import Foundation
import PresenterCore

/// Which chat this call is in, for Ask: builds each Ask's chat plan from the settings, notes the chat id the Ask
/// reported, and keeps the chat once the Ask has answered.
@MainActor final class AskChats {
    /// Posted (on the main thread) when `current` changes through Ask itself: a first answer in a kept chat, or a new call.
    static let changed = Notification.Name("CuelineAskCallChatChanged")

    private let settings: () -> PresenterSettings
    private var calls = CallChats()
    private var session: String?
    private var shown: CallChat?
    /// The assistant and the plan of the Ask in flight.
    private(set) var assistant = Assistant.claude
    private(set) var plan = ChatPlan.plain

    init(settings: @escaping () -> PresenterSettings) { self.settings = settings }

    /// The plan for the next Ask, from the settings now.
    func begin() -> ChatPlan {
        let s = settings()
        assistant = s.askAssistant
        plan = calls.plan(assistant: s.askAssistant, picked: s.askChat(for: s.askAssistant), save: s.askSaveChats, inPlace: s.askChatInPlace,
                          folderExists: { FileManager.default.fileExists(atPath: $0) }, now: Date())
        session = nil
        return plan
    }

    /// The plan for the next Ask when it carries a screen picture (`ChatPlan.forScreen`): never saved, never the call's
    /// chat, and an unsaved copy of the presenter's picked chat when there is one.
    func beginForScreen() -> ChatPlan {
        let s = settings()
        plan = begin().forScreen(assistant: s.askAssistant, picked: s.askChat(for: s.askAssistant)?.id)
        return plan
    }

    /// The Ask in flight reported its chat's id.
    func reported(_ id: String) { session = id }

    /// The Ask in flight ended as `outcome`: only a whole answer keeps the chat.
    func finished(_ outcome: AskAnswer.Outcome) {
        calls.finished(outcome, session: session, plan: plan)
        notify()
    }

    /// Another script was loaded: a new call.
    func reset() {
        calls.reset()
        notify()
    }

    /// This call's chat, if Ask kept it (Claude and Codex when saving or continuing the picked chat itself, Antigravity always) and the settings are still
    /// the ones the call started with.
    var current: CallChat? {
        let s = settings()
        return calls.current(assistant: s.askAssistant, pickedId: s.askChat(for: s.askAssistant)?.id, save: s.askSaveChats, inPlace: s.askChatInPlace)
    }

    private func notify() {
        let now = current
        guard now != shown else { return }
        shown = now
        NotificationCenter.default.post(name: Self.changed, object: self)
    }
}
