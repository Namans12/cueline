namespace Cueline.Core;

/// <summary>
/// Ask during a call (AskController.swift and its parts): carries out what AskFlow decides. It listens, sends the words
/// heard and the script lines around the presenter's place to the user's own assistant, and streams the answer onto
/// the strip. The strip pauses while Ask listens and while a card shows, and resumes only if it ran.
/// </summary>
public sealed partial class AskController
{
    readonly IAskHost host;
    readonly IAskEars ears;
    readonly IAskRunner runner;

    readonly AskFlow flow = new();
    readonly AskPlayback playback = new();
    readonly AskAnswer answer = new();
    readonly AskMemory memory = new();   // this call's earlier exchanges, in memory only
    readonly AskKeyGate key = new();
    readonly AskChats chats;             // which chat this call is in
    IDisposable? ticker, contextTimeout;
    AskTranscript heard = new();
    string note = "", question = "", sentHeard = "", lastShown = "";
    string? pluginCard;                  // the text of a plugin card, while one shows
    bool heardCallSent;
    AskRequest? request;                 // a chip's request, for the Ask it starts
    bool reusesHeard;                    // that Ask sends the last words again, so memory does not keep them twice
    string lastHeard = "";               // the last words heard in this call, for a chip when this listen heard nothing
    string askedQuestion = "", askedHeard = "";   // what memory keeps with the answer that is coming
    AskRequest? sentRequest;
    int? waitingForContext;              // the question waiting for the page's script lines
    int call, askedCall;                 // which call this is, and the one the Ask being answered was sent in

    public AskController(IAskHost host, IAskEars ears, IAskRunner runner, IAskRunner recapRunner)
    {
        (this.host, this.ears, this.runner, this.recapRunner) = (host, ears, runner, recapRunner);
        chats = new(() => host.Settings, Directory.Exists);
        chats.Changed += host.ChatChanged;
        ears.Updated += HeardUpdate;
        ears.Noted += Show;
        ears.CallHeard += CallHeard;
    }

    public AskState State => flow.State;
    /// <summary>This call's chat, when the assistant keeps it.</summary>
    public CallChat? CallChat => chats.Current;

    // ---- input ----

    public void KeyDown()
    {
        if (RecapRefuses() || !key.Down(host.Now)) return;
        pressedAt = host.Now;
        Event(new AskEvent.KeyDown(host.Now));
    }
    public void KeyUp() { if (key.Up() && !Recapping) Pressed(new AskEvent.KeyUp(host.Now)); }

    /// <summary>The Ask pill (or the self-check): a press with no hold.</summary>
    public void Press() { if (!RecapRefuses()) Pressed(new AskEvent.PillClick(host.Now)); }
    public void Cancel() => Event(new AskEvent.Cancel());
    public void Close() => Event(new AskEvent.Close());

    /// <summary>A chip. While listening it stops and sends now; on an answer card it sends a new Ask on the words already
    /// heard, without listening again (AskController+Request.swift).</summary>
    public void Request(AskPreset preset)
    {
        if (pluginCard is not null || OnRecapCard || flow.State is AskState.Idle or AskState.Thinking) return;   // such a card has no call to work from
        var listening = flow.State is AskState.Listening;
        var window = Window();
        request = AskRequest.Preset(preset);
        reusesHeard = window is null ? !listening : window.Length == 0;
        liveHeard = window;
        Event(new AskEvent.Requested(host.Now, heard.HasWords || lastHeard.Length > 0 || memory.Exchanges.Count > 0 || window is { Length: > 0 }));
        liveHeard = null;
        if (flow.State is AskState.Error) request = null;   // nothing to work from: the card says so, and nothing was sent
        else if (!listening && host.Settings.AskKeepListening) Live(new LiveEvent.Start());   // it was the call's first Ask
    }

    /// <summary>The plugin's card: plain text with no question, in place of any card. Null when it shows, else why not.</summary>
    public string? ShowCard(string text)
    {
        if (Recapping) return RecapBusy;
        if (flow.State is AskState.Listening or AskState.Thinking) return PluginTool.Busy;
        Put(text);
        return null;
    }

    /// <summary>A plain card in place of any card.</summary>
    void Put(string text)
    {
        EndAnswer();   // an answer still streaming in must not write over it
        CloseTyping(closeBlank: false);   // this card replaces the one the field was on
        questionCard = false;
        LiveCard();
        pluginCard = text;
        Event(new AskEvent.Show());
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
        if (h == Hearing.Caller) kept.DropMe();
        if (flow.State is not AskState.Listening && !LiveOn) return;
        if (LiveOn && h == Hearing.CallerAndMe) NewChunk();   // this one has already forgotten the microphone for good
        ears.SetHearing(h);
    }

    /// <summary>Another script was loaded: a new call, so the earlier exchanges are forgotten.</summary>
    public void ScriptLoaded()
    {
        CloseTyping(resume: false);   // the new script does not start playing by itself
        // A card the presenter paged to keeps the answer it shows, as a plain card: it belongs to the old call.
        if (flow.State is AskState.Answer && pluginCard is null && history.Shown is { } old) pluginCard = old.Answer;
        call++;   // an Ask still running keeps its card, but its answer is not part of the new call
        Live(new LiveEvent.Stop());
        memory.Clear();
        ForgetWords();
        callEnded = false;
        unseen = 0;
        history.Clear();
        recorded = false;
        chats.Reset();
        Render();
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

    /// <summary>The new page is ready: it shows a card or Keep listening's dot again.</summary>
    public void PageReady()
    {
        if (LiveOn) Render();
    }

    /// <summary>The app is quitting: the ears stop and a running assistant is ended.</summary>
    public void Quit()
    {
        Live(new LiveEvent.Stop());
        kept.Clear(host.Now);
        ears.Stop();
        EndAnswer();
        job = null;
        recapRunner.Cancel();
        ticker?.Dispose();
        ticker = null;
    }
}
