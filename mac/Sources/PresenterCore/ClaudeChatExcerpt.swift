import Foundation

/// The recent conversation of a Claude Code chat as plain text, for a Claude copy of that chat. Pure: the app reads
/// the chat file and passes its text in.
///
/// Why text and not a fork: a chat file also stores the tool lists, skill listings and hook text the chat was started
/// with, and a resumed copy replays them as context. Ask gives the model no tools, so it then writes tool calls out as
/// plain text. Only what the presenter and the assistant said is kept here.
public enum ClaudeChatExcerpt {
    static let leftOut = "(earlier parts of the chat left out)"

    /// A user text that starts like this is Claude Code's own bookkeeping (a slash command, its output), not speech.
    private static let notSpeech = ["<command-name>", "<command-message>", "<command-args>", "<local-command-stdout>",
                                    "<local-command-stderr>", "Caveat:"]

    /// `jsonl`: the chat file, one JSON entry per line (lines that are not whole are skipped). `budget`: the most
    /// characters kept; the newest lines win. Nil when no conversation is left.
    public static func make(jsonl: String, budget: Int = 12_000) -> String? {
        var lines: [(role: String, text: String)] = []
        // Only "\n" ends an entry: a pasted U+2028 inside a JSON string is part of that entry, and "\r\n" is one Character.
        for raw in jsonl.utf8.split(separator: 10) {
            guard let entry = (try? JSONSerialization.jsonObject(with: Data(raw))) as? [String: Any],
                  let type = entry["type"] as? String, type == "user" || type == "assistant",
                  entry["isMeta"] as? Bool != true, entry["isSidechain"] as? Bool != true,
                  let message = entry["message"] as? [String: Any] else { continue }
            let user = type == "user"
            var text = Self.text(of: message["content"])
            text = text.replacingOccurrences(of: "<system-reminder>[\\s\\S]*?</system-reminder>", with: "",
                                             options: .regularExpression)
            text = text.trimmingCharacters(in: .whitespacesAndNewlines)
            if user, notSpeech.contains(where: { text.hasPrefix($0) }) { continue }
            if text.isEmpty { continue }
            lines.append((user ? "User: " : "Assistant: ", text))
        }
        guard !lines.isEmpty else { return nil }

        // Newest first, whole lines, until the budget is used (a newline joins two lines).
        var kept: [String] = []
        var used = 0
        for line in lines.reversed() {
            let whole = line.role + line.text
            let cost = whole.count + (kept.isEmpty ? 0 : 1)
            if used + cost > budget { break }
            kept.append(whole)
            used += cost
        }
        let header = lines.count > 1 && kept.count < lines.count ? leftOut + "\n" : ""
        if kept.isEmpty, let newest = lines.last {
            // Even the newest line is too long: keep its end, still marked with who spoke, within the budget.
            let room = max(0, budget - newest.role.count - 1)
            return header + newest.role + "…" + String(newest.text.suffix(room))
        }
        kept.reverse()
        return (kept.count < lines.count ? leftOut + "\n" : "") + kept.joined(separator: "\n")
    }

    /// A string, or the "text" blocks of a block list. Tool calls, tool results, thinking and images have no text here.
    private static func text(of content: Any?) -> String {
        if let s = content as? String { return s }
        guard let blocks = content as? [[String: Any]] else { return "" }
        return blocks.compactMap { $0["type"] as? String == "text" ? $0["text"] as? String : nil }.joined(separator: "\n")
    }
}
