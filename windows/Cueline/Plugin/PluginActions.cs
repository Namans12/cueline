using System.Text.Json;
using Cueline.Core;

namespace Cueline.Plugin;

/// <summary>What the Claude Code plugin's three tools do in the app (PluginActions.swift): show a card on the strip, load
/// a script as a drop does, and say what the strip is doing. All of it on the UI thread.</summary>
sealed class PluginActions : IDisposable
{
    static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(5);

    readonly PresenterApp app;
    readonly PluginPipe pipe;
    (string Name, TaskCompletionSource<ToolResult> Done)? load;

    public PluginActions(PresenterApp app, string pipeName)
    {
        this.app = app;
        pipe = new PluginPipe(pipeName, SynchronizationContext.Current!, Run);
        app.Session.LoadEnded += LoadEnded;
        pipe.Start();
    }

    internal async Task<ToolResult> Run(string tool, JsonElement args)
    {
        Log.Write("plugin tool call: " + (tool is "show_on_strip" or "load_script" or "strip_status" ? tool : "unknown"));
        JsonElement? Arg(string name) => args.TryGetProperty(name, out var v) ? v : null;
        switch (tool)
        {
            case "show_on_strip":
                var text = PluginTool.Text(Arg("text"));
                if (!text.Ok) return text;
                if (!app.StripUsable) return new(false, "The strip cannot be shown right now. Quit Cueline and open it again.");
                if (app.Session.Phase == PagePhase.WaitingForSample) return new(false, "Cueline is still starting. Try again in a moment.");
                if (app.Ask.ShowCard(text.Text) is { } refused) return new(false, refused);
                return new(true, app.Window.IsShown ? "Shown on the strip."
                    : "Shown on the strip, but the strip is hidden. The presenter can show it from the tray menu.");
            case "load_script":
                if (PluginTool.LoadRefusal(app.Ask.State) is { } busy) return new(false, busy);
                if (!app.Session.TakesScript || load is not null) return new(false, "Cueline is still loading a script. Try again in a moment.");
                var name = PluginTool.ScriptName(Arg("name"));
                if (!name.Ok)
                {
                    app.SetStatus(name.Text);   // as a refused drop shows it
                    return name;
                }
                app.Ask.Close();   // a card on the strip goes as its close x would
                var done = new TaskCompletionSource<ToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                load = (name.Text, done);
                app.Load(name.Text, PluginTool.Markdown(Arg("markdown")));
                try { return await done.Task.WaitAsync(LoadLimit); }
                catch (TimeoutException) { return new(false, "The strip did not load the script in time. Try again."); }
                finally { load = null; }
            case "strip_status":
                var s = app.State;
                return new(true, PluginTool.Status(s.ScriptTitle, app.Session.Line, app.Session.Lines, s.Voice, s.Playing));
            default:
                return new(false, "Cueline has no tool called that.");
        }
    }

    /// <summary>The page has a script the app asked for, or refused it (with the message the strip shows).</summary>
    void LoadEnded(string? name, string? error)
    {
        if (load is not { } l) return;
        l.Done.TrySetResult(error is not null ? new(false, error)
            : name == l.Name ? new(true, $"Loaded {name} on the strip, {app.Session.Lines} lines.")
            : new(false, "The presenter opened another script instead."));
    }

    public void Dispose()
    {
        app.Session.LoadEnded -= LoadEnded;
        pipe.Dispose();
    }
}
