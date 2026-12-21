import Foundation

/// Keep listening (plan ruling R6): the whole call as heard, in memory only, so one press can answer from the last
/// 90 s and the recap can read the call. The listener cuts its running transcript into chunks in silence
/// (`ListenRotation`) and archives each chunk's lines here, so no update ever re-reads more than one chunk.
/// Times are seconds on one clock that only moves forward (the listener's uptime clock).
public struct CallTranscript: Sendable {
    public typealias Line = AskTranscript.TimedLine

    /// The most it keeps: 3 hours or 200,000 characters, the oldest whole lines dropped first.
    public static let maxAge = 3 * 3600.0
    public static let maxChars = 200_000

    public private(set) var lines: [Line] = []
    /// Characters of every archived line's words, kept as lines come and go so trimming never re-counts.
    public private(set) var chars = 0
    /// Lines were dropped by the caps: the start of the call is gone.
    public private(set) var trimmed = false

    public init() {}

    /// A chunk ends: its lines go on the end, in order. A speaker's line that runs on into the next chunk stays two
    /// lines here (the window picks lines by time); the text joins them.
    public mutating func archive(_ new: [Line]) {
        for line in new where !line.words.isEmpty {
            lines.append(line)
            chars += line.words.count
        }
    }

    /// Drops the oldest whole lines older than `maxAge` (by when they ended), then while over `maxChars`.
    public mutating func trim(now: Double, maxAge: Double = CallTranscript.maxAge, maxChars: Int = CallTranscript.maxChars) {
        var drop = 0
        var left = chars
        while drop < lines.count, now - lines[drop].end > maxAge || left > maxChars {
            left -= lines[drop].words.count
            drop += 1
        }
        guard drop > 0 else { return }
        lines.removeFirst(drop)
        chars = left
        trimmed = true
    }

    /// The text for one press: lines of the archive and of the chunk being heard now (`current`, its volatile tail
    /// included) that fall in the window `AskWindow.range` gives, capped at `cap` characters with the newest kept.
    public func window(current: [Line], now: Double, lastAskSentAt: Double?, cap: Int = AskWindow.cap) -> String {
        let r = AskWindow.range(now: now, lastAskSentAt: lastAskSentAt)
        // Newest first: only the end of the archive can be in the window, so this stops once lines began long before it
        // (a chunk is cut by 8,000 characters at the latest, so no line runs on for longer than that).
        var picked: [Line] = []
        for line in current.reversed() + lines.reversed() {
            if line.end < r.from { if line.start < r.from - Self.scanBack { break } else { continue } }
            guard r.since.map({ line.start >= $0 }) ?? true else { continue }
            picked.append(line)
        }
        return Self.capped(picked.reversed(), cap: cap).text
    }

    /// How far before the window the newest-first scan keeps looking for a long line that still reaches into it.
    static let scanBack = 900.0

    /// The whole call as text for the recap: archived and current lines, at most `budget` characters, newest kept and
    /// cut at a line start. When anything older is missing (cut here, or trimmed by the caps) the text says so first,
    /// and the note counts toward the budget.
    public func fullText(current: [Line], budget: Int) -> String {
        let all = lines + current
        let (text, whole) = Self.capped(all, cap: budget)
        guard !text.isEmpty else { return "" }
        guard trimmed || !whole else { return text }
        let note = Self.cutNote + "\n"
        let (kept, _) = Self.capped(all, cap: max(0, budget - note.count))
        return kept.isEmpty ? "" : note + kept
    }

    public static let cutNote = "(The start of the call is left out: it was too long to keep.)"

    /// Words were heard in this call (archived, or in `current`).
    public func hasWords(current: [Line]) -> Bool { !lines.isEmpty || current.contains { !$0.words.isEmpty } }

    /// The caller icon was chosen: what the microphone heard is forgotten.
    public mutating func dropMe() {
        lines.removeAll { $0.label == "Me" }
        chars = lines.reduce(0) { $0 + $1.words.count }
    }

    public mutating func clear() {
        lines = []
        chars = 0
        trimmed = false
    }

    /// Joined text of `lines`, at most `cap` characters: whole lines from the newest back, so the cut falls at a line
    /// start. A newest line that alone is over the cap keeps its end, from a word start. `whole`: nothing was left out.
    static func capped(_ lines: [Line], cap: Int) -> (text: String, whole: Bool) {
        var kept: [Line] = []
        var size = 0
        var whole = true
        for line in lines.reversed() where !line.words.isEmpty {
            let add = line.words.count + line.label.count + 3   // "Me: " and the new line; joining lines only shortens it
            if size + add > cap {
                if kept.isEmpty {
                    var tail = line
                    tail.words = Transcript.tail(line.words, limit: max(1, cap - line.label.count - 3))
                    kept.append(tail)
                }
                whole = false
                break
            }
            kept.append(line)
            size += add
        }
        return (AskTranscript.joined(kept.reversed()), whole)
    }
}

/// What one press sends while Keep listening is on: the last 90 s, but nothing that began more than 3 s before the
/// previous Ask was sent (that question is answered and in the call's memory), and never less than the last 15 s.
/// A line that overlaps the window comes whole. At most 4,000 characters, the newest kept.
public enum AskWindow {
    public static let seconds = 90.0
    public static let floor = 15.0
    public static let beforePrevious = 3.0
    public static let cap = 4_000
    public static let nothingHeard = "Nothing heard in the last 90 s"

    /// `from`: lines that ended before it are out. `since`: lines that began before it are out (the previous Ask's
    /// bound), or nil when the 90 s or the 15 s floor decides alone.
    public static func range(now: Double, lastAskSentAt: Double?) -> (from: Double, since: Double?) {
        let from = now - seconds
        guard let last = lastAskSentAt else { return (from, nil) }
        let since = last - beforePrevious
        guard since > from else { return (from, nil) }
        // The previous Ask was so recent that less than 15 s would be left: the last 15 s, whole lines.
        if now - since < floor { return (now - floor, nil) }
        return (from, since)
    }
}

/// When the listener cuts its running transcript into a new chunk: in a pause, once the chunk is 3 minutes old or
/// 2,500 characters long, or at 8,000 characters even mid-sentence, so one update never re-reads more than that.
public enum ListenRotation {
    public static let age = 180.0
    public static let chars = 2_500
    public static let silence = 1.5
    public static let forced = 8_000

    public static func shouldRotate(chunkAge: Double, chunkChars: Int, silentFor: Double) -> Bool {
        guard chunkChars > 0 else { return false }   // nothing heard: nothing to bound
        if chunkChars >= forced { return true }
        return (chunkAge >= age || chunkChars >= chars) && silentFor >= silence
    }
}
