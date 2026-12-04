import Foundation

public enum Speaker: Sendable { case them, me }

/// The two on-device transcripts of a call, woven into labelled lines in time order.
///
/// Each speaker's recogniser reports its whole running transcript so far (finalised words plus a
/// volatile tail that may be revised). A speaker's words are cut into turns: a new turn starts when
/// the other speaker has said something since that speaker's last update.
public struct AskTranscript: Sendable {
    private struct Turn { var offset: Int; var start: Double }
    private struct Stream {
        var running = ""
        var turns: [Turn] = []
        /// The other speaker said something since this speaker's last update.
        var otherSpoke = false
    }

    private var them = Stream()
    private var me = Stream()
    private var meDropped = false

    public init() {}

    /// `running` is that speaker's whole transcript so far, at time `at` (seconds).
    public mutating func update(_ who: Speaker, running: String, at: Double) {
        switch who {
        case .them: Self.apply(&them, other: &me, running, at)
        case .me: if !meDropped { Self.apply(&me, other: &them, running, at) }
        }
    }

    private static func apply(_ mine: inout Stream, other: inout Stream, _ running: String, _ at: Double) {
        let before = mine.running.count
        if mine.turns.isEmpty {
            if hasWords(running) { mine.turns = [Turn(offset: 0, start: at)] }
        } else if mine.otherSpoke && running.count > before && hasWords(String(running.dropFirst(before))) {
            mine.turns.append(Turn(offset: before, start: at))
            mine.otherSpoke = false
        }
        mine.running = running
        if hasWords(running) { other.otherSpoke = true }
    }

    /// Forget what the mic heard and ignore it from now on (the user switched to the caller icon).
    public mutating func dropMe() {
        meDropped = true
        me = Stream()
        them.otherSpoke = false
    }

    /// The labelled lines, `Them: ...` and `Me: ...`, oldest first.
    public var text: String {
        let all = lines(for: them, label: "Them") + lines(for: me, label: "Me")
        let themLines = all.filter { $0.label == "Them" }
        return all
            .filter { line in
                guard line.label == "Me" else { return true }
                return !Self.isEcho(line, of: themLines)
            }
            .sorted { $0.start < $1.start }
            .map { "\($0.label): \($0.words)" }
            .joined(separator: "\n")
    }

    /// Any words survived (an echo of the caller does not count as the presenter speaking).
    public var hasWords: Bool { !text.isEmpty }

    /// The caller said something.
    public var heardCall: Bool { Self.hasWords(them.running) }

    // MARK: - Private

    private struct Line { var label: String; var words: String; var start: Double }

    private func lines(for stream: Stream, label: String) -> [Line] {
        let chars = Array(stream.running)
        return stream.turns.indices.compactMap { i in
            let from = min(stream.turns[i].offset, chars.count)
            let to = i + 1 < stream.turns.count ? min(stream.turns[i + 1].offset, chars.count) : chars.count
            let words = String(chars[from..<max(from, to)]).trimmingCharacters(in: .whitespacesAndNewlines)
            return words.isEmpty ? nil : Line(label: label, words: words, start: stream.turns[i].start)
        }
    }

    private static func hasWords(_ s: String) -> Bool {
        !s.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// Lower-cased letters and digits only, split on everything else.
    private static func tokens(_ s: String) -> [String] {
        s.lowercased().split { !($0.isLetter || $0.isNumber) }.map(String.init)
    }

    /// At least 60% of the mic line's words appear in Them lines that started within 2 s of it.
    private static func isEcho(_ me: Line, of them: [Line]) -> Bool {
        let mine = tokens(me.words)
        guard !mine.isEmpty else { return false }
        var heard = Set<String>()
        for line in them where abs(line.start - me.start) <= 2 { heard.formUnion(tokens(line.words)) }
        let matching = mine.filter { heard.contains($0) }.count
        return Double(matching) >= 0.6 * Double(mine.count)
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
