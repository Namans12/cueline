using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The one-tap prompts: the four presets, the prompt with a request, the heard text kept in memory, and the
/// flow's Requested event in every state (AskPresetChecks.swift).</summary>
static class AskPresetChecks
{
    static readonly ScriptContext Script = new("T", "", ["a", "b"], 0);
    static readonly AskRequest Check1 = AskRequest.Preset(AskPreset.Check), Sumup = AskRequest.Preset(AskPreset.Sumup);

    static AskFlow Listening(bool words)
    {
        var f = new AskFlow();
        f.Handle(new AskEvent.PillClick(0), true);
        if (words) f.Handle(new AskEvent.Sendable(true), true);
        return f;
    }

    static AskFlow Card(AskEvent end)
    {
        var f = Listening(true);
        f.Handle(new AskEvent.PillClick(3), true);
        f.Handle(end, true);
        return f;
    }

    static string Effects(AskFlow f, AskEvent e, bool running = true) => string.Join(" ", f.Handle(e, running).Select(x => x.GetType().Name));
    static AskOutcome Done(string a) => new(AskOutcomeKind.Done, a);

    public static void Run()
    {
        Check("presets: the Mac's four, in order, with its ids, labels and instructions", () =>
        {
            Equal(new[] { "say", "followups", "check", "sumup" }, AskPresets.All.Select(p => p.Id()).ToArray());
            var swift = RepoFiles.Read("mac/Sources/PresenterCore/AskPresets.swift").Replace("\r", "").Replace("\"\n                + \"", "");
            var page = RepoFiles.Read("mac/web/ask.js");
            foreach (var p in AskPresets.All)
            {
                Expect(swift.Contains($"case .{p.Id()}: return \"{p.Label()}\""), p.Label());
                Expect(swift.Contains($"case .{p.Id()}:\n            return \"{p.Instruction()}\""), p.Instruction());
                Expect(page.Contains($"'{p.Id()}'") && page.Contains(p.Label()), "the page's chip");
                NoDashes(p.Label() + p.Instruction());
                Equal(p, AskPresets.Parse(p.Id()));
            }
            foreach (var other in new[] { "recap", "", "Say", null }) Equal(null, AskPresets.Parse(other));
        });

        Check("the prompt with no request is as before, with or without heard text in memory", () =>
        {
            var plain = AskPrompt.User("Them: hi", Script, [new("q", "a")]);
            Equal(plain, AskPrompt.User("Them: hi", Script, [new("q", "a", "Them: before")]));
            Expect(!plain.Contains("Asked for") && plain.EndsWith("Heard on the call:\nThem: hi\n"));
        });

        Check("the prompt with a request: earlier words oldest first, the call text, then one Asked for line", () =>
        {
            var p = AskPrompt.User("Them: the price is $5", Script, request: Check1);
            Expect(p.EndsWith($"\nHeard on the call:\nThem: the price is $5\n\nAsked for: {Check1.Instruction}\n") && !p.Contains("earlier"), p);
            p = AskPrompt.User("Them: the price is $5", Script, [new("when?", "June.", "Them: when does it launch?"), new("Sum up", "Launch in June."),
                new("price?", "$5.", "Them: how much?"), new("again", "$5.", "price is $5")], request: Sumup);
            Expect(p.EndsWith("\nEarlier in this call:\nQ: when?\nA: June.\nQ: Sum up\nA: Launch in June.\nQ: price?\nA: $5.\nQ: again\nA: $5.\n" +
                "\nHeard earlier in this call, oldest first:\nThem: when does it launch?\n\nThem: how much?\n" +
                $"\nHeard on the call:\nThem: the price is $5\n\nAsked for: {Sumup.Instruction}\n"), p);
            Expect(!AskPrompt.User("Them: x", Script, [new("q", "a")], request: Sumup).Contains("Heard earlier"), "no words, no block");
        });

        Check("a request with no new words says so and carries the earlier words", () =>
        {
            var p = AskPrompt.User("", Script, [new("q", "a", "Them: hello")], request: Sumup);
            Expect(p.EndsWith($"oldest first:\nThem: hello\n\nHeard on the call:\n{AskPrompt.NothingNew}\n\nAsked for: {Sumup.Instruction}\n"), p);
            Expect(RepoFiles.Read("mac/Sources/PresenterCore/AskPrompt.swift").Contains($"\"{AskPrompt.NothingNew}\""));
        });

        Check("memory keeps the heard words, up to 8,000 characters, the oldest cut first", () =>
        {
            var m = new AskMemory();
            m.Record("lost", new(AskOutcomeKind.Failed, "no"), "Them: lost");
            var block = new string('w', 3_000);
            for (var i = 1; i <= 3; i++) m.Record($"q{i}", Done($"a{i}"), block + i);
            Equal(new[] { 1_998, 3_001, 3_001 }, m.Exchanges.Select(e => e.Heard.Length).ToArray());
            Expect(m.Exchanges[0].Heard.EndsWith("w1"), "its newest words stay");
            m.Record("q4", Done("a4"), new string('z', 8_000));
            m.Record("q5", Done("a5"), "Them: short");
            Equal(new[] { 0, 0, 0, 7_989, 11 }, m.Exchanges.Select(e => e.Heard.Length).ToArray());
            Equal(new[] { "a1", "a2", "a3", "a4", "a5" }, m.Exchanges.Select(e => e.Answer).ToArray(), "answers stay");
            var big = new AskMemory();
            big.Record("q", Done("a"), new string('a', 5_000) + new string('b', 9_000));
            Equal(new string('b', 8_000), big.Exchanges[0].Heard);
        });

        Check("a cut never leaves half an emoji", () =>
        {
            Equal("b", Cut.Tail("a\U0001F600b", 2));
            Equal("\U0001F600b", Cut.Tail("a\U0001F600b", 3));
            Equal("a", Cut.Head("a\U0001F600b", 2));
            Equal("ab", Cut.Head("ab", 9));
            Equal("", Cut.Tail("ab", -1));
        });

        Check("a chip while listening stops and sends at once, with words or with memory", () =>
        {
            foreach (var (words, earlier) in new[] { (true, false), (true, true), (false, true) })
            {
                var f = Listening(words);
                Equal("StopListening Send", Effects(f, new AskEvent.Requested(5, earlier)));
                Equal(new AskState.Thinking(5), f.State);
            }
            var empty = Listening(false);
            Equal("StopListening", Effects(empty, new AskEvent.Requested(5, false)));
            Equal(new AskState.Error("Nothing heard yet. Press Ask and let the caller speak first."), empty.State);
            Equal("ResumePlayback", Effects(empty, new AskEvent.Close()));
        });

        Check("a chip on an answer or error card stops the answer and sends, without listening", () =>
        {
            foreach (var end in new AskEvent[] { new AskEvent.AnswerDone(), new AskEvent.AnswerStarted(), new AskEvent.Failed("x") })
            {
                var f = Card(end);
                Equal("CancelAnswer Send", Effects(f, new AskEvent.Requested(9, true)));
                Equal(new AskState.Thinking(9), f.State);
                f = Card(end);
                Equal("", Effects(f, new AskEvent.Requested(9, false)));
                Equal(new AskState.Error(AskFlow.NothingHeardYet), f.State);
            }
        });

        Check("a chip while thinking or idle does nothing", () =>
        {
            var busy = Listening(true);
            busy.Handle(new AskEvent.PillClick(3), true);
            foreach (var f in new[] { new AskFlow(), busy })
                foreach (var earlier in new[] { true, false })
                {
                    var was = f.State;
                    Equal("", Effects(f, new AskEvent.Requested(4, earlier)));
                    Equal(was, f.State);
                }
        });
    }
}
