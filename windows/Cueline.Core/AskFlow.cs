namespace Cueline.Core;

public abstract record AskState
{
    public sealed record Idle : AskState;
    public sealed record Listening(double Since) : AskState;
    public sealed record Thinking(double Since) : AskState;
    public sealed record Answer : AskState;
    public sealed record Error(string Message) : AskState;
}

public abstract record AskEvent
{
    public sealed record KeyDown(double At) : AskEvent;
    public sealed record KeyUp(double At) : AskEvent;
    public sealed record PillClick(double At) : AskEvent;
    public sealed record Tick(double At) : AskEvent;
    public sealed record HeardCall : AskEvent;
    /// <summary>Whether what was heard so far has any words to send.</summary>
    public sealed record Sendable(bool Yes) : AskEvent;
    public sealed record AnswerStarted : AskEvent;
    public sealed record AnswerDone : AskEvent;
    public sealed record Failed(string Message) : AskEvent;
    public sealed record Close : AskEvent;
    public sealed record Cancel : AskEvent;
    /// <summary>A card that is not an answer coming in: the plugin's, an old answer, or the one that holds only the field.</summary>
    public sealed record Show : AskEvent;
    public sealed record PageRestarted : AskEvent;
    /// <summary>A chip: while listening, stop and send now; on an answer or error card, send a new Ask without listening.
    /// `Earlier`: this call has something to work from besides this listen's words.</summary>
    public sealed record Requested(double At, bool Earlier) : AskEvent;
    /// <summary>A typed follow-up, sent from the card it was typed on: like a chip, but always with something to work from.</summary>
    public sealed record Typed(double At) : AskEvent;
    /// <summary>A screen Ask that cannot go: no picture could be taken. The error card, in place of whatever was happening.</summary>
    public sealed record ScreenFailed(string Message) : AskEvent;
}

public abstract record AskEffect
{
    public sealed record StartListening : AskEffect;
    public sealed record StopListening : AskEffect;
    /// <summary>Keep listening: the listen that sends this Ask goes on for the rest of the call instead of stopping.</summary>
    public sealed record KeepListening : AskEffect;
    public sealed record Send : AskEffect;
    public sealed record CancelAnswer : AskEffect;
    public sealed record PausePlayback : AskEffect;
    public sealed record ResumePlayback : AskEffect;
    public sealed record Note(string Text) : AskEffect;
}

/// <summary>
/// The Ask state machine (AskFlow.swift): pure, so every rule is checked. The app feeds it events and carries out the
/// effects. A press is decided when the key comes up, so a hold of 0.8 s or more can cancel instead.
/// </summary>
public sealed class AskFlow
{
    public const double HoldToCancel = 0.8, ListenLimit = 60, CallNoteAfter = 10;
    /// <summary>The error card when a chip is tapped and there is nothing to work from.</summary>
    public const string NothingHeardYet = "Nothing heard yet. Press Ask and let the caller speak first.";

    public AskState State { get; private set; } = new AskState.Idle();
    /// <summary>Seconds a question may take: the chosen assistant's.</summary>
    public int AnswerLimit { get; set; } = Assistant.Claude.TimeoutSeconds();
    double? keyDownAt;
    bool sendable, heardCall, callNoteShown;
    bool live, liveWords;

    /// <summary>The Keep listening switch is on: the send that ends a listen keeps the listener going.</summary>
    public bool KeepOnSend;
    /// <summary>Before a press: Keep listening is on for this call, and there are words in the window it would send.</summary>
    public void SetLive(bool on, bool hasWords) => (live, liveWords) = (on, hasWords);

    /// <summary>`playbackWasRunning` is what the caller remembered when listening began; it only decides whether to
    /// resume.</summary>
    public IReadOnlyList<AskEffect> Handle(AskEvent e, bool playbackWasRunning)
    {
        AskEffect[] resume = playbackWasRunning ? [new AskEffect.ResumePlayback()] : [];
        switch (e)
        {
            case AskEvent.KeyDown k:
                keyDownAt = k.At;
                return [];
            case AskEvent.KeyUp k:
                if (keyDownAt is not { } down) return [];
                keyDownAt = null;
                // The small allowance keeps a hold of exactly 0.8 s from missing by floating-point rounding.
                if (State is AskState.Listening && k.At - down >= HoldToCancel - 1e-9) return Cancel(resume);
                return Press(k.At, down, resume);
            case AskEvent.PillClick p:
                return Press(p.At, p.At, resume);
            case AskEvent.Tick t:
                return Tick(t.At, resume);
            case AskEvent.HeardCall when State is AskState.Listening:
                heardCall = true;
                return [];
            case AskEvent.Sendable s when State is AskState.Listening:
                sendable = s.Yes;
                return [];
            case AskEvent.AnswerStarted or AskEvent.AnswerDone when State is AskState.Thinking:
                State = new AskState.Answer();
                return [];
            case AskEvent.Failed f when State is AskState.Thinking:
                State = new AskState.Error(f.Message);
                return [];
            case AskEvent.Close when State is AskState.Answer or AskState.Error:
                State = new AskState.Idle();
                return resume;
            case AskEvent.Cancel:
                return Cancel(resume);
            case AskEvent.Show when State is AskState.Idle or AskState.Answer or AskState.Error:
                // Like an Ask: what runs pauses, and a close resumes it. It replaces a card.
                var idle = State is AskState.Idle;
                State = new AskState.Answer();
                return idle ? [new AskEffect.PausePlayback()] : [];
            case AskEvent.Requested r:
                return Requested(r.At, r.Earlier);
            case AskEvent.Typed y when State is AskState.Answer or AskState.Error:
                return Requested(y.At, true);
            case AskEvent.ScreenFailed f:
                var was = State;
                State = new AskState.Error(f.Message);
                return was switch
                {
                    AskState.Idle => [new AskEffect.PausePlayback()],
                    AskState.Listening => [new AskEffect.StopListening()],
                    AskState.Thinking => [new AskEffect.CancelAnswer()],
                    _ => [],
                };
            case AskEvent.PageRestarted:
                return Cancel([]);
            default:
                return [];
        }
    }

