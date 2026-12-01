using Cueline.Native;

namespace Cueline.Windows;

/// <summary>
/// Keeps Cueline's windows out of screen shares, recordings and screenshots (the Mac's sharingType = .none), with
/// WDA_EXCLUDEFROMCAPTURE. There is no fallback to WDA_MONITOR (a black box the audience would see): when the
/// exclusion is not available the strip is not shown at all. Every other top-level window of this process (Open,
/// Settings, menus, drop-downs, tooltips, alerts) is excluded before it first shows (WatchOurWindows).
/// </summary>
static class CaptureGuard
{
    /// <summary>Windows 10 version 2004: the first build with WDA_EXCLUDEFROMCAPTURE.</summary>
    public const int MinBuild = 19041;

    public const string OldWindowsMessage =
        "This version of Windows can't hide the strip from screen sharing, so Cueline won't show it. Update to Windows 10 version 2004 or later.";
    public const string RefusedMessage =
        "Windows did not let Cueline hide the strip from screen sharing, so Cueline won't show it.";
    public const string MenuNote = "Can't hide the strip from sharing";

    /// <summary>Verification only (`--show-in-capture`): nothing is excluded, so screenshots can show the strip.
    /// The self-check fails while it is set.</summary>
    public static bool ShowInCapture { get; set; }

    public static int OsBuild => Environment.OSVersion.Version.Build;
    public static bool OsSupported => Environment.OSVersion.Version.Major >= 10 && OsBuild >= MinBuild;

    /// <summary>Excludes `hwnd` from capture and reads it back. Null on success, else the message for the user.</summary>
    public static string? Exclude(IntPtr hwnd)
    {
        if (ShowInCapture) return null;
        if (!OsSupported) return OldWindowsMessage;
        if (!Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE)) return RefusedMessage;
        return Read(hwnd) == Win32.WDA_EXCLUDEFROMCAPTURE ? null : RefusedMessage;
    }

    /// <summary>The window's display affinity as Windows reports it (uint.MaxValue if it cannot be read).</summary>
    public static uint Read(IntPtr hwnd) => Win32.GetWindowDisplayAffinity(hwnd, out var a) ? a : uint.MaxValue;

    static IntPtr hook, showHook;
    static Win32.WinEventProc? proc;   // kept alive while the hook is set
    static Win32.HookProc? showProc;   // kept alive while the hook is set

    /// <summary>From now on, every top-level window this process shows is excluded from capture before it is first
    /// visible. Call on the UI thread, where all of Cueline's windows are made: a WH_CALLWNDPROC hook on that thread
    /// sees the messages sent just before a window shows (CaptureTiming) and excludes it there, so menus, drop-downs,
    /// tooltips, Open and the alerts are never captured for even a frame. EVENT_OBJECT_SHOW stays as a backstop
    /// for a window of another thread; it arrives only after the window is visible.</summary>
    public static void WatchOurWindows()
    {
        if (hook != IntPtr.Zero || ShowInCapture || !OsSupported) return;
        showProc = BeforeShow;
        showHook = Win32.SetWindowsHookEx(Win32.WH_CALLWNDPROC, showProc, IntPtr.Zero, Win32.GetCurrentThreadId());
        if (showHook == IntPtr.Zero) Log.Write("capture: the show hook was refused; windows are excluded as they appear");
        proc = (_, _, hwnd, idObject, _, _, _) => { if (idObject == Win32.OBJID_WINDOW) ExcludeTopLevel(hwnd); };
        hook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_SHOW, IntPtr.Zero, proc,
            (uint)Environment.ProcessId, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>True once the show hook is set on the UI thread (the self-check reports it).</summary>
    public static bool ExcludesBeforeShow => showHook != IntPtr.Zero;

    static IntPtr BeforeShow(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var m = System.Runtime.InteropServices.Marshal.PtrToStructure<Win32.CWPSTRUCT>(lParam);
            var flags = m.message == Win32.WM_WINDOWPOSCHANGING && m.lParam != IntPtr.Zero
                ? System.Runtime.InteropServices.Marshal.PtrToStructure<Win32.WINDOWPOS>(m.lParam).flags : 0;
            if (Core.CaptureTiming.AboutToShow(m.message, m.wParam.ToInt64(), flags)) ExcludeTopLevel(m.hwnd);
        }
        return Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <summary>Only top-level windows take a display affinity (child windows follow their top-level window).</summary>
    static void ExcludeTopLevel(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || Win32.GetAncestor(hwnd, Win32.GA_ROOT) != hwnd) return;
        if (Read(hwnd) != Win32.WDA_EXCLUDEFROMCAPTURE) Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
    }
}
