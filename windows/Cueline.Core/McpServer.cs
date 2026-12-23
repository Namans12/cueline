using System.Text;
using System.Text.Json;

namespace Cueline.Core;

/// <summary>
/// The Claude Code plugin's MCP server (MCPServer.swift), which the helper cueline-mcp.exe speaks over stdio: JSON-RPC
/// 2.0, one message per line. It answers `initialize`, `ping` and `tools/list` itself and passes `tools/call` for the
/// three tools to `call`, which reaches the running app. Pure: it never reads, writes or throws on any line it is given.
/// Compiled into the helper too, which is trimmed, so nothing here uses reflection.
/// </summary>
public sealed class McpServer(Func<string, JsonElement, ToolResult> call)
{
    const string DefaultProtocol = "2025-06-18";

    /// <summary>The tools, in the order Claude Code lists them, in the Mac's words.</summary>
    public const string Tools = """
        [{"name":"show_on_strip",
          "description":"Show a short text on the Cueline teleprompter strip, as a card the presenter can read during a call. The strip is hidden from screen share, so only the presenter sees it. The card stays until the presenter closes it. Use plain sentences, at most 2000 characters.",
          "inputSchema":{"type":"object","properties":{"text":{"type":"string","description":"The text to show on the strip."}},"required":["text"]}},
         {"name":"load_script",
          "description":"Load a script into the Cueline teleprompter strip, replacing the one it shows, exactly as if the presenter dropped the file on the strip. Use Cueline's markdown format: an optional title in front matter, # headings for sections, one short spoken line per line, and lines starting with > for notes that are not read aloud.",
          "inputSchema":{"type":"object","properties":{"name":{"type":"string","description":"The script's file name, for example pitch.md."},"markdown":{"type":"string","description":"The whole script, as markdown."}},"required":["name","markdown"]}},
         {"name":"strip_status",
          "description":"Say what the Cueline strip is doing: the script's name, the line the presenter is on, the mode (Steady pace or Follow my voice) and whether it is playing or paused.",
          "inputSchema":{"type":"object","properties":{},"required":[]}}]
        """;

    static readonly JsonElement tools = JsonDocument.Parse(Tools).RootElement.Clone();
    static readonly JsonElement empty = JsonDocument.Parse("{}").RootElement.Clone();

    /// <summary>One line in, at most one line out (no newline at its end). A notification (no `id`) gets no reply.</summary>
    public string? Handle(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        JsonElement m;
        try
        {
            using var d = JsonDocument.Parse(line);
            m = d.RootElement.Clone();
        }
        catch (JsonException) { return Error(null, -32700, "Parse error"); }
        if (m.ValueKind != JsonValueKind.Object) return Error(null, -32600, "Invalid request");

        var hasId = m.TryGetProperty("id", out var idValue);
        // JSON-RPC ids are strings or numbers; anything else is an invalid request.
        JsonElement? id = hasId && idValue.ValueKind is JsonValueKind.String or JsonValueKind.Number ? idValue : null;
        if (!m.TryGetProperty("method", out var method) || method.ValueKind != JsonValueKind.String)
        {
            // A reply from the client (Claude Code sends none we asked for), or a broken request.
            if (hasId && (m.TryGetProperty("result", out _) || m.TryGetProperty("error", out _))) return null;
            return Error(id, -32600, "Invalid request");
        }
        if (id is not { } rid) return hasId ? Error(null, -32600, "Invalid request") : null;   // a notification: never answered

        var p = m.TryGetProperty("params", out var given) && given.ValueKind == JsonValueKind.Object ? given : empty;
        switch (method.GetString())
        {
            case "initialize":
                var asked = p.TryGetProperty("protocolVersion", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                return Result(rid, w =>
                {
                    w.WriteString("protocolVersion", asked ?? DefaultProtocol);
                    w.WriteStartObject("capabilities");
                    w.WriteStartObject("tools");
                    w.WriteEndObject();
                    w.WriteEndObject();
                    w.WriteStartObject("serverInfo");
                    w.WriteString("name", "cueline");
                    w.WriteString("version", "1.0");
                    w.WriteEndObject();
                });
            case "ping":
                return Result(rid, _ => { });
            case "tools/list":
                return Result(rid, w =>
                {
                    w.WritePropertyName("tools");
                    tools.WriteTo(w);
                });
            case "tools/call":
                if (!p.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                    !tools.EnumerateArray().Any(t => t.GetProperty("name").GetString() == name.GetString()))
                    return Error(rid, -32602, "Unknown tool");
                if (!p.TryGetProperty("arguments", out var args) || args.ValueKind == JsonValueKind.Null) args = empty;
                if (args.ValueKind != JsonValueKind.Object) return Error(rid, -32602, "The arguments must be an object");
                var outcome = call(name.GetString()!, args);
                return Result(rid, w =>
                {
                    w.WriteStartArray("content");
                    w.WriteStartObject();
                    w.WriteString("type", "text");
                    w.WriteString("text", outcome.Text);
                    w.WriteEndObject();
                    w.WriteEndArray();
                    w.WriteBoolean("isError", !outcome.Ok);
                });
            default:
                return Error(rid, -32601, "Method not found");
        }
    }

    static string Result(JsonElement id, Action<Utf8JsonWriter> fields) => Message(id, w =>
    {
        w.WriteStartObject("result");
        fields(w);
        w.WriteEndObject();
    });

    static string Error(JsonElement? id, int code, string message) => Message(id, w =>
    {
        w.WriteStartObject("error");
        w.WriteNumber("code", code);
        w.WriteString("message", message);
        w.WriteEndObject();
    });

    static string Message(JsonElement? id, Action<Utf8JsonWriter> body)
    {
        using var m = new MemoryStream();
        using (var w = new Utf8JsonWriter(m))
        {
            w.WriteStartObject();
            w.WriteString("jsonrpc", "2.0");
            w.WritePropertyName("id");
            if (id is { } i) i.WriteTo(w); else w.WriteNullValue();
            body(w);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(m.ToArray());
    }
}
