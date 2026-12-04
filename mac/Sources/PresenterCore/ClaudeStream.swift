import Foundation

public enum ClaudeEvent: Equatable, Sendable {
    case text(String)
    case done
    case failed(String)
}

/// Reads the lines of `claude -p --output-format stream-json --include-partial-messages`.
///
/// Text comes from the partial `text_delta` lines. The answer ends at `message_stop` (or, if that
/// never arrives, at a successful `result` line); a `result` with `is_error` set is a failure.
/// Everything else (system, rate limit, the full `assistant` message, thinking) is ignored.
public struct ClaudeStream: Sendable {
    private var finished = false

    public init() {}

    public mutating func read(line: String) -> [ClaudeEvent] {
        guard let data = line.data(using: .utf8),
              let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let type = object["type"] as? String else { return [] }
        switch type {
        case "stream_event":
            let event = object["event"] as? [String: Any]
            switch event?["type"] as? String {
            case "content_block_delta":
                let delta = event?["delta"] as? [String: Any]
                guard delta?["type"] as? String == "text_delta",
                      let text = delta?["text"] as? String, !text.isEmpty else { return [] }
                return [.text(text)]
            case "message_stop":
                return finish()
            default:
                return []
            }
        case "result":
            if object["is_error"] as? Bool == true {
                let message = (object["result"] as? String) ?? ""
                return [.failed(message.isEmpty ? "Claude stopped without an answer." : message)]
            }
            return finish()
        default:
            return []
        }
    }

    private mutating func finish() -> [ClaudeEvent] {
        if finished { return [] }
        finished = true
        return [.done]
    }
}
