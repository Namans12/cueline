using Cueline.Native;

namespace Cueline.Windows;

/// <summary>
/// Keeps Cueline's windows out of screen shares, recordings and screenshots (the Mac's sharingType = .none), with
/// WDA_EXCLUDEFROMCAPTURE. There is no fallback to WDA_MONITOR (a black box the audience would see): when the
/// exclusion is not available the strip is not shown at all. Every other top-level window of this process (Open,
/// Paste, Settings, alerts) is excluded as it appears.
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

    static IntPtr hook;
    static Win32.WinEventProc? proc;   // kept alive while the hook is set

    /// <summary>From now on, every top-level window this process shows is excluded from capture as it appears.</summary>
    public static void WatchOurWindows()
    {
        if (hook != IntPtr.Zero || ShowInCapture || !OsSupported) return;
        proc = (_, _, hwnd, idObject, _, _, _) =>
        {
            if (idObject != Win32.OBJID_WINDOW || hwnd == IntPtr.Zero) return;
            if (Win32.GetAncestor(hwnd, Win32.GA_ROOT) != hwnd) return;
            if (Read(hwnd) != Win32.WDA_EXCLUDEFROMCAPTURE) Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
        };
        hook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_SHOW, IntPtr.Zero, proc,
            (uint)Environment.ProcessId, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }
}
