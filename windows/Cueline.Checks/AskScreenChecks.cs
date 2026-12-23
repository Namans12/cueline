using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Ask about my screen with the stand-ins (AskFlowCheck+Screen.swift). The picture is a few made-up bytes.</summary>
static partial class AskMoreChecks
{
    static readonly ScreenShot Shot = new([1, 2, 3], 4, 2);

    static (World, AskController) NewScreen()
    {
        var (w, c) = New();
        w.Settings.AskIncludeScreen = true;
        return (w, c);
    }

    /// <summary>A whole Ask that starts with the screen key and ends with it or the Ask key.</summary>
    static void AskScreen(World w, AskController c, string words, string reply)
    {
        c.ScreenPress();
        w.Picture!(Shot);
        w.Hear(Speaker.Them, words);
        c.Press();
        Reply(w, c, reply);
    }

    static bool Tag(World w) => w.Card.Contains("\"screen\":true");

    static void Screens()
    {
        Check("the screen key listens, takes one picture and sends it with the words", () =>
        {
            var (w, c) = NewScreen();
            c.ScreenPress();
            Expect(w.Listening && w.Pictures == 1 && Tag(w), w.Card);
            w.Picture!(Shot);
            w.Hear(Speaker.Them, "What does this chart show?");
            c.ScreenPress();
            Reply(w, c, "Growth.");
            Expect(w.Pictures == 1 && w.Asked!.Screen == Shot && w.Prompt.Contains(AskPrompt.ScreenLine) && w.Asked.Plan == ChatPlan.Plain, w.Prompt);
            Expect(w.Card.Contains("\"question\":\"Screen: What does this chart show?\"") && !Tag(w), w.Card);
            Ask(w, c, "And the second quarter?", "Less.");
            Expect(w.Pictures == 1 && w.Asked!.Screen is null && !w.Prompt.Contains(AskPrompt.ScreenLine) && w.Prompt.Contains("Q: What does this chart show?\nA: Growth.")
                && w.Card.Contains("\"question\":\"And the second quarter?\""), w.Prompt);
            c.PageHistory(-1);
            Expect(w.Card.Contains("Screen: What does this chart show?"));
            c.EndCall();
            Expect(w.Recap.Asked!.User.Contains("Question: What does this chart show?") && w.Recap.Asked.Screen is null, w.Recap.Asked.User);
        });

        Check("the screen key that ends a plain listen takes the picture then, and the Ask waits for it", () =>
        {
            var (w, c) = NewScreen();
            c.Press();
            Expect(w.Pictures == 0 && !Tag(w));
            w.Hear(Speaker.Them, "What is in this slide?");
            c.ScreenPress();
            c.Context(Lines);
            Expect(w.Pictures == 1 && c.State is AskState.Thinking && w.Asked is null);
            w.Picture!(Shot);
            Expect(w.Asked?.Screen == Shot);
        });

        Check("a chip on the listening card carries the picture; a chip or a typed question on the answer does not", () =>
        {
            var (w, c) = NewScreen();
            c.ScreenPress();
            w.Picture!(Shot);
            w.Hear(Speaker.Them, "The revenue is four million dollars.");
            c.Request(AskPreset.Check);
            Reply(w, c, "It is.");
            Expect(w.Asked!.Screen == Shot && w.Card.Contains("\"question\":\"Screen: Fact check\""), w.Card);
            c.Request(AskPreset.Sumup);
            Reply(w, c, "Revenue.");
            Expect(w.Asked.Screen is null && w.Card.Contains("\"question\":\"Sum up\""), w.Card);
            c.OpenTyping();
            c.SendTyped("And in Europe?");
            Reply(w, c, "Two.");
            Expect(w.Asked.Screen is null && w.Pictures == 1);
        });

        Check("the hold that cancels, a restarted page and a new listen each drop the picture", () =>
        {
            var (w, c) = NewScreen();
            c.ScreenPress();
            c.KeyDown();
            w.Wait(0.9);
            c.ScreenKeyUp();
            Expect(c.State is AskState.Idle && w.Pictures == 1);
            w.Picture!(null);
            Expect(c.State is AskState.Idle, "a late failure of a dropped picture says nothing");
            c.Press();
            w.Picture(null);
            Expect(c.State is AskState.Listening, "nor in the next listen");
            c.Cancel();
            Ask(w, c, "a plain one here", "Yes.");
            Expect(w.Asked!.Screen is null);
            c.ScreenPress();
            c.PageRestarted();
            Ask(w, c, "another plain one", "Yes.");
            Expect(w.Asked.Screen is null && !w.Card.Contains("Screen: "));
        });

        Check("no picture: the error card while listening, and after the send, and nothing is sent", () =>
        {
            var (w, c) = NewScreen();
            c.ScreenPress();
            w.Picture!(null);
            Expect(!w.Listening && w.Card.Contains("so nothing was sent. Try again.") && w.Asked is null, w.Card);
            c.ScreenPress();
            w.Hear(Speaker.Them, "a quick question here");
            c.Press();
            c.Context(Lines);
            w.Picture(null);
            Expect(c.State is AskState.Error && w.Card.Contains("so nothing was sent. Try again.") && w.Asked is null, w.Card);
            Ask(w, c, "it works again now", "Yes.");
            Expect(w.Card.Contains("Yes.") && !w.Prompt.Contains("quick question"));
        });

        Check("closing the Ask while its picture is still being taken sends nothing", () =>
        {
            var (w, c) = NewScreen();
            c.ScreenPress();
            w.Hear(Speaker.Them, "a quick question here");
            c.Press();
            c.Context(Lines);
            c.Cancel();
            w.Picture!(Shot);
            Expect(w.Asked is null && c.State is AskState.Idle);
        });

        Check("the switch off, or Antigravity: the key does nothing; changed after the picture, the Ask goes without it", () =>
        {
            var (w, c) = New();
            c.ScreenPress();
            Expect(!w.Listening && w.Pictures == 0 && w.Log.Contains($"status {ScreenAsk.OffNote} 5"));
            (w.Settings.AskIncludeScreen, w.Settings.AskAssistant) = (true, Assistant.Antigravity);
            c.ScreenPress();
            Expect(!w.Listening && w.Pictures == 0 && w.Log.Contains($"status {ScreenAsk.AntigravityNote} 5"));
            w.Settings.AskAssistant = Assistant.Claude;
            c.ScreenPress();
            w.Picture!(Shot);
            w.Hear(Speaker.Them, "How big is the market?");
            w.Settings.AskIncludeScreen = false;
            c.Press();
            Reply(w, c, "Big.");
            Expect(w.Asked!.Screen is null && w.Card.Contains("\"question\":\"How big is the market?\"") && w.Log.Contains($"status {ScreenAsk.DroppedOff} 6"), w.Card);
        });

        Check("with chats kept, a screen Ask is not in the call's chat, so the next Ask sends it once as text", () =>
        {
            var (w, c) = NewScreen();
            w.Settings.AskSaveChats = true;
            c.Press();
            w.Hear(Speaker.Them, "Opening remarks here");
            c.Press();
            c.Context(Lines);
            w.Answer!(new ClaudeEvent.Session("call-chat"));
            w.Answer(new ClaudeEvent.Text("Hello."));
            w.Answer(new ClaudeEvent.Done());
            c.ScreenPress();
            w.Picture!(Shot);
            w.Hear(Speaker.Them, "Chart on screen here");
            c.Press();
            c.Context(Lines);
            Expect(w.Asked!.Plan == ChatPlan.Plain && w.Prompt.Contains("Opening remarks"), "it is told the call so far: " + w.Prompt);
            w.Answer!(new ClaudeEvent.Session("screen-chat"));
            w.Answer(new ClaudeEvent.Text("Bars."));
            w.Answer(new ClaudeEvent.Done());
            Equal("call-chat", c.CallChat?.Id);
            Ask(w, c, "Third one here", "Three.");
            Expect(w.Asked.Plan.ContinueId == "call-chat" && w.Prompt.Contains("Q: Chart on screen here\nA: Bars.") && !w.Prompt.Contains("Opening remarks"), w.Prompt);
            Ask(w, c, "Fourth one here", "Four.");
            Expect(w.Asked.Plan.ContinueId == "call-chat" && !w.Prompt.Contains("Earlier in this call"), w.Prompt);
        });

        Check("a picked chat goes with a screen Ask as text, and its own chat is not touched", () =>
        {
            var (w, c) = NewScreen();
            (w.Settings.AskSaveChats, w.Settings.AskChatInPlace) = (true, true);
            w.Settings.AskChats[Assistant.Claude] = new("pick-1", "Picked", DateTimeOffset.Now, null);
            c.ScreenPress();
            w.Picture!(Shot);
            w.Hear(Speaker.Them, "Look at this slide");
            c.Press();
            c.Context(Lines);
            Expect(w.Log.Contains("read pick-1") && w.Asked is null);
            w.Excerpt!("User: saffron");
            Expect(w.Asked!.Screen == Shot && w.Asked.Plan == new ChatPlan(ExcerptOf: "pick-1") && w.Prompt.Contains("User: saffron"), w.Prompt);
        });
    }
}
