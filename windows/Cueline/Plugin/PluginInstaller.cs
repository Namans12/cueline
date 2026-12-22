using System.ComponentModel;
using Cueline.Ask;
using Cueline.Core;

namespace Cueline.Plugin;

/// <summary>Runs the user's own `claude plugin ...` commands for Settings (PluginInstaller.swift), with the same
/// environment as Ask. Blocks: never on the UI thread.</summary>
static class PluginInstaller
{
    /// <summary>What a command said, or null output with the reason it did not finish.</summary>
    static (string? Output, string? Failure) Run(IReadOnlyList<string> args, int seconds = PluginInstall.TimeoutSeconds)
    {
        if (ClaudeCode.Find() is not { } command) return (null, AskFailure.NotInstalled);
        try
        {
            var late = false;
            using var child = ClaudeCode.Start(command, args, "");
            using var limit = new System.Threading.Timer(_ => { late = true; child.Kill(); }, null, seconds * 1000, Timeout.Infinite);
            var output = child.Output.ReadToEnd();
            child.WaitForExit(2000);
            if (late) return (null, $"Claude Code did not answer in {seconds} s.");
            return child.ExitCode == 0 ? (output, null) : (null, PluginInstall.FailureMessage(output, child.Errors()));
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
        {
            Log.Write("plugin: Claude Code did not run: " + e.GetType().Name);
            return (null, "Could not start Claude Code.");
        }
    }

    /// <summary>Only reads the list of installed plugins.</summary>
    public static bool IsInstalled() => Run(PluginInstall.ListPlugins, 15).Output is { } list && PluginInstall.IsInstalled(list);

    /// <summary>Adds the marketplace, then installs the plugin. Null when both worked, else the plain reason.</summary>
    public static string? Install() => Run(PluginInstall.AddMarketplace).Failure ?? Run(PluginInstall.InstallPlugin).Failure;
}
