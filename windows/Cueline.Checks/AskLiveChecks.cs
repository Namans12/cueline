using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Keep listening with the stand-ins (AskFlowCheck+Live.swift).</summary>
static partial class AskMoreChecks
{
    const string Heard = "Heard on the call:\n";

    /// <summary>A call whose first Ask has been answered and closed, so Keep listening is on.</summary>
    static (World, AskController) NewLive(string first = "What does the kettle cost?")
    {
        var (w, c) = New();
        w.Settings.AskKeepListening = true;
        c.Press();
        w.Hear(Speaker.Them, first);
        w.Wait(5);   // as on a real call: words that began within 3 s of the press go with the next one too
        c.Press();
        Reply(w, c, "Five.");
        c.Close();
        w.Wait(20);
        said = first;
        return (w, c);
    }

    static string said = "";
    /// <summary>The caller says more, and a few seconds pass, as on a real call.</summary>
    static void Say(World w, string words)
    {
        w.Hear(Speaker.Them, said += " " + words);
        w.Wait(5);
    }

    static bool Dot(World w, bool paused = false) => w.Card.Contains("\"live\":true") && w.Card.Contains("\"livePaused\":true") == paused;
    static int Listens(World w) => Count(w, "presenter.ask({\"state\":\"listening\"");

    static void LiveAsks()
    {
        Check("Keep listening: the first Ask's listen goes on, and one press then sends what was heard since", () =>
        {
            var (w, c) = NewLive();
            Expect(c.LiveHearing && w.Listening && Count(w, "ears stop") == 0 && w.LiveChanges == 1 && w.Prompt.Contains(Heard + "Them: What does the kettle cost?\n"), w.Prompt);
            Expect(w.Card.Contains("idle") && Dot(w), w.Card);
            Say(w, "And when does it ship?");
            var cards = Listens(w);
            c.KeyDown();
            c.KeyUp();
            Expect(c.State is AskState.Thinking && Dot(w) && w.Log[^2].Contains("askContext"), w.Log[^2]);
            Reply(w, c, "June.");
            Expect(w.Prompt.Contains(Heard + "Them: And when does it ship?\n") && w.Prompt.Contains("Q: What does the kettle cost?\nA: Five."), w.Prompt);
            Expect(w.Card.Contains("\"question\":\"And when does it ship?\"") && Listens(w) == cards && Count(w, "ears C") == 1, w.Card);
        });

        Check("Keep listening: nothing in the last 90 s sends nothing, and an old chunk still counts", () =>
        {
            var (w, c) = NewLive();
            w.Wait(100);
            var sent = Count(w, "claude haiku");
            c.Press();
            Expect(Count(w, "claude haiku") == sent && c.State is AskState.Idle && w.Log.Contains($"status {AskWindow.NothingHeard} 5"));
            w.Wait(52);
            Say(w, "The budget is ten.");
            Expect(Count(w, "ears fresh") == 1, "3 minutes old, in a pause");
            said = "";
            Say(w, "Is that fine?");
            c.Press();
            Reply(w, c, "Yes.");
            Expect(w.Prompt.Contains(Heard + "Them: The budget is ten. Is that fine?\n"), w.Prompt);
            w.Wait(20);
            c.Press();
            Expect(c.State is AskState.Answer && w.Card.Contains("Yes."), "the card stays");
        });

        Check("Keep listening: a chip and a typed follow-up send the window, and a press after them is a plain Ask", () =>
        {
            var (w, c) = NewLive();
            Say(w, "Is there a discount?");
            c.Press();
            Reply(w, c, "No.");
            w.Wait(30);
            Say(w, "We are a school.");
            c.Request(AskPreset.Check);
            Reply(w, c, "Fine.");
            Expect(w.Prompt.Contains(Heard + "Them: We are a school.\n\nAsked for: " + AskPreset.Check.Instruction()), w.Prompt);
            w.Wait(30);
            Say(w, "We need it by Friday.");
            c.Press();
            Reply(w, c, "OK.");
            Expect(w.Prompt.Contains(Heard + "Them: We need it by Friday.\n") && !w.Prompt.Contains("Asked for:") && w.Card.Contains("\"question\":\"We need it by Friday.\""), w.Prompt);
            w.Wait(30);
            Say(w, "Or on Monday.");
            c.OpenTyping();
            c.SendTyped("Which day is best?");
            Reply(w, c, "Monday.");
            Expect(w.Prompt.Contains(Heard + "Them: Or on Monday.\n\nAsked for: Which day is best?"), w.Prompt);
            w.Wait(30);
            c.Request(AskPreset.Sumup);
            Reply(w, c, "All of it.");
            Expect(w.Prompt.Contains(Heard + "Them: Or on Monday.\n"), "nothing new: the last words again");
        });

        Check("a chip that found nothing leaves nothing behind for the next Ask", () =>
        {
            var (w, c) = New();
            c.Press();
            c.Request(AskPreset.Sumup);
            c.Request(AskPreset.Sumup);
            Expect(c.State is AskState.Error);
            Ask(w, c, "What does the kettle cost?", "Five.");
            c.EndCall();
            Expect(w.Recap.Asked!.User.Contains(Heard + "Them: What does the kettle cost?"), "its words are the call's: " + w.Recap.Asked.User);
        });

        Check("Keep listening: a question typed from idle takes no heard words with it", () =>
        {
            var (w, c) = NewLive();
            Say(w, "Private words here");
            c.OpenTyping();
            c.SendTyped("What is a kettle?");
            Reply(w, c, "A pot.");
            Expect(!w.Prompt.Contains("Private"), w.Prompt);
            c.Close();
            w.Wait(20);
            c.Press();
            Reply(w, c, "Yes.");
            Expect(w.Prompt.Contains("Them: Private words here"), "it did not move the window on: " + w.Prompt);
        });

        Check("Keep listening: the window moves on only when an Ask is answered", () =>
        {
            var (w, c) = NewLive();
            Say(w, "Can you send the contract?");
            c.Press();
            c.Context(Lines);
            w.Answer!(new ClaudeEvent.Failed("no"));
            c.Close();
            w.Wait(20);
            Say(w, "Hello?");
            c.Press();
            c.Cancel();
            w.Wait(20);
            c.Press();
            Reply(w, c, "Yes.");
            Expect(w.Prompt.Contains(Heard + "Them: Can you send the contract? Hello?\n"), w.Prompt);
            Say(w, "Thanks.");
            w.Wait(20);
            c.Press();
            Reply(w, c, "Sure.");
            Expect(w.Prompt.Contains(Heard + "Them: Thanks.\n"), w.Prompt);
        });

        Check("Keep listening: the caller icon forgets the microphone's words, and the mic icon hears them again", () =>
        {
            var (w, c) = NewLive();
            w.Hear(Speaker.Me, "my private aside");
            c.SetHearing(Hearing.Caller);
            w.Hear(Speaker.Me, "my private aside more");
            Say(w, "Shall we go on?");
            c.Press();
            Reply(w, c, "Yes.");
            Expect(!w.Prompt.Contains("private") && c.LiveHearing, w.Prompt);
            c.SetHearing(Hearing.CallerAndMe);
            Expect(w.Log[^2..].SequenceEqual(["ears fresh", "ears switch CallerAndMe"]), string.Join(" | ", w.Log[^2..]));
            w.Hear(Speaker.Me, "yes let us");
            w.Wait(20);
            c.Press();
            Reply(w, c, "Go.");
            Expect(w.Prompt.Contains("Me: yes let us"), w.Prompt);
            // And also once it is switched off, from what is kept for the recap.
            w.Settings.AskKeepListening = false;
            c.KeepListeningSwitched();
            c.SetHearing(Hearing.Caller);
            c.EndCall();
            Expect(w.Recap.Asked!.User.Contains("Shall we go on?") && !w.Recap.Asked.User.Split("What the presenter asked")[0].Contains("Me: "), w.Recap.Asked.User);
        });

        Check("Keep listening: a failure is tried again with the words kept, then it stops and the next Ask starts it", () =>
        {
            var (w, c) = NewLive();
            Say(w, "The launch is in May.");
            w.Call(false);
            Expect(!w.Listening && c.LiveOn && Dot(w, paused: true), w.Card);
            w.Wait(1.1);
            Expect(w.Listening && !c.LiveHearing);
            w.Call(true);
            Expect(c.LiveHearing && Dot(w));
            c.Press();
            Reply(w, c, "Yes.");
            Expect(w.Prompt.Contains("The launch is in May."), w.Prompt);
            c.Close();
            w.Call(false);
            for (var i = 0; i < 10 && c.LiveOn; i++) { w.Wait(16); if (w.Listening) w.Call(false); }
            Expect(!c.LiveOn && !w.Listening && !w.Card.Contains("live") && w.Log.Contains($"status {LiveListening.StoppedNote} 8"), w.Card);
            c.Press();
            Expect(c.State is AskState.Listening);
            w.HearsCall = true;
            w.Hear(Speaker.Them, "Can you hear me again?");
            c.Press();
            Reply(w, c, "Yes.");
            Expect(c.LiveHearing);
        });

        Check("Keep listening: a start that never finishes is tried again, and a stop while it starts wins", () =>
        {
            var (w, c) = NewLive();
            w.Call(false);
            w.Wait(1.1);
            var starts = Count(w, "ears C");
            w.Wait(AskController.LiveStartLimit + 2.1);
            Expect(Count(w, "ears C") == starts + 1 && c.LiveOn, "timed out, then started again");
            w.Settings.AskKeepListening = false;
            c.KeepListeningSwitched();
            w.Call(true);
            w.Wait(60);
            Expect(!c.LiveOn && !w.Listening && Count(w, "ears C") == starts + 1);
        });

        Check("Keep listening: a locked PC hears nothing, and it goes on 2 s after the unlock", () =>
        {
            var (w, c) = NewLive();
            c.Live(new LiveEvent.Lock());
            Expect(!w.Listening && Dot(w, paused: true));
            c.Live(new LiveEvent.Unlock());
            w.Wait(1.9);
            Expect(!w.Listening);
            w.Wait(0.2);
            w.Call(true);
            Expect(w.Listening && c.LiveHearing);
            var clean = New();
            clean.Item1.Settings.AskKeepListening = true;
            clean.Item2.Live(new LiveEvent.Lock());
            clean.Item2.Live(new LiveEvent.Unlock());
            clean.Item1.Wait(5);
            Expect(!clean.Item1.Listening, "nothing starts it before the first Ask");
        });

        Check("Keep listening: End Call sends the call's text, stops, and forgets it when the recap is in", () =>
        {
            var (w, c) = NewLive();
            Say(w, "We agreed on ten kettles.");
            w.Settings.AskAssistant = Assistant.Claude;
            c.EndCall();
            Expect(!w.Listening && !c.LiveOn && w.Recap.Asked!.User.Contains("Call text, oldest first:\nThem: What does the kettle cost? We agreed on ten kettles.\n"), w.Recap.Asked!.User);
            w.Recap.Answer!(new ClaudeEvent.Failed("no"));
            Expect(c.CanEndCall, "kept to try again");
            c.EndCall();
            Expect(w.Recap.Asked.User.Contains("ten kettles"));
            WriteRecap(w);
            Expect(!c.CanEndCall && !w.Card.Contains("live"));
            Ask(w, c, "a new call here", "Yes.");
            Expect(c.LiveOn && !w.Prompt.Contains("kettles"));
        });

        Check("Keep listening: End Call works on heard words alone; a new script and the switch stop it", () =>
        {
            var (w, c) = New();
            w.Settings.AskKeepListening = true;
            c.Press();
            w.Hear(Speaker.Them, "Shall we start then?");
            c.Press();
            c.Cancel();
            Expect(c.LiveOn && c.CanEndCall);
            c.ScriptLoaded();
            Expect(!c.LiveOn && !w.Listening && !c.CanEndCall && !w.Card.Contains("live"), w.Card);
            Ask(w, c, "Hello again there", "Hi.");
            c.Close();
            w.Settings.AskKeepListening = false;
            c.KeepListeningSwitched();
            Expect(!c.LiveOn && !w.Listening && c.CanEndCall);
            c.Press();
            Expect(c.State is AskState.Listening, "with the switch off a press listens as ever");
            w.Hear(Speaker.Them, "one more thing here");
            c.Press();
            Expect(!w.Listening && !c.LiveOn);
        });

        Check("Keep listening: a chip on a card that never listened starts it, and a page restart leaves it on", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            Expect(!w.Listening);
            w.Settings.AskKeepListening = true;
            c.Request(AskPreset.Sumup);
            Expect(w.Listening && c.LiveOn && !c.LiveHearing);
            w.Call(true);
            Reply(w, c, "Sum.");
            Expect(c.LiveHearing);
            c.PageRestarted();
            Expect(c.LiveHearing && w.Listening);
            var sent = w.Log.Count;
            c.PageReady();
            Expect(w.Log.Count == sent + 1 && Dot(w), "the new page gets the dot");
            c.Quit();
            Expect(!w.Listening && !c.LiveOn);
        });

