import Foundation

/// The chat of the current call, as Settings shows it ("open this call later").
public struct CallChat: Equatable, Sendable {
    public var assistant: Assistant
    public var id: String
    /// Claude only: the folder the chat runs in, when it is not the ask folder.
    public var folder: String?

    public init(assistant: Assistant, id: String, folder: String?) {
        self.assistant = assistant; self.id = id; self.folder = folder
    }

    /// The command to type in Terminal to open this call's chat later.
    public func openLater(askFolder: String) -> String {
        ChatPlan.openLaterCommand(assistant: assistant, id: id, folder: folder, askFolder: askFolder)
    }
}

/// Which chat the current call is in. A call starts at app launch and when another script is loaded (`reset`), and
/// starts over when the assistant, the picked chat, the save switch or the copy-or-itself choice changes. Pure: the app passes the settings and
/// what each Ask reported.
public struct CallChats: Sendable {
    struct Config: Equatable, Sendable {
        var assistant: Assistant
        var pickedId: String?
        var save: Bool
        var inPlace: Bool
    }

    private var config: Config?
    private var asking: Config?
    private var epoch = 0
    private var asked = 0
    private var chat: CallChat?

    public init() {}

    /// A new call (another script was loaded).
    public mutating func reset() {
        epoch += 1
        config = nil
        chat = nil
    }

    /// What the next Ask does about chats. Starts the call over first if the settings differ from the call's.
    public mutating func plan(assistant: Assistant, picked: ChatRef?, save: Bool, inPlace: Bool,
                              folderExists: (String) -> Bool, now: Date) -> ChatPlan {
        let wanted = Config(assistant: assistant, pickedId: picked?.id, save: save, inPlace: inPlace)
        if config != wanted { config = wanted; chat = nil }
        asking = wanted
        asked = epoch
        // Only Antigravity, and a picked chat continued in place, keep a chat they were not told to save.
        let known = chat?.assistant == assistant ? chat?.id : nil
        return ChatPlan.make(assistant: assistant, callChat: known, picked: picked, save: save, inPlace: inPlace,
                             folderExists: folderExists, now: now)
    }

    /// The Ask that `plan` made has ended as `outcome`; `session` is the chat's id it reported. Only a whole answer
    /// (`.done`) makes it the call's chat, and only when the chat is kept: saving, Antigravity, which keeps every
    /// chat, or a picked chat continued in place. A cut-off, failed or cancelled Ask never records one, and nothing counts if the call was reset or
    /// started over since the plan was made. A fork that reports the id it was forked from is not recorded: the next
    /// Ask would continue the user's own chat instead of forking it again.
    public mutating func finished(_ outcome: AskAnswer.Outcome, session: String?, plan: ChatPlan) {
        guard case .done = outcome, let session, !session.isEmpty, asked == epoch, let c = asking, c == config,
              c.save || c.assistant == .antigravity || (c.inPlace && c.pickedId != nil), !(plan.fork && session == plan.continueId) else { return }
        chat = CallChat(assistant: c.assistant, id: session, folder: plan.folder)
    }

    /// The call's chat, if the settings are still the ones it started with.
    public func current(assistant: Assistant, pickedId: String?, save: Bool, inPlace: Bool) -> CallChat? {
        config == Config(assistant: assistant, pickedId: pickedId, save: save, inPlace: inPlace) ? chat : nil
    }
}
