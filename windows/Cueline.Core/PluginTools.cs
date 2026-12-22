using System.Globalization;
using System.Text.Json;

namespace Cueline.Core;

/// <summary>What the Claude Code plugin's tools accept and say (PluginTools.swift). The app does the work.</summary>
public static class PluginTool
{
    public const int MaxText = 2000;
    public const string Busy = "Cueline is busy with an Ask. Try again in a moment.";
    public const string TooLong = "That text is too long for the strip.";
    public const string NoText = "There is no text to show.";
    public const string NoName = "Give the script a file name, for example pitch.md.";

    static string Str(JsonElement? v) => v is { ValueKind: JsonValueKind.String } s ? s.GetString()! : "";

    /// <summary>show_on_strip's text, trimmed: refused when empty or longer than 2000 characters.</summary>
    public static ToolResult Text(JsonElement? value)
    {
        var t = Str(value).Trim();
        if (t.Length == 0) return new(false, NoText);
        return t.Length > MaxText && new StringInfo(t).LengthInTextElements > MaxText ? new(false, TooLong) : new(true, t);
    }

    /// <summary>load_script is refused only while Ask is listening or thinking. A card that is showing does not refuse
    /// it; the app closes the card first, as its close x does.</summary>
    public static string? LoadRefusal(AskState state) => state is AskState.Listening or AskState.Thinking ? Busy : null;

    /// <summary>load_script's name, as a drop would have it: only the file name, `.md` when it has no extension, and
    /// refused (with the drop's message) when its extension is not one Cueline opens.</summary>
    public static ToolResult ScriptName(JsonElement? value)
    {
        var name = Str(value).Trim();
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        if (name.Length == 0) return new(false, NoName);
        var dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1) return new(true, name.TrimEnd('.') + ".md");
        return ScriptFile.Allowed.Contains(name[(dot + 1)..].ToLowerInvariant()) ? new(true, name) : new(false, ScriptFile.TypesMessage);
    }

    /// <summary>load_script's markdown ("" when it is missing, which the page refuses as having no lines).</summary>
    public static string Markdown(JsonElement? value) => Str(value);

    /// <summary>strip_status. `line` counts from 0 as the page does; the line shown is clamped to the script.</summary>
    public static string Status(string name, int line, int lines, bool voice, bool playing)
    {
        var m = Math.Max(1, lines);
        return $"{name}, line {Math.Clamp(line + 1, 1, m)} of {m}, {PanelState.Modes[voice ? 1 : 0]}, {(playing ? "playing" : "paused")}";
    }
}

/// <summary>The commands behind Settings, Claude plugin, Install, and how their results are read (PluginInstall.swift).</summary>
public static class PluginInstall
{
    /// <summary>Where Claude Code finds the marketplace: the repo's default branch, as on the Mac.</summary>
    public const string MarketplaceSource = "Namans12/cueline";
    public const string PluginId = "cueline@cueline";
    public const int TimeoutSeconds = 60;
    const int MaxMessage = 120;

    /// <summary>Each command's arguments after `claude`; every flag is its own argument (no shell).</summary>
    public static readonly IReadOnlyList<string> AddMarketplace =
        ["plugin", "marketplace", "add", MarketplaceSource, "--json", "--sparse", ".claude-plugin", "claude-plugin"];
    public static readonly IReadOnlyList<string> InstallPlugin = ["plugin", "install", PluginId, "--json"];
    public static readonly IReadOnlyList<string> ListPlugins = ["plugin", "list", "--json"];

    /// <summary>The name the helper is added under in Codex and Antigravity.</summary>
    public const string ServerName = "cueline";

    /// <summary>After `codex` or `agy`: add the helper, by its full path.</summary>
    public static IReadOnlyList<string> AddArguments(Assistant a, string helper) =>
        a == Assistant.Codex ? ["mcp", "add", ServerName, "--", helper] : ["mcp", "add", ServerName, helper];
    public static IReadOnlyList<string> ListArguments(Assistant a) => a == Assistant.Codex ? ["mcp", "list", "--json"] : ["mcp", "list"];

    /// <summary>True when the list holds a server named `cueline`. Codex: an array of objects with a "name". Antigravity: a
    /// table whose first column is the name.</summary>
    public static bool IsAdded(Assistant a, string list) => a == Assistant.Codex
        ? Json(list) is { ValueKind: JsonValueKind.Array } all && all.EnumerateArray().Any(i => Str(i, "name") == ServerName)
        : list.Split('\n').Any(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == ServerName);

    public static string CouldNotStart(Assistant a) => $"Could not start {a.ShortName()}.";
    public static string DidNotAnswer(Assistant a, int seconds) => $"{a.ShortName()} did not answer in {seconds} s.";

    static string? Str(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static JsonElement? Json(string text)
    {
        try
        {
            using var d = JsonDocument.Parse(text);
            return d.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>True when `claude plugin list --json` (an array of `{"id": "name@marketplace", ...}`) holds the plugin.</summary>
    public static bool IsInstalled(string listJson) =>
        Json(listJson) is { ValueKind: JsonValueKind.Array } a && a.EnumerateArray().Any(i => Str(i, "id") == PluginId);

    /// <summary>Why a command failed, in plain English: the first line of stderr with words in it (without a leading mark
    /// such as a cross), else the `message` of the JSON result line on stdout, else a plain sentence.</summary>
    public static string FailureMessage(string stdout, string stderr)
    {
        static IEnumerable<string> Lines(string s) => s.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var text = Lines(stderr).Select(l => new string(l.SkipWhile(c => !char.IsLetterOrDigit(c)).ToArray()).TrimEnd()).FirstOrDefault(l => l.Length > 0)
            ?? Lines(stdout).Reverse().Select(l => Json(l) is { } o ? (Str(o, "message") ?? Str(o, "error"))?.Trim() : null).FirstOrDefault(l => !string.IsNullOrEmpty(l))
            ?? "The install did not finish.";
        text = text.Replace('\u2014', '-').Replace('\u2013', '-');
        return text.Length > MaxMessage ? text[..MaxMessage].Trim() : text;
    }
}
