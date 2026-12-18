import Foundation

/// The four one-tap prompts on the Ask card. Each is a ready-made instruction, so the presenter taps a chip
/// instead of waiting for a caller's question. The raw value is what the page posts, so it never changes.
public enum AskPreset: String, CaseIterable, Sendable {
    case say, followups, check, sumup

    /// The chip's text, and the question line on the answer card.
    public var label: String {
        switch self {
        case .say: return "What should I say?"
        case .followups: return "Follow-ups"
        case .check: return "Fact check"
        case .sumup: return "Sum up"
        }
    }

    /// What the assistant is asked to do, in plain English. Each fits the answer rules (short, or numbered steps).
    /// Fact check can only use what the model knows: the rules turn web search off, so it says so.
    public var instruction: String {
        switch self {
        case .say:
            return "Tell me what to say next, in at most 3 short sentences that I can say aloud. Use my script lines when they cover it."
        case .followups:
            return "Give me 3 short questions I could ask the caller next, as numbered steps, one short line each."
        case .check:
            return "Check the last claim made on the call. Say in a sentence or two whether it is right. "
                + "You cannot look anything up, so say so when you cannot tell."
        case .sumup:
            return "Sum up this call so far, from the earlier questions, answers and heard text, in at most 4 short numbered lines."
        }
    }
}

/// What the presenter asked Ask to do instead of answering the caller's last question. Today only a chip; a typed
/// follow-up is meant to join as one more case, which the two switches below then require handling.
public enum AskRequest: Equatable, Sendable {
    case preset(AskPreset)

    /// Shown as the question line of the answer card, and kept as the question in the call's memory.
    public var label: String {
        switch self {
        case .preset(let p): return p.label
        }
    }

    /// The sentence that goes into the prompt after "Asked for:".
    public var instruction: String {
        switch self {
        case .preset(let p): return p.instruction
        }
    }
}
