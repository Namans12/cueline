using System.Text.Json;

namespace Cueline.Core;

/// <summary>Something the app must do because of the page, returned by PageSession in the order to do it.</summary>
public abstract record PageCommand
{
    /// <summary>Send `presenter.configure(settings.PageConfig())`. `RedrawLook`: the backdrop (Glass blur, shadow)
    /// should be made again once the page has drawn it.</summary>
    public sealed record Configure(bool RedrawLook) : PageCommand;
    /// <summary>Tell the voice mode the page started (it puts voice mode back, paused if it was).</summary>
    public sealed record VoicePageStarted : PageCommand;
    public sealed record LoadScript(string Name, string Text) : PageCommand
    {
        public string Js => Bridge.Call("load", Name, Text);
    }
    /// <summary>Send the restore; when that call has run, call PageSession.RestoreDone(Generation).</summary>
    public sealed record Restore(int Line, double Factor, int Generation) : PageCommand
    {
        public string Js => Bridge.Call("restore", new { line = Line, factor = Factor });
    }
    /// <summary>A new script is in: the voice transcript starts again.</summary>
    public sealed record VoiceScriptLoaded : PageCommand;
    /// <summary>The page's mode and playing state, for the voice mode (pausing stops the microphone).</summary>
    public sealed record VoicePosition(string? Mode, bool? Playing) : PageCommand;
    public sealed record Save : PageCommand;
    /// <summary>Show this in the pill; "" clears it.</summary>
    public sealed record SetStatus(string Text) : PageCommand;
    /// <summary>Bring the Settings window and the tray menu up to date.</summary>
    public sealed record Refresh : PageCommand;
    public sealed record OpenSettings : PageCommand;
    /// <summary>A file was dropped on the page: read it (ScriptFile.Read) and load it through PageSession.Load.</summary>
    public sealed record ReadDrop(string? Name) : PageCommand;
    public sealed record Log(string Text) : PageCommand;
    /// <summary>The page's web process died: load the page again.</summary>
    public sealed record Reload : PageCommand;
    /// <summary>It died too often: hide the strip for this run and tell the user (StripFailure), once.</summary>
    public sealed record GiveUp(string Reason) : PageCommand;
}

/// <summary>
/// The app's side of the page's life: the message handling, start-up order and restarts of AppDelegate.swift
/// without the UI, so the order is the Mac's and can be checked. At start and after every restart: wait for the
/// page's own sample to load, then configure it, then load the stored script, then restore its line and pace.
/// Positions the page posts are saved only once they belong to that script at its restored line.
/// </summary>
public sealed class PageSession(Func<PresenterSettings> settings, RestartBudget? restarts = null)
{
    const string DefaultError = "Something went wrong with that script.";
    readonly RestartBudget restarts = restarts ?? new RestartBudget();
    LastScript? pending;

    public PagePhase Phase { get; private set; } = PagePhase.WaitingForSample;
    /// <summary>Counts page starts, so a restore's completion from before a restart cannot trust the new page.</summary>
    public int Generation { get; private set; }
    /// <summary>Positions are saved: not the built-in sample's, and not between loading and restoring a script.</summary>
    public bool TrustPositions { get; private set; }
    /// <summary>The page's latest playback state (every position message, trusted or not), for the Settings panel.</summary>
    public bool PagePlaying { get; private set; }
    public double PageFactor { get; private set; } = settings().Factor;
    /// <summary>Moves and resizes of the strip are saved once the page is past its start-up sample.</summary>
    public bool SavesFrame => Phase != PagePhase.WaitingForSample;

    /// <summary>The app asks for a script (Open, Paste, a drop, a recent). It is recorded when the page has it.</summary>
    public IReadOnlyList<PageCommand> Load(string name, string text)
    {
        pending = new LastScript(name, text, 0);
        return [new PageCommand.LoadScript(name, text)];
    }

    /// <summary>The restore call sent for `generation` has run in the page.</summary>
    public void RestoreDone(int generation)
    {
        if (generation == Generation) TrustPositions = true;
    }