        Check("Keep listening: the screen key sends one picture with the window at once, and none when nothing was heard", () =>
        {
            var (w, c) = NewLive();
            w.Settings.AskIncludeScreen = true;
            Say(w, "What does this chart show?");
            var cards = Listens(w);
            c.ScreenPress();
            Expect(w.Pictures == 1 && c.State is AskState.Thinking && Listens(w) == cards);
            w.Picture!(Shot);
            Reply(w, c, "Growth.");
            Expect(w.Asked!.Screen == Shot && w.Prompt.Contains(Heard + "Them: What does this chart show?\n") && w.Card.Contains("Screen: What does"), w.Prompt);
            c.Close();
            w.Wait(100);
            c.ScreenPress();
            Expect(w.Pictures == 1 && c.State is AskState.Idle && w.Log[^1] == $"status {AskWindow.NothingHeard} 5", w.Log[^1]);
        });

        Check("Keep listening: Antigravity's recap fits its command line", () =>
        {
            var (w, c) = NewLive();
            for (var i = 0; i < 30; i++) { Say(w, string.Concat(Enumerable.Repeat($"word{i} ", 100)).Trim()); }
            w.Settings.AskAssistant = Assistant.Antigravity;
            c.EndCall();
            var text = w.Recap.Asked!.User;
            Expect(text.Length < 2 * RecapPrompt.CommandLineLimit + 1000 && text.Contains(CallTranscript.CutNote) && text.Contains("word29"), text.Length.ToString());
        });
    }
}
