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

/// What the presenter asked Ask to do instead of answering the caller's last question: a chip, or a follow-up the
/// presenter typed on the strip. Each case answers the switches below.
public enum AskRequest: Equatable, Sendable {
    case preset(AskPreset)
    /// A typed follow-up, already cleaned by `typedQuestion` (one line, trimmed, at most `typedLimit` characters).
    case typed(String)

    /// The most characters of a typed follow-up that are sent. The page's field also stops at 500, but counts UTF-16
    /// code units, so it never allows more than this keeps (with emoji it stops a little earlier).
    public static let typedLimit = 500
    /// About how many characters of a typed follow-up the card's question line shows; the rest is cut with an ellipsis.
    public static let typedShown = 80

    /// What the presenter typed -> the request to send, or nil when nothing is left once it is trimmed (Return in an
    /// empty field does nothing). Line breaks become spaces, so a pasted paragraph is still one question.
    public static func typedQuestion(_ raw: String) -> AskRequest? {
        let oneLine = raw.components(separatedBy: .newlines).joined(separator: " ")
        let text = String(oneLine.trimmingCharacters(in: .whitespacesAndNewlines).prefix(typedLimit))
            .trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty ? nil : .typed(text)
    }

    /// Shown as the question line of the answer card, and kept as the question in the call's history. A long typed
    /// question is cut for the card, which has room for a line or two.
    public var label: String {
        switch self {
        case .preset(let p): return p.label
        case .typed(let text):
            guard text.count > Self.typedShown else { return text }
            let cut = String(text.prefix(Self.typedShown - 1))
            return cut.replacingOccurrences(of: "\\s+$", with: "", options: .regularExpression) + "\u{2026}"
        }
    }

    /// Kept as the question in the call's memory, which later prompts read: a typed question whole, so a follow-up
    /// to it still has all of it.
    public var remembered: String {
        switch self {
        case .preset(let p): return p.label
        case .typed(let text): return text
        }
    }

    /// The sentence that goes into the prompt after "Asked for:". A typed question goes as the presenter typed it.
    public var instruction: String {
        switch self {
        case .preset(let p): return p.instruction
        case .typed(let text): return text
        }
    }
}
