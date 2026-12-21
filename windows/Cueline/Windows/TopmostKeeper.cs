using Cueline.Native;

namespace Cueline.Windows;

/// <summary>
/// Keeps the strip above everything, including a PowerPoint slideshow that makes itself topmost: whenever another
/// app comes to the front (EVENT_SYSTEM_FOREGROUND), and every 2 seconds as a backstop, the strip is put back at
/// the top of the topmost band, without activating it. Cueline's own windows (Open, Settings, the tray menu) are
/// left above it: nothing is done while one of them is in front or while `Held` is true.
/// </summary>
sealed class TopmostKeeper : IDisposable
{
    readonly Func<IntPtr> strip;
    readonly Win32.WinEventProc proc;   // kept alive while the hook is set
    readonly IntPtr hook;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };

    /// <summary>True while the tray menu is open, so the menu never opens behind the strip.</summary>
    public bool Held { get; set; }

    public TopmostKeeper(Func<IntPtr> strip)
    {
        this.strip = strip;
        proc = (_, _, hwnd, _, _, _, _) => Raise(hwnd);
        hook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        timer.Tick += (_, _) => Raise(Win32.GetForegroundWindow());
        timer.Start();
    }

    void Raise(IntPtr foreground)
    {
        var h = strip();
        if (Held || h == IntPtr.Zero || !Win32.IsWindowVisible(h) || Win32.IsOurs(foreground)) return;
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
    }

    public void Dispose()
    {
        timer.Dispose();
        if (hook != IntPtr.Zero) Win32.UnhookWinEvent(hook);
    }
}
