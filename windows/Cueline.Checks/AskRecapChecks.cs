using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>End Call and Write Recap with the stand-ins (AskFlowCheck+Recap.swift).</summary>
static partial class AskMoreChecks
{
    const string RecapText = "Summary\nThe launch is in June.\nAction items\n- Sam sends the plan.";

    static void WriteRecap(World w, string text = RecapText)
    {
        w.Recap.Answer!(new ClaudeEvent.Session("recap-session"));
        w.Recap.Answer(new ClaudeEvent.Text(text));
        w.Recap.Answer?.Invoke(new ClaudeEvent.Done());
    }

    static void Recap()
    {
        Check("End Call writes a recap from every Ask, shows it, and a new call starts", () =>
        {
            var (w, c) = New();
            Expect(!c.CanEndCall);
            c.EndCall();
            Equal(0, w.Recap.Runs);
            w.Settings.AskModel = "sonnet";
            w.Settings.AskMode = AskMode.Sales;
            Ask(w, c, "What does the kettle cost?", "Five.");
            Ask(w, c, "When does it ship?", "June.");
            c.EndCall();
            Expect(c.Recapping && !c.CanEndCall && w.Card.Contains("Writing recap"), w.Card);
            var a = w.Recap.Asked!;
            Expect(a.User.StartsWith("Talk: My talk\n") && a.User.Contains("Heard on the call:\nThem: What does the kettle cost?\n") && a.User.Contains("Question: When does it ship?"), a.User);
            Expect(a.Model == "sonnet" && a.Timeout == 120 && a.Rules == RecapPrompt.RulesFor(AskMode.Sales, "") && a.Plan == ChatPlan.Plain);
            // While it is written the Ask keys, the plugin's card, the field and the last answer are refused.
            c.Press();
            c.KeyDown();
            w.Wait(0.2);
            c.KeyUp();
            c.OpenTyping();
            c.HistoryKey();
            Expect(!w.Listening && !w.Keyboard && w.Card.Contains("Writing recap") && w.Log.Any(l => l.StartsWith("status Writing the recap")));
            Equal(AskController.RecapBusy, c.ShowCard("From the plugin"));
            WriteRecap(w);
            Expect(w.Card.Contains("\"question\":\"Recap\"") && w.Card.Contains("\"history\":{\"index\":2,\"count\":3}") && w.Card.Contains("\"recap\":true"), w.Card);
            Expect(!c.Recapping && !c.CanEndCall && w.Saved.Count == 0 && c.CallChat is null);
            c.OpenTyping();
            c.Request(AskPreset.Sumup);
            Expect(!w.Keyboard && c.State is AskState.Answer, "nothing is asked from the recap card");
            c.PageHistory(-1);
            Expect(w.Card.Contains("June.") && !w.Card.Contains("recap"), "the call's answers can still be read: " + w.Card);
            Ask(w, c, "Is there a warranty?", "Yes.");
            Expect(!w.Prompt.Contains("Earlier in this call") && w.Card.Contains("\"count\":1"), w.Card);
            Ask(w, c, "And for how long?", "Two years.");
            Expect(w.Card.Contains("\"count\":2"), "only the first Ask starts it over: " + w.Card);
            c.EndCall();
            Expect(w.Recap.Asked!.User.Contains("warranty") && !w.Recap.Asked.User.Contains("kettle"));
        });

        Check("a field open on an older card closes when paging onto the recap", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            c.EndCall();
            WriteRecap(w);
            c.PageHistory(-1);
            c.OpenTyping();
            Expect(w.Keyboard);
            c.PageHistory(1);
            Expect(!w.Keyboard && w.Card.Contains("\"recap\":true") && !Input(w), w.Card);
        });