    /// <summary>The page's web process died. `now`: seconds on a steady clock.</summary>
    public IReadOnlyList<PageCommand> Died(double now)
    {
        StartOver();
        return restarts.Allow(now)
            ? [new PageCommand.Reload()]
            : [new PageCommand.GiveUp($"its web content stopped {restarts.Limit} times within a minute")];
    }

    /// <summary>A message the page posted, as JSON (WebView2's WebMessageAsJson).</summary>
    public IReadOnlyList<PageCommand> Message(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Handle(doc.RootElement) : [];
        }
        catch (JsonException) { return []; }
    }

    List<PageCommand> Handle(JsonElement m)
    {
        var s = settings();
        switch (Str(m, "type"))
        {
            case "loaded":
                switch (PageLifecycle.Step(Phase, pending is not null))
                {
                    case LoadedStep.PageReady: return PageReady();
                    case LoadedStep.Restart: StartOver(); return PageReady();
                    case LoadedStep.FinishRestore:
                        Phase = PagePhase.Live;
                        pending = null;
                        return s.LastScript is { } last ? [new PageCommand.Restore(last.Line, s.Factor, Generation)] : [];
                    default:
                        List<PageCommand> record = [new PageCommand.VoiceScriptLoaded()];
                        if (pending is not { } p) return record;
                        pending = null;
                        s.LastScript = p;
                        s.Recents = s.AddingRecent(p);
                        TrustPositions = true;
                        record.AddRange([new PageCommand.Save(), new PageCommand.SetStatus(""), new PageCommand.Refresh()]);
                        return record;
                }
            case "openSettings":
                return [new PageCommand.OpenSettings()];
            case "dropRequest":
                return [new PageCommand.ReadDrop(Str(m, "name"))];
            case "position":
                return Position(m, s);
            case "log":
                return [new PageCommand.Log(Str(m, "text") ?? "")];
            case "error":
                if (Phase == PagePhase.Restoring) Phase = PagePhase.Live;   // the stored script failed: no restore
                pending = null;
                return [new PageCommand.SetStatus(Str(m, "message") ?? DefaultError)];
            default:
                return [];
        }
    }

    List<PageCommand> Position(JsonElement m, PresenterSettings s)
    {
        var playing = m.TryGetProperty("playing", out var pl) && pl.ValueKind is JsonValueKind.True or JsonValueKind.False ? pl.GetBoolean() : (bool?)null;
        var factor = m.TryGetProperty("factor", out var f) && f.ValueKind == JsonValueKind.Number && double.IsFinite(f.GetDouble()) ? f.GetDouble() : (double?)null;
        List<PageCommand> cmds = [new PageCommand.VoicePosition(Str(m, "mode"), playing)];
        if (playing is { } p) PagePlaying = p;
        if (factor is { } pf) PageFactor = pf;
        if (TrustPositions)
        {
            if (m.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out var line) && s.LastScript is { } last)
                s.LastScript = last with { Line = line };
            if (factor is { } sf) s.Factor = PresenterSettings.ClampFactor(sf);
            cmds.Add(new PageCommand.Save());
        }
        cmds.Add(new PageCommand.Refresh());
        return cmds;
    }

    List<PageCommand> PageReady()
    {
        // The page's first "loaded" is the built-in sample; the stored script comes after it.
        List<PageCommand> cmds = [new PageCommand.Configure(RedrawLook: true), new PageCommand.VoicePageStarted()];
        if (settings().LastScript is { } s)
        {
            Phase = PagePhase.Restoring;
            pending = s;
            cmds.Add(new PageCommand.LoadScript(s.Name, s.Text));
        }
        else
        {
            Phase = PagePhase.Live;
            TrustPositions = true;
        }
        return cmds;
    }

    /// <summary>Back to waiting for the page's sample: nothing it posts is saved until the stored script is restored.</summary>
    void StartOver()
    {
        Phase = PagePhase.WaitingForSample;
        TrustPositions = false;
        pending = null;
        Generation++;
    }

    static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
