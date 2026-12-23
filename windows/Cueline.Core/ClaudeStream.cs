using System.Text.Json;

namespace Cueline.Core;

/// <summary>What an assistant's answer is made of, whichever assistant it is.</summary>
public abstract record ClaudeEvent
{
    public sealed record Text(string Value) : ClaudeEvent;
    /// <summary>The chat's id (Claude `session_id`, Codex `thread_id`, Antigravity `conversation_id`), reported once.</summary>
    public sealed record Session(string Id) : ClaudeEvent;
    public sealed record Done : ClaudeEvent;
    /// <summary>`Message` is what the strip shows (AskFailure) once it leaves the runner.</summary>
    public sealed record Failed(string Message) : ClaudeEvent;
}

/// <summary>
/// Reads the lines of `claude -p --output-format stream-json --include-partial-messages` (ClaudeStream.swift). Text
/// comes from the partial `text_delta` lines. The answer ends at `message_stop` (or, if that never arrives, at a
/// successful `result` line); a `result` with `is_error` set is a failure. Everything else is ignored.
/// </summary>
public sealed class ClaudeStream : AnswerStream
{
    protected override IReadOnlyList<ClaudeEvent> Read(JsonElement o)
    {
        switch (o.Str("type"))
        {
            case "stream_event" when o.Get("event") is { } e:
                if (e.Str("type") == "message_stop") return End(new ClaudeEvent.Done());
                return e.Str("type") == "content_block_delta" && e.Get("delta") is { } delta && delta.Str("type") == "text_delta" && delta.Str("text") is { Length: > 0 } text
                    ? [new ClaudeEvent.Text(text)] : [];
            case "system":
                return Session(o.Str("session_id"));
            case "result":
                if (!o.Is("is_error")) return End(new ClaudeEvent.Done());
                return [new ClaudeEvent.Failed(o.Str("result") is { Length: > 0 } why ? why : "Claude stopped without an answer.")];
            default:
                return [];
        }
    }
}
