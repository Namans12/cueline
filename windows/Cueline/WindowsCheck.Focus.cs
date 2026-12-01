using System.Runtime.InteropServices;
using Cueline.Native;

namespace Cueline;

/// <summary>The windows check's tray focus items: the tray menu is opened as a tray click opens it (which puts
/// Cueline's hidden tray window in front), an item is chosen, and focus must go back to the window that was in
/// front. That window is the check's own; at the end focus goes back to whatever was in front before the check.</summary>
static partial class WindowsCheck
{
    sealed class FrontForm : Form
    {
        public FrontForm()
        {
            Text = "Cueline focus check";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-32000, -32000, 300, 120);
        }
    }

    static async Task CheckTrayFocus(List<Item> items)
    {
        var before = Win32.GetForegroundWindow();
        var parts = PresenterParts.Default with
        {
            HotKeys = _ => new NoHotKeys(), Voice = (page, _) => new SteadyOnlyVoice(page), Settings = a => new NoSettingsWindow(a),
        };
        using var app = new PresenterApp(parts) { DryRun = true };
        using var front = new FrontForm();
        front.Show();
        ForceForeground(front.Handle);
        await Pump(300);
        if (Win32.GetForegroundWindow() != front.Handle)
        {
            items.Add(new("tray focus", "skipped: Windows did not let the check put its window in front", true, false));
            return;
        }

        async Task Case(string name, Action<ContextMenuStrip> choose)
        {
            app.Tray.OpenAsFromTray();
            await Pump(300);
            var menu = app.Tray.Menu;
            var fg = Win32.GetForegroundWindow();
            var tookFocus = Win32.IsOurs(fg) && !Win32.IsWindowVisible(fg);
            choose(menu);
            if (menu.Visible) menu.Close(ToolStripDropDownCloseReason.ItemClicked);
            await Pump(400);
            var back = Win32.GetForegroundWindow() == front.Handle;
            items.Add(new($"tray focus: {name}", $"menu open={YesNo(menu.Visible || tookFocus)}, the tray window took focus={YesNo(tookFocus)}, focus back={YesNo(back)}", back));
            ForceForeground(front.Handle);
            await Pump(200);
        }

        await Case("Pause or Resume, then focus goes back", m =>
            m.Items.OfType<ToolStripMenuItem>().First(i => i.Text is "Pause" or "Resume").PerformClick());
        await Case("closed with Escape, then focus goes back", m => m.Close(ToolStripDropDownCloseReason.Keyboard));

        if (before != IntPtr.Zero && Win32.IsWindow(before)) ForceForeground(before);
    }

    /// <summary>Like SettingsWindow.ForceForeground: join the foreground thread's input for a moment.</summary>
    static void ForceForeground(IntPtr hwnd)
    {
        var fg = Win32.GetForegroundWindow();
        var theirs = Win32.GetWindowThreadProcessId(fg, out _);
        var mine = Win32.GetCurrentThreadId();
        if (fg == IntPtr.Zero || theirs == mine) { Win32.SetForegroundWindow(hwnd); return; }
        AttachThreadInput(mine, theirs, true);
        Win32.SetForegroundWindow(hwnd);
        AttachThreadInput(mine, theirs, false);
    }

    [DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint from, uint to, bool attach);
}
