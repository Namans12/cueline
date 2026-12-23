using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The strip, the clock, the ears and Claude Code, writing down what they are asked to do.</summary>
sealed class World : IAskHost, IAskEars, IAskRunner
{
    public readonly List<string> Log = [];
    public PresenterSettings Settings { get; set; } = new();
    public double Now { get; set; } = 100;
    readonly List<(double At, Action Do)> timers = [];
    AskTranscript heard = new();
    public Action<ClaudeEvent>? Answer;
    public string Prompt = "", Model = "";
    public string Card => Log.LastOrDefault(l => l.StartsWith("presenter.ask(")) ?? "";

    public void Send(string fn, params object?[] args) => Log.Add(Bridge.Call(fn, args));
    public void SetStatus(string text, double? clearAfter) => Log.Add($"status {text} {clearAfter}");
    public void Pause() => Log.Add("pause");
    public void Resume() => Log.Add("resume");
    public void EndedByRestart(AskRunningMode was) => Log.Add("restart " + was);
    public void Apply(PresenterSettings s) { Settings = s; Log.Add("apply " + s.AskHearing); }

    public IDisposable After(double seconds, Action action)
    {
        var t = (Now + seconds, action);
        timers.Add(t);
        return new Gone(() => timers.Remove(t));
    }

    sealed class Gone(Action end) : IDisposable { public void Dispose() => end(); }

    /// <summary>Time passes; timers fire in order.</summary>
    public void Wait(double seconds)
    {
        var end = Now + seconds;
        while (timers.Count > 0 && timers.MinBy(t => t.At) is var next && next.At <= end)
        {
            timers.Remove(next);
            Now = next.At;
            next.Do();
        }
        Now = end;
    }

    /// <summary>The strip has the keyboard; it cannot while it is hidden.</summary>
    public bool Keyboard, Hidden;
    public bool BeginTyping() { Log.Add("keyboard"); return Keyboard = !Hidden; }
    public void EndTyping(bool hiding) { Log.Add("keyboard back" + (hiding ? ", hiding" : "")); Keyboard = false; }

    public event Action<AskTranscript>? Updated;
    public event Action<string>? Noted;
    public bool Listening;
    public event Action<bool>? CallHeard;
    /// <summary>The call's audio opened, or was lost.</summary>
    public void Call(bool heard) { HearsCall = heard; CallHeard?.Invoke(heard); }
    public bool HearsCall { get; set; } = true;
    double heardFrom;
    public int LiveChanges;
    public void LiveChanged() => LiveChanges++;
    void IAskEars.Fresh() { heard = new(); heardFrom = Now; Log.Add("ears fresh"); }
    void IAskEars.Start(Hearing h) { heard = new(); heardFrom = Now; Listening = true; Log.Add("ears " + h); }
    void IAskEars.SetHearing(Hearing h) { if (h == Hearing.Caller) heard.DropMe(); Log.Add("ears switch " + h); }
    AskTranscript IAskEars.Stop() { if (Listening) Log.Add("ears stop"); Listening = false; return heard; }
    public void Hear(Speaker who, string running) { heard.Update(who, running, Now - heardFrom); Updated?.Invoke(heard); }
    public void EarNote(string t) => Noted?.Invoke(t);

    void IAskRunner.Ask(AssistantAsk ask, Action<ClaudeEvent> events)
    {
        Expect(ask.Rules == AskPrompt.RulesFor(Settings.AskMode, Settings.AskInstructions, ask.Screen is not null));
        (Prompt, Model, Answer, Asked) = (ask.User, ask.Model, events, ask);
        Log.Add("claude " + ask.Model);
    }
    /// <summary>The picture being taken: call it with what was taken.</summary>
    public Action<ScreenShot?>? Picture;
    public int Pictures;
    public void TakePicture(Action<ScreenShot?> then) => (Picture, Pictures) = (then, Pictures + 1);
    /// <summary>The recap's own runner.</summary>
    public readonly RecapWorld Recap = new();
    public readonly List<string> Saved = [];
    public string? SaveFailure;
    public void SaveRecap(string folder, string title, DateTime at, string markdown, Action<string?> then) { Saved.Add($"{folder}|{title}|{markdown}"); then(SaveFailure); }
    public AssistantAsk? Asked;
    /// <summary>A Claude chat being read for its text: call it with what was found.</summary>
    public Action<string?>? Excerpt;
    public void ReadChat(string id, Action<string?> then) { Log.Add("read " + id); Excerpt = then; }
    public void ChatChanged() => Log.Add("chat");
    void IAskRunner.Cancel() { if (Answer is not null) Log.Add("claude cancel"); Answer = null; }
}

sealed class RecapWorld : IAskRunner
{
    public AssistantAsk? Asked;
    public Action<ClaudeEvent>? Answer;
    public int Runs;
    public void Ask(AssistantAsk ask, Action<ClaudeEvent> events) => (Asked, Answer, Runs) = (ask, events, Runs + 1);
    public void Cancel() => Answer = null;
}