    void BeginListening(double t)
    {
        State = new AskState.Listening(t);
        sendable = heardCall = callNoteShown = false;
    }

    /// <summary>`t` is when the press ended (a send counts its 30 s from there); `start` is when it began (listening
    /// counts from there).</summary>
    AskEffect[] Press(double t, double start, AskEffect[] resume)
    {
        if (live && State is not AskState.Listening)   // one press sends what was heard, with no listening card
        {
            if (!liveWords) return [new AskEffect.Note(AskWindow.NothingHeard)];
            var idle = State is AskState.Idle;
            State = new AskState.Thinking(t);
            return [idle ? new AskEffect.PausePlayback() : new AskEffect.CancelAnswer(), new AskEffect.Send()];
        }
        switch (State)
        {
            case AskState.Idle:
                BeginListening(start);
                return [new AskEffect.PausePlayback(), new AskEffect.StartListening()];
            case AskState.Listening:
                return FinishListening(t, resume);
            case AskState.Thinking:
                BeginListening(start);
                return [new AskEffect.CancelAnswer(), new AskEffect.StartListening()];
            default:
                BeginListening(start);
                return [new AskEffect.StartListening()];
        }
    }

    /// <summary>Stops listening: sends what was heard, or says nothing was heard and gives playback back.</summary>
    AskEffect[] FinishListening(double t, AskEffect[] resume)
    {
        if (!sendable)
        {
            State = new AskState.Idle();
            return [new AskEffect.StopListening(), new AskEffect.Note("Nothing heard"), .. resume];
        }
        State = new AskState.Thinking(t);
        return [EndOfListen, new AskEffect.Send()];
    }

    AskEffect EndOfListen => KeepOnSend ? new AskEffect.KeepListening() : new AskEffect.StopListening();

    /// <summary>A chip needs something to work from: words from this listen, or `earlier`. With neither an error card says
    /// so (playback stays held, as for any card). While thinking or idle it does nothing.</summary>
    AskEffect[] Requested(double t, bool earlier)
    {
        switch (State)
        {
            case AskState.Listening when !sendable && !earlier:
                State = new AskState.Error(NothingHeardYet);
                return [new AskEffect.StopListening()];
            case AskState.Listening:
                State = new AskState.Thinking(t);
                return [EndOfListen, new AskEffect.Send()];
            case AskState.Answer or AskState.Error when !earlier:
                State = new AskState.Error(NothingHeardYet);
                return [];
            case AskState.Answer or AskState.Error:
                // An answer may still be streaming: it stops first, so two assistants never write to one chat at once.
                State = new AskState.Thinking(t);
                return [new AskEffect.CancelAnswer(), new AskEffect.Send()];
            default:
                return [];
        }
    }

    AskEffect[] Cancel(AskEffect[] resume)
    {
        var was = State;
        State = new AskState.Idle();
        return was switch
        {
            AskState.Listening => [new AskEffect.StopListening(), .. resume],
            AskState.Thinking => [new AskEffect.CancelAnswer(), .. resume],
            AskState.Idle => [],
            _ => resume,
        };
    }

    AskEffect[] Tick(double t, AskEffect[] resume)
    {
        switch (State)
        {
            case AskState.Listening l:
                if (t - l.Since >= ListenLimit) return FinishListening(t, resume);
                if (t - l.Since < CallNoteAfter || heardCall || callNoteShown) return [];
                callNoteShown = true;
                return [new AskEffect.Note("Nothing from the call yet")];
            case AskState.Thinking th when t - th.Since >= AnswerLimit:
                State = new AskState.Error(AskFailure.TimedOut(AnswerLimit));
                return [new AskEffect.CancelAnswer()];
            default:
                return [];
        }
    }
}

/// <summary>The Ask key: one key down per physical press. A key down while the key is already down is dropped, so a
/// repeat never restarts the hold. A key up that never came (the keys were unregistered mid-press) does not swallow a
/// later press: repeats arrive well within 2.5 s.</summary>
public sealed class AskKeyGate
{
    public const double RepeatGap = 2.5;
    bool isDown;
    double last;

    /// <summary>True when this key down starts a press.</summary>
    public bool Down(double t)
    {
        var repeat = isDown && t - last < RepeatGap;
        last = t;
        if (repeat) return false;
        return isDown = true;
    }

    /// <summary>True when this key up ends a press.</summary>
    public bool Up()
    {
        var was = isDown;
        isDown = false;
        return was;
    }
}
