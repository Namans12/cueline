using System.Diagnostics;
using System.Runtime.InteropServices;
using Cueline.Ask;
using Cueline.Core;

namespace Cueline;

/// <summary>`--windows-check --only ask-live [--with stand-in]`, never run unless named: one real Ask from the global key
/// to the card. It speaks a sentence out loud from another program, opens the microphone for a moment (Follow my voice),
/// presses its own hot key (Ctrl+Alt+Shift+F11, which no other app gets while it is registered), and asks Claude Code, or
/// the stand-in, that one sentence.</summary>
static partial class WindowsCheck
{
    const string Question = "when will the new kettle be in the shops";

    static async Task CheckAskLive(List<Item> items)
    {
        using var s = await TestStrip.Start(p => PresenterParts.Default, settings =>
        {
            settings.Keys[KeyAction.Ask] = "ctrl+alt+shift+f11";
            settings.AskHearing = Hearing.Caller;
        });
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("ask live: the strip starts", "it did not", false)); return; }
        var w = s.App.Window;
        w.SetFrame(new Rectangle(-32000, -32000, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(200 * w.DpiScale)));
        if (s.App.RefusedKeys.Contains(KeyAction.Ask)) { items.Add(new("ask live: the key", "another app holds it", false)); return; }
        bool Is<T>() where T : AskState => s.App.Ask.State is T;
        async Task<string> Shown() => System.Text.Json.JsonSerializer.Deserialize<string>(await Page(s, Card)) ?? "";

        s.App.SetMode(followVoice: true);
        var voice = await Until(() => s.App.State.ModeIndex == 1 && s.App.Session.PagePlaying, 10000);
        items.Add(new("ask live: Follow my voice is on", YesNo(voice), voice));

        await PressAsk(100);
        var ok = await Until(() => Is<AskState.Listening>() && !s.App.Session.PagePlaying, 3000);
        items.Add(new("ask live: a tap on the key listens, and Follow my voice pauses", $"{s.App.Ask.State.GetType().Name}, playing={YesNo(s.App.Session.PagePlaying)}", ok));
        await Pump(1200);   // the call's audio opens
        await HearCheck.SpeakOutside(Question);
        await Pump(6500);
        var clock = Stopwatch.StartNew();
        await PressAsk(100);
        ok = await Until(() => Is<AskState.Answer>() || Is<AskState.Error>(), 32000);
        var first = clock.Elapsed.TotalSeconds;
        await Pump(400);
        var card = await Shown();
        items.Add(new("ask live: the sentence spoken by another program is answered on the card", $"after {first:0.0} s, card {card}", ok && Is<AskState.Answer>() && card.Contains("kettle")));

        s.App.Toggle();   // the pause key closes a card
        ok = await Until(() => Is<AskState.Idle>() && s.App.Session.PagePlaying && s.App.State.ModeIndex == 1, 5000);
        items.Add(new("ask live: the pause key closes it, and Follow my voice listens again", $"{s.App.Ask.State.GetType().Name}, playing={YesNo(s.App.Session.PagePlaying)}, voice={YesNo(s.App.State.ModeIndex == 1)}", ok));

        await PressAsk(100);
        await Until(() => Is<AskState.Listening>(), 3000);
        await PressAsk(1000);
        ok = await Until(() => Is<AskState.Idle>() && s.App.Session.PagePlaying, 3000);
        items.Add(new("ask live: holding the key a second while it listens cancels", s.App.Ask.State.GetType().Name, ok));

        await PressAsk(100);
        await Until(() => Is<AskState.Listening>(), 3000);
        await Pump(800);
        await PressAsk(100);
        await Pump(300);
        ok = await Until(() => Is<AskState.Idle>(), 3000);
        var pill = await Page(s, "document.getElementById('strip').innerText.includes('Nothing heard')");
        items.Add(new("ask live: nothing said: nothing is sent, and the strip says so", $"{s.App.Ask.State.GetType().Name}, \"Nothing heard\" shown={pill}", ok && pill == "true"));
    }

    static async Task PressAsk(int ms)
    {
        byte[] keys = [0x11, 0x12, 0x10, 0x7A];   // Ctrl, Alt, Shift, F11
        try
        {
            foreach (var k in keys) keybd_event(k, 0, 0, 0);
            await Pump(ms);
        }
        finally { foreach (var k in keys.Reverse()) keybd_event(k, 0, 2, 0); }   // never left down
    }

    [DllImport("user32.dll")]
    static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);
}
