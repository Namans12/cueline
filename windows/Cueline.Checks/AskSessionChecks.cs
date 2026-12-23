using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The pure parts of one Ask (AskSessionChecks.swift): what playback it paused, the question-id gate on the
/// answer, this call's memory and the question on the card.</summary>
static class AskSessionChecks
{
    static readonly ClaudeEvent Done = new ClaudeEvent.Done();
    static ClaudeEvent Text(string t) => new ClaudeEvent.Text(t);
    static ClaudeEvent Failed(string t) => new ClaudeEvent.Failed(t);
    static AskOutcome Is(AskOutcomeKind k, string t = "") => new(k, t);

    static AskPlayback Playback(bool voice, bool playing)
    {
        var p = new AskPlayback();
        p.Observe(voice, playing);
        return p;
    }

    public static void Run()
    {
        Check("Ask playback: pauses only what runs and remembers it at the first pause", () =>
        {
            var p = Playback(voice: true, playing: true);
            Expect(p.Pause() == AskRunningMode.Voice && p.WasRunning);
            p.Observe(voice: true, playing: false);   // the page reports the pause Ask asked for
            Expect(p.Pause() is null && p.WasRunning, "a second pause changes nothing and keeps the memory");
            Equal(AskRunningMode.Voice, p.Resume());
            Expect(!p.WasRunning && p.Resume() is null, "the session ended: nothing more to resume");
            var s = Playback(voice: false, playing: true);
            Expect(s.Pause() == AskRunningMode.Steady && s.Resume() == AskRunningMode.Steady);
        });

        Check("Ask playback: a paused strip stays paused", () =>
        {
            var p = Playback(voice: false, playing: false);
            Expect(p.Pause() is null && !p.WasRunning);
            p.Observe(voice: false, playing: true);   // even if it starts during the Ask, Ask did not pause it
            Expect(p.Pause() is null && p.Resume() is null);
            var v = Playback(voice: true, playing: false);
            Expect(v.Pause() is null && v.Resume() is null, "paused voice stays paused");
        });

        Check("Ask playback: resume only in the mode that was paused; end and restart forget", () =>
        {
            var p = Playback(voice: true, playing: true);
            p.Pause();
            p.Observe(voice: false, playing: false);   // the user chose Steady pace while the card showed
            Expect(p.Resume() is null, "voice is not played back into steady pace");
            var e = Playback(voice: false, playing: true);
            e.Pause();
            e.End();
            Expect(!e.WasRunning && e.Resume() is null);
            e.Observe(voice: false, playing: true);
            Expect(e.Pause() == AskRunningMode.Steady, "after end, the next Ask remembers afresh");
            var r = Playback(voice: true, playing: true);
            r.Pause();
            Expect(r.Restart() == AskRunningMode.Voice && r.Restart() is null && !r.WasRunning, "a page restart takes it once");
        });

        Check("Ask answer: text builds up, done ends it, later text is ignored", () =>
        {
            var a = new AskAnswer();
            var q = a.Begin();
            Equal(Is(AskOutcomeKind.Text, "The"), a.Take(Text("The"), q));
            Equal(Is(AskOutcomeKind.Text, "The end."), a.Take(Text(" end."), q));
            Equal(Is(AskOutcomeKind.Done, "The end."), a.Take(Done, q));
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Text(" more"), q));
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Failed("x"), q));
        });

        Check("Ask answer: events of a dropped or older question are ignored", () =>
        {
            var a = new AskAnswer();
            var first = a.Begin();
            var second = a.Begin();
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Text("old"), first), "a superseded question");
            Equal(Is(AskOutcomeKind.Text, "new"), a.Take(Text("new"), second));
            a.Drop();
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Text("late"), second), "closed");
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Done, second), "closed");
            var third = a.Begin();
            Equal(Is(AskOutcomeKind.Failed, "Not signed in"), a.Take(Failed("Not signed in"), third));
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Done, third), "one ending only");
            var fourth = a.Begin();
            Expect(a.IsCurrent(fourth) && !a.IsCurrent(third), "open until it ends");
            Equal(Is(AskOutcomeKind.Failed, "Claude Code gave no answer"), a.Take(Done, fourth));
            Expect(!a.IsCurrent(fourth), "ended");
        });

        Check("Ask answer: the finished answer loses its trailing blank space", () =>
        {
            var a = new AskAnswer();
            var q = a.Begin();
            a.Take(Text("Say it twice"), q);
            a.Take(Text(".\n"), q);
            Equal(Is(AskOutcomeKind.Done, "Say it twice."), a.Take(Done, q));
            Equal("Say it twice.", a.Shown, "the card shows it trimmed");
            var lead = a.Begin();
            a.Take(Text("  indented \n\n  "), lead);
            Equal(Is(AskOutcomeKind.Done, "  indented"), a.Take(Done, lead), "only the end is trimmed");
            var blank = a.Begin();
            Equal(Is(AskOutcomeKind.Ignore), a.Take(Text(" \n"), blank), "nothing to see yet keeps the thinking card");
            Equal(Is(AskOutcomeKind.Failed, "Claude Code gave no answer"), a.Take(Done, blank));
            var cut = a.Begin();
            a.Take(Text("half\n"), cut);
            Equal(Is(AskOutcomeKind.CutOff, "half (cut off)"), a.Take(Failed("No answer in 30 s"), cut), "no blank line before the marker");
        });

        Check("Ask answer: a failure after text keeps the text, marked as cut off", () =>
        {
            var a = new AskAnswer();
            var q = a.Begin();
            a.Take(Text("The kettle launches"), q);
            Equal(Is(AskOutcomeKind.CutOff, "The kettle launches (cut off)"), a.Take(Failed("No answer in 30 s"), q));
            Equal("The kettle launches (cut off)", a.Shown);
            Expect(a.Take(Text(" in June"), q).Kind == AskOutcomeKind.Ignore && !a.IsCurrent(q));
            var r = a.Begin();
            Equal(Is(AskOutcomeKind.Failed, "No answer in 30 s"), a.Take(Failed("No answer in 30 s"), r), "no text: an error");
        });

        Check("Ask answer: a tool call written out as text never shows, and ends the answer", () =>
        {
            var a = new AskAnswer();
            var q = a.Begin();
            Equal(Is(AskOutcomeKind.Text, "It ships in June. "), a.Take(Text("It ships in June. <inv"), q), "a half-written tag is held back");
            Equal(Is(AskOutcomeKind.Done, "It ships in June."), a.Take(Text("oke name=\"WebSearch\">"), q));
            Expect(a.StoppedToolCall && !a.IsCurrent(q));
            var r = a.Begin();
            Expect(!a.StoppedToolCall);
            Equal(Is(AskOutcomeKind.Failed, AskAnswer.ToolCallMessage), a.Take(Text("<function_calls>"), r));
            var s = a.Begin();
            Equal(Is(AskOutcomeKind.Text, "a < b and <3 and <b>x</b>"), a.Take(Text("a < b and <3 and <b>x</b>"), s), "ordinary brackets stay");
            Equal(0, ToolCallText.HeldBack("a < b"));
            Equal(1, ToolCallText.HeldBack("wait <"));
            Equal(0, ToolCallText.HeldBack("a <b> c"));
            NoDashes(AskAnswer.ToolCallMessage);
        });

        Check("Ask memory: keeps the last 5 answered exchanges, ignores the rest, clears on a new script", () =>
        {
            var m = new AskMemory();
            m.Record("q0", Is(AskOutcomeKind.Failed, "Not signed in"));
            m.Record("q0", Is(AskOutcomeKind.Ignore));
            m.Record("q0", Is(AskOutcomeKind.Text, "partial"));
            Equal(0, m.Exchanges.Count, "failed, cancelled and unfinished Asks add nothing");
            m.Record("q1", Is(AskOutcomeKind.CutOff, "half (cut off)"));
            Equal(new[] { new AskExchange("q1", "half (cut off)") }, m.Exchanges.ToArray());
            for (var i = 2; i <= 6; i++) m.Record($"q{i}", Is(AskOutcomeKind.Done, $"a{i}"));
            Equal(new[] { "q2", "q3", "q4", "q5", "q6" }, m.Exchanges.Select(e => e.Question).ToArray(), "the oldest is dropped");
            m.Clear();
            Equal(0, m.Exchanges.Count);
        });

        Check("Ask question: the last caller line, else the last line, without its label", () =>
        {
            Equal("when is the launch?", AskQuestion.Pick("Them: hello there\nMe: hi\nThem: when is the launch?\nMe: good question"));
            Equal("what about pricing", AskQuestion.Pick("Me: what about pricing"));
            Equal("", AskQuestion.Pick(""));
        });
    }
}
