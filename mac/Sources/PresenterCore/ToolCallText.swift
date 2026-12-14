import Foundation

/// Tool-call markup an assistant wrote out as plain text. Ask turns every tool off, but a model that has seen a chat
/// with tool lists in it may still write a call out as text, sometimes in a loop. The card must never show that.
public enum ToolCallText {
    static let markers = ["<invoke", "</invoke", "<parameter", "<function_calls", "<tool_use", "<tool_result",
                          "<tool_schema", "<tool_call"]

    /// Nil when `text` has no tool-call markup. Otherwise the text before the first marker, trimmed (maybe empty).
    public static func cleanPrefix(_ text: String) -> String? {
        let first = markers.compactMap { text.range(of: $0, options: .caseInsensitive)?.lowerBound }.min()
        guard let first else { return nil }
        return text[..<first].trimmingCharacters(in: .whitespacesAndNewlines)
    }
}
