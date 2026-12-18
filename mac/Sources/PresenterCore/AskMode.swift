import Foundation

/// What kind of call the presenter is on. A mode adds a few plain sentences to the rules Ask sends, so the answers
/// lean the right way. General adds nothing, so Ask behaves as it always did. The raw value is what Settings stores.
public enum AskMode: String, CaseIterable, Codable, Sendable {
    case general, sales, demo, interview, support

    /// The name in Settings.
    public var displayName: String {
        switch self {
        case .general: return "General"
        case .sales: return "Sales"
        case .demo: return "Demo"
        case .interview: return "Interview"
        case .support: return "Support"
        }
    }

    /// What the assistant is told about this kind of call. Empty for General. No dashes, like all prompt text.
    public var instructions: String {
        switch self {
        case .general:
            return ""
        case .sales:
            return "Focus on value and the customer's needs, and handle objections calmly."
        case .demo:
            return "Explain features simply and suggest what to show next."
        case .interview:
            return "Answer as a candidate would, with clear examples."
        case .support:
            return "Be patient, give clear fix steps, and confirm understanding."
        }
    }
}
