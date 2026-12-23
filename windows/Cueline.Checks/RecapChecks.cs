using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The recap's parts (RecapChecks.swift): the call log, the rules and prompt, the file's name and text, the chat
/// plan and the time limit.</summary>
static class RecapChecks
{
    static readonly DateTime At = new(2026, 12, 18, 14, 5, 0);
    static AskOutcome Done(string a) => new(AskOutcomeKind.Done, a);

    static CallLog Log(params (string Q, string Heard, string A)[] rows)
    {
        var l = new CallLog();
        foreach (var r in rows) l.Record(r.Q, r.Heard, Done(r.A), At);
        return l;
    }

    public static void Run()
    {
        Check("recap: the call log keeps whole and cut-off answers in order, and only those", () =>
        {
            var l = Log(("first", "Them: one", "A1"));
            foreach (var k in new[] { AskOutcomeKind.Failed, AskOutcomeKind.Text, AskOutcomeKind.Ignore }) l.Record("no", "x", new(k, "x"), At);
            l.Record("second", "", new(AskOutcomeKind.CutOff, "A2 (cut off)"), At);
            Equal("first|Them: one|A1, second||A2 (cut off)", string.Join(", ", l.Entries.Select(e => $"{e.Question}|{e.Heard}|{e.Answer}")));
            var copy = l.Copy();
            l.Clear();
            Expect(l.IsEmpty && l.Characters == 0 && copy.Entries.Count == 2);
        });

        Check("recap: the call log is capped at 60,000 characters, oldest out first, and says how many went", () =>
        {
            var l = new CallLog();
            for (var i = 1; i <= 10; i++) l.Record($"q{i}", new string('w', 9_000), Done($"a{i}"), At);
            Expect(l.Entries.Count == 6 && l.Entries[^1].Question == "q10" && l.Entries[0].Question == "q5" && l.Dropped == 4);
            var said = RecapPrompt.User(l, "T");
            Expect(said.Contains("The first 4 Asks of the call are left out") && said.Contains("Ask 5, at ") && !said.Contains("Ask 1, at "));
            var md = RecapFile.Markdown("T", At, "Summary\nS.\nAction items\nNo action items.", l);
            Expect(md.Contains("The first 4 Asks of the call are left out") && md.Contains("### 5. q5") && !md.Contains("### 1. "));
            var small = l.Copy(20_000);
            Expect(small.Entries.Count == 2 && small.Dropped == 8 && l.Entries.Count == 6);
            l.Clear();
            Equal(0, l.Dropped);
            var one = Log(("q", new string('a', 70_000) + "NEWEST", "answer"));
            Expect(one.Characters == CallLog.Limit && one.Entries[0].Heard.EndsWith("NEWEST") && one.Entries[0].Answer == "answer");
        });

        Check("recap: the rules are the Mac's, word for word, and a mode only adds to them", () =>
        {
            var swift = RepoFiles.Read("mac/Sources/PresenterCore/RecapPrompt.swift").Replace("\r", "").Replace("\\\n    ", "");
            Expect(swift.Contains(RecapPrompt.Rules) && swift.Contains($"\"{RecapPrompt.RulesStillApply}\""));
            Equal(RecapPrompt.Rules, RecapPrompt.RulesFor(AskMode.General, " \n"));
            Equal($"{RecapPrompt.Rules}\n\nMode: Sales. {AskMode.Sales.Instructions()}\n\nThe presenter's own instructions: Mention the trial.\n\n{RecapPrompt.RulesStillApply}",
                RecapPrompt.RulesFor(AskMode.Sales, "Mention the trial."));
            NoDashes(RecapPrompt.Rules + RecapPrompt.RulesStillApply);
        });

        Check("recap: the prompt has the title, every Ask in order, and says what it covers", () =>
        {
            var l = Log(("When does it ship?", "Them: When does it ship?", "March."), ("Sum up", "", "A short sum."));
            Equal("Talk: Kettle\n\nOnly the parts of the call where the presenter pressed Ask are included.\n\nWhat the presenter asked Ask, oldest first:\n"
                + "\nAsk 1, at 14:05\nQuestion: When does it ship?\nHeard on the call:\nThem: When does it ship?\nAnswer Ask gave the presenter (a suggestion, not said on the call):\nMarch.\n"
                + "\nAsk 2, at 14:05\nQuestion: Sum up\nAnswer Ask gave the presenter (a suggestion, not said on the call):\nA short sum.\n", RecapPrompt.User(l, "Kettle"));
            Expect(RecapPrompt.User(l, "").StartsWith("Talk: (no title)\n"));
            var t = RecapPrompt.User(l, "T", "Them: hello\nMe: hi");
            Expect(t.Contains("with gaps where listening was paused") && t.Contains("\nCall text, oldest first:\nThem: hello\nMe: hi\n\nWhat the presenter") && !t.Contains("Only the parts"));
            Equal(RecapPrompt.User(l, "T"), RecapPrompt.User(l, "T", ""));
        });

        Check("recap: the file name has the date, time and a safe, short title, and never one that is taken", () =>
        {
            const string b = "Cueline recap 2026-12-18 14.05";
            string N(string title, params string[] taken) => RecapFile.Name(At, title, taken.Contains);
            Equal(b + " Nimbus Kettle launch.md", N("Nimbus Kettle launch"));
            foreach (var none in new[] { "", "  \n ", "///", "..." }) Equal(b + ".md", N(none));
            Equal(b + " a b c d e f g h i j.md", N("a/b\\c:d*e?f\"g<h>i|j"));
            Equal(b + " Q4 plan review now.md", N("Q4\tplan\nreview\0now"));
            Equal(b + " etc passwd.md", N("../../etc/passwd"));
            var longName = N(string.Concat(Enumerable.Repeat("word ", 40)));
            Expect(longName.Length <= b.Length + 1 + RecapFile.TitleLimit + 3 && !longName.Contains(" .md"), longName);
            Expect(!char.IsHighSurrogate(N("a" + string.Concat(Enumerable.Repeat("\U0001F600", 40)))[^4]), "no half emoji");
            Equal(b + " Plan 4.md", N("Plan", b + " Plan.md", b + " Plan 2.md", b + " Plan 3.md"));
            Equal(b + " Plan.md", N("Plan", b + " Plan 2.md"));
        });

        Check("recap: the two sections are found in plain, colon, hash and bold forms", () =>
        {
            string? S(string t) => RecapFile.Split(t) is { } s ? string.Join('|', s.Summary) + " / " + string.Join('|', s.Actions) : null;
            Equal("Ship in March.|Pricing is open. / - Sam sends it.|- Ana books.", S("Summary\nShip in March.\nPricing is open.\nAction items\n- Sam sends it.\n- Ana books."));
            Equal("One. / No action items.", S("**Summary:**\r\nOne.\r\n## action items:\r\nNo action items."));
            Equal("One. / - A", S("SUMMARY\n\nOne.\n\nACTION ITEMS\n- A"));
            foreach (var bad in new[] { "Just a paragraph.", "Summary\nOnly this.", "Action items\n- A" }) Equal(null, S(bad));
        });

        Check("recap: the Markdown has the sections and the questions, never the heard words", () =>
        {
            var l = Log(("When does\nit ship?", "Them: SECRET when does it ship?", "March."), ("Sum up", "", "One.\nTwo."));
            Equal("# Call recap: Kettle launch\n\n18 Dec 2026, 14:05\n\n## Summary\n\n- Ship in March.\n\n## Action items\n\n- Sam sends the quote.\n\n## Questions and answers\n"
                + "\n### 1. When does it ship?\n\nMarch.\n\n### 2. Sum up\n\nOne.\nTwo.\n", RecapFile.Markdown("Kettle\nlaunch", At, "Summary\nShip in March.\nAction items\n- Sam sends the quote.", l));
            Equal("# Call recap\n\n18 Dec 2026, 14:05\n\n## Recap\n\nFree text.\n\n", RecapFile.Markdown("", At, "Free text.", new CallLog()));
            Expect(RecapFile.Markdown("", At, "Summary\nS.\nAction items", new CallLog()).Contains("## Action items\n\nNo action items.\n"));
        });

        Check("recap: it continues the call's own kept chat, and is a plain unsaved chat otherwise", () =>
        {
            ChatPlan P(Assistant a, string? call, bool save, ChatRef? picked = null) => RecapPrompt.Plan(ChatPlan.Make(a, call, picked, save, false, _ => false, At));
            var mine = new ChatRef("mine", "My chat", DateTimeOffset.Now, null);
            Equal(new ChatPlan("chat-1", Save: true, IncludeEarlier: false), P(Assistant.Claude, "chat-1", true));
            Equal(new ChatPlan("chat-1", Save: true, IncludeEarlier: false), P(Assistant.Claude, "chat-1", true, mine));
            Equal("conv-1", P(Assistant.Antigravity, "conv-1", false).ContinueId);
            foreach (var plain in new[] { P(Assistant.Claude, null, false), P(Assistant.Claude, null, true), P(Assistant.Claude, null, false, mine), P(Assistant.Codex, null, true, mine), P(Assistant.Antigravity, null, false) })
                Equal(ChatPlan.Plain, plain);
        });

        Check("recap: its 120 s reach Antigravity's own flag and message", () =>
        {
            var args = Assistant.Antigravity.Arguments(ChatPlan.Plain, "haiku", "R", "U", RecapPrompt.TimeoutSeconds).ToList();
            Equal("120s", args[args.IndexOf("--print-timeout") + 1]);
            Equal("No answer in 120 s", AnswerStream.For(Assistant.Antigravity, 120).Read("""{"event":"result","result":{"status":"TIMEOUT","response":""}}""").OfType<ClaudeEvent.Failed>().Single().Message);
        });

        Check("settings: no recap folder by default; a bad one is none; a good one is kept", () =>
        {
            foreach (var bad in new[] { "{}", """{"askRecapFolder":7}""", """{"askRecapFolder":""}""", """{"askRecapFolder":null}""" }) Equal(null, PresenterSettings.Load(bad).AskRecapFolder);
            Expect(!new PresenterSettings().ToJson().Contains("askRecapFolder"));
            var s = new PresenterSettings { AskRecapFolder = @"C:\Users\me\Recaps" };
            Expect(PresenterSettings.Load(s.ToJson()).Equals(s) && !s.Equals(new PresenterSettings()));
        });
    }
}
