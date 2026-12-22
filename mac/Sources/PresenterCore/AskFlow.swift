import Foundation

/// Who Ask listens to: the call only, or the call and the presenter's microphone.
public enum Hearing: String, Codable, Sendable { case caller, callerAndMe }

/// The Ask state machine: pure, so every rule is checked. The app feeds it events and carries out the effects.
/// A press is decided when the key comes up, so a hold of 0.8 s or more can cancel instead.
public struct AskFlow {
    public enum State: Equatable {
        case idle, listening(since: Double), thinking(since: Double), answer, error(String)
    }
    public enum Event {
        case keyDown(Double), keyUp(Double), pillClick(Double), tick(Double)
        case heardCall, heardAnything, sendable(Bool)
        case answerStarted, answerDone, failed(String)
        case close, cancel, pageRestarted
        /// A card from Claude Code (the plugin's show_on_strip): an answer with no question.
        case show
        /// A chip: while listening, stop and send now; on an answer or error card, send a new Ask without listening.
        /// `earlier` is true when words were heard earlier in this call (the last words heard) or memory holds an exchange.
        case requested(Double, earlier: Bool)
        /// The Type a follow-up key with no answer card up: a card that holds only the input opens, and pauses what runs, as
        /// a card does. On an answer or error card it changes nothing (the input opens on the card that is there).
        case typeCard
        /// A typed follow-up sent from an answer card: a new Ask without listening, like a chip. The typed text is always
        /// something to work from, so it never ends in the nothing heard error.
        case typed(Double)
        /// A screen Ask that cannot go (no Screen Recording permission, or no picture could be taken): the error card, in
        /// place of whatever was happening. Nothing is sent. Listening stops, and an answer still arriving is stopped.
        case screenFailed(String)
    }
    public enum Effect: Equatable {
        case startListening, stopListening, send, cancelAnswer, pausePlayback, resumePlayback, note(String)
        /// Keep listening: the listen that sent this Ask carries on for the rest of the call instead of stopping.
        case keepListening
    }

    /// Keep listening (plan ruling R6): `on` while it runs for this call, `hasWords` when the window a press would send
    /// has words. The app sets it just before each press; it has no effects of its own and adds no card state.
    public struct Live: Equatable, Sendable {
        public var on: Bool
        public var hasWords: Bool
        public init(on: Bool, hasWords: Bool) { self.on = on; self.hasWords = hasWords }
    }

    public static let holdToCancel = 0.8
    public static let listenLimit = 60.0
    public static let callNoteAfter = 10.0
    /// The error card when a chip is tapped and there is nothing to work from.
    public static let nothingHeardYet = "Nothing heard yet. Press Ask and let the caller speak first."

    public private(set) var state: State = .idle
    /// Seconds from the send to wait for an answer: the assistant's own limit (`Assistant.timeoutSeconds`), set at each send.
    public var answerLimit = Double(Assistant.claude.timeoutSeconds)
    public private(set) var live = Live(on: false, hasWords: false)
    /// The Keep listening switch is on: the send that ends a listen keeps the listener going (`.keepListening`).
    public var keepOnSend = false
    private var keyDownAt: Double?
    private var sendable = false
    private var heardCall = false
    private var callNoteShown = false

    public init() {}

    public mutating func setLive(on: Bool, hasWords: Bool) { live = Live(on: on, hasWords: hasWords) }

    /// `playbackWasRunning` is what the caller remembered when listening began; it only decides whether to resume.
    public mutating func handle(_ e: Event, playbackWasRunning: Bool) -> [Effect] {
        let resume: [Effect] = playbackWasRunning ? [.resumePlayback] : []
        switch e {
        case .keyDown(let t):
            keyDownAt = t
            return []
        case .keyUp(let t):
            guard let down = keyDownAt else { return [] }
            keyDownAt = nil
            // The small allowance keeps a hold of exactly 0.8 s from missing by floating-point rounding.
            if case .listening = state, t - down >= Self.holdToCancel - 1e-9 { return cancel(resume) }
            return press(t, from: down, resume)
        case .pillClick(let t):
            return press(t, from: t, resume)
        case .tick(let t):
            return tick(t, resume)
        case .heardCall:
            if case .listening = state { heardCall = true }
            return []
        case .heardAnything:
            if case .listening = state { sendable = true }
            return []
        case .sendable(let yes):
            if case .listening = state { sendable = yes }
            return []
        case .answerStarted, .answerDone:
            if case .thinking = state { state = .answer }
            return []
        case .failed(let message):
            if case .thinking = state { state = .error(message) }
            return []
        case .close:
            switch state {
            case .answer, .error: state = .idle; return resume
            default: return []
            }
        case .cancel:
            return cancel(resume)
        case .show, .typeCard:
            // Like an Ask: what runs pauses, and a close resumes it. It replaces a card; the app refuses it while Ask
            // listens or thinks, and it changes nothing then.
            switch state {
            case .idle: state = .answer; return [.pausePlayback]
            case .answer, .error: state = .answer; return []
            case .listening, .thinking: return []
            }
        case .requested(let t, let earlier):
            return requested(t, earlier: earlier)
        case .typed(let t):
            // As a chip on a card: a streaming answer stops first. The input is only ever open on a card.
            switch state {
            case .answer, .error: state = .thinking(since: t); return [.cancelAnswer, .send]
            case .idle, .listening, .thinking: return []
            }
        case .screenFailed(let message):
            let was = state
            state = .error(message)
            switch was {
            case .idle: return [.pausePlayback]   // an error card pauses what runs, as any card does; its close gives it back
            case .listening: return [.stopListening]
            case .thinking: return [.cancelAnswer]
            case .answer, .error: return []
            }
        case .pageRestarted:
            let was = state
            state = .idle
            switch was {
            case .listening: return [.stopListening]
            case .thinking: return [.cancelAnswer]
            default: return []
            }
        }
    }

