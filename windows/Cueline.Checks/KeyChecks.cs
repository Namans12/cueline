using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Global key combos: parsing, display, virtual-key codes, recording a pressed key, duplicates.</summary>
static class KeyChecks
{
    // RegisterHotKey's modifier bits and the virtual-key codes the defaults use.
    const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4, Win = 0x8;
    const uint VkSpace = 0x20, VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28, VkH = 0x48;

    public static void Run()
    {
        Check("default keys parse and round-trip", () =>
        {
            var defaults = new PresenterSettings();
            foreach (var action in KeyActions.All)
            {
                var s = defaults.Keys[action];
                var combo = KeyCombo.Parse(s);
                Expect(combo is not null, $"{s} did not parse");
                Equal(s, combo!.Canonical, "round trip");
            }
            Equal("ctrl+alt+space", defaults.Keys[KeyAction.Toggle]);
            Equal("ctrl+alt+up", defaults.Keys[KeyAction.Back]);
            Equal("ctrl+alt+down", defaults.Keys[KeyAction.Forward]);
            Equal("ctrl+alt+left", defaults.Keys[KeyAction.Slower]);
            Equal("ctrl+alt+right", defaults.Keys[KeyAction.Faster]);
            Equal("ctrl+alt+h", defaults.Keys[KeyAction.ShowHide]);
            Equal("ctrl+alt+a", defaults.Keys[KeyAction.Ask]);
        });

        Check("key display is plain English", () =>
        {
            Equal("Ctrl+Alt+Space", KeyCombo.Parse("ctrl+alt+space")?.Display);
            Equal("Ctrl+Alt+Up", KeyCombo.Parse("ctrl+alt+up")?.Display);
            Equal("Ctrl+Alt+H", KeyCombo.Parse("ctrl+alt+h")?.Display);
            Equal("Ctrl+Shift+Win+F5", KeyCombo.Parse("win+shift+ctrl+f5")?.Display);
            Equal("Ctrl+7", KeyCombo.Parse("ctrl+7")?.Display);
        });

        Check("display strings parse back to the same combo", () =>
        {
            foreach (var s in new[] { "ctrl+alt+space", "ctrl+alt+left", "ctrl+shift+f12", "win+alt+0", "ctrl+q" })
            {
                var c = KeyCombo.Parse(s)!;
                Equal(c, KeyCombo.Parse(c.Display), c.Display);
            }
            Equal("ctrl+alt+space", KeyCombo.Parse(" Ctrl + Alt + Space ")?.Canonical);
            Equal("ctrl+alt+h", KeyCombo.Parse("alt+ctrl+H")?.Canonical, "modifiers in a fixed order");
        });

        Check("virtual-key codes and RegisterHotKey modifiers", () =>
        {
            Equal(VkSpace, KeyCombo.Parse("ctrl+alt+space")!.VirtualKey);
            Equal(VkUp, KeyCombo.Parse("ctrl+alt+up")!.VirtualKey);
            Equal(VkDown, KeyCombo.Parse("ctrl+alt+down")!.VirtualKey);
            Equal(VkLeft, KeyCombo.Parse("ctrl+alt+left")!.VirtualKey);
            Equal(VkRight, KeyCombo.Parse("ctrl+alt+right")!.VirtualKey);
            Equal(VkH, KeyCombo.Parse("ctrl+alt+h")!.VirtualKey);
            Equal(0x74u, KeyCombo.Parse("ctrl+shift+f5")!.VirtualKey);
            Equal(0x30u, KeyCombo.Parse("ctrl+0")!.VirtualKey);
            Equal(0x5Au, KeyCombo.Parse("ctrl+z")!.VirtualKey);
            Equal(Ctrl | Alt, KeyCombo.Parse("ctrl+alt+space")!.Modifiers);
            Equal(Ctrl | Shift | Win, KeyCombo.Parse("ctrl+shift+win+f5")!.Modifiers);
            Equal(0x4000u, KeyCombo.NoRepeat);
        });

        Check("bad key strings are rejected", () =>
        {
            foreach (var s in new[] { "hyper+q", "ctrl+alt", "space", "", "ctrl+", "ctrl+f13", "ctrl+f0", "ctrl+f05", "ctrl+escape", "cmd+q" })
                Expect(KeyCombo.Parse(s) is null, $"\"{s}\" should not parse");
            Expect(KeyCombo.Parse(null) is null);
        });

        Check("combos need Ctrl or Win", () =>
        {
            foreach (var m in new[] { "shift", "alt", "alt+shift" }) Expect(KeyCombo.Parse($"{m}+p") is null, m);
            Expect(KeyCombo.Parse("ctrl+p") is not null && KeyCombo.Parse("win+p") is not null && KeyCombo.Parse("ctrl+shift+p") is not null);
            Expect(KeyCombo.FromKey(0x50, ctrl: false, alt: false, shift: true, win: false) is null);
            Expect(KeyCombo.FromKey(0x50, ctrl: false, alt: true, shift: false, win: false) is null);
            Expect(KeyCombo.FromKey(0x50, ctrl: false, alt: true, shift: true, win: false) is null);
            Expect(KeyCombo.FromKey(0x50, ctrl: false, alt: true, shift: false, win: true) is not null);
            var s = new PresenterSettings();
            s.Keys[KeyAction.Back] = "shift+p";
            Equal(KeyCombo.Parse("ctrl+alt+up"), s.Combo(KeyAction.Back), "a stored Shift-only key falls back");
        });

        Check("combo from a pressed key", () =>
        {
            Equal(KeyCombo.Parse("ctrl+alt+space"), KeyCombo.FromKey(VkSpace, ctrl: true, alt: true, shift: false, win: false));
            Equal("ctrl+shift+h", KeyCombo.FromKey(VkH, ctrl: true, alt: false, shift: true, win: false)?.Canonical);
            Equal("ctrl+f5", KeyCombo.FromKey(0x74, ctrl: true, alt: false, shift: false, win: false)?.Canonical);
            Expect(KeyCombo.FromKey(VkSpace, ctrl: false, alt: false, shift: false, win: false) is null);
            Expect(KeyCombo.FromKey(0x1B, ctrl: true, alt: false, shift: false, win: false) is null, "Escape cancels, it is never a key");
            Expect(KeyCombo.FromKey(0x11, ctrl: true, alt: false, shift: false, win: false) is null, "a modifier alone is not a key");
        });

        Check("bad key string falls back to default", () =>
        {
            var s = new PresenterSettings();
            s.Keys[KeyAction.Back] = "hyper+q";
            Equal(KeyCombo.Parse("ctrl+alt+up"), s.Combo(KeyAction.Back));
            s.Keys[KeyAction.Back] = "ctrl+b";
            Equal(KeyCombo.Parse("ctrl+b"), s.Combo(KeyAction.Back));
        });

        Check("a key used twice is refused for the later action, as the Mac's second registration is", () =>
        {
            var s = new PresenterSettings();
            Equal(0, KeyCombo.Duplicates(s.Combos()).Count, "the defaults are all different");
            s.Keys[KeyAction.Faster] = "ctrl+alt+space";
            Equal(new[] { KeyAction.Faster }, KeyCombo.Duplicates(s.Combos()).ToArray());
            s.Keys[KeyAction.Back] = "Ctrl+Alt+Space";
            Equal(new[] { KeyAction.Back, KeyAction.Faster }, KeyCombo.Duplicates(s.Combos()).ToArray(), "in action order");
            s.Keys[KeyAction.Toggle] = "ctrl+shift+space";
            Equal(new[] { KeyAction.Faster }, KeyCombo.Duplicates(s.Combos()).ToArray(), "Back now owns the combo");
        });

        Check("actions keep the Mac's stored names and order", () =>
        {
            Equal(new[] { "toggle", "back", "forward", "slower", "faster", "showHide", "ask", "history", "type", "askScreen" }, KeyActions.All.Select(KeyActions.Name).ToArray());
            Equal(KeyAction.ShowHide, KeyActions.Parse("showHide"));
            Expect(KeyActions.Parse("mystery") is null);
        });

        Check("key messages are plain", () =>
        {
            foreach (var t in new[] { KeyCombo.TakenMessage, KeyCombo.UnusableMessage, KeyCombo.NeedsCtrlMessage, KeyCombo.RecordHint })
                NoDashes(t);
            foreach (var a in KeyActions.All) NoDashes(KeyActions.Title(a));
            Equal("Pause or resume", KeyActions.Title(KeyAction.Toggle));
        });
    }
}
