using Cueline.Core;

namespace Cueline;

/// <summary>The windows check's items for Keep listening: the dot on the real page's hear pill and on the tray icon.</summary>
static partial class WindowsCheck
{
    static async Task CheckLive(List<Item> items)
    {
        var who = new AskStandIn();
        using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who }, x => x.AskKeepListening = true);
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("live: the strip starts", "it did not", false)); return; }
        const string Dot = "(e=>e?e.className+', '+Math.round(e.getBoundingClientRect().width)+' px wide':'none')(document.querySelector('.livedot'))";
        async Task<string> Now()
        {
            await Pump(300);
            return $"{(await Page(s, Dot)).Trim('"')}; tray: {s.App.Tray.Icon.Text}";
        }
        int Bright()
        {
            using var b = s.App.Tray.Icon.Icon!.ToBitmap();
            var n = 0;
            for (var y = 0; y < b.Height / 2; y++) for (var x = b.Width / 2; x < b.Width; x++) if (b.GetPixel(x, y) is { R: > 200, G: < 120 }) n++;
            return n;
        }

        var (off, plain) = (await Now(), Bright());
        s.App.Perform(KeyAction.Ask);
        await Until(() => who.Listening, 3000);
        who.Hear("what does the kettle cost");
        s.App.Perform(KeyAction.Ask);
        await Until(() => who.Answer is not null, 3000);
        who.Answer!(new ClaudeEvent.Text("Five dollars."));
        who.Answer(new ClaudeEvent.Done());
        s.App.Ask.Close();
        var (on, red) = (await Now(), Bright());
        items.Add(new("live: the dot shows on the hear pill and the tray icon once an Ask keeps listening", $"{off} | {on}; {plain} and {red} red dots of the icon",
            off == "none; tray: Cueline" && on.StartsWith("livedot, ") && !on.Contains(" 0 px") && on.EndsWith("Cueline is listening to the call") && red > plain && who.Listening));
        s.App.Ask.Live(new LiveEvent.Lock());
        var (locked, hollow) = (await Now(), Bright());
        items.Add(new("live: it is hollow, and nothing is heard, while the PC is locked", $"{locked}; {hollow} red dots", locked.StartsWith("livedot paused") && locked.Contains("not hearing") && hollow < red / 2 && !who.Listening));
        s.App.Ask.Live(new LiveEvent.Unlock());
        await Until(() => who.Listening, 4000);
        items.Add(new("live: it hears again after the unlock", who.Listening ? "listening" : "not listening", who.Listening));

        var page = s.App.Session.Generation;
        s.App.Web.Reload();
        await Until(() => s.App.Session.Generation > page && s.App.Session.Settled, 15000);
        var again = await Now();
        items.Add(new("live: a page that starts again shows the dot, and listening goes on", again, again.StartsWith("livedot, ") && who.Listening && s.App.Ask.LiveOn));

        var changed = s.App.Settings.Clone();
        changed.AskKeepListening = false;
        s.App.Apply(changed);
        var gone = await Now();
        items.Add(new("live: the switch stops it and the dot goes", gone, gone == off && !who.Listening && Bright() == plain));
    }
}
