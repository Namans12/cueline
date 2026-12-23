using Cueline.Core;
using Microsoft.Web.WebView2.Core;

namespace Cueline;

/// <summary>The windows check's Ask items: whole Asks on the real page, by clicks on its pills and cards, with
/// stand-ins for the ears and Claude Code (no microphone, nothing sent). Off every screen (but for a second, for a screen
/// capture), settings never written.</summary>
static partial class WindowsCheck
{
    /// <summary>Hears what it is told to and answers what it is told to.</summary>
    sealed class AskStandIn : IAskEars, IAskRunner
    {
        public event Action<AskTranscript>? Updated;
        public event Action<string>? Noted { add { } remove { } }
        public event Action<bool>? CallHeard;
        public bool HearsCall => true;
        public void Fresh() => heard = new();
        AskTranscript heard = new();
        public bool Listening;
        public string Prompt = "";
        public Action<ClaudeEvent>? Answer;
        public ScreenShot? Screen;
        public void Start(Hearing h) { heard = new(); Listening = true; CallHeard?.Invoke(true); }
        public void SetHearing(Hearing h) { }
        public AskTranscript Stop() { Listening = false; return heard; }
        public void Hear(string them) { heard.Update(Speaker.Them, them, 1); Updated?.Invoke(heard); }
        public void Ask(AssistantAsk ask, Action<ClaudeEvent> events) => (Prompt, Answer, Screen) = (ask.User, events, ask.Screen);
        public void Cancel() => Answer = null;
    }

    const string Card = "(e=>e?e.className.replace('askcard ','')+': '+e.innerText.replace(/\\s+/g,' ').trim():'none')(document.querySelector('.askcard'))";

