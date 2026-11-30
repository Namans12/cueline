import Foundation

/// The running transcript the strip's follower reads.
public enum Transcript {
    public static let limit = 200

    /// Finalized text plus the current volatile text, trimmed to its last `limit` characters.
    public static func running(final: String, volatile: String, limit: Int = Transcript.limit) -> String {
        let a = final.trimmingCharacters(in: .whitespacesAndNewlines)
        let b = volatile.trimmingCharacters(in: .whitespacesAndNewlines)
        let joined = a.isEmpty ? b : b.isEmpty ? a : a + " " + b
        return tail(joined, limit: limit)
    }

    /// The last `limit` characters, starting at a whole word when the cut falls inside one (unless that would
    /// leave nothing, as with one very long word).
    public static func tail(_ text: String, limit: Int = Transcript.limit) -> String {
        guard text.count > limit else { return text }
        let cut = text.index(text.endIndex, offsetBy: -limit)
        var kept = text[cut...]
        if !text[text.index(before: cut)].isWhitespace, let space = kept.firstIndex(where: { $0.isWhitespace }) {
            kept = kept[space...]
        }
        let trimmed = kept.drop(while: { $0.isWhitespace })
        return String(trimmed.isEmpty ? text[cut...] : trimmed)
    }
}

/// Spacing for calls to the strip: at most one every `interval` seconds.
public enum Throttle {
    public static let interval = 0.1

    /// Seconds to wait before the next call may go (0: now).
    public static func delay(now: Double, lastSent: Double?, interval: Double = Throttle.interval) -> Double {
        guard let lastSent else { return 0 }
        return max(0, lastSent + interval - now)
    }
}
