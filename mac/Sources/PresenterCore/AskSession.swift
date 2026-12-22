import Foundation

/// What Ask paused for one Ask session: voice listening or steady playing, remembered at the first pause.
/// Pausing is never a toggle: only what runs is paused, and resuming gives back exactly that, so a strip that
/// was paused stays paused. The strip's state comes from the page's position messages (`observe`).
public struct AskPlayback: Equatable, Sendable {
    public enum Running: Equatable, Sendable { case voice, steady }

    private var voice = false
    private var playing = false
    private var active = false
    public private(set) var paused: Running?

    public init() {}

    /// The page's latest mode and whether it is moving (voice listening, or steady playing).
    public mutating func observe(voice: Bool, playing: Bool) {
        self.voice = voice
        self.playing = playing
    }

    /// What runs now, if anything.
    public var running: Running? { playing ? (voice ? .voice : .steady) : nil }

    /// Ask paused something that ran (so a close should resume it).
    public var wasRunning: Bool { paused != nil }

    /// The first pause of a session remembers what runs and gives it, to be paused now. Later pauses change nothing.
    public mutating func pause() -> Running? {
        guard !active else { return nil }
        active = true
        paused = running
        return paused
    }

    /// What to play again (nil: nothing), and the session ends. Only in the mode that was paused: voice is never
    /// played back into steady pace, or steady into voice, if the user changed mode while Ask held the strip.
    public mutating func resume() -> Running? {
        defer { end() }
        guard let p = paused, (p == .voice) == voice else { return nil }
        return p
    }

    /// The page started again: what Ask had paused (it must come back as it was), and the session ends.
    public mutating func restart() -> Running? {
        defer { end() }
        return paused
    }

    /// The session ended with nothing to resume.
    public mutating func end() {
        active = false
        paused = nil
    }
}

/// The answer to the current question. Each question has an id; events from an older or closed question are
/// ignored, and nothing counts after the first done or failure. A failure after some text (the 30 s limit stopped a
/// slow answer) keeps the text, marked as cut off.
public struct AskAnswer: Sendable {
    public enum Outcome: Equatable, Sendable { case ignore, text(String), done(String), cutOff(String), failed(String) }
    public static let cutOffMarker = " (cut off)"
    /// Shown when an answer was only a tool call written out as text.
    public static let toolCallMessage = "The assistant tried to use a tool, such as web search, which Ask turns off. Ask again."
    /// Added to `toolCallMessage` only when the chat Ask resumed is the user's own, which replays its tool lists.
    public static let toolCallAdvice = " If this chat keeps doing it, set Continue in to A copy of the chat in Settings."

    private var id = 0
    private var ended = true
    public private(set) var text = ""
    /// This question ended because the assistant wrote a tool call out as text (see `ToolCallText`): the caller must
    /// stop the assistant, which would otherwise keep going and burn tokens.
    public private(set) var stoppedToolCall = false

    public init() {}

    /// A new question: its id, for tagging its events.
    public mutating func begin() -> Int {
        id += 1
        ended = false
        text = ""
        stoppedToolCall = false
        return id
    }

    /// The question was closed, cancelled or replaced: any events still coming are ignored.
    public mutating func drop() {
        id += 1
        ended = true
    }

    public func isCurrent(_ question: Int) -> Bool { question == id && !ended }

