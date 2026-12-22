using Cueline.Core;
using Microsoft.Web.WebView2.Core;

namespace Cueline;

/// <summary>The windows check's Ask items: whole Asks on the real page, by clicks on its pills and cards, with
/// stand-ins for the ears and Claude Code (no microphone, nothing sent). Off every screen, settings never written.</summary>
static partial class WindowsCheck
{
    /// <summary>Hears what it is told to and answers what it is told to.</summary>
    sealed class AskStandIn : IAskEars, IAskRunner
    {
        public event Action<AskTranscript>? Updated;
        public event Action<string>? Noted { add { } remove { } }
        AskTranscript heard = new();
        public bool Listening;
        public string Prompt = "";
        public Action<ClaudeEvent>? Answer;
        public void Start(Hearing h) { heard = new(); Listening = true; }
        public void SetHearing(Hearing h) { }
        public AskTranscript Stop() { Listening = false; return heard; }
        public void Hear(string them) { heard.Update(Speaker.Them, them, 1); Updated?.Invoke(heard); }
        public void Ask(string user, string model, string rules, Action<ClaudeEvent> events) => (Prompt, Answer) = (user, events);
        public void Cancel() => Answer = null;
    }

    const string Card = "(e=>e?e.className.replace('askcard ','')+': '+e.innerText.replace(/\\s+/g,' ').trim():'none')(document.querySelector('.askcard'))";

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
        await Step("the x closes it, and the strip plays on", () => Click("askClose"), c => c == "none", Playing);

        await Step("the key does what the pill does", () => { s.App.Perform(KeyAction.Ask); return Task.CompletedTask; }, c => c.StartsWith("listening"), () => who.Listening);
        await Step("Cancel throws it away, and the strip plays on", () => Click("askCancel"), c => c == "none", () => !who.Listening && Playing());

        await Click("ask");
        await Until(() => who.Listening && !Playing(), 3000);
        s.Kill(CoreWebView2ProcessKind.Renderer);
        await Until(() => s.Restored, 20000);
        await Step("the page stops while Ask listens: Ask stops, and the strip comes back playing", () => Task.CompletedTask, c => c == "none", () => !who.Listening && Playing());
    }
}
