import Foundation

public enum Speaker: Sendable { case them, me }

/// The two on-device transcripts of a call, woven into labelled lines in time order.
///
/// Each speaker's recogniser reports its whole running transcript so far (finalised words plus a
/// volatile tail that may be revised). A speaker's words are cut into turns: a new turn starts only when
/// the other speaker added words (not an echo of the caller) since this speaker last added words, and this
/// speaker's previous new words came at least 0.8 s earlier. A turn starts at a word, never inside one.
public struct AskTranscript: Sendable {
    /// `last`: when this speaker's running text was last updated while this was its current turn.
    private struct Turn { var offset: Int; var start: Double; var last: Double }
    private struct Stream {
        var running = ""
        var turns: [Turn] = []
        /// The other speaker added words since this speaker last added words.
        var otherSpoke = false
        /// When this speaker last added words.
        var lastNewAt: Double?
    }

    private var them = Stream()
    private var me = Stream()
    private var meDropped = false

    public init() {}

    /// `running` is that speaker's whole transcript so far, at time `at` (seconds).
    public mutating func update(_ who: Speaker, running: String, at: Double) {
        switch who {
        case .them: Self.apply(&them, other: &me, running, at) { _ in true }
        case .me:
            guard !meDropped else { return }
            // New mic words mostly heard from the caller around the same time are an echo: not the presenter speaking.
            let near = lines(for: them, label: "Them").filter { Self.overlaps($0, from: at, to: at) }
            let heard = Set(near.flatMap { Self.tokens($0.words) })
            Self.apply(&me, other: &them, running, at) { added in !Self.mostlyIn(added, heard) }
        }
    }

    private static let turnGap = 0.8

    private static func apply(_ mine: inout Stream, other: inout Stream, _ running: String, _ at: Double,
                              counts: ([String]) -> Bool) {
        let before = mine.running
        mine.running = running
        if !mine.turns.isEmpty { mine.turns[mine.turns.count - 1].last = at }
        let added = newWords(from: before, to: running)
        guard !added.isEmpty else { return }
        if mine.turns.isEmpty {
            mine.turns = [Turn(offset: 0, start: at, last: at)]
        } else if mine.otherSpoke, let last = mine.lastNewAt, at - last >= turnGap, let floor = mine.turns.last?.offset {
            let offset = wordStart(running, at: before.count)
            if offset > floor { mine.turns.append(Turn(offset: offset, start: at, last: at)) }
        }
        mine.otherSpoke = false
        mine.lastNewAt = at
        if counts(added) { other.otherSpoke = true }
    }

    /// The words `now` adds after the words it shares with `old`; none unless the text grew.
    private static func newWords(from old: String, to now: String) -> [String] {
        guard now.count > old.count else { return [] }
        let a = tokens(old), b = tokens(now)
        var same = 0
        while same < a.count, same < b.count, a[same] == b[same] { same += 1 }
        return Array(b.dropFirst(same))
    }

    /// The offset moved back to the whitespace before the word it falls in (it stays if it is on whitespace).
    private static func wordStart(_ s: String, at offset: Int) -> Int {
        let chars = Array(s)
        var i = min(offset, chars.count)
        while i > 0, i < chars.count, !chars[i].isWhitespace { i -= 1 }
        return i
    }

    /// The echo window: a Them line counts for Me words heard from `from` to `to` (seconds) when it started at most
    /// 2 s after them and was last updated at most 2 s before them, so a long caller turn still going counts.
    private static func overlaps(_ them: Line, from: Double, to: Double) -> Bool {
        them.start <= to + 2 && them.end >= from - 2
    }

    /// At least 60% of `words` are in `heard`.
    private static func mostlyIn(_ words: [String], _ heard: Set<String>) -> Bool {
        guard !words.isEmpty else { return false }
        return Double(words.filter { heard.contains($0) }.count) >= 0.6 * Double(words.count)
    }

    /// Forget what the mic heard and ignore it from now on (the user switched to the caller icon).
    public mutating func dropMe() {
        meDropped = true
        me = Stream()
        them.otherSpoke = false
    }

    /// The labelled lines, `Them: ...` and `Me: ...`, oldest first; a speaker's adjacent lines are joined.
    public var text: String {
        let themLines = lines(for: them, label: "Them")
        let kept = (themLines + lines(for: me, label: "Me").filter { !Self.isEcho($0, of: themLines) })
            .sorted { $0.start < $1.start }
        var merged: [Line] = []
        for line in kept {
            if let last = merged.last, last.label == line.label {
                merged[merged.count - 1].words += " " + line.words
            } else {
                merged.append(line)
            }
        }
        return merged.map { "\($0.label): \($0.words)" }.joined(separator: "\n")
    }

    /// Any words survived (an echo of the caller does not count as the presenter speaking).
    public var hasWords: Bool { !text.isEmpty }

    /// The caller said something.
    public var heardCall: Bool { Self.hasWords(them.running) }

    // MARK: - Private

    private struct Line { var label: String; var words: String; var start: Double; var end: Double }

    private func lines(for stream: Stream, label: String) -> [Line] {
        let chars = Array(stream.running)
        return stream.turns.indices.compactMap { i in
            let from = min(stream.turns[i].offset, chars.count)
            let to = i + 1 < stream.turns.count ? min(stream.turns[i + 1].offset, chars.count) : chars.count
            let words = String(chars[from..<max(from, to)]).trimmingCharacters(in: .whitespacesAndNewlines)
            return words.isEmpty ? nil : Line(label: label, words: words, start: stream.turns[i].start, end: stream.turns[i].last)
        }
    }

    private static func hasWords(_ s: String) -> Bool {
        !s.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// Lower-cased letters and digits only, split on everything else.
    private static func tokens(_ s: String) -> [String] {
        s.lowercased().split { !($0.isLetter || $0.isNumber) }.map(String.init)
    }

    /// At least 60% of the mic line's words appear in Them lines inside its echo window.
    private static func isEcho(_ me: Line, of them: [Line]) -> Bool {
        var heard = Set<String>()
        for line in them where overlaps(line, from: me.start, to: me.end) { heard.formUnion(tokens(line.words)) }
        return mostlyIn(tokens(me.words), heard)
    }
}

/// One speaker's words for Ask, for the whole time Ask listens. The recogniser reports its running text (finalized
/// plus volatile); when it starts a new transcript (a restart), what it had said stays in front. So the text only
/// ever changes after the words already kept, and AskTranscript's turn offsets stay valid.
public struct AskRunning: Sendable {
    private var kept = ""
    private var current = ""

    public init() {}

    public var text: String { kept.isEmpty ? current : current.isEmpty ? kept : kept + " " + current }

    /// The current recogniser run's whole running text.
    public mutating func update(_ running: String) {
        current = running.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// The recogniser starts a new transcript: keep everything it said so far.
    public mutating func restart() {
        kept = text
        current = ""
    }
}