        Check("a recap is saved only with a folder, and the pill says how it went", () =>
        {
            var (w, c) = New();
            w.Settings.AskRecapFolder = "F";
            Ask(w, c, "What does the kettle cost?", "Five.");
            c.EndCall();
            w.Settings.AskRecapFolder = "G";
            WriteRecap(w);
            Expect(w.Saved.Single().StartsWith("F|My talk|# Call recap: My talk\n") && w.Saved[0].Contains("### 1. What does the kettle cost?") && w.Log.Contains("status Recap saved. 6"), w.Saved[0]);
            w.SaveFailure = "Gone.";
            Ask(w, c, "another one here", "One.");
            c.EndCall();
            WriteRecap(w);
            Expect(w.Log.Contains("status Gone. 10") && w.Card.Contains("\"recap\":true"));
        });

        Check("a recap that fails says why and keeps the call, so End Call works again", () =>
        {
            var (w, c) = New();
            Ask(w, c, "What does the kettle cost?", "Five.");
            void Fails(string why, params ClaudeEvent[] events)
            {
                c.EndCall();
                foreach (var e in events) w.Recap.Answer?.Invoke(e);
                Expect(w.Card.Contains($"The recap did not work. {why} The call is kept: choose End Call and Write Recap to try again.") && c.CanEndCall && !c.Recapping, w.Card);
            }
            Fails("No answer in 120 s.", new ClaudeEvent.Failed("No answer in 120 s"));
            Fails("The recap was cut off before it finished.", new ClaudeEvent.Text(RecapText), new ClaudeEvent.Failed("x"));
            Fails("The recap did not come back with a Summary and Action items.", new ClaudeEvent.Text("Summary\nOnly."), new ClaudeEvent.Done());
            Fails("The assistant tried to use a tool, so the recap is not complete.", new ClaudeEvent.Text(RecapText + "\n<invoke name=\"x\">"));
            Expect(w.Recap.Answer is null, "a failed one is stopped");
            c.Close();
            c.EndCall();
            c.Close();
            WriteRecap(w);
            Expect(w.Card.Contains("\"recap\":true"), "it shows though its Writing card was closed");
        });

        Check("End Call drops a listening or thinking Ask, but is off while an answer arrives", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            c.OpenTyping();
            c.EndCall();
            Expect(!w.Keyboard && c.Recapping);
            WriteRecap(w);
            Ask(w, c, "second one here", "Two.");
            c.Press();
            c.EndCall();
            Expect(!w.Listening && c.Recapping);
            WriteRecap(w);
            Ask(w, c, "third one here", "Three.");
            c.Press();
            w.Hear(Speaker.Them, "dropped one here");
            c.Press();
            c.EndCall();
            Expect(c.Recapping && w.Answer is null && !w.Recap.Asked!.User.Contains("dropped"));
            WriteRecap(w);
            Ask(w, c, "fourth one here", "Four.");
            c.Press();
            w.Hear(Speaker.Them, "arriving one here");
            c.Press();
            c.Context(Lines);
            w.Answer!(new ClaudeEvent.Text("Fi"));
            c.EndCall();
            Expect(!c.CanEndCall && !c.Recapping && w.Card.Contains("Fi"));
        });

        Check("a new script while a recap fails leaves nothing to try again; quitting stops it", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            c.EndCall();
            c.ScriptLoaded();
            w.Recap.Answer!(new ClaudeEvent.Failed("boom"));
            Expect(w.Card.Contains("did not work. boom.") && !w.Card.Contains("kept"), w.Card);
            Ask(w, c, "second one here", "Two.");
            c.EndCall();
            c.Quit();
            Expect(w.Recap.Answer is null && !c.Recapping);
        });

        Check("for Antigravity the recap's text is kept short enough for its command line", () =>
        {
            var (w, c) = New();
            w.Settings.AskAssistant = Assistant.Antigravity;
            for (var i = 0; i < 6; i++) Ask(w, c, $"part {i} " + new string('w', 5_000), "Yes.");
            c.EndCall();
            Expect(w.Recap.Asked!.User.Length < 13_000 && w.Recap.Asked.User.Contains("The first 5 Asks of the call are left out") && w.Recap.Asked.User.Contains("part 5"), $"{w.Recap.Asked.User.Length}");
        });
    }
}