    /// `.text` carries the whole answer so far.
    /// `assistant` names whose empty answer it was. A finished answer loses its trailing blank space (Antigravity
    /// ends with a newline), before it is shown and recorded.
    public mutating func take(_ event: ClaudeEvent, for question: Int, assistant: Assistant = .claude) -> Outcome {
        guard isCurrent(question) else { return .ignore }
        switch event {
        case .session:
            return .ignore   // the chat's id is for the app, not the card
        case .text(let t):
            text += t
            if let clean = ToolCallText.cleanPrefix(text) {
                // The answer so far is what came before the markup; anything after it never counts.
                ended = true
                stoppedToolCall = true
                text = clean
                return clean.isEmpty ? .failed(Self.toolCallMessage) : .done(clean)
            }
            // A trailing half-written tag (`<`, `<inv`) stays off the card until the next piece settles it.
            // Nothing to see yet is not an answer: the card stays on "thinking", where a failure can still be shown.
            let shown = String(text.dropLast(ToolCallText.heldBack(text)))
            return shown.allSatisfy(\.isWhitespace) ? .ignore : .text(shown)
        case .done:
            ended = true
            trimEnd()
            return text.isEmpty ? .failed("\(assistant.shortName) gave no answer") : .done(text)
        case .failed(let message):
            ended = true
            trimEnd()
            guard !text.isEmpty else { return .failed(message) }
            text += Self.cutOffMarker
            return .cutOff(text)
        }
    }
}

extension AskAnswer {
    fileprivate mutating func trimEnd() { while let last = text.last, last.isWhitespace { text.removeLast() } }
}

/// The questions and answers of this call, so a follow-up Ask can be understood. Kept only in memory: the last 5
/// answered exchanges, each as the card showed it, with the words heard for it. A failed, cancelled or nothing-heard
/// Ask adds nothing. The heard words are kept up to 8,000 characters in all, so a long call cannot grow a prompt
/// without end; the oldest words go first (cut by characters) and the question and answer stay.
public struct AskMemory: Sendable {
    public static let limit = 5
    public static let heardLimit = 8_000
    public private(set) var exchanges: [AskExchange] = []

    public init() {}

    /// `outcome` is how the answer ended: only a whole or cut-off answer is kept. `heard` is what this Ask heard;
    /// pass nothing when the Ask reused words an earlier exchange already holds (a chip on an answer card).
    public mutating func record(question: String, heard: String = "", _ outcome: AskAnswer.Outcome) {
        switch outcome {
        case .done(let answer), .cutOff(let answer):
            exchanges = Array((exchanges + [AskExchange(question: question, answer: answer, heard: heard)]).suffix(Self.limit))
            trimHeard()
        case .ignore, .text, .failed:
            break
        }
    }

    /// Another script was loaded: a new call.
    public mutating func clear() { exchanges = [] }

    /// The total of the heard words is at most `heardLimit` characters: the oldest words go first, so the oldest
    /// exchange's text is cut from its start to fit (or emptied, then the next one is cut), and the newest words stay.
    private mutating func trimHeard() {
        var excess = exchanges.reduce(0) { $0 + $1.heard.count } - Self.heardLimit
        var i = 0
        while excess > 0, i < exchanges.count {
            let n = exchanges[i].heard.count
            exchanges[i].heard = n <= excess ? "" : String(exchanges[i].heard.dropFirst(excess))
            excess -= min(n, excess)
            i += 1
        }
    }
}

/// The Ask key: one key down per physical press. Key auto-repeat sends more key downs while the key is held;
/// those must never restart the hold, so a key down while the key is already down is dropped. A key up that never
/// came (the keys were unregistered mid-press) does not swallow a later press: repeats arrive well within 2.5 s.
public struct AskKeyGate: Sendable {
    private var isDown = false
    private var last = 0.0
    public static let repeatGap = 2.5

    public init() {}

    /// True when this key down starts a press.
    public mutating func down(at t: Double) -> Bool {
        defer { last = t }
        if isDown, t - last < Self.repeatGap { return false }
        isDown = true
        return true
    }

    /// True when this key up ends a press.
    public mutating func up() -> Bool {
        guard isDown else { return false }
        isDown = false
        return true
    }
}

/// The question shown on the answer card: the caller's last line of what was sent, else its last line.
public enum AskQuestion {
    public static func pick(from transcript: String) -> String {
        let lines = transcript.split(separator: "\n").map(String.init)
        let line = lines.last { $0.hasPrefix("Them: ") } ?? lines.last ?? ""
        for label in ["Them: ", "Me: "] where line.hasPrefix(label) { return String(line.dropFirst(label.count)) }
        return line
    }
}
