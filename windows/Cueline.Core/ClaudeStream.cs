using System.Text.Json;

namespace Cueline.Core;

public abstract record ClaudeEvent
{
    public sealed record Text(string Value) : ClaudeEvent;
    public sealed record Done : ClaudeEvent;
    /// <summary>`Message` is what the strip shows (AskFailure) once it leaves the runner.</summary>
    public sealed record Failed(string Message) : ClaudeEvent;
}

/// <summary>
/// Reads the lines of `claude -p --output-format stream-json --include-partial-messages` (ClaudeStream.swift). Text
/// comes from the partial `text_delta` lines. The answer ends at `message_stop` (or, if that never arrives, at a
/// successful `result` line); a `result` with `is_error` set is a failure. Everything else is ignored.
/// </summary>
public sealed class ClaudeStream
{
    bool finished;

    public IReadOnlyList<ClaudeEvent> Read(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            switch (Str(o, "type"))
            {
                case "stream_event" when o.TryGetProperty("event", out var e):
                    if (Str(e, "type") == "message_stop") return Finish();
                    return Str(e, "type") == "content_block_delta" && e.TryGetProperty("delta", out var delta) &&
                        Str(delta, "type") == "text_delta" && Str(delta, "text") is { Length: > 0 } text
                        ? [new ClaudeEvent.Text(text)] : [];
                case "result":
                    if (!o.TryGetProperty("is_error", out var bad) || bad.ValueKind != JsonValueKind.True) return Finish();
                    return [new ClaudeEvent.Failed(Str(o, "result") is { Length: > 0 } why ? why : "Claude stopped without an answer.")];
                default:
                    return [];
            }
        }
        catch (JsonException) { return []; }
    }

    IReadOnlyList<ClaudeEvent> Finish()
    {
        if (finished) return [];
        finished = true;
        return [new ClaudeEvent.Done()];
    }

    static string? Str(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
