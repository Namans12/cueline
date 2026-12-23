using System.Runtime.InteropServices;
using Cueline.Native;

namespace Cueline.Windows;

/// <summary>Makes a window of Cueline's the active one.</summary>
static class Foreground
{
    /// <summary>When Windows refuses (another app holds the foreground), joins that app's input queue for a moment, which
    /// Windows accepts. True when the window is in front.</summary>
    public static bool Take(IntPtr hwnd)
    {
        if (Win32.GetForegroundWindow() == hwnd) return true;
        Win32.SetForegroundWindow(hwnd);
        var front = Win32.GetForegroundWindow();
        if (front == hwnd) return true;
        var theirs = Win32.GetWindowThreadProcessId(front, out _);
        var mine = Win32.GetCurrentThreadId();
        if (front == IntPtr.Zero || theirs == mine) return false;
        AttachThreadInput(mine, theirs, true);
        Win32.SetForegroundWindow(hwnd);
        AttachThreadInput(mine, theirs, false);
        return Win32.GetForegroundWindow() == hwnd;
    }

    [DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint from, uint to, bool attach);
}
