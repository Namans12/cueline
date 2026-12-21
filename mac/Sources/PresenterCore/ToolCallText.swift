import Foundation

/// Tool-call markup an assistant wrote out as plain text. Ask turns every tool off, but a model that has seen a chat
/// with tool lists in it may still write a call out as text, sometimes in a loop. The card must never show that.
public enum ToolCallText {
    /// `<`, an optional `/`, an optional namespace such as `antml:`, then a tool-call tag name. A name may go on
    /// (`<invoke:ToolSearch`, `<invoke_tool`). Ordinary angle brackets (`a < b`, `<3`, `<b>`) do not match.
    private static let markup = try! NSRegularExpression(
        pattern: "</?(?:[a-z0-9_-]+:)?(?:invoke|parameter|function_calls|tool_use|tool_result|tool_schema|tool_call)",
        options: .caseInsensitive)

    /// The tag names, for telling whether a half-written tag could still become one.
    private static let names = ["invoke", "parameter", "function_calls", "tool_use", "tool_result", "tool_schema", "tool_call"]

    /// Nil when `text` has no tool-call markup. Otherwise the text before the first marker, trimmed (maybe empty).
    public static func cleanPrefix(_ text: String) -> String? {
        let all = NSRange(text.startIndex..., in: text)
        guard let m = markup.firstMatch(in: text, range: all), let r = Range(m.range, in: text) else { return nil }
        return text[..<r.lowerBound].trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// How many characters at the end of `text` are a half-written tag that could still grow into a marker: a
    /// trailing `<`, `</`, `<ant` or `<inv` with no `>` after it. Zero for anything else. The card holds these
    /// back until the next piece of text settles them.
    public static func heldBack(_ text: String) -> Int {
        guard let lt = text.lastIndex(of: "<") else { return 0 }
        let tail = text[lt...]
        guard !tail.contains(">") else { return 0 }
        var rest = tail.dropFirst().lowercased()[...]
        if rest.hasPrefix("/") { rest = rest.dropFirst() }
        func word(_ s: Substring) -> Bool { s.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "_" || $0 == "-") } }
        if let colon = rest.firstIndex(of: ":") {
            let name = rest[rest.index(after: colon)...]
            guard colon != rest.startIndex, word(rest[..<colon]), names.contains(where: { $0.hasPrefix(name) }) else { return 0 }
        } else if !word(rest) {
            return 0
        }
        return tail.count
    }
}
