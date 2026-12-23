using System.Runtime.InteropServices;
using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline;

/// <summary>The self-check's global keys and Settings window items, and `--settings-snapshot`.</summary>
static partial class SelfCheck
{
    static void CheckKeysAndSettings(PresenterApp app, List<Item> items)
    {
        var registered = app.Keys is HotKeys hk ? hk.Registered : -1;
        var refused = string.Join(", ", app.RefusedKeys.Select(KeyActions.Name));
        // Not required: a running Cueline (or another app) may hold the keys while the check runs.
        items.Add(new("global keys", $"registered {registered} of {KeyActions.All.Count}, refused [{refused}]", true, false));

        using var w = new SettingsWindow(app);
        var h = w.Handle;   // made, never shown
        var excluded = CaptureGuard.Read(h) == Win32.WDA_EXCLUDEFROMCAPTURE;
        items.Add(new("settings window display affinity", $"EXCLUDEFROMCAPTURE={YesNo(excluded)} title=\"{w.Text}\"", excluded || CaptureGuard.ShowInCapture));
        var ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64();
        var inTaskbar = (ex & Win32.WS_EX_APPWINDOW) != 0 || w.ShowInTaskbar;
        items.Add(new("settings window not in the taskbar", YesNo(!inTaskbar), !inTaskbar));

        // A key used twice: the later action is refused, and Settings says a key above has it.
        w.Record(KeyAction.ShowHide, app.Settings.Combo(KeyAction.Toggle));
        var dup = app.RefusedKeys.Contains(KeyAction.ShowHide) && w.KeyNote(KeyAction.ShowHide) == KeyRecorder.DuplicateMessage;
        items.Add(new("settings: a key used twice", $"refused={YesNo(app.RefusedKeys.Contains(KeyAction.ShowHide))} note=\"{w.KeyNote(KeyAction.ShowHide)}\"", dup));

        // A key another hot key holds: Windows refuses it, and Settings says another app has it.
        var held = KeyCombo.Parse("ctrl+alt+shift+f12")!;
        var holding = RegisterHotKey(IntPtr.Zero, 0x7F00, held.Modifiers | KeyCombo.NoRepeat, held.VirtualKey);
        w.Record(KeyAction.ShowHide, held);
        var taken = app.RefusedKeys.Contains(KeyAction.ShowHide) && w.KeyNote(KeyAction.ShowHide) == KeyCombo.TakenMessage;
        items.Add(new("settings: a key another app holds", $"held here={YesNo(holding)} note=\"{w.KeyNote(KeyAction.ShowHide)}\"", taken));
        if (holding) UnregisterHotKey(IntPtr.Zero, 0x7F00);

        w.ResetKeys();
        var reset = app.Settings.Keys.Count == PresenterSettings.DefaultKeys.Count &&
                    PresenterSettings.DefaultKeys.All(k => app.Settings.Keys[k.Key] == k.Value);
        items.Add(new("settings: reset keys to defaults", YesNo(reset), reset));
    }

    /// <summary>`Cueline.exe --settings-snapshot file.png`: draws the Settings window's pages (never shown) into file.png,
    /// file.keys.png, file.ask.png, file.chats.png and file.plugins.png, with the stored settings, which are never written.</summary>
    public static int SettingsSnapshot(string file)
    {
        var parts = PresenterParts.Default with { HotKeys = _ => new NoHotKeys() };
        using var app = new PresenterApp(parts) { DryRun = true };
        using var w = new SettingsWindow(app) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
        w.Show();   // off every screen and not activated, so its controls exist to be drawn
        var lines = new List<string>();
        foreach (var (page, part) in new[] { (SettingsWindow.StripPage, ""), (SettingsWindow.KeysPage, ".keys"), (SettingsWindow.AskPage, ".ask"), (SettingsWindow.ChatsPage, ".chats"), (SettingsWindow.PluginsPage, ".plugins") })
        {
            w.ShowPage(page);
            Application.DoEvents();
            var to = part.Length > 0 ? Path.ChangeExtension(file, part + Path.GetExtension(file)) : file;
            using var bmp = new Bitmap(w.Width, w.Height);
            w.DrawToBitmap(bmp, new Rectangle(Point.Empty, w.Size));
            bmp.Save(to, System.Drawing.Imaging.ImageFormat.Png);
            lines.Add($"settings {w.Width}x{w.Height} at {w.DeviceDpi} dpi -> {to}");
        }
        Report(lines, null);
        return 0;
    }

    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
