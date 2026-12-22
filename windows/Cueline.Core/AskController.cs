namespace Cueline.Core;

/// <summary>What Ask needs from the app: the strip's page, the voice mode, the settings and a clock.</summary>
public interface IAskHost
{
    void Send(string fn, params object?[] args);
    void SetStatus(string text, double? clearAfter);
    /// <summary>Pause and resume the strip through the page's pause and play, never its toggle.</summary>
    void Pause();
    void Resume();
    /// <summary>The page started again while Ask held the strip paused: it must come back as it was before.</summary>
    void EndedByRestart(AskRunningMode was);
    PresenterSettings Settings { get; }
    void Apply(PresenterSettings s);
    /// <summary>Seconds on a steady clock.</summary>
    double Now { get; }
    /// <summary>Runs `action` once after `seconds`, on the same thread; disposing it first stops that.</summary>
    IDisposable After(double seconds, Action action);
}

/// <summary>What hears the call. Everything is called and raised on the UI thread.</summary>
public interface IAskEars
{
    event Action<AskTranscript>? Updated;
    event Action<string>? Noted;
    void Start(Hearing hearing);
    /// <summary>The caller icon closes the microphone at once and forgets what it heard.</summary>
    void SetHearing(Hearing hearing);
    /// <summary>Stops listening and gives what was heard, which never changes afterwards.</summary>
    AskTranscript Stop();
}

/// <summary>Runs the user's own Claude Code. `events` is called on the UI thread, and never after Cancel.</summary>
public interface IAskRunner
{
    void Ask(string user, string model, string rules, Action<ClaudeEvent> events);
    void Cancel();
}

/// <summary>
/// Ask during a call (AskController.swift and its parts): carries out what AskFlow decides. It listens, sends the words
/// heard and the script lines around the presenter's place to the user's own Claude Code, and streams the answer onto
/// the strip. The strip pauses while Ask listens and while a card shows, and resumes only if it ran.
/// </summary>
public sealed class AskController
{
    readonly IAskHost host;
    readonly IAskEars ears;
    readonly IAskRunner runner;

    readonly AskFlow flow = new();
    readonly AskPlayback playback = new();
    readonly AskAnswer answer = new();
    readonly AskMemory memory = new();   // this call's earlier exchanges, in memory only
    readonly AskKeyGate key = new();
    IDisposable? ticker, contextTimeout;
    AskTranscript heard = new();
    string note = "", question = "", sentHeard = "", lastShown = "";
    string? pluginCard;                  // the text of a plugin card, while one shows
    bool heardCallSent;
    int? waitingForContext;              // the question waiting for the page's script lines
    int call, askedCall;                 // which call this is, and the one the Ask being answered was sent in

    public AskController(IAskHost host, IAskEars ears, IAskRunner runner)
    {
        (this.host, this.ears, this.runner) = (host, ears, runner);
        ears.Updated += HeardUpdate;
        ears.Noted += Show;
    }

    public AskState State => flow.State;

    // ---- input ----

    public void KeyDown() { if (key.Down(host.Now)) Event(new AskEvent.KeyDown(host.Now)); }
    public void KeyUp() { if (key.Up()) Event(new AskEvent.KeyUp(host.Now)); }

    /// <summary>The Ask pill (or the self-check): a press with no hold.</summary>
    public void Press() => Event(new AskEvent.PillClick(host.Now));
    public void Cancel() => Event(new AskEvent.Cancel());
    public void Close() => Event(new AskEvent.Close());

    /// <summary>The plugin's card: plain text with no question, in place of any card. Null when it shows, else why not.</summary>
    public string? ShowCard(string text)
    {
        if (flow.State is AskState.Listening or AskState.Thinking) return PluginTool.Busy;
        EndAnswer();   // an answer still streaming in must not write over it
        pluginCard = text;
        Event(new AskEvent.Show());
        return null;
    }

    public void HearSwitch() => SetHearing(host.Settings.AskHearing == Hearing.Caller ? Hearing.CallerAndMe : Hearing.Caller);

    /// <summary>The page's position messages: what the strip is doing.</summary>
    public void Position(string? mode, bool? playing)
    {
        if (mode is not null && playing is { } p) playback.Observe(mode == "voice", p);
    }

    /// <summary>The hear pill, the tray and Settings: saved, shown everywhere, and applied at once while listening.</summary>
    public void SetHearing(Hearing h)
    {
        if (host.Settings.AskHearing == h) return;
        var s = host.Settings.Clone();
        s.AskHearing = h;
        host.Apply(s);
        if (flow.State is AskState.Listening) ears.SetHearing(h);
    }

    /// <summary>Another script was loaded: a new call, so the earlier exchanges are forgotten.</summary>
    public void ScriptLoaded()
    {
        call++;   // an Ask still running keeps its card, but its answer is not part of the new call
        memory.Clear();
    }

