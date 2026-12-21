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

/// Finalized text plus the latest volatile result, as the recogniser revises it. A final result often covers only
/// the front of what the last volatile result covered: the volatile words after it stay until the next volatile
/// result replaces them, so the transcript never loses its last words (which could step the follower back).
public struct RunningTranscript: Sendable {
    /// Part of a volatile result: its text (with any leading space) and when its audio starts, in seconds.
    public struct Piece: Equatable, Sendable {
        public var text: String
        public var start: Double?
        public init(_ text: String, _ start: Double?) { self.text = text; self.start = start }
    }

    private var finalText = ""
    private var pieces: [Piece] = []
    private var volatileEnd = 0.0
    private let limit: Int

    /// `limit`: the most characters `text` keeps (the strip's follower reads only the last 200; Ask keeps all).
    public init(limit: Int = Transcript.limit) { self.limit = limit }

    public var text: String {
        Transcript.running(final: finalText, volatile: pieces.map { $0.text }.joined(), limit: limit)
    }

    /// A volatile result replaces the previous one. `end`: where its audio ends.
    public mutating func volatile(_ pieces: [Piece], end: Double) {
        self.pieces = pieces
        volatileEnd = end
    }

    /// A final result is added. Volatile words starting at or after its end stay; when the volatile result ends
    /// at or before it, all of it goes. Without word times, a longer volatile result stays whole until replaced.
    public mutating func final(_ text: String, end: Double) {
        finalText = Transcript.running(final: finalText, volatile: text, limit: max(1000, limit))
        if volatileEnd <= end { pieces = []; return }
        if pieces.allSatisfy({ $0.start != nil }) {
            pieces = pieces.filter { $0.start! >= end - 1e-6 }
        }
    }

    public mutating func clear() {
        finalText = ""
        pieces = []
        volatileEnd = 0
    }
}
