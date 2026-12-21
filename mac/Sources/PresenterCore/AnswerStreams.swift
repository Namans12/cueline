import Foundation

private func object(_ line: String) -> [String: Any]? {
    guard let data = line.data(using: .utf8) else { return nil }
    return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
}

/// Reads the lines of `codex exec --json`. The answer arrives whole, as `agent_message` items; a turn that completes
/// is done, a turn that fails is a failure. Warnings and everything else are ignored, and the stream ends once.
public struct CodexStream: Sendable {
    private var finished = false
    private var session = false
    private var wrote = false
    private var lastError = ""

    public init() {}

    public mutating func read(line: String) -> [ClaudeEvent] {
        guard !finished, let o = object(line), let type = o["type"] as? String else { return [] }
        switch type {
        case "thread.started":
            guard !session, let id = o["thread_id"] as? String, !id.isEmpty else { return [] }
            session = true
            return [.session(id)]
        case "item.completed":
            guard let item = o["item"] as? [String: Any], item["type"] as? String == "agent_message",
                  let text = item["text"] as? String, !text.isEmpty else { return [] }
            defer { wrote = true }
            return [.text(wrote ? "\n\n" + text : text)]
        case "error":
            if let m = o["message"] as? String, !m.isEmpty { lastError = m }
            return []   // may be a retry: only a failed turn ends the answer
        case "turn.completed":
            finished = true
            return [.done]
        case "turn.failed":
            finished = true
            let m = ((o["error"] as? [String: Any])?["message"] as? String) ?? ""
            let text = m.isEmpty ? lastError : m
            return [.failed(text.isEmpty ? AskFailure.stoppedText(for: .codex) : text)]
        default:
            return []
        }
    }
}

/// Reads the lines of `agy -p --output-format stream-json`: the conversation id from `init`, the `agent_response` text
/// deltas as they come, and the `result` line, which is done when its status is SUCCESS and a failure otherwise.
public struct AntigravityStream: Sendable {
    private var finished = false
    private var session = false
    private var wrote = false
    private let timeout: Int

    /// `timeout` is the limit this run was started with, for the failure Antigravity reports when it stops at it.
    public init(timeout: Int = Assistant.antigravity.timeoutSeconds) { self.timeout = timeout }

    public mutating func read(line: String) -> [ClaudeEvent] {
        guard !finished, let o = object(line), let event = o["event"] as? String else { return [] }
        switch event {
        case "init":
            guard !session, let id = o["conversation_id"] as? String, !id.isEmpty else { return [] }
            session = true
            return [.session(id)]
        case "step_update":
            guard let step = o["step_update"] as? [String: Any], step["step_type"] as? String == "agent_response",
                  let delta = step["text_delta"] as? String, !delta.isEmpty else { return [] }
            wrote = true
            return [.text(delta)]
        case "result":
            finished = true
            let r = o["result"] as? [String: Any] ?? [:]
            if r["status"] as? String == "SUCCESS" {
                let response = r["response"] as? String ?? ""
                return (wrote || response.isEmpty ? [] : [.text(response)]) + [.done]
            }
            if (r["status"] as? String)?.uppercased() == "TIMEOUT" {
                return [.failed(AskFailure.timedOut(seconds: timeout).message(for: .antigravity))]
            }
            let error = (r["error"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            return [.failed(error.isEmpty ? AskFailure.stoppedText(for: .antigravity) : error)]
        default:
            return []
        }
    }
}