    /// <summary>The answer card on a real screen for a second: a screen capture of that place must look as it did
    /// without the strip. (With --show-in-capture this item fails, which shows that it can.)</summary>
    static async Task CardInCapture(List<Item> items, Cueline.Strip.StripWindow w)
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        var at = new Rectangle(area.X + 40, area.Y + 40, w.Width, w.Height);
        Bitmap Capture()
        {
            var b = new Bitmap(at.Width, at.Height);
            using var g = Graphics.FromImage(b);
            g.CopyFromScreen(at.Location, Point.Empty, at.Size);
            return b;
        }
        var off = w.Bounds;
        using var before = Capture();
        w.SetFrame(at);
        await Pump(700);
        using var during = Capture();
        w.SetFrame(off);
        int changed = 0, all = 0;
        for (var y = 2; y < at.Height; y += 5)
            for (var x = 2; x < at.Width; x += 5, all++)
                if (before.GetPixel(x, y) != during.GetPixel(x, y)) changed++;
        items.Add(new("ask: an answer card on the screen is not in a screen capture", $"{100.0 * changed / all:0.0}% of the captured place changed", changed < all / 50));
    }

    static async Task CheckAsk(List<Item> items)
    {
        var who = new AskStandIn();
        using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who, Voice = PresenterParts.Default.Voice });
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("ask: the strip starts", "it did not", false)); return; }
        var w = s.App.Window;   // the size a strip starts with, so the cards have the room they have in use
        w.SetFrame(new Rectangle(-32000, -32000, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(200 * w.DpiScale)));
        await Pump(300);
        Task Click(string act) => Page(s, $"(()=>{{const r=document.querySelector('[data-act={act}]').getBoundingClientRect();presenter.clickAt(r.x+r.width/2,r.y+r.height/2)}})()");
        async Task Step(string name, Func<Task> act, Func<string, bool> card, Func<bool> also)
        {
            await act();
            var shown = "";
            for (var i = 0; i < 40; i++)
            {
                await Pump(75);
                shown = System.Text.Json.JsonSerializer.Deserialize<string>(await Page(s, Card)) ?? "";
                if (card(shown) && also()) break;
            }
            items.Add(new("ask: " + name, $"card {shown}; playing={YesNo(s.App.Session.PagePlaying)}", card(shown) && also()));
        }
        bool Playing() => s.App.Session.PagePlaying;

        var before = s.App.Settings.AskHearing;
        await Step("the hear pill switches who is heard", () => Click("hear"), c => c == "none", () => s.App.Settings.AskHearing != before);
        await Step("the strip plays", () => { s.App.Send("play"); return Task.CompletedTask; }, c => c == "none", Playing);
        await Step("the Ask pill listens, and the strip pauses", () => Click("ask"), c => c.StartsWith("listening: Listening"), () => who.Listening && !Playing());
        who.Hear("when is the launch");
        await Step("a second click sends the words and the script lines", () => Click("ask"), c => c.StartsWith("thinking: Thinking"), () => who.Answer is not null && !who.Listening);
        var lines = who.Prompt.Contains("Them: when is the launch") && who.Prompt.Contains("> ") && who.Prompt.Contains("The first line.") && who.Prompt.Contains("The fifth line.");
        items.Add(new("ask: what is sent has the heard words and the lines around the current one", YesNo(lines), lines));
        await Step("the answer streams onto the card", () => { who.Answer!(new ClaudeEvent.Text("It ships")); who.Answer(new ClaudeEvent.Text(" in June.\n")); return Task.CompletedTask; },
            c => c.Contains("when is the launch") && c.Contains("It ships in June."), () => !Playing());
        who.Answer!(new ClaudeEvent.Done());
        await CardInCapture(items, w);
        await Step("the x closes it, and the strip plays on", () => Click("askClose"), c => c == "none", Playing);

        await Step("the key does what the pill does", () => { s.App.Perform(KeyAction.Ask); return Task.CompletedTask; }, c => c.StartsWith("listening"), () => who.Listening);
        await Step("Cancel throws it away, and the strip plays on", () => Click("askCancel"), c => c == "none", () => !who.Listening && Playing());

        // The one-tap chips. Script is a page's own click, as a tap on the strip is.
        await Click("ask");
        await Until(() => who.Listening, 3000);
        who.Hear("our price is five dollars");
        await Pump(200);
        const string Row = "JSON.stringify([...document.querySelectorAll('.chip')].map(e=>{const r=e.getBoundingClientRect(),c=document.querySelector('.askcard').getBoundingClientRect();return [e.innerText,r.left>=c.left-1&&r.right<=c.right+1&&r.bottom<=c.bottom+1&&r.height>0]}))";
        var chips = System.Text.Json.JsonSerializer.Deserialize<string>(await Page(s, Row)) ?? "";
        items.Add(new("ask: the four chips show, and fit on the card", chips, chips == """[["What should I say?",true],["Follow-ups",true],["Fact check",true],["Sum up",true]]"""));
        Task Chip(string id) => Page(s, $"(()=>{{const r=document.querySelector('[data-preset={id}]').getBoundingClientRect();presenter.clickAt(r.x+r.width/2,r.y+r.height/2)}})()");
        await Step("a chip while listening sends at once", () => Chip("check"), c => c.StartsWith("thinking"), () => !who.Listening && who.Answer is not null && who.Prompt.Contains(AskPreset.Check.Instruction()));
        await Step("its card has the chip's name", () => { who.Answer!(new ClaudeEvent.Text("That is right.")); who.Answer(new ClaudeEvent.Done()); return Task.CompletedTask; }, c => c.Contains("Fact check") && c.Contains("That is right."), () => true);
        who.Answer = null;
        await Step("a chip on the answer card asks again without listening", () => Chip("sumup"), c => c.StartsWith("thinking"), () => !who.Listening && who.Answer is not null && who.Prompt.Contains(AskPreset.Sumup.Instruction()) && who.Prompt.Contains("That is right."));
        await Step("its answer shows where it is among the call's answers", () => { who.Answer!(new ClaudeEvent.Text("1. A price.")); who.Answer(new ClaudeEvent.Done()); return Task.CompletedTask; }, c => c.Contains("3/3"), () => true);
        await Step("the slower key pages to an older answer, with no chips, and the pace stays", () => { s.App.Perform(KeyAction.Slower); return Task.CompletedTask; },
            c => c.Contains("2/3") && c.Contains("That is right.") && !c.Contains("Sum up"), () => s.App.Settings.Factor == 1);
        await Step("so does the pager's arrow", () => Click("askOlder"), c => c.Contains("1/3") && c.Contains("It ships in June."), () => true);
        await Step("the x closes it", () => Click("askClose"), c => c == "none", Playing);
        await Step("the Show last answer key opens the newest", () => { s.App.Perform(KeyAction.History); return Task.CompletedTask; }, c => c.Contains("3/3") && c.Contains("A price."), () => !Playing());
        await Step("a new Ask from there listens", () => { s.App.Perform(KeyAction.Ask); return Task.CompletedTask; }, c => c.StartsWith("listening"), () => who.Listening);
        await Step("and Cancel gives the strip back", () => Click("askCancel"), c => c == "none", Playing);

        await Click("ask");
        await Until(() => who.Listening && !Playing(), 3000);
        s.Kill(CoreWebView2ProcessKind.Renderer);
        await Until(() => s.Restored, 20000);
        await Step("the page stops while Ask listens: Ask stops, and the strip comes back playing", () => Task.CompletedTask, c => c == "none", () => !who.Listening && Playing());
    }
}
