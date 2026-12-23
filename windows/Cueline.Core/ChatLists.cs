using System.Globalization;
using System.Text.Json;

namespace Cueline.Core;

/// <summary>The chats Settings offers to continue (ChatLists.swift): what each assistant keeps, newest first. Lines or rows
/// in, chats out; the app reads the files and the database.</summary>
public static class ChatLists
{
    /// <summary>How many chats the picker lists, and how long a title may be.</summary>
    public const int Limit = 25, TitleLength = 60;
    const string Untitled = "Untitled chat";
    /// <summary>A date before this is an unset one (Antigravity writes year 1 for a chat that never ran).</summary>
    static readonly DateTimeOffset Earliest = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>One Claude chat from the start and the end of its file. The title is the last `custom-title` or `summary`,
    /// else the first real user message; a file with neither is not a chat to continue. The folder is the first `cwd`.</summary>
    public static ChatRef? Claude(string id, DateTimeOffset updated, string head, string tail)
    {
        string? named = null, first = null, folder = null;
        var sawUser = false;
        foreach (var (o, inHead) in Objects(head).Select(o => (o, true)).Concat(Objects(tail).Select(o => (o, false))))
        {
            if (inHead && folder is null && o.Str("cwd") is { Length: > 0 } cwd) folder = cwd;
            switch (o.Str("type"))
            {
                case "custom-title": named = Clean(o.Str("customTitle")) ?? named; break;
                case "summary": named = Clean(o.Str("summary")) ?? named; break;
                case "user" when !o.Is("isSidechain"):
                    sawUser = true;
                    if (first is null && !o.Is("isMeta") && UserText(o) is { } text && !text.StartsWith('<')) first = Clean(text);
                    break;
            }
        }
        return named is null && !sawUser ? null : new(id, named ?? first ?? Untitled, updated, folder);
    }

    /// <summary>The first `cwd` in the start of a Claude chat's file: the folder it ran in.</summary>
    public static string? Folder(string head) => Objects(head).Select(o => o.Str("cwd")).FirstOrDefault(c => !string.IsNullOrEmpty(c));

    static IEnumerable<JsonElement> Objects(string text) => text.Split('\n').Select(JsonLine.Object).OfType<JsonElement>();

    /// <summary>A user line's text: the message itself when it is a string, else its first text block.</summary>
    static string? UserText(JsonElement line) => line.Get("message")?.Get("content") switch
    {
        { ValueKind: JsonValueKind.String } => line.Get("message")!.Value.Str("content")?.Trim(),
        { ValueKind: JsonValueKind.Array } blocks => blocks.EnumerateArray().Where(b => b.Str("type") == "text").Select(b => b.Str("text")?.Trim()).FirstOrDefault(t => t is not null),
        _ => null,
    };

    /// <summary>The lines of Codex's session_index.jsonl. An id may repeat: the last line wins.</summary>
    public static IReadOnlyList<ChatRef> Codex(IEnumerable<string> lines)
    {
        var byId = new Dictionary<string, ChatRef>();
        foreach (var line in lines)
            if (JsonLine.Object(line) is { } o && o.Str("id") is { Length: > 0 } id && Date(o.Str("updated_at") ?? "") is { } updated)
                byId[id] = new(id, Clean(o.Str("thread_name")) ?? Untitled, updated, null);
        return Newest(byId.Values);
    }

    /// <summary>A row of Antigravity's `conversation_summaries`. `LastModified` is the stored text.</summary>
    public readonly record struct AntigravityRow(string Id, string Title, string Preview, string LastModified, string Parent, int Depth);

    /// <summary>Conversations an agent started inside another, and ones that never ran, are not chats to continue.</summary>
    public static IReadOnlyList<ChatRef> Antigravity(IEnumerable<AntigravityRow> rows) =>
        Newest(rows.Where(r => r.Id.Length > 0 && r.Parent.Length == 0 && r.Depth == 0)
            .Select(r => Date(r.LastModified) is { } at && at > Earliest ? new ChatRef(r.Id, Clean(r.Title) ?? Clean(r.Preview) ?? Untitled, at, null) : null).OfType<ChatRef>());

    static IReadOnlyList<ChatRef> Newest(IEnumerable<ChatRef> refs) =>
        refs.OrderByDescending(r => r.Updated).ThenBy(r => r.Id, StringComparer.Ordinal).Take(Limit).ToList();

    /// <summary>One line, spaces collapsed, cut to 60 characters as people count them; null when nothing is left.</summary>
    static string? Clean(string? text)
    {
        var one = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (one.Length > TitleLength && new StringInfo(one) is { LengthInTextElements: > TitleLength } long_) one = long_.SubstringByTextElements(0, TitleLength).Trim();
        return one.Length > 0 ? one : null;
    }

    /// <summary>"2026-12-12 14:44:35.8526+00:00" (SQLite) or "2026-12-03T20:30:31.455832Z" (ISO).</summary>
    public static DateTimeOffset? Date(string text) =>
        text.Length >= 19 && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    /// <summary>What the picker lists: the recent chats, and the stored one first when it has fallen off the list.</summary>
    public static IReadOnlyList<ChatRef> Choices(IReadOnlyList<ChatRef> recent, ChatRef? stored) =>
        stored is null || recent.Any(r => r.Id == stored.Id) ? recent : [stored, .. recent];

    /// <summary>A Claude chat that Cueline's own connection check made: it ran in the ask folder and is not a saved call.</summary>
    public static bool IsCuelineCheck(ChatRef chat, string askFolder)
    {
        static string Plain(string f) => f.Replace('/', '\\').TrimEnd('\\');
        return chat.Folder is { } f && Plain(f).Equals(Plain(askFolder), StringComparison.OrdinalIgnoreCase) && !chat.Title.StartsWith("Cueline call");
    }
}

/// <summary>What the Chat pop-up of Settings lists (ChatPicker.swift): every chat is an entry of its own, also when two have
/// the same title and day. `Note`: a line that is not a choice.</summary>
public static class ChatPicker
{
    public sealed record Item(string Text, string? Id, bool Note = false)
    {
        public override string ToString() => Text;
    }

    public static IReadOnlyList<Item> Items(IReadOnlyList<ChatRef> choices, bool loading, TimeZoneInfo? zone = null)
    {
        var items = new List<Item> { new("New chat each call", null) };
        items.AddRange(choices.Select(c => new Item($"{c.Title}, {TimeZoneInfo.ConvertTime(c.Updated, zone ?? TimeZoneInfo.Local).ToString("d MMM", CultureInfo.InvariantCulture)}", c.Id)));
        if (loading || choices.Count == 0) items.Add(new(loading ? "Looking for chats..." : "No earlier chats found", null, true));
        return items;
    }
}
