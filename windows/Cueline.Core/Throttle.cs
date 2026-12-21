namespace Cueline.Core;

/// <summary>Spacing for calls to the strip: at most one every `interval` seconds. Port of Throttle in Transcript.swift.</summary>
public static class Throttle
{
    public const double Interval = 0.1;

    /// <summary>Seconds to wait before the next call may go (0: now).</summary>
    public static double Delay(double now, double? lastSent, double interval = Interval) =>
        lastSent is { } last ? Math.Max(0, last + interval - now) : 0;
}

/// <summary>
/// Sends the running transcript to the strip at most 10 times a second: the newest text only, never the same text
/// twice in a row. The queue and flush of Speech.swift, with the clock and the timer passed in so it can be checked.
/// Call it on one thread (the UI thread).
/// </summary>
public sealed class SpeechSender
{
    readonly Func<double> clock;
    readonly Action<double, Action> after;
    readonly Action<string> send;
    readonly Action reset;
    string? pending;
    string lastSent = "";
    double? lastSentAt;
    bool flushScheduled;

    /// <param name="clock">Seconds on a steady clock.</param>
    /// <param name="after">Runs the action once after that many seconds, on the same thread.</param>
    /// <param name="send">Sends `presenter.speech(text)`.</param>
    /// <param name="reset">Sends `presenter.speechReset()`.</param>
    public SpeechSender(Func<double> clock, Action<double, Action> after, Action<string> send, Action reset)
    {
        this.clock = clock; this.after = after; this.send = send; this.reset = reset;
    }

    /// <summary>Speech is on. Nothing is sent while it is off, even a flush that was already waiting.</summary>
    public bool Running { get; set; }

    /// <summary>The recogniser started a new transcript: words heard before never count.</summary>
    public void NewTranscript()
    {
        pending = null;
        lastSent = "";
        reset();
    }

    public void Queue(string text)
    {
        pending = text;
        if (flushScheduled) return;
        var wait = Throttle.Delay(clock(), lastSentAt);
        if (wait == 0) { Flush(); return; }
        flushScheduled = true;
        after(wait, () =>
        {
            flushScheduled = false;
            Flush();
        });
    }

    void Flush()
    {
        if (!Running || pending is not { } text) return;
        pending = null;
        if (text == lastSent) return;
        lastSent = text;
        lastSentAt = clock();
        send(text);
    }
}
