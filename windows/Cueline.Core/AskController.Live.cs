namespace Cueline.Core;

/// <summary>
/// Keep listening during a call (AskController+Live.swift, LiveListener.swift). Off by default. With the switch on, the
/// listen that sends the call's first Ask goes on until the switch is turned off, End Call, a new script or quit. From then
/// on one press sends the last 90 s heard at once, with no listening card, and chips and a typed follow-up on an answer
/// card send them too. The words stay in memory: they leave the PC only when the presenter asks or chooses End Call.
/// </summary>
public sealed partial class AskController
{
    /// <summary>A start with no answer after this long has failed, so it is tried again.</summary>
    public const double LiveStartLimit = 20;

    readonly LiveListening live = new();
    readonly CallTranscript kept = new();
    AskTranscript? hearing;      // what the listen now going writes
    double listenedAt;           // when it began
    string? liveHeard;           // the window this press, chip or typed question sends, for Send
    bool sentFromWindow;
    IDisposable? liveWait, liveSecond;   // the retry or the start's limit; the clock that cuts chunks

    /// <summary>Keep listening is on for this call, also while it is paused or being started again.</summary>
    public bool LiveOn => live.Engaged;
    public bool LiveHearing => live.Hearing;

    /// <summary>Also for the PC sleeping, being locked or changing user, which the app reports.</summary>
    public void Live(LiveEvent e)
    {
        var was = live.Phase;
        foreach (var effect in live.Handle(e))
            switch (effect)
            {
                case LiveEffect.StartListener:
                    kept.Begin(host.Now);
                    Wait(LiveStartLimit, () => Live(new LiveEvent.Started(false, host.Now)));
                    ears.Start(host.Settings.AskHearing);
                    break;
                case LiveEffect.StopListener:
                    Wait(0, null);
                    ears.Stop();
                    kept.EndChunk(host.Now);
                    break;
                case LiveEffect.ScheduleRetry r: Wait(r.Seconds, () => Live(new LiveEvent.RetryTimer())); break;
                case LiveEffect.Note n: host.SetStatus(n.Text, 8); break;
            }
        if (live.Phase == was) return;
        if (live.Hearing) { Wait(0, null); liveSecond ??= host.After(1, LiveTick); }
        else { liveSecond?.Dispose(); liveSecond = null; }
        Render();
        host.LiveChanged();
    }

    void Wait(double seconds, Action? then)
    {
        liveWait?.Dispose();
        liveWait = then is null ? null : host.After(seconds, then);
    }

    /// <summary>Once a second while the call is heard.</summary>
    void LiveTick()
    {
        liveSecond = host.After(1, LiveTick);
        kept.Trim(host.Now);
        if (kept.ShouldCut(host.Now)) NewChunk();
    }

    void NewChunk()
    {
        kept.EndChunk(host.Now);
        ears.Fresh();
    }

    /// <summary>The call's audio opened, or could not be opened or kept. A plain listen says so on its card instead.</summary>
    void CallHeard(bool yes)
    {
        if (live.Phase == LivePhase.Starting) Live(new LiveEvent.Started(yes, host.Now));
        else if (!yes) Live(new LiveEvent.Broke(host.Now));
    }

    /// <summary>The window for the next press, null when Keep listening is not on. Tells the flow about it.</summary>
    string? Window()
    {
        var window = LiveOn ? kept.Recent(host.Now) : null;
        flow.SetLive(window is not null, window is { Length: > 0 });
        return window;
    }

    /// <summary>A press of a key or the pill: never a chip or a typed question, even on the card one of them answered.</summary>
    void Pressed(AskEvent e)
    {
        request = null;
        reusesHeard = false;
        liveHeard = Window();
        Event(e);
        liveHeard = null;
    }

    /// <summary>The listen that sends this Ask goes on for the rest of the call.</summary>
    void KeepListening()
    {
        liveHeard = hearing?.Text ?? "";   // now: the transcript goes on changing
        if (liveHeard.Length > 0) lastHeard = liveHeard;
        kept.Begin(listenedAt);
        if (hearing is not null) kept.Heard(hearing, host.Now);
        Live(new LiveEvent.Adopted(ears.HearsCall, host.Now));
    }

    /// <summary>The switch in Settings. Off stops listening, and what was heard stays for the recap. On starts nothing: the
    /// next Ask does.</summary>
    public void KeepListeningSwitched()
    {
        if (!host.Settings.AskKeepListening) Live(new LiveEvent.Stop());
    }
}
