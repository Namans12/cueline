using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The typed follow-up (AskTypeChecks.swift): what is typed, the flow's event, and whole typed Asks with the
/// stand-ins, the strip's keyboard included.</summary>
static partial class AskMoreChecks
{
    static bool Input(World w) => w.Card.Contains("\"input\":true");
    static string After(World w, string from) => w.Prompt[w.Prompt.IndexOf(from)..];

    static void Typing()
    {
        Check("typed: one line, trimmed, cut at 500 characters, nothing when empty", () =>
        {
            string? T(string s) => AskRequest.Typed(s)?.Instruction;
            Equal("What about pricing?", T("  What about pricing?  \n"));
            Equal("first line second  third", T("first line\nsecond\r\nthird"));
            Expect(T("") is null && T("   \n\t ") is null);
            Equal(499, T(new string('a', 499) + " " + new string('b', 100))!.Length);
            Equal(500, T(new string('x', 600))!.Length);
            Equal("</script><b>\"x\" & 'y'</b>", T("</script><b>\"x\" & 'y'</b>"));
            Expect(!char.IsHighSurrogate(T("a" + string.Concat(Enumerable.Repeat("\U0001F600", 400)))![^1]), "no half emoji at the cut");
        });

        Check("typed: the card shows about 80 characters; memory and the prompt get all of it", () =>
        {
            var shortOne = AskRequest.Typed("What about pricing?")!;
            Expect(shortOne.Label == "What about pricing?" && shortOne.Remembered == shortOne.Label);
            var text = string.Join(" ", Enumerable.Repeat("word", 40));
            var r = AskRequest.Typed(text)!;
            Expect(r.Label.Length <= 80 && r.Label.EndsWith('\u2026') && text.StartsWith(r.Label[..^1]) && !r.Label.EndsWith(" \u2026"), r.Label);
            Expect(r.Remembered == text && r.Instruction == text);
            Equal(80, AskRequest.Typed(new string('y', 80))!.Label.Length);
        });

        Check("flow: a typed follow-up is sent only from a card, and has the usual time limit", () =>
        {
            string Go(AskFlow f, AskEvent e) => string.Join(" ", f.Handle(e, true).Select(x => x.GetType().Name));
            var f = new AskFlow();
            Expect(Go(f, new AskEvent.Typed(1)) == "" && f.State is AskState.Idle);
            f.Handle(new AskEvent.Show(), true);
            Equal("CancelAnswer Send", Go(f, new AskEvent.Typed(5)));
            Expect(Go(f, new AskEvent.Typed(6)) == "" && f.State is AskState.Thinking, "nothing while thinking");
            Go(f, new AskEvent.Tick(36));
            Expect(f.State is AskState.Error);
        });

        Check("the Type chip opens the field; Return asks with the last words and memory, without listening", () =>
        {
            var (w, c) = New();
            Ask(w, c, "What does the kettle cost?", "Five.");
            var ears = Count(w, "ears Caller");
            c.OpenTyping();
            Expect(w.Keyboard && Input(w) && w.Card.Contains("Five."), w.Card);
            c.SendTyped("   ");
            Expect(w.Keyboard && Count(w, "claude haiku") == 1, "an empty field stays open");
            c.SendTyped("And is there a student discount?");
            Expect(!w.Keyboard && c.State is AskState.Thinking);
            Reply(w, c, "Yes.");
            Expect(w.Prompt.EndsWith("\nHeard on the call:\nThem: What does the kettle cost?\n\nAsked for: And is there a student discount?\n"), w.Prompt);
            Expect(w.Prompt.Contains("Q: What does the kettle cost?") && Count(w, "ears Caller") == ears);
            Expect(!Input(w) && w.Card.Contains("\"question\":\"And is there a student discount?\"") && w.Card.Contains("\"count\":2"), w.Card);
            Equal(1, Count(w, "keyboard back"));
            var text = string.Join(" ", Enumerable.Repeat("long", 40));
            c.OpenTyping();
            c.SendTyped(text);
            Reply(w, c, "Sure.");
            Expect(w.Prompt.EndsWith($"Asked for: {text}\n") && w.Card.Contains("\\u2026") && !w.Card.Contains(text), w.Card);
            Ask(w, c, "one more question here", "Fine.");
            Expect(w.Prompt.Contains($"Q: {text}\n"), "memory keeps all of it");
        });

        Check("Escape, 30 s with no key, another window and a new Ask each close the field", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            c.OpenTyping();
            c.CloseTyping();
            Expect(!w.Keyboard && !Input(w) && w.Card.Contains("One."));
            c.CloseTyping();
            Equal(1, Count(w, "keyboard back"));
            c.OpenTyping();
            w.Wait(29);
            c.TypingActivity();
            w.Wait(20);
            Expect(w.Keyboard, "a key starts the 30 s again");
            w.Wait(11);
            Expect(!w.Keyboard && !Input(w) && c.State is AskState.Answer);
            c.OpenTyping();
            c.Press();
            Expect(!w.Keyboard && w.Listening && c.State is AskState.Listening);
            c.OpenTyping();
            Expect(!w.Keyboard, "the key does nothing while Ask listens");
            w.Hear(Speaker.Them, "second one here");
            c.Press();
            c.OpenTyping();
            Expect(!w.Keyboard && c.State is AskState.Thinking, "or thinks");
        });

