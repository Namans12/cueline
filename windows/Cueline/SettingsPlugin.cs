using Cueline.Ask;
using Cueline.Core;
using Cueline.Plugin;

namespace Cueline;

/// <summary>The Plugins page of the Settings window (SettingsPlugin.swift, SettingsStripPlugins.swift): lets Claude Code,
/// Codex and Antigravity put text and scripts on the strip, by running the user's own `claude plugin`, `codex mcp` and
/// `agy mcp` commands. Looking only reads their lists.</summary>
sealed partial class SettingsWindow
{
    readonly Label pluginStatus = Status();
    Button? pluginButton;
    /// <summary>Install is running, so a look-up must not overwrite its result.</summary>
    bool pluginBusy;
    bool pluginInstalled;
    readonly List<StripPlugin> stripPlugins = [];

    void BuildPlugin()
    {
        Section("Plugins");
        pluginButton = MakeButton("Install", InstallPlugin);
        pluginButton.Enabled = false;
        Row("Claude plugin", pluginButton);
        pluginStatus.Text = "Looking for the plugin...";
        Row("", pluginStatus);
        Note("Lets Claude Code put text and scripts on your strip while Cueline is open.");
        foreach (var a in new[] { Assistant.Codex, Assistant.Antigravity })
        {
            var row = new StripPlugin(a);
            stripPlugins.Add(row);
            Row($"{a.ShortName()} plugin", row.Add);
            Row("", row.Status);
            Note($"Lets {a.ShortName()} put text and scripts on your strip while Cueline is open.");
        }
    }

    /// <summary>Each time this page opens, for those not there yet. Only reads their lists; changes nothing.</summary>
    async void LookForPlugins()
    {
        foreach (var row in stripPlugins) row.Look();
        if (pluginInstalled || pluginBusy) return;
        var (claude, installed) = await Task.Run(() => AssistantCli.Find(Assistant.Claude, again: true) is null ? (false, false) : (true, PluginInstaller.IsInstalled()));
        if (IsDisposed || pluginBusy) return;
        if (installed) { ShowPluginInstalled(); return; }
        pluginStatus.Text = claude ? "Not installed" : AskFailure.NotInstalled();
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

/// <summary>One "Codex plugin" or "Antigravity plugin" row: an Add button and a status line.</summary>
sealed class StripPlugin
{
    readonly Assistant who;
    bool added, busy;

    public Button Add { get; } = new() { Text = "Add", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2), Enabled = false };
    public Label Status { get; } = new() { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 6), UseMnemonic = false };

    public StripPlugin(Assistant who)
    {
        this.who = who;
        Status.Text = $"Looking for {who.ShortName()}...";
        Add.Click += (_, _) => Added();
    }

    public async void Look()
    {
        if (added || busy) return;
        var (there, has) = await Task.Run(() => AssistantCli.Find(who, again: true) is null ? (false, false) : (true, PluginInstaller.IsAdded(who)));
        if (busy || added || Add.IsDisposed) return;   // Add has started meanwhile: its result stays
        if (has) { ShowAdded(); return; }
        Status.Text = there ? "Not added" : AskFailure.NotInstalled(who);
        Add.Enabled = there;
    }

    void ShowAdded()
    {
        added = true;
        Add.Text = "Added";
        Add.Enabled = false;
        Status.Text = $"Added. Start a new {who.ShortName()} session to use it.";
    }

    async void Added()
    {
        if (busy) return;
        busy = true;
        Add.Enabled = false;
        Add.Text = Status.Text = "Adding...";
        var failure = await Task.Run(() => PluginInstaller.Add(who));
        busy = false;
        if (Add.IsDisposed) return;
        if (failure is null) { ShowAdded(); return; }
        Status.Text = failure;
        Add.Text = "Add";
        Add.Enabled = true;
    }
}
