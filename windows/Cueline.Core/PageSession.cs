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
    /// <summary>A click on the strip's look pill: Paper or Glass, each at its own opacity.</summary>
    public sealed record SwitchLook : PageCommand;
    /// <summary>A file was dropped on the page: read it (ScriptFile.Read) and load it through PageSession.Load.</summary>
    public sealed record ReadDrop(string? Name) : PageCommand;
    /// <summary>A click on one of Ask's pills or cards.</summary>
    public sealed record Ask(AskClick Click) : PageCommand;
    /// <summary>Return in the follow-up field, and where the field is, in page pixels.</summary>
    public sealed record AskTyped(string Text) : PageCommand;
    public sealed record AskTypeBox(RectD Box) : PageCommand;
    /// <summary>A chip on the Ask card.</summary>
    public sealed record AskFor(AskPreset Preset) : PageCommand;
    /// <summary>The script lines around the current one, which Ask asked for.</summary>
    public sealed record AskContext(ScriptContext Script) : PageCommand;
    public sealed record Log(string Text) : PageCommand;
    /// <summary>The page's web process died: load the page again.</summary>
    public sealed record Reload : PageCommand;
    /// <summary>It died too often: hide the strip for this run and tell the user (StripFailure), once.</summary>
    public sealed record GiveUp(string Reason) : PageCommand;
}

public enum AskClick { Press, HearSwitch, Cancel, Close, Older, Newer, Type, TypeClose, TypeActivity }

/// <summary>
/// The app's side of the page's life: the message handling, start-up order and restarts of AppDelegate.swift
/// without the UI, so the order is the Mac's and can be checked. At start and after every restart: wait for the
/// page's own sample to load, then configure it, then load the stored script, then restore its line and pace.
/// Positions the page posts are saved only once they belong to that script at its restored line. The page loads one
/// script at a time, and the user's newest choice wins: one made while the page is starting, restarting or loading
/// another waits, and is loaded next.
/// </summary>
public sealed class PageSession(Func<PresenterSettings> settings, RestartBudget? restarts = null)
{
    const string DefaultError = "Something went wrong with that script.";
    readonly RestartBudget restarts = restarts ?? new RestartBudget();
    /// <summary>The script the page is loading: its next "loaded" or "error" is about this one.</summary>
    LastScript? pending;
    /// <summary>The user's newest choice, waiting until the page can take it.</summary>
    LastScript? wanted;
    /// <summary>The script that was loading when the page last stopped: tried once more, then dropped, so a script
    /// that stops the page cannot take the strip down with it.</summary>
    LastScript? stoppedOn;
    /// <summary>The page refused the stored script since it last started: it is not sent again.</summary>
    bool storedFailed;

    public PagePhase Phase { get; private set; } = PagePhase.WaitingForSample;
    /// <summary>Counts page starts, so a restore's completion from before a restart cannot trust the new page.</summary>
    public int Generation { get; private set; }
    /// <summary>Positions are saved: not the built-in sample's, and not between loading and restoring a script.</summary>
    public bool TrustPositions { get; private set; }
    /// <summary>The page shows what it should: the user's script at its line, or the sample when there is none (or it
    /// could not be used). Until then the strip is kept see-through, so the sample never flashes up.</summary>
    public bool Settled => Phase == PagePhase.Live && pending is null && (TrustPositions || storedFailed);
    /// <summary>The page's latest playback state (every position message, trusted or not), for the Settings panel.</summary>
    public bool PagePlaying { get; private set; }
    public double PageFactor { get; private set; } = settings().Factor;
    /// <summary>The line the page is on (from 0) and how many its script has, as its latest messages said.</summary>
    public int Line { get; private set; }
    public int Lines { get; private set; }
    /// <summary>Nothing is loading or waiting to load.</summary>
    public bool TakesScript => Phase == PagePhase.Live && pending is null && wanted is null;
    /// <summary>A script the app asked for is recorded (its name), or refused (the message the strip shows).</summary>
    public event Action<string?, string?>? LoadEnded;
    /// <summary>Moves and resizes of the strip are saved once the page is past its start-up sample.</summary>
    public bool SavesFrame => Phase != PagePhase.WaitingForSample;

