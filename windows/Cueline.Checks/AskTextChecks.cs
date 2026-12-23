using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The labelled transcript of a call and the Ask prompt (AskTextChecks.swift).</summary>
static class AskTextChecks
{
    const Speaker Them = Speaker.Them, Me = Speaker.Me;

    static AskTranscript Transcript(params (Speaker Who, string Running, double At)[] steps)
    {
        var t = new AskTranscript();
        foreach (var (who, running, at) in steps) t.Update(who, running, at);
        return t;
    }

    static ScriptContext Script(string title = "T", string section = "", string[]? lines = null, int current = 0) =>
        new(title, section, lines ?? ["a"], current);

    public static void Run()
    {
        Check("turns: each speaker's new words start a new line when the other spoke in between", () =>
            Equal("Them: what is the timeline\nMe: let me check\nThem: for launch",
                Transcript((Them, "what is", 0), (Them, "what is the timeline", 1), (Me, "let me check", 2), (Them, "what is the timeline for launch", 3)).Text));

        Check("a revised tail replaces only that speaker's last line", () =>
        {
            Equal("Them: the timeline", Transcript((Them, "the time line", 0), (Them, "the timeline", 0.5)).Text);
            Equal("Them: what is the\nMe: let me check\nThem: time line",
                Transcript((Them, "what is the", 0), (Me, "let me check", 2), (Them, "what is the timeline", 3), (Them, "what is the time line", 3.5)).Text);
        });

        Check("an echo of the caller on the microphone is dropped", () =>
        {
            Equal("Them: what is the launch timeline", Transcript((Them, "what is the launch timeline", 1), (Me, "what is the launch time", 1.5)).Text);
            Expect(Transcript((Them, "what is the launch timeline", 1), (Me, "what is the launch time", 4)).Text.Contains("Me: what is the launch time"),
                "an old Them line is not an echo source");
            Expect(Transcript((Them, "what is the launch timeline", 1), (Me, "I will check the plan, Punctuation!", 1.5)).Text.Contains("Me: I will check"),
                "the presenter's own words stay");
        });

        Check("switching to the caller icon drops what the microphone heard", () =>
        {
            var t = Transcript((Them, "what is", 0), (Me, "let me check", 1), (Them, "what is the timeline", 2));
            t.DropMe();
            Equal("Them: what is the timeline", t.Text, "the Them pieces are one line");
            t.Update(Me, "later words", 5);
            Expect(!t.Text.Contains("Me:") && !t.Text.Contains("later"));
        });

        Check("nothing heard: no words, no call", () =>
        {
            var t = new AskTranscript();
            Expect(!t.HasWords && !t.HeardCall && t.Text == "");
            t.Update(Them, "  \n ", 0);
            t.Update(Me, " ", 1);
            Expect(!t.HasWords && !t.HeardCall && t.Text == "");
            t.Update(Me, "hello", 2);
            Expect(t.HasWords && !t.HeardCall, "only the microphone heard something");
            t.Update(Them, "hi", 3);
            Expect(t.HasWords && t.HeardCall);
        });

        Check("a running transcript that gets shorter is safe", () =>
            Equal("Them: one\nMe: okay", Transcript((Them, "one two three", 0), (Me, "okay", 1), (Them, "one two three four", 2), (Them, "one", 3)).Text));

        Check("the call echoed on the microphone stays one Them line", () =>
        {
            string[] them = ["What", "What is the", "What is the launch", "What is the launch time", "What is the launch timeline?"];
            string[] me = ["What", "What is", "What is the launch", "What is the launch tim", "What is the launch timeline?"];
            var steps = Enumerable.Range(0, 5).SelectMany(i => new[] { (Them, them[i], i * 0.5), (Me, me[i], i * 0.5 + 0.25) }).ToArray();
            Equal("Them: What is the launch timeline?", Transcript(steps).Text);
            Equal("Them: What is the launch timeline?", Transcript([(Me, "What is", 0), .. steps.Select(s => (s.Item1, s.Item2, s.Item3 + 0.1))]).Text, "the microphone heard it first");
        });

        Check("a long caller turn echoed on the microphone, with a pause mid-turn, stays one Them line", () =>
        {
            var words = ("so the plan is to ship the kettle to beta testers in march and then " +
                         "open public orders in the first week of june with retail two weeks before").Split(' ');
            List<(Speaker, string, double)> all = [], late = [];
            for (var i = 0; i < words.Length; i++)
            {
                var at = i * 0.25 + (i >= 10 ? 0.9 : 0);
                var running = string.Join(" ", words[..(i + 1)]);
                all.AddRange([(Them, running, at), (Me, running, at + 0.4)]);
                late.Add((Them, running, at));
                if (i >= 12) late.Add((Me, string.Join(" ", words[12..(i + 1)]), at + 0.4));
            }
            var whole = "Them: " + string.Join(" ", words);
            Equal(whole, Transcript(all.OrderBy(s => s.Item3).ToArray()).Text);
            Equal(whole, Transcript(late.OrderBy(s => s.Item3).ToArray()).Text, "the microphone opened late");
        });

        Check("a real reply after the caller stops is its own Me line", () =>
            Equal("Them: what is the launch timeline\nMe: it ships in june",
                Transcript((Them, "what is the", 0), (Them, "what is the launch timeline", 1), (Me, "it ships", 3.5), (Me, "it ships in june", 4)).Text));

        Check("a quick reply over the caller does not split the caller's words", () =>
            Equal("Them: what is the timeline\nMe: okay", Transcript((Them, "what is the", 0), (Me, "okay", 0.3), (Them, "what is the timeline", 0.5)).Text));

        Check("a split never cuts a word", () =>
        {
            Equal("Them: what is the launch\nMe: let me check\nThem: timeline? soon",
                Transcript((Them, "what is the launch time", 0), (Me, "let me check", 1), (Them, "what is the launch timeline? soon", 2)).Text);
            Equal("Them: timeline\nMe: let me check", Transcript((Them, "time", 0), (Me, "let me check", 1), (Them, "timeline", 2)).Text, "no empty or half line");
        });

        Check("a dropped echo leaves one Them line", () =>
            Equal("Them: what is the launch timeline",
                Transcript((Them, "what is the launch", 0), (Me, "what is", 1), (Me, "what is the launch", 1.3), (Them, "what is the launch timeline", 1.5)).Text));

        Check("a cough or a click, heard as \"the\" or \"huh\" alone, is nothing heard", () =>
        {
            static string Hear(params (bool Final, string Text)[] all)
            {
                var r = new RunningTranscript(int.MaxValue);
                var at = 0.0;
                foreach (var (final, text) in all) VoskResults.Apply(VoskResults.WithoutNoise(new Heard(final, text, at += 1)), r);
                return r.Text.Trim();
            }
            Equal("", Hear((false, "the")));
            Equal("", Hear((false, "the"), (true, "the")));
            Equal("", Hear((false, "huh"), (true, "the huh")));
            Equal("the launch", Hear((false, "the"), (false, "the launch"), (true, "the launch")), "the start of a real sentence");
            Equal("when is it", Hear((true, "when is it"), (false, "huh"), (true, "huh")));
        });

        Check("Ask keeps every word heard, past the strip's limits and across recogniser restarts", () =>
        {
            var r = new RunningTranscript(int.MaxValue);
            var words = string.Join(" ", Enumerable.Range(1, 300).Select(i => "word" + i));
            r.Final(words, 10);
            r.Partial([new RunningTranscript.Piece("more", 10)], 11);
            Equal(words + " more", r.Text);
            var a = new AskRunning();
            a.Update(r.Text);
            var before = a.Text;
            a.Restart();
            Equal(before, a.Text, "a restart lost words");
            a.Update("after the restart");
            Equal(before + " after the restart", a.Text);
            a.Update("after the restarts");
            Equal(before + " after the restarts", a.Text, "the new run may only revise its own words");
            a.Restart();
            a.Update("");
            Equal(before + " after the restarts", a.Text);
            var fresh = new AskRunning();
            fresh.Restart();
            fresh.Update(" hello ");
            Equal("hello", fresh.Text);
        });

        Check("the prompt carries the window, marks the current line and keeps text as text", () =>
        {
            const string heard = "Them: \"quoted\" \\ </script> {\"a\":1} `x` $(y)";
            Equal("Talk: Q3\nSection: Revenue\n\nScript around the presenter's place (the line marked with > is being read now):\n" +
                  "  a\n> b\n  c\n\nHeard on the call:\n" + heard + "\n",
                AskPrompt.User(heard, Script("Q3", "Revenue", ["a", "b", "c"], 1)));
            var q = AskPrompt.User("Them: ok", Script("A \"B\" \\ </script>", "", ["say \"hi\" \\n </script>", "x"]));
            Expect(q.Contains("Talk: A \"B\" \\ </script>") && q.Contains("> say \"hi\" \\n </script>"));
            Expect(!q.Contains("Section:"), "no empty section line");
            Expect(AskPrompt.User("Them: ok", Script(current: 9)).Contains("  a"), "a current index outside the window marks nothing");
        });

        Check("the prompt puts earlier exchanges of this call before the heard text, as text", () =>
        {
            Expect(!AskPrompt.User("Them: and the price?", Script()).Contains("Earlier in this call:"));
            const string tricky = "It is \"$5\" \\ </script> {\"a\":1}";
            var p = AskPrompt.User("Them: and the price?", Script(),
                [new AskExchange("when is the launch?", "In June."), new AskExchange("how many testers?", tricky)]);
            Expect(p.EndsWith("\nEarlier in this call:\nQ: when is the launch?\nA: In June.\nQ: how many testers?\nA: " + tricky +
                "\n\nHeard on the call:\nThem: and the price?\n"), p);
        });

        Check("the rules are the Mac's, word for word", () =>
        {
            var swift = RepoFiles.Read("mac/Sources/PresenterCore/AskPrompt.swift");
            const string open = "public static let rules = \"\"\"\n";
            var from = swift.IndexOf(open, StringComparison.Ordinal) + open.Length;
            var body = swift[from..swift.IndexOf("\n    \"\"\"", from, StringComparison.Ordinal)];
            // A Swift multi-line string: the closing quotes' 4 spaces go from every line, and a last \ joins two lines.
            var mac = string.Join("\n", body.Split('\n').Select(l => l.StartsWith("    ") ? l[4..] : l)).Replace("\\\n", "");
            Equal(mac, AskPrompt.Rules);
            NoDashes(AskPrompt.Rules);
        });
    }
}
