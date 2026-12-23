using Cueline.Windows;

namespace Cueline;

/// <summary>
/// `Cueline.exe --windows-check [file] [--no-focus]`: verification only, run by hand (not by build.ps1), because it
/// opens real windows of Cueline's own on the screen for a moment (a menu, a drop-down, the Open dialog, an alert),
/// and the dialogs take focus while they are up (`--no-focus` leaves those out). It never clicks or types in any window but its own;
/// every window is closed by the check itself, and only the strip's own WebView2 processes are ended. The settings
/// are never written. `--only ask-live` (WindowsCheck.AskLive.cs) is left out unless named: it makes a sound and
/// presses a key. So is `--only plugin-install`, which installs the plugin into the Claude Code folder that
/// CLAUDE_CONFIG_DIR names, and does nothing without one, and `--only plugin-add`, the same for Codex and Antigravity
/// (CODEX_HOME and USERPROFILE). Exits 0 only when every required item is right.
/// </summary>
static partial class WindowsCheck
{
    sealed record Item(string Name, string Value, bool Ok, bool Required = true);

    public static async Task<int> RunAsync(string? outFile, string[] args)
    {
        var items = new List<Item>();
        CaptureGuard.WatchOurWindows();
        var only = Array.IndexOf(args, "--only") is var o && o >= 0 && o + 1 < args.Length ? args[o + 1] : null;
        var focus = !args.Contains("--no-focus");
        bool Part(string name) => only is null || only == name;
        if (focus && Part("capture")) await CheckCapture(items);
        if (focus && Part("focus")) await CheckTrayFocus(items);
        if (focus && Part("typing")) await CheckTyping(items);
        if (Part("menus")) await CheckMenus(items);
        if (Part("recovery")) await CheckRecovery(items);
        if (Part("choices")) await CheckChoices(items);
        if (Part("ask")) await CheckAsk(items);
        if (Part("recap")) await CheckRecap(items);
        if (Part("screen")) await CheckScreen(items);
        if (Part("live")) await CheckLive(items);
        if (Part("chats")) await CheckChats(items);
        if (Part("plugin")) await CheckPlugin(items);
        if (only == "plugin-install") await CheckPluginInstall(items);
        if (only == "plugin-add") await CheckPluginAdd(items);
        if (only == "ask-live") await CheckAskLive(items);
        if (Part("displays")) await CheckDisplays(items);
        if (Part("startup")) await CheckNoRuntime(items);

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
