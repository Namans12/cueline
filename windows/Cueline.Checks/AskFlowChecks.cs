using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The Ask state machine and the Ask key (AskChecks.swift): every rule about a press, a hold and a wait.</summary>
static class AskFlowChecks
{
    static readonly AskEffect Start = new AskEffect.StartListening(), Stop = new AskEffect.StopListening(), Send = new AskEffect.Send(),
        CancelAnswer = new AskEffect.CancelAnswer(), Pause = new AskEffect.PausePlayback(), Resume = new AskEffect.ResumePlayback();
    static AskEffect Note(string t) => new AskEffect.Note(t);
    static readonly AskState Idle = new AskState.Idle(), Answer = new AskState.Answer();
    static AskState Listening(double t) => new AskState.Listening(t);
    static AskState Thinking(double t) => new AskState.Thinking(t);
    static AskState Error(string m) => new AskState.Error(m);

    static AskEvent Down(double t) => new AskEvent.KeyDown(t);
    static AskEvent Up(double t) => new AskEvent.KeyUp(t);
    static AskEvent Pill(double t) => new AskEvent.PillClick(t);
    static AskEvent Tick(double t) => new AskEvent.Tick(t);
    static AskEvent Sendable(bool yes) => new AskEvent.Sendable(yes);
    static AskEvent Failed(string m) => new AskEvent.Failed(m);
    static readonly AskEvent HeardCall = new AskEvent.HeardCall(), Started = new AskEvent.AnswerStarted(), Done = new AskEvent.AnswerDone(),
        Close = new AskEvent.Close(), Cancel = new AskEvent.Cancel(), Restarted = new AskEvent.PageRestarted();

    /// <summary>The effects of one event, and the state after it.</summary>
    static void Gives(AskFlow f, AskEvent e, bool wasRunning, AskEffect[] effects, AskState after, string? why = null)
    {
        Equal(effects, f.Handle(e, wasRunning).ToArray(), why);
        Equal(after, f.State, why);
    }

    /// <summary>A flow already listening since `t`, with playback paused by Ask.</summary>
    static AskFlow InListening(double t = 0)
    {
        var f = new AskFlow();
        f.Handle(Down(t), true);
        f.Handle(Up(t + 0.1), true);
        return f;
    }

    static AskFlow InThinking(double t)
    {
        var f = InListening(t);
        f.Handle(Sendable(true), true);
        f.Handle(Pill(t), true);
        return f;
    }

    static AskFlow Showing(AskEvent end)
    {
        var f = InThinking(0);
        f.Handle(end, true);
        return f;
    }

