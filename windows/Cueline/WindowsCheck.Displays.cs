using System.Runtime.InteropServices;
using Cueline.Core;
using Cueline.Native;

namespace Cueline;

/// <summary>The windows check's display items: a strip that is on no screen when the displays change (as when the
/// monitor holding it is unplugged) moves to the primary screen with the same size in DIPs, and the frame is
/// saved (in memory only). The display change is sent to this process's own SystemEvents window, never to other
/// apps; the strip shows near the top of the primary screen for a moment.</summary>
static partial class WindowsCheck
{
    static async Task CheckDisplays(List<Item> items)
    {
        using var s = await TestStrip.Start();   // off every screen, at -32000
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("displays", "the strip did not start", false)); return; }
        var w = s.App.Window;
        w.SetFrame(new Rectangle(-32000, -32000, (int)Math.Round(800 * w.DpiScale), (int)Math.Round(250 * w.DpiScale)));   // 800 x 250 DIPs
        var before = w.Bounds;
        var dips = (before.Width / w.DpiScale, before.Height / w.DpiScale);

        var sent = 0;
        EnumWindows((h, _) =>
        {
            if (Win32.IsOurs(h) && ClassOf(h).StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal))
            {
                SendMessage(h, 0x007E /* WM_DISPLAYCHANGE */, 32, IntPtr.Zero);
                sent++;
            }
            return true;
        }, IntPtr.Zero);

        var moved = await Until(() => w.Bounds != before, 5000);
        var after = w.Bounds;
        var area = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        var onScreen = area.Contains(after.Left + after.Width / 2, after.Top);
        var nowDips = (after.Width / w.DpiScale, after.Height / w.DpiScale);
        var sameSize = Math.Abs(nowDips.Item1 - dips.Item1) <= 1 && Math.Abs(nowDips.Item2 - dips.Item2) <= 1;
        var saved = s.App.Settings.Frame is { Length: 4 } f && (int)f[0] == after.X && (int)f[1] == after.Y && (int)f[2] == after.Width;
        items.Add(new("display change: a strip on no screen moves to the primary screen",
            $"sent to {sent} SystemEvents window(s); {Show(before)} -> {Show(after)}, {dips.Item1:0}x{dips.Item2:0} DIPs -> {nowDips.Item1:0}x{nowDips.Item2:0}, frame saved={YesNo(saved)}",
            sent > 0 && moved && onScreen && sameSize && saved));

        // A strip that is on a screen is left where it is.
        var stay = new Rectangle(area.X + 40, area.Y + 40, after.Width, after.Height);
        w.SetFrame(stay);
        s.App.KeepOnScreen();
        items.Add(new("display change: a strip on a screen stays", Show(w.Bounds), w.Bounds == stay));
    }

    static string Show(Rectangle r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";

    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc proc, IntPtr l);
}
