import Foundation

/// One answered Ask of this call, as its card showed it. `question` is the caller's line or a chip's label. The recap
/// at the call's end is an entry too (`recap`), so the page can leave the chips off its card.
public struct AskHistoryEntry: Equatable, Sendable {
    public var question: String
    public var answer: String
    public var at: Date
    public var recap: Bool

    public init(question: String, answer: String, at: Date, recap: Bool = false) {
        self.question = question
        self.answer = answer
        self.at = at
        self.recap = recap
    }
}

/// The answers of this call that the presenter can page back to: the last 20, oldest first, kept only in memory and
/// cleared when a new call starts. It is separate from `AskMemory`, which feeds the next prompt (5 exchanges): this is
/// only for reading, so showing an old entry never sends or records anything. `viewing` is the entry a card shows
/// because of paging; nil means the card is the live one (or there is none).
public struct AskHistory: Sendable {
    public static let limit = 20
    public private(set) var entries: [AskHistoryEntry] = []
    public private(set) var viewing: Int?

    public init() {}

    public var count: Int { entries.count }
    public var isEmpty: Bool { entries.isEmpty }

    /// The entry a paged card shows.
    public var shown: AskHistoryEntry? { viewing.flatMap { entries.indices.contains($0) ? entries[$0] : nil } }

    /// Adds an answered Ask, or the recap. The oldest go when there are more than `limit`. Adding stops any viewing.
    public mutating func add(question: String, answer: String, at: Date = Date(), recap: Bool = false) {
        entries = Array((entries + [AskHistoryEntry(question: question, answer: answer, at: at, recap: recap)]).suffix(Self.limit))
        viewing = nil
    }

    /// Like `AskMemory.record`: only a whole or cut-off answer is kept.
    public mutating func record(question: String, _ outcome: AskAnswer.Outcome, at: Date = Date()) {
        switch outcome {
        case .done(let answer), .cutOff(let answer): add(question: question, answer: answer, at: at)
        case .ignore, .text, .failed: break
        }
    }

    /// A new call: nothing of the old one is kept.
    public mutating func clear() {
        entries = []
        viewing = nil
    }

    /// Shows the newest entry. False (and nothing changes) when there is none.
    public mutating func openNewest() -> Bool {
        guard !entries.isEmpty else { return false }
        viewing = entries.count - 1
        return true
    }

    /// Pages one entry older (`dir` below 0) or newer (above 0), never past either end. A card that is not paged is the
    /// newest answer, so the first step from it starts there. True when the card moved to another entry.
    public mutating func page(_ dir: Int) -> Bool {
        guard !entries.isEmpty, dir != 0 else { return false }
        let from = viewing ?? entries.count - 1
        let to = min(entries.count - 1, max(0, from + (dir < 0 ? -1 : 1)))
        guard to != from else { return false }
        viewing = to
        return true
    }

    /// The card is the live one again (or gone).
    public mutating func stopViewing() { viewing = nil }
}