    /// <summary>The page's web process died, or the page started again: Ask goes back to idle with everything stopped,
    /// and what it paused comes back as it was.</summary>
    public void PageRestarted()
    {
        var was = playback.Restart();   // first: going idle below forgets it
        Event(new AskEvent.PageRestarted());
        if (was is { } w) host.EndedByRestart(w);
        lastShown = "";   // a new page: show the state again
    }

    /// <summary>The app is quitting: the ears stop and a running Claude Code is ended.</summary>
    public void Quit()
    {
        ears.Stop();
        EndAnswer();
        ticker?.Dispose();
        ticker = null;
    }

    // ---- the flow ----

    void Event(AskEvent e)
    {
        foreach (var effect in flow.Handle(e, playback.WasRunning))
            switch (effect)
            {
                case AskEffect.PausePlayback: if (playback.Pause() is not null) host.Pause(); break;
                case AskEffect.ResumePlayback: if (playback.Resume() is not null) host.Resume(); break;
                case AskEffect.StartListening: StartListening(); break;
                case AskEffect.StopListening: heard = ears.Stop(); break;
                case AskEffect.Send: Send(); break;
                case AskEffect.CancelAnswer: EndAnswer(); break;
                case AskEffect.Note n: Show(n.Text); break;
            }
        if (flow.State is not AskState.Answer) pluginCard = null;
        if (flow.State is AskState.Idle)
        {
            playback.End();
            EndAnswer();
            ticker?.Dispose();
            ticker = null;
        }
        else
        {
            if (flow.State is AskState.Listening) EndAnswer();
            ticker ??= host.After(1, Tick);
        }
        Render();
    }

    void Tick()
    {
        ticker = null;
        Event(new AskEvent.Tick(host.Now));   // starts the next second, unless Ask is idle now
    }

    /// <summary>Stops a Claude Code still running for an earlier or closed question; its events are dropped.</summary>
    void EndAnswer()
    {
        runner.Cancel();
        answer.Drop();
        StopWaiting();
    }

    void StopWaiting()
    {
        waitingForContext = null;
        contextTimeout?.Dispose();
        contextTimeout = null;
    }

    // ---- listening ----

    void StartListening()
    {
        note = "";
        heardCallSent = false;
        heard = new AskTranscript();
        ears.Start(host.Settings.AskHearing);
    }

    void HeardUpdate(AskTranscript t)
    {
        if (flow.State is not AskState.Listening) return;
        Event(new AskEvent.Sendable(t.HasWords));
        if (!t.HeardCall || heardCallSent) return;
        heardCallSent = true;
        Event(new AskEvent.HeardCall());
    }

    /// <summary>A note goes on the listening card; with no card it shows in the strip's pill for a few seconds.</summary>
    void Show(string text)
    {
        if (flow.State is AskState.Listening) { note = text; Render(); }
        else if (flow.State is AskState.Idle) host.SetStatus(text, 5);
    }

    // ---- sending ----

    /// <summary>Asks the page for the script lines around the current one; with no reply in 0.5 s it sends without.</summary>
    void Send()
    {
        var id = answer.Begin();
        askedCall = call;
        sentHeard = heard.Text;
        question = AskQuestion.Pick(sentHeard);
        waitingForContext = id;
        contextTimeout = host.After(0.5, () => Context(ScriptContext.None));
        host.Send("askContext");
    }

    /// <summary>The script lines the page gave. Only they, the words heard and this call's earlier exchanges leave the
    /// PC, through the user's own Claude Code.</summary>
    public void Context(ScriptContext script)
    {
        if (waitingForContext is not { } id) return;
        StopWaiting();
        if (!answer.IsCurrent(id)) return;
        runner.Ask(AskPrompt.User(sentHeard, script, memory.Exchanges), host.Settings.AskModel, AskPrompt.Rules, e => Answered(e, id));
    }

    void Answered(ClaudeEvent e, int id)
    {
        var outcome = answer.Take(e, id);
        if (outcome.Kind == AskOutcomeKind.Ignore) return;
        if (askedCall == call) memory.Record(question, outcome);
        if (answer.StoppedToolCall) runner.Cancel();   // so it does not loop on tokens
        Event(outcome.Kind switch
        {
            AskOutcomeKind.Text => new AskEvent.AnswerStarted(),
            AskOutcomeKind.Failed => new AskEvent.Failed(outcome.Text),
            _ => new AskEvent.AnswerDone(),   // a cut-off answer keeps its text, marked, on the answer card
        });
    }

    // ---- the page ----

    void Render()
    {
        object card = flow.State switch
        {
            AskState.Listening => new { state = "listening", note },
            AskState.Thinking => new { state = "thinking" },
            AskState.Answer when pluginCard is not null => new { state = "answer", question = "", answer = pluginCard },
            AskState.Answer => new { state = "answer", question, answer = answer.Shown },
            AskState.Error e => new { state = "error", note = e.Message },
            _ => new { state = "idle" },
        };
        var js = Bridge.Call("ask", card);
        if (js == lastShown) return;
        lastShown = js;
        host.Send("ask", card);
    }
}
