using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Modes and "My instructions" (the rules built per Ask, the settings that hold them) and the call's answer
/// history (AskModeChecks.swift).</summary>
static class AskModeChecks
{
    static AskOutcome Done(string a) => new(AskOutcomeKind.Done, a);
    static string All(AskHistory h) => string.Join(",", h.Entries.Select(e => e.Question));

    public static void Run()
    {
        Check("rules: General with no instructions is exactly the plain rules", () =>
        {
            foreach (var blank in new[] { "", "  \n\t ", "\0\u0001" }) Equal(AskPrompt.Rules, AskPrompt.RulesFor(AskMode.General, blank));
        });

        Check("rules: each mode adds the Mac's sentence between the rules and the closing one", () =>
        {
            var swift = RepoFiles.Read("mac/Sources/PresenterCore/AskMode.swift").Replace("\r", "");
            Equal(new[] { "general", "sales", "demo", "interview", "support" }, AskModes.All.Select(m => m.Name()).ToArray());
            Expect(RepoFiles.Read("mac/Sources/PresenterCore/AskPrompt.swift").Contains($"\"{AskPrompt.RulesStillApply}\""));
            foreach (var m in AskModes.All)
            {
                Expect(swift.Contains($"case .{m.Name()}: return \"{m.DisplayName()}\"") && swift.Contains($"case .{m.Name()}:\n            return \"{m.Instructions()}\""), m.Name());
                Equal(m, AskModes.Parse(m.Name()));
                NoDashes(m.Instructions());
                if (m != AskMode.General) Equal($"{AskPrompt.Rules}\n\nMode: {m.DisplayName()}. {m.Instructions()}\n\n{AskPrompt.RulesStillApply}", AskPrompt.RulesFor(m, ""));
            }
            Equal(null, AskModes.Parse("Sales"));
        });

        Check("rules: the presenter's own text is trimmed, cleaned, cut at 1,000 characters and labelled", () =>
        {
            string Own(string text) => AskPrompt.RulesFor(AskMode.Sales, text).Split("The presenter's own instructions: ")[1];
            Equal("Keep it short.\n\n" + AskPrompt.RulesStillApply, Own("  Keep it short.\n "));
            Equal("Bekind.\nSecond\tline[0m\n\n" + AskPrompt.RulesStillApply, Own("Be\0kind\a.\nSecond\tline\x1B[0m\r\u0085"));
            Equal(new string('x', 1_000) + "\n\n" + AskPrompt.RulesStillApply, Own(new string('x', 1_500)));
            Equal(new string('z', 999) + "\n\n" + AskPrompt.RulesStillApply, Own(new string(' ', 50) + new string('z', 999) + " tail"), "a cut that ends in a blank is trimmed");
        });

        Check("settings: the mode and instructions are saved, and survive an old or broken file", () =>
        {
            var old = PresenterSettings.Load("""{"theme":"glass"}""");
            Expect(old.AskMode == AskMode.General && old.AskInstructions == "");
            var bad = PresenterSettings.Load("""{"askMode":"pirate","askInstructions":7,"theme":"glass"}""");
            Expect(bad.AskMode == AskMode.General && bad.AskInstructions == "" && bad.Theme == "glass");
            var kept = PresenterSettings.Load("""{"askMode":"support","askInstructions":"Be kind."}""");
            Expect(kept.AskMode == AskMode.Support && kept.AskInstructions == "Be kind.");
            Equal(kept, PresenterSettings.Load(kept.ToJson()));
            Expect(!kept.Equals(old) && !kept.Equals(new PresenterSettings { AskMode = AskMode.Support }));
            Equal(1_000, PresenterSettings.Load($$"""{"askInstructions":"{{new string('a', 1_300)}}"}""").AskInstructions.Length);
        });

        Check("history: the last 20 whole or cut-off answers, oldest first", () =>
        {
            var h = new AskHistory();
            for (var i = 1; i <= 25; i++) h.Record($"Q{i}", Done($"A{i}"));
            Expect(h.Count == 20 && h.Entries[0].Question == "Q6" && h.Entries[^1] == new AskHistoryEntry("Q25", "A25"));
            h.Clear();
            h.Record("a", new(AskOutcomeKind.CutOff, "Part (cut off)"));
            foreach (var k in new[] { AskOutcomeKind.Ignore, AskOutcomeKind.Text, AskOutcomeKind.Failed }) h.Record("x", new(k, "x"));
            Equal("a", All(h));
        });

        Check("history: paging stops at both ends, and the live card counts as the newest", () =>
        {
            var h = new AskHistory();
            Expect(!h.Page(-1) && !h.Page(1) && !h.OpenNewest() && h.Shown is null);
            for (var i = 1; i <= 3; i++) h.Record($"Q{i}", Done($"A{i}"));
            Expect(!h.Page(1) && h.Viewing is null);
            Expect(h.Page(-1) && h.Viewing == 1 && h.Page(-1) && h.Shown?.Question == "Q1" && !h.Page(-1) && h.Viewing == 0);
            Expect(h.Page(1) && h.Page(1) && h.Viewing == 2 && !h.Page(1) && !h.Page(0));
            h.StopViewing();
            Expect(h.Shown is null && h.OpenNewest() && h.Viewing == 2);
            h.Record("Q4", Done("A4"));
            Expect(h.Viewing is null && h.Count == 4, "a new answer ends any paging");
        });
    }
}
