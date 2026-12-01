using System.Text;
using Cueline.Native;

namespace Cueline.Windows;

/// <summary>
/// Remembers the last window of another app that was in front (the slides, Notepad), so that when Open, Paste or
/// Settings closes, focus goes back to it. The taskbar and the tray are skipped: clicking the tray icon brings
/// them to the front just before Cueline's menu opens.
/// </summary>
sealed class ForegroundTracker : IDisposable
{
    readonly Win32.WinEventProc proc;   // kept alive while the hook is set
    readonly IntPtr hook;

    public IntPtr LastOther { get; private set; }

    public ForegroundTracker()
    {
        proc = (_, _, hwnd, _, _, _, _) => Note(hwnd);
        hook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        Note(Win32.GetForegroundWindow());
    }

    void Note(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || Win32.IsOurs(hwnd) || IsShell(hwnd)) return;
        LastOther = hwnd;
    }

    /// <summary>The window to return to: the one in front now if it is another app's, else the last one that was.</summary>
    public IntPtr Current()
    {
        Note(Win32.GetForegroundWindow());
        return LastOther != IntPtr.Zero && Win32.IsWindow(LastOther) ? LastOther : IntPtr.Zero;
    }

    static readonly string[] ShellClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland"];

    static bool IsShell(IntPtr hwnd)
    {
        var sb = new StringBuilder(64);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 && ShellClasses.Contains(sb.ToString());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    public void Dispose()
    {
        if (hook != IntPtr.Zero) Win32.UnhookWinEvent(hook);
    }
}