    /// <summary>Settings saved before 0.2.3 can hold a longer script than ScriptFile accepts now.</summary>
    static bool TooBig(string text) => text.Length > ScriptFile.MaxTextChars;

    /// <summary>The app asks for a script (Open, Paste, a drop, a recent). It is recorded when the page has it. One
    /// over the size limit is refused, and what the strip shows stays.</summary>
    public IReadOnlyList<PageCommand> Load(string name, string text)
    {
        if (TooBig(text))
        {
            LoadEnded?.Invoke(null, ScriptFile.TooBigMessage);
            return [new PageCommand.SetStatus(ScriptFile.TooBigMessage)];
        }
        wanted = new LastScript(name, text, 0);
        return Phase == PagePhase.Live && pending is null ? LoadWanted() : [];
    }

    /// <summary>Sends the waiting choice, if any. The page is live from here on, with that script on its way.</summary>
    List<PageCommand> LoadWanted()
    {
        if (wanted is not { } w) return [];
        Phase = PagePhase.Live;
        pending = w;
        wanted = null;
        return [new PageCommand.LoadScript(w.Name, w.Text)];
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
                Lines = Int(m, "lines") ?? Lines;
                Line = 0;
                switch (PageLifecycle.Step(Phase, pending is not null))
                {
                    case LoadedStep.PageReady: return PageReady();
                    case LoadedStep.Restart: StartOver(); return PageReady();
                    case LoadedStep.FinishRestore:
                        Phase = PagePhase.Live;
                        pending = null;
                        if (wanted is not null) return LoadWanted();
                        return s.LastScript is { } last ? [new PageCommand.Restore(last.Line, s.Factor, Generation)] : [];
                    default:
                        List<PageCommand> record = [new PageCommand.VoiceScriptLoaded()];
                        if (pending is not { } p) return record;
                        pending = null;
                        if (wanted is not null) return LoadWanted();   // already replaced by a newer choice
                        s.LastScript = p;
                        s.Recents = s.AddingRecent(p);
                        TrustPositions = true;
                        LoadEnded?.Invoke(p.Name, null);
                        record.AddRange([new PageCommand.Save(), new PageCommand.SetStatus(""), new PageCommand.Refresh()]);
                        return record;
                }
            case "openSettings":
                return [new PageCommand.OpenSettings()];
            case "switchLook":
                return [new PageCommand.SwitchLook()];
            case "dropRequest":
                return [new PageCommand.ReadDrop(Str(m, "name"))];
            case "position":
                return Position(m, s);
            case "askPress":
                return [new PageCommand.Ask(AskClick.Press)];
            case "hearSwitch":
                return [new PageCommand.Ask(AskClick.HearSwitch)];
            case "askCancel":
                return [new PageCommand.Ask(AskClick.Cancel)];
            case "askClose":
                return [new PageCommand.Ask(AskClick.Close)];
            case "askOlder":
                return [new PageCommand.Ask(AskClick.Older)];
            case "askNewer":
                return [new PageCommand.Ask(AskClick.Newer)];
            case "askType":
                return [new PageCommand.Ask(AskClick.Type)];
            case "askTypeClose":
                return [new PageCommand.Ask(AskClick.TypeClose)];
            case "askTypeActivity":
                return [new PageCommand.Ask(AskClick.TypeActivity)];
            case "askTyped":
                return [new PageCommand.AskTyped(Str(m, "text") ?? "")];
            case "askTypeBox":
                return Box(m) is { } box ? [new PageCommand.AskTypeBox(box)] : [];
            case "askPreset":
                return AskPresets.Parse(Str(m, "preset")) is { } chip ? [new PageCommand.AskFor(chip)] : [];
            case "askContext":
                return [new PageCommand.AskContext(Context(m))];
            case "log":
                return [new PageCommand.Log(Str(m, "text") ?? "")];
            case "error":
                var status = new PageCommand.SetStatus(Str(m, "message") ?? DefaultError);
                if (Phase == PagePhase.WaitingForSample) return [status];
                storedFailed |= Phase == PagePhase.Restoring;   // the stored script failed: no restore
                Phase = PagePhase.Live;
                pending = null;
                LoadEnded?.Invoke(null, status.Text);
                if (wanted is not null) return LoadWanted();
                // A choice made at start failed, so the page still shows its sample: bring the stored script back.
                return !TrustPositions && !storedFailed && s.LastScript is { } stored ? [.. Restoring(stored), status] : [status];
            default:
                return [];
        }
    }

    /// <summary>A sensible rectangle, or nothing.</summary>
    static RectD? Box(JsonElement m)
    {
        double N(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : double.NaN;
        var (x, y, w, h) = (N("x"), N("y"), N("w"), N("h"));
        return double.IsFinite(x) && double.IsFinite(y) && w is > 0 and < 100_000 && h is > 0 and < 100_000 ? new(x, y, w, h) : null;
    }

    static ScriptContext Context(JsonElement m)
    {
        string[] lines = m.TryGetProperty("lines", out var l) && l.ValueKind == JsonValueKind.Array ? [.. l.EnumerateArray().Select(v => v.ToString())] : [];
        var current = m.TryGetProperty("current", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var i) ? i : 0;
        return new ScriptContext(Str(m, "title") ?? "", Str(m, "section") ?? "", lines, Math.Clamp(current, 0, Math.Max(0, lines.Length - 1)));
    }

    List<PageCommand> Position(JsonElement m, PresenterSettings s)
    {
        var playing = m.TryGetProperty("playing", out var pl) && pl.ValueKind is JsonValueKind.True or JsonValueKind.False ? pl.GetBoolean() : (bool?)null;
        var factor = m.TryGetProperty("factor", out var f) && f.ValueKind == JsonValueKind.Number && double.IsFinite(f.GetDouble()) ? f.GetDouble() : (double?)null;
        List<PageCommand> cmds = [new PageCommand.VoicePosition(Str(m, "mode"), playing)];
        if (playing is { } p) PagePlaying = p;
        if (factor is { } pf) PageFactor = pf;
        if (Int(m, "line") is { } at) Line = at;
        if (TrustPositions)
        {
            if (Int(m, "line") is { } line && s.LastScript is { } last)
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
        if (wanted is not null) cmds.AddRange(LoadWanted());
        else if (settings().LastScript is { } s) cmds.AddRange(Restoring(s));
        else
        {
            Phase = PagePhase.Live;
            TrustPositions = true;
        }
        return cmds;
    }

    List<PageCommand> Restoring(LastScript stored)
    {
        if (TooBig(stored.Text))
        {
            Phase = PagePhase.Live;   // the sample stays; the script stays in the settings
            storedFailed = true;
            return [new PageCommand.SetStatus(ScriptFile.TooBigMessage)];
        }
        Phase = PagePhase.Restoring;
        pending = stored;
        return [new PageCommand.LoadScript(stored.Name, stored.Text)];
    }

    /// <summary>Back to waiting for the page's sample: nothing it posts is saved until the stored script is restored.
    /// A choice the page had not finished loading waits for it (unless there is a newer one).</summary>
    void StartOver()
    {
        if (Phase == PagePhase.Live && pending is not null)
        {
            if (pending != stoppedOn) wanted ??= pending;
            stoppedOn = pending;
        }
        Phase = PagePhase.WaitingForSample;
        TrustPositions = false;
        storedFailed = false;
        pending = null;
        Generation++;
    }

    static int? Int(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
