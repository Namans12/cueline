using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cueline.Core;

/// <summary>
/// The recent conversation of a Claude Code chat as plain text, for a copy of that chat (ClaudeChatExcerpt.swift). A chat
/// file also holds the tool lists and hook text the chat was started with; a resumed copy replays them, and the model,
/// which Ask gives no tools, then writes tool calls out as text. Only what was said is kept here.
/// </summary>
public static partial class ClaudeChatExcerpt
{
    const string LeftOut = "(earlier parts of the chat left out)\n";

    /// <summary>A user text that starts like this is Claude Code's own bookkeeping, not speech.</summary>
    static readonly string[] NotSpeech =
        ["<command-name>", "<command-message>", "<command-args>", "<local-command-stdout>", "<local-command-stderr>", "Caveat:"];

    [GeneratedRegex(@"<system-reminder>[\s\S]*?</system-reminder>")]
    private static partial Regex Reminder();

    /// <summary>`jsonl`: the chat's file, one entry per line. `budget`: the most characters kept; the newest lines win.
    /// Null when nothing was said.</summary>
    public static string? Make(string jsonl, int budget = 12_000)
    {
        var lines = new List<(string Who, string Text)>();
        foreach (var raw in jsonl.Split('\n'))   // only a line feed ends an entry
        {
            if (JsonLine.Object(raw) is not { } o || o.Str("type") is not ("user" or "assistant") || o.Is("isMeta") || o.Is("isSidechain")) continue;
            if (o.Get("message") is not { ValueKind: JsonValueKind.Object } message) continue;
            var user = o.Str("type") == "user";
            var text = Reminder().Replace(Said(message), "").Trim();
            if (text.Length == 0 || (user && NotSpeech.Any(text.StartsWith))) continue;
            lines.Add((user ? "User: " : "Assistant: ", text));
        }
        if (lines.Count == 0) return null;

        var from = lines.Count;
        var used = 0;
        while (from > 0)
        {
            var cost = lines[from - 1].Who.Length + lines[from - 1].Text.Length + (from == lines.Count ? 0 : 1);
            if (used + cost > budget) break;
            used += cost;
            from--;
        }
        var header = from > 0 && lines.Count > 1 ? LeftOut : "";
        if (from < lines.Count) return header + string.Join('\n', lines.Skip(from).Select(l => l.Who + l.Text));
        // Even the newest line is too long: its end, still marked with who spoke.
        var (who, last) = lines[^1];
        var start = last.Length - Math.Max(0, budget - who.Length - 1);
        if (start < last.Length && char.IsLowSurrogate(last[start])) start++;
        return header + who + "\u2026" + last[start..];
    }

    /// <summary>A string, or the text blocks of a list. Tool calls, their results, thinking and pictures have none.</summary>
    static string Said(JsonElement message) => message.Get("content") switch
    {
        { ValueKind: JsonValueKind.Array } blocks => string.Join('\n', blocks.EnumerateArray().Where(b => b.Str("type") == "text").Select(b => b.Str("text")).OfType<string>()),
        _ => message.Str("content") ?? "",
    };
}