    public static void Run()
    {
        Check("Ask: key down alone does nothing in any state", () =>
        {
            foreach (var f in new[] { new AskFlow(), InListening(), InThinking(0), Showing(Started), Showing(Failed("x")) })
                Gives(f, Down(9), true, [], f.State);
        });

        Check("Ask: a press starts listening and pauses playback; a second press sends", () =>
        {
            var f = new AskFlow();
            Gives(f, Down(0), false, [], Idle);
            Gives(f, Up(0.1), false, [Pause, Start], Listening(0));
            Gives(f, Sendable(true), true, [], Listening(0));
            Gives(f, Down(5), true, [], Listening(0));
            Gives(f, Up(5.1), true, [Stop, Send], Thinking(5.1));
        });

        Check("Ask: holding the key 0.8 s cancels", () =>
        {
            var f = InListening();
            f.Handle(Down(3), true);
            Gives(f, Up(3.8), true, [Stop, Resume], Idle);
            var g = InListening();
            g.Handle(Sendable(true), true);
            g.Handle(Down(3), true);
            Gives(g, Up(3.79), true, [Stop, Send], Thinking(3.79), "a shorter hold sends");
            var h = InListening();
            h.Handle(Down(3), false);
            Gives(h, Up(5), false, [Stop], Idle, "no resume if it was paused");
        });

        Check("Ask: nothing heard sends nothing", () =>
        {
            var f = InListening();
            f.Handle(Sendable(false), true);
            Gives(f, Pill(4), true, [Stop, Note("Nothing heard"), Resume], Idle);
            Gives(InListening(), Pill(4), false, [Stop, Note("Nothing heard")], Idle);
            Gives(InListening(), Tick(60), true, [Stop, Note("Nothing heard"), Resume], Idle, "the 60 s limit with nothing heard");
        });

        Check("Ask: the 60 s limit sends, and a note comes after 10 s without the call", () =>
        {
            var f = InListening();
            Gives(f, Tick(9.9), true, [], Listening(0));
            Gives(f, Tick(10), true, [Note("Nothing from the call yet")], Listening(0));
            Gives(f, Tick(11), true, [], Listening(0), "the note shows once");
            f.Handle(Sendable(true), true);
            Gives(f, Tick(60), true, [Stop, Send], Thinking(60));
            var g = InListening();
            g.Handle(HeardCall, true);
            Gives(g, Tick(12), true, [], Listening(0), "hearing the call first skips the note");
            var h = InListening(100);
            Gives(h, Tick(109), true, [], Listening(100), "measured from when listening began");
            Gives(h, Tick(110), true, [Note("Nothing from the call yet")], Listening(100));
        });

        Check("Ask: no answer 30 s after the send is an error", () =>
        {
            var f = InThinking(5);
            Gives(f, Tick(34.9), true, [], Thinking(5));
            Gives(f, Tick(35), true, [CancelAnswer], Error("No answer in 30 s"));
            var g = InThinking(5);
            Gives(g, Started, true, [], Answer);
            Gives(g, Tick(90), true, [], Answer);
            Gives(g, Done, true, [], Answer);
            Gives(InThinking(5), Failed("Claude is not signed in"), true, [], Error("Claude is not signed in"));
            Gives(InThinking(5), Done, true, [], Answer, "a one-piece answer");
        });

        Check("Ask: close resumes only what was running", () =>
        {
            foreach (var end in new[] { Started, Failed("x") })
            {
                Gives(Showing(end), Close, false, [], Idle);
                Gives(Showing(end), Close, true, [Resume], Idle);
            }
            Gives(InListening(), Close, true, [], Listening(0));
        });

        Check("Ask: a press on an answer, an error or a question in flight starts the next question", () =>
        {
            foreach (var end in new[] { Started, Failed("x") }) Gives(Showing(end), Pill(40), true, [Start], Listening(40));
            var t = InThinking(5);
            Gives(t, Pill(8), true, [CancelAnswer, Start], Listening(8));
            Gives(t, Tick(18), true, [Note("Nothing from the call yet")], Listening(8), "a fresh session");
        });

        Check("Ask: cancel throws the question away and resumes only what was running", () =>
        {
            Gives(InListening(), Cancel, true, [Stop, Resume], Idle);
            Gives(InThinking(0), Cancel, true, [CancelAnswer, Resume], Idle);
            Gives(InThinking(0), Cancel, false, [CancelAnswer], Idle);
            Gives(Showing(Started), Cancel, true, [Resume], Idle);
            Gives(new AskFlow(), Cancel, true, [], Idle);
        });

        Check("Ask: the page restarting resets everything", () =>
        {
            Gives(InListening(), Restarted, true, [Stop], Idle);
            Gives(InThinking(0), Restarted, true, [CancelAnswer], Idle);
            Gives(Showing(Started), Restarted, true, [], Idle);
            Gives(new AskFlow(), Restarted, true, [], Idle);
        });

        Check("Ask: a pill click is a press with no hold", () =>
        {
            var f = new AskFlow();
            Gives(f, Pill(7), false, [Pause, Start], Listening(7));
            f.Handle(Sendable(true), true);
            Gives(f, Pill(20), true, [Stop, Send], Thinking(20), "never a hold-cancel");
        });

        Check("Ask: events that do not apply change nothing", () =>
        {
            foreach (var e in new[] { Up(1), Tick(500), HeardCall, Sendable(true), Started, Done, Failed("x"), Close })
                Gives(new AskFlow(), e, true, [], Idle, e.ToString());
            foreach (var e in new[] { Sendable(true), HeardCall, Close }) Gives(InThinking(0), e, true, [], Thinking(0), e.ToString());
            Gives(InListening(), Up(50), true, [], Listening(0), "a key up with no key down");
        });

        Check("Ask key: one key down per physical press; auto-repeat never resets the hold", () =>
        {
            var k = new AskKeyGate();
            Expect(k.Down(10));
            Expect(!k.Down(10.3) && !k.Down(10.35) && !k.Down(10.4), "auto-repeat");
            Expect(k.Up(), "the real key up");
            Expect(!k.Up(), "a second key up is not another press");
            Expect(k.Down(11) && k.Up());
            Expect(k.Down(20), "a key up that never came");
            Expect(k.Down(30), "a press long after a lost key up is a new press");
        });
    }
}
