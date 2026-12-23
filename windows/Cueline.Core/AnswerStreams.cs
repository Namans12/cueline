using System.Text.Json;

namespace Cueline.Core;

/// <summary>Reads the lines an assistant prints as it answers, as the same few events for all three.</summary>
public abstract class AnswerStream
{
    bool session;
    protected bool Finished { get; private set; }

    public static AnswerStream For(Assistant a, int? timeout = null) => a switch
    {
        Assistant.Codex => new CodexStream(),
        Assistant.Antigravity => new AntigravityStream(timeout ?? a.TimeoutSeconds()),
        _ => new ClaudeStream(),
    };

    public IReadOnlyList<ClaudeEvent> Read(string line) => JsonLine.Object(line) is { } o ? Read(o) : [];
    protected abstract IReadOnlyList<ClaudeEvent> Read(JsonElement line);

    /// <summary>The chat's id, reported once.</summary>
    protected IReadOnlyList<ClaudeEvent> Session(string? id)
    {
        if (session || string.IsNullOrEmpty(id)) return [];
        session = true;
        return [new ClaudeEvent.Session(id)];
    }

    /// <summary>The end, once.</summary>
    protected IReadOnlyList<ClaudeEvent> End(params ClaudeEvent[] with)
    {
        if (Finished) return [];
        Finished = true;
        return with;
    }
}

/// <summary>`codex exec --json` (CodexStream in AnswerStreams.swift). The answer comes whole, as `agent_message` items; a
/// turn that completes is done, a turn that fails is a failure. Warnings and everything else are ignored.</summary>
public sealed class CodexStream : AnswerStream
{
    bool wrote;
    string lastError = "";

    protected override IReadOnlyList<ClaudeEvent> Read(JsonElement o)
    {
        if (Finished) return [];
        switch (o.Str("type"))
        {
            case "thread.started":
                return Session(o.Str("thread_id"));
            case "item.completed" when o.Get("item") is { } item && item.Str("type") == "agent_message" && item.Str("text") is { Length: > 0 } text:
                var more = wrote;
                wrote = true;
                return [new ClaudeEvent.Text(more ? "\n\n" + text : text)];
            case "error":
                if (o.Str("message") is { Length: > 0 } m) lastError = m;
                return [];   // may be a retry: only a failed turn ends the answer
            case "turn.completed":
                return End(new ClaudeEvent.Done());
            case "turn.failed":
                var why = o.Get("error")?.Str("message") is { Length: > 0 } said ? said : lastError;
                return End(new ClaudeEvent.Failed(why.Length > 0 ? why : AskFailure.Stopped(Assistant.Codex)));
            default:
                return [];
        }
    }
}

/// <summary>`agy -p --output-format stream-json` (AntigravityStream in AnswerStreams.swift): the conversation from `init`,
/// the `agent_response` pieces as they come, and the `result`. `timeout`: the limit it was started with.</summary>
public sealed class AntigravityStream(int timeout) : AnswerStream
{
    bool wrote;

    protected override IReadOnlyList<ClaudeEvent> Read(JsonElement o)
    {
        if (Finished) return [];
        switch (o.Str("event"))
        {
            case "init":
                return Session(o.Str("conversation_id"));
            case "step_update" when o.Get("step_update") is { } step && step.Str("step_type") == "agent_response" && step.Str("text_delta") is { Length: > 0 } piece:
                wrote = true;
                return [new ClaudeEvent.Text(piece)];
            case "result":
                var r = o.Get("result") ?? default;
                var status = r.Str("status");
                if (status == "SUCCESS")
                    return !wrote && r.Str("response") is { Length: > 0 } whole ? End(new ClaudeEvent.Text(whole), new ClaudeEvent.Done()) : End(new ClaudeEvent.Done());
                if (string.Equals(status, "TIMEOUT", StringComparison.OrdinalIgnoreCase)) return End(new ClaudeEvent.Failed(AskFailure.TimedOut(timeout)));
                return End(new ClaudeEvent.Failed(r.Str("error")?.Trim() is { Length: > 0 } why ? why : AskFailure.Stopped(Assistant.Antigravity)));
            default:
                return [];
        }
    }
}
