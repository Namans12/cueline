namespace Cueline.Core;

public enum LivePhase
{
    Off,
    /// <summary>The listener is being started.</summary>
    Starting,
    On,
    /// <summary>The PC is asleep or locked, or another user has it: nothing is heard until that is over.</summary>
    Paused,
    /// <summary>The listener failed and is stopped; it starts again after a wait.</summary>
    Retrying,
    /// <summary>Too many failures: stopped until the next Ask.</summary>
    Failed,
}

public abstract record LiveEvent
{
    /// <summary>Start the listener (a chip on an answer card was the call's first Ask).</summary>
    public sealed record Start : LiveEvent;
    /// <summary>The listen the first Ask began goes on. `Ok`: the call is heard.</summary>
    public sealed record Adopted(bool Ok, double At) : LiveEvent;
    /// <summary>The start is over. `Ok`: the call is heard.</summary>
    public sealed record Started(bool Ok, double At) : LiveEvent;
    /// <summary>The call's audio or its recogniser stopped.</summary>
    public sealed record Broke(double At) : LiveEvent;
    /// <summary>The switch was turned off, End Call, a new script or quit.</summary>
    public sealed record Stop : LiveEvent;
    public sealed record Sleep : LiveEvent;
    public sealed record Wake : LiveEvent;
    public sealed record Lock : LiveEvent;
    public sealed record Unlock : LiveEvent;
    /// <summary>Another user took the PC, and came back. Kept apart from the lock, so the end of one never ends the other.</summary>
    public sealed record SwitchedOut : LiveEvent;
    public sealed record SwitchedIn : LiveEvent;
    public sealed record RetryTimer : LiveEvent;
}

public abstract record LiveEffect
{
    public sealed record StartListener : LiveEffect;
    public sealed record StopListener : LiveEffect;
    public sealed record ScheduleRetry(double Seconds) : LiveEffect;
    public sealed record Note(string Text) : LiveEffect;
}

/// <summary>
/// Whether Keep listening hears the call (LiveListening.swift): pure, so every rule is checked. It runs from the call's
/// first Ask until the switch is turned off, End Call, a new script or quit. Sleep and a locked screen pause it. A listener
/// that fails is started again after growing waits, and after too many failures it stops until the next Ask, with a note.
/// </summary>
public sealed class LiveListening
{
    public static readonly double[] Backoff = [1, 2, 4, 8, 15];
    /// <summary>The wait after waking or unlocking, for the audio to come back.</summary>
    public const double ResumeDelay = 2;
    /// <summary>A run shorter than this that fails is a quick failure; a longer one starts that count again.</summary>
    public const double QuickRun = 30;
    /// <summary>It stops at this many quick failures in a row, this many of any kind in FailureWindow seconds, or in a call.</summary>
    public const int MaxQuickFailures = 6, MaxFailures = 12, MaxFailuresPerCall = 30;
    public const double FailureWindow = 600;
    public const string StoppedNote = "Keep listening stopped. Your next Ask starts it again.";

    bool asleep, locked, switchedOut;
    int quick, total;
    readonly List<double> failures = [];
    double? runFrom;

    public LivePhase Phase { get; private set; }
    /// <summary>On for this call: a press answers from what was heard, even while the listener is being started again.</summary>
    public bool Engaged => Phase is not (LivePhase.Off or LivePhase.Failed);
    /// <summary>The call is being heard now: the dot is solid only then.</summary>
    public bool Hearing => Phase == LivePhase.On;

    bool Held => asleep || locked || switchedOut;

    public IReadOnlyList<LiveEffect> Handle(LiveEvent e)
    {
        switch (e)
        {
            case LiveEvent.Start when !Engaged:
                Reset();
                if (Held) { Phase = LivePhase.Paused; return []; }
                Phase = LivePhase.Starting;
                return [new LiveEffect.StartListener()];
            case LiveEvent.Adopted a when !Engaged:
                Reset();
                if (Held) { Phase = LivePhase.Paused; return [new LiveEffect.StopListener()]; }
                return Began(a.Ok, a.At);
            case LiveEvent.Started s when Phase == LivePhase.Starting:
                return Began(s.Ok, s.At);
            case LiveEvent.Broke b when Phase == LivePhase.On:
                return Fail(b.At, b.At - runFrom < QuickRun);
            case LiveEvent.Stop:
                var was = Engaged;
                Phase = LivePhase.Off;
                Reset();
                return was ? [new LiveEffect.StopListener()] : [];
            case LiveEvent.Sleep: asleep = true; return Pause();
            case LiveEvent.Lock: locked = true; return Pause();
            case LiveEvent.SwitchedOut: switchedOut = true; return Pause();
            case LiveEvent.Wake: asleep = false; return Resume();
            case LiveEvent.Unlock: locked = false; return Resume();
            case LiveEvent.SwitchedIn: switchedOut = false; return Resume();
            case LiveEvent.RetryTimer when Phase == LivePhase.Retrying:
                Phase = LivePhase.Starting;
                return [new LiveEffect.StartListener()];
            default:
                return [];
        }
    }

    LiveEffect[] Pause()
    {
        if (Phase is not (LivePhase.Starting or LivePhase.On or LivePhase.Retrying)) return [];
        Phase = LivePhase.Paused;
        return [new LiveEffect.StopListener()];
    }

    LiveEffect[] Resume()
    {
        if (Phase != LivePhase.Paused || Held) return [];
        quick = 0;
        Phase = LivePhase.Retrying;
        return [new LiveEffect.ScheduleRetry(ResumeDelay)];
    }

    LiveEffect[] Began(bool ok, double at)
    {
        if (!ok) return Fail(at, quickly: true);
        Phase = LivePhase.On;
        runFrom = at;
        return [];
    }

    void Reset()
    {
        quick = total = 0;
        failures.Clear();
        runFrom = null;
    }

    LiveEffect[] Fail(double at, bool quickly)
    {
        quick = quickly ? quick + 1 : 0;
        total++;
        failures.RemoveAll(t => at - t >= FailureWindow);
        failures.Add(at);
        runFrom = null;
        if (quick >= MaxQuickFailures || failures.Count >= MaxFailures || total >= MaxFailuresPerCall)
        {
            Phase = LivePhase.Failed;
            return [new LiveEffect.StopListener(), new LiveEffect.Note(StoppedNote)];
        }
        Phase = LivePhase.Retrying;
        return [new LiveEffect.StopListener(), new LiveEffect.ScheduleRetry(Backoff[Math.Clamp(quick - 1, 0, Backoff.Length - 1)])];
    }
}
