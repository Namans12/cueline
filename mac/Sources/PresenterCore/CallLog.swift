import Foundation

/// One answered Ask of the call, kept for the recap. `question` is what memory keeps (the caller's line, a chip's label
/// or the whole typed text); `heard` is all the words that Ask heard, empty when it reused words an earlier Ask holds.
public struct CallEntry: Equatable, Sendable {
    public var question: String
    public var heard: String
    public var answer: String
    public var at: Date

    public init(question: String, heard: String, answer: String, at: Date) {
        self.question = question
        self.heard = heard
        self.answer = answer
        self.at = at
    }

    /// How much of the log this entry uses.
    var size: Int { question.count + heard.count + answer.count }
}

/// What the whole call said so far, for the recap at its end: every answered Ask with all the words it heard, oldest
/// first. `AskMemory` keeps only 5 exchanges and 8,000 characters of heard words, because it feeds each next prompt;
/// this log is for the one recap, so it keeps more. It lives only in memory and is cleared when a new call starts. It is
/// capped at `limit` characters in all: the oldest entries go first, and a single entry that alone is over the cap loses the
/// start of its heard words.
public struct CallLog: Sendable {
    public static let limit = 60_000
    public private(set) var entries: [CallEntry] = []
    /// How many of the call's first Asks the cap pushed out, so the recap and its file can say they start later.
    public private(set) var dropped = 0

    public init() {}

    public var isEmpty: Bool { entries.isEmpty }

    /// Characters held, as the cap counts them.
    public var characters: Int { entries.reduce(0) { $0 + $1.size } }

    /// Like `AskMemory.record`: only a whole or cut-off answer is kept.
    public mutating func record(question: String, heard: String, _ outcome: AskAnswer.Outcome, at: Date = Date()) {
        switch outcome {
        case .done(let answer), .cutOff(let answer):
            entries.append(CallEntry(question: question, heard: heard, answer: answer, at: at))
            trim()
        case .ignore, .text, .failed:
            break
        }
    }

    /// A new call (or the recap is done).
    public mutating func clear() { entries = []; dropped = 0 }

    private mutating func trim() {
        while entries.count > 1, characters > Self.limit { entries.removeFirst(); dropped += 1 }
        guard characters > Self.limit, var only = entries.first else { return }
        // One Ask on its own is over the cap: keep its newest words and the question and answer whole.
        let room = max(0, Self.limit - only.question.count - only.answer.count)
        only.heard = String(only.heard.suffix(room))
        entries = [only]
    }
}
