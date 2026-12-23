using System.Text.Json;

namespace Cueline.Core;

/// <summary>What a plugin tool says: its answer, or why it was refused.</summary>
public readonly record struct ToolResult(bool Ok, string Text);

/// <summary>
/// Between the helper (cueline-mcp.exe) and the app (PluginWire in PluginTools.swift): one JSON line
/// `{"tool": ..., "args": {...}}` in, one line `{"ok": true, "text": ...}` or `{"ok": false, "error": ...}` out, over a
/// named pipe. This file is compiled into both.
/// </summary>
public static class PluginWire
{
    public const string HelperName = "cueline-mcp.exe";
    public const int MaxRequest = 1_048_576;
    public const string TooBig = "That request is too big for Cueline.";
    public const string Unreadable = "Cueline gave an answer the helper could not read.";
    public const string NotRunning = "Cueline is not running. Open Cueline and try again.";

    /// <summary>One pipe for each Windows user; the pipe itself also lets no other user in.</summary>
    public static string PipeName(string userSid) => "Cueline.Presenter." + userSid;

    static readonly JsonElement NoArguments = JsonDocument.Parse("{}").RootElement.Clone();

    public static byte[] Request(string tool, JsonElement args) => Line(w =>
    {
        w.WriteString("tool", tool);
        w.WritePropertyName("args");
        args.WriteTo(w);
    });

    public static (string Tool, JsonElement Args)? ParseRequest(ReadOnlyMemory<byte> line)
    {
        if (Object(line) is not { } o || !o.TryGetProperty("tool", out var tool) || tool.ValueKind != JsonValueKind.String) return null;
        if (!o.TryGetProperty("args", out var args) || args.ValueKind == JsonValueKind.Null) return (tool.GetString()!, NoArguments);
        return args.ValueKind == JsonValueKind.Object ? (tool.GetString()!, args) : null;
    }

    public static byte[] Reply(ToolResult r) => Line(w =>
    {
        w.WriteBoolean("ok", r.Ok);
        w.WriteString(r.Ok ? "text" : "error", r.Text);
    });

    public static ToolResult ParseReply(ReadOnlyMemory<byte> line)
    {
        if (Object(line) is { } o && o.TryGetProperty("ok", out var ok) && ok.ValueKind is JsonValueKind.True or JsonValueKind.False &&
            o.TryGetProperty(ok.GetBoolean() ? "text" : "error", out var text) && text.ValueKind == JsonValueKind.String)
            return new(ok.GetBoolean(), text.GetString()!);
        return new(false, Unreadable);
    }

    static JsonElement? Object(ReadOnlyMemory<byte> line)
    {
        try
        {
            using var d = JsonDocument.Parse(line);
            return d.RootElement.ValueKind == JsonValueKind.Object ? d.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    static byte[] Line(Action<Utf8JsonWriter> fields)
    {
        using var m = new MemoryStream();
        using (var w = new Utf8JsonWriter(m))
        {
            w.WriteStartObject();
            fields(w);
            w.WriteEndObject();
        }
        m.WriteByte((byte)'\n');   // the writer escapes every newline inside a string, so this is the only one
        return m.ToArray();
    }

    /// <summary>Reads up to the first newline, or the end if the other side stopped writing. `TooBig`: more than `limit`
    /// bytes came first. A null line: nothing came. Cancelling throws.</summary>
    public static async Task<(byte[]? Line, bool TooBig)> ReadLine(Stream s, int limit, CancellationToken stop)
    {
        using var all = new MemoryStream();
        var part = new byte[65_536];
        while (true)
        {
            var n = await s.ReadAsync(part, stop).ConfigureAwait(false);
            if (n == 0) return (all.Length == 0 ? null : all.ToArray(), false);
            var end = Array.IndexOf(part, (byte)'\n', 0, n);
            all.Write(part, 0, end < 0 ? n : end);
            if (all.Length > limit) return (null, true);
            if (end >= 0) return (all.ToArray(), false);
        }
    }
}