    private mutating func beginListening(_ t: Double) {
        state = .listening(since: t)
        sendable = false; heardCall = false; callNoteShown = false
    }

    /// `t` is when the press ended (a send counts its 30 s from there); `start` is when it began (listening counts from there).
    private mutating func press(_ t: Double, from start: Double, _ resume: [Effect]) -> [Effect] {
        if live.on, !isListening { return livePress(t) }
        switch state {
        case .idle:
            beginListening(start)
            return [.pausePlayback, .startListening]
        case .listening:
            return finishListening(t, resume)
        case .thinking:
            beginListening(start)
            return [.cancelAnswer, .startListening]
        case .answer, .error:
            beginListening(start)
            return [.startListening]
        }
    }

    private var isListening: Bool {
        if case .listening = state { return true }
        return false
    }

    /// Keep listening is on: one press sends the window at once, with no listening card. A press while thinking asks
    /// again (the running answer stops), and a press on a card replaces it. An empty window sends nothing.
    private mutating func livePress(_ t: Double) -> [Effect] {
        guard live.hasWords else { return [.note(AskWindow.nothingHeard)] }
        let was = state
        state = .thinking(since: t)
        switch was {
        case .idle: return [.pausePlayback, .send]
        case .thinking, .answer, .error, .listening: return [.cancelAnswer, .send]   // a card's answer may still be arriving
        }
    }

    /// How a listen that sends ends: it stops, or with Keep listening on it carries on for the rest of the call.
    private var endOfListen: Effect { keepOnSend ? .keepListening : .stopListening }

    /// Stops listening: sends what was heard, or says nothing was heard and gives playback back.
    private mutating func finishListening(_ t: Double, _ resume: [Effect]) -> [Effect] {
        guard sendable else {
            state = .idle
            return [.stopListening, .note("Nothing heard")] + resume
        }
        state = .thinking(since: t)
        return [endOfListen, .send]
    }

    /// A chip. It needs something to work from: words from this listen, or `earlier`. With neither, an error card says so
    /// (playback stays held, as for any card, and the close gives it back). A chip while thinking or idle does nothing.
    private mutating func requested(_ t: Double, earlier: Bool) -> [Effect] {
        switch state {
        case .listening:
            guard sendable || earlier else { state = .error(Self.nothingHeardYet); return [.stopListening] }
            state = .thinking(since: t)
            return [endOfListen, .send]
        case .answer, .error:
            guard earlier else { state = .error(Self.nothingHeardYet); return [] }
            // An answer may still be streaming (its card is up from the first word): stop it before the new Ask, so two
            // assistant processes never write to one chat at once.
            state = .thinking(since: t)
            return [.cancelAnswer, .send]
        case .idle, .thinking:
            return []
        }
    }

    private mutating func cancel(_ resume: [Effect]) -> [Effect] {
        let was = state
        switch was {
        case .listening: state = .idle; return [.stopListening] + resume
        case .thinking: state = .idle; return [.cancelAnswer] + resume
        case .answer, .error: state = .idle; return resume
        case .idle: return []
        }
    }

    private mutating func tick(_ t: Double, _ resume: [Effect]) -> [Effect] {
        switch state {
        case .listening(let since):
            if t - since >= Self.listenLimit { return finishListening(t, resume) }
            if t - since >= Self.callNoteAfter, !heardCall, !callNoteShown {
                callNoteShown = true
                return [.note("Nothing from the call yet")]
            }
            return []
        case .thinking(let since):
            guard t - since >= answerLimit else { return [] }
            state = .error("No answer in \(Int(answerLimit)) s")
            return [.cancelAnswer]
        default:
            return []
        }
    }
}
