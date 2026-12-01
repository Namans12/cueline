using Cueline.Windows;

namespace Cueline;

/// <summary>
/// `Cueline.exe --windows-check [file]`: verification only, run by hand (not by build.ps1), because it opens real
/// windows of Cueline's own on the screen for a moment (a menu, a drop-down, the Open dialog, an alert), and the
/// dialogs take focus while they are up. It never clicks or types anywhere; every window is closed by the check
/// itself. The settings are never written. Exits 0 only when every required item is right.
/// </summary>
static partial class WindowsCheck
{
    sealed record Item(string Name, string Value, bool Ok, bool Required = true);

    public static async Task<int> RunAsync(string? outFile)
    {
        var items = new List<Item>();
        CaptureGuard.WatchOurWindows();
        await CheckCapture(items);

        var failed = items.Count(i => i.Required && !i.Ok);
        var lines = new List<string> { "Cueline windows check" };
        lines.AddRange(items.Select(i => $"{(i.Required ? (i.Ok ? "ok  " : "FAIL") : "    ")} {i.Name}: {i.Value}"));
        lines.Add(failed == 0 ? "windows check: all required items ok" : $"windows check: {failed} required item(s) failed");
        SelfCheck.Report(lines, outFile);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Lets the message loop run for `ms` (timers, posted calls, painting).</summary>
    static async Task Pump(int ms)
    {
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until) await Task.Delay(20);
    }
}