        Check("the x on the card gives the keyboard back too", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            c.OpenTyping();
            c.Close();
            Expect(!w.Keyboard && c.State is AskState.Idle);
        });

        Check("from idle the key opens a card with only the field; its question has no heard words", () =>
        {
            var (w, c) = New();
            Ask(w, c, "What does the kettle cost?", "Five.");
            c.Close();
            c.Position("steady", true);
            w.Log.Clear();
            c.OpenTyping();
            Expect(w.Card.Contains("\"typeCard\":true") && Input(w) && w.Log.Contains("pause"), w.Card);
            c.PageHistory(-1);
            Expect(w.Card.Contains("typeCard"), "it is not an answer to page from");
            c.CloseTyping();
            Expect(c.State is AskState.Idle && w.Log.Contains("resume"));
            c.OpenTyping();
            c.SendTyped("What is the warranty?");
            Reply(w, c, "A year.");
            Expect(After(w, "\nHeard on the call:").StartsWith($"\nHeard on the call:\n{AskPrompt.NothingNew}\n\nAsked for: What is the warranty?"), w.Prompt);
            c.OpenTyping();
            c.SendTyped("And delivery?");
            Reply(w, c, "A week.");
            Expect(After(w, "\nHeard on the call:").Contains("Them: What does the kettle cost?"), "on an answer card the last words go again");
        });

        Check("the history key takes the place of the card that holds only the field", () =>
        {
            var (w, c) = New();
            Ask(w, c, "first one here", "One.");
            Ask(w, c, "second one here", "Two.");
            c.Close();
            c.OpenTyping();
            c.PageHistory(-1);
            Expect(w.Card.Contains("typeCard") && w.Keyboard, "the field's card is not an answer to page from: " + w.Card);
            c.HistoryKey();
            Expect(!w.Keyboard && w.Card.Contains("Two.") && w.Card.Contains("\"history\""), w.Card);
        });

        Check("a hidden strip cannot be typed into; hiding it and a new script close the field", () =>
        {
            var (w, c) = New();
            w.Hidden = true;
            c.OpenTyping();
            Expect(c.State is AskState.Idle);
            w.Hidden = false;
            c.OpenTyping();
            c.CloseTyping(hiding: true);
            Expect(w.Log.Contains("keyboard back, hiding") && c.State is AskState.Idle);
            c.Position("steady", true);
            c.OpenTyping();
            w.Log.Clear();
            c.ScriptLoaded();
            Expect(c.State is AskState.Idle && !w.Keyboard && !w.Log.Contains("resume"), "the new script does not start by itself");
        });

        Check("a card from the plugin takes the field's place", () =>
        {
            var (w, c) = New();
            c.OpenTyping();
            c.ShowCard("From Claude");
            Expect(!w.Keyboard && w.Card.Contains("From Claude") && !w.Card.Contains("typeCard"), w.Card);
        });
    }
}
