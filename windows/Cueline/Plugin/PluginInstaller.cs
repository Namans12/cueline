using System.ComponentModel;
using Cueline.Ask;
using Cueline.Core;

namespace Cueline.Plugin;

/// <summary>Runs the user's own `claude plugin ...`, `codex mcp ...` and `agy mcp ...` commands for Settings (PluginInstaller.swift), with the same
/// environment as Ask. Blocks: never on the UI thread.</summary>
static class PluginInstaller
{
    /// <summary>What a command said, or null output with the reason it did not finish.</summary>
    static (string? Output, string? Failure) Run(Assistant a, IReadOnlyList<string> args, int seconds = PluginInstall.TimeoutSeconds)
    {
        if (AssistantCli.Find(a) is not { } what) return (null, AskFailure.NotInstalled(a));
        try
        {
            var late = false;
            using var child = AssistantCli.Start(what, args);
            using var limit = new System.Threading.Timer(_ => { late = true; child.Kill(); }, null, seconds * 1000, Timeout.Infinite);
            var output = child.Output.ReadToEnd();
            child.WaitForExit(2000);
            if (late) return (null, PluginInstall.DidNotAnswer(a, seconds));
            return child.ExitCode == 0 ? (output, null) : (null, PluginInstall.FailureMessage(output, child.Errors()));
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
        {
            Log.Write($"plugin: {a.ShortName()} did not run: " + e.GetType().Name);
            return (null, PluginInstall.CouldNotStart(a));
        }
    }

    /// <summary>Only reads the list of installed plugins.</summary>
    public static bool IsInstalled() => Run(Assistant.Claude, PluginInstall.ListPlugins, 15).Output is { } list && PluginInstall.IsInstalled(list);

    /// <summary>Adds the marketplace, then installs the plugin. Null when both worked, else the plain reason.</summary>
    public static string? Install() => Run(Assistant.Claude, PluginInstall.AddMarketplace).Failure ?? Run(Assistant.Claude, PluginInstall.InstallPlugin).Failure;

    /// <summary>Whether Codex or Antigravity has the helper. Only reads their list.</summary>
    public static bool IsAdded(Assistant a) => Run(a, PluginInstall.ListArguments(a), 15).Output is { } list && PluginInstall.IsAdded(a, list);

    /// <summary>Adds the helper to Codex or Antigravity, then checks that their list shows it. Null when it does.</summary>
    public static string? Add(Assistant a)
    {
        if (!File.Exists(PluginHelper.Path)) return "The Cueline helper is missing. Quit Cueline and open it again.";
        return Run(a, PluginInstall.AddArguments(a, PluginHelper.Path)).Failure ?? (IsAdded(a) ? null : a.ShortName() + " did not keep the change.");
    }
}
