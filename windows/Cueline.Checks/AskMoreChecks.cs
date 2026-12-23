using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Whole Asks beyond the plain one, with the same stand-ins as AskControllerChecks: chips.</summary>
static partial class AskMoreChecks
{
    static readonly ScriptContext Lines = new("My talk", "Intro", ["one", "two"], 1);

    static (World, AskController) New(bool playing = true)
    {
        var w = new World();
        var c = new AskController(w, w, w);
        c.Position("steady", playing);
        return (w, c);
    }

    /// <summary>The page gives the script lines, and the assistant answers.</summary>
    static void Reply(World w, AskController c, string text)
    {
        c.Context(Lines);
        w.Answer!(new ClaudeEvent.Text(text));
        w.Answer!(new ClaudeEvent.Done());
    }

    static void Ask(World w, AskController c, string words, string reply)
    {
        c.Press();
        w.Hear(Speaker.Them, words);
        c.Press();
        Reply(w, c, reply);
    }

    static int Count(World w, string start) => w.Log.Count(l => l.StartsWith(start));

    public static void Run()
    {
        Chips();
    }

    static void Chips()
    {
        Check("a chip while listening sends now; a chip on its answer card sends again without listening", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Hear(Speaker.Them, "our price is five dollars");
            c.Request(AskPreset.Check);
            Expect(!w.Listening);
            Reply(w, c, "Yes.");
            Equal(AskPrompt.User("Them: our price is five dollars", Lines, request: AskRequest.Preset(AskPreset.Check)), w.Prompt);
            Expect(w.Card.Contains("\"question\":\"Fact check\""), w.Card);
            c.Request(AskPreset.Sumup);
            Reply(w, c, "1. Price.");
            Equal(1, Count(w, "ears Caller"), "it does not listen again");
            Equal(AskPrompt.User("Them: our price is five dollars", Lines, [new("Fact check", "Yes.", "Them: our price is five dollars")], request: AskRequest.Preset(AskPreset.Sumup)), w.Prompt);
            Expect(!w.Prompt.Contains("Heard earlier"), "the words are in once");
            // The reused words were kept once: with other words now, they show up as earlier words a single time.
            c.Press();
            w.Hear(Speaker.Them, "and the date");
            c.Request(AskPreset.Sumup);
            c.Context(Lines);
            Equal(2, w.Prompt.Split("five dollars").Length, w.Prompt);
        });

        Check("a chip that heard nothing works on the last words of the call, also from a cancelled listen", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Hear(Speaker.Them, "the budget is ten thousand");
            c.Cancel();
            c.Press();
            c.Request(AskPreset.Check);
            c.Context(Lines);
            Expect(w.Prompt.Contains("\nHeard on the call:\nThem: the budget is ten thousand\n\nAsked for: "), w.Prompt);
        });

        Check("a chip with nothing to work from is an error card, and nothing is sent", () =>
        {
            var (w, c) = New();
            Ask(w, c, "hello there", "Hi.");
            c.Close();
            c.ScriptLoaded();   // a new call: the old words are gone
            w.Prompt = "";
            c.Press();
            c.Request(AskPreset.Say);
            Equal(new AskState.Error(AskFlow.NothingHeardYet), c.State);
            c.Context(Lines);
            Expect(w.Prompt.Length == 0 && !w.Listening);
            c.Press();   // from the error card, without closing it
            w.Hear(Speaker.Them, "a real question");
            c.Press();
            c.Context(Lines);
            Equal(AskPrompt.User("Them: a real question", Lines), w.Prompt, "the refused chip leaves nothing behind");
            w.Log.Clear();
            c.Cancel();
            Expect(w.Log.Contains("resume"), "and the strip comes back");
        });

        Check("a chip does nothing on a plugin card, while thinking or when idle", () =>
        {
            var (w, c) = New();
            Ask(w, c, "hello there", "Hi.");
            c.ShowCard("From Claude");
            w.Log.Clear();
            c.Request(AskPreset.Say);
            c.Close();
            c.Request(AskPreset.Say);
            Equal(0, Count(w, "presenter.askContext"));
            c.Press();
            w.Hear(Speaker.Them, "a real question");
            c.Press();
            c.Request(AskPreset.Say);
            c.Context(Lines);
            Expect(!w.Prompt.Contains("Asked for"));
        });

        Check("a chip stops an answer still coming, which is not remembered", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Hear(Speaker.Them, "hello there");
            c.Press();
            c.Context(Lines);
            var old = w.Answer!;
            old(new ClaudeEvent.Text("Half"));
            c.Request(AskPreset.Say);
            Expect(w.Log.Contains("claude cancel"));
            old(new ClaudeEvent.Done());
            c.Context(Lines);
            Expect(!w.Prompt.Contains("Half") && w.Prompt.Contains("Them: hello there"), w.Prompt);
        });

        Check("a script loaded before the page answers changes nothing in the chip's prompt", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Hear(Speaker.Them, "hello there");
            c.Request(AskPreset.Say);
            c.ScriptLoaded();
            c.Context(Lines);
            Equal(AskPrompt.User("Them: hello there", Lines, request: AskRequest.Preset(AskPreset.Say)), w.Prompt);
        });
    }
}
