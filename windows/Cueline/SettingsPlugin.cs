using Cueline.Ask;
using Cueline.Core;
using Cueline.Plugin;

namespace Cueline;

/// <summary>The Claude plugin section of the Settings window (SettingsPlugin.swift): installs the plugin that lets Claude
/// Code put text and scripts on the strip, by running the user's own `claude plugin` commands.</summary>
sealed partial class SettingsWindow
{
    readonly Label pluginStatus = new() { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 6), UseMnemonic = false };
    Button? pluginButton;
    /// <summary>Install is running, so a look-up must not overwrite its result.</summary>
    bool pluginBusy;
    bool pluginInstalled;

    void BuildPlugin()
    {
        Section("Plugin");
        pluginButton = MakeButton("Install", InstallPlugin);
        pluginButton.Enabled = false;
        Row("Claude plugin", pluginButton);
        pluginStatus.Text = "Looking for the plugin...";
        Row("", pluginStatus);
        Note("Lets Claude Code put text and scripts on your strip while Cueline is open.");
    }

    /// <summary>Each time Settings opens, until it is installed. Only reads the list; changes nothing.</summary>
    async void LookForPlugin()
    {
        if (pluginInstalled || pluginBusy) return;
        var (claude, installed) = await Task.Run(() => ClaudeCode.Find(again: true) is null ? (false, false) : (true, PluginInstaller.IsInstalled()));
        if (IsDisposed || pluginBusy) return;
        if (installed) { ShowPluginInstalled(); return; }
        pluginStatus.Text = claude ? "Not installed" : AskFailure.NotInstalled;
        pluginButton!.Enabled = claude;
    }

    void ShowPluginInstalled()
    {
        pluginInstalled = true;
        pluginButton!.Text = "Installed";
        pluginButton.Enabled = false;
        pluginStatus.Text = "Installed. Start a new Claude Code session to use it.";
    }

    async void InstallPlugin()
    {
        if (pluginBusy) return;
        pluginBusy = true;
        pluginButton!.Enabled = false;
        pluginButton.Text = pluginStatus.Text = "Installing...";
        var failure = await Task.Run(PluginInstaller.Install);
        pluginBusy = false;
        if (IsDisposed) return;
        if (failure is null) { ShowPluginInstalled(); return; }
        pluginStatus.Text = failure;
        pluginButton.Text = "Install";
        pluginButton.Enabled = true;
    }
}
