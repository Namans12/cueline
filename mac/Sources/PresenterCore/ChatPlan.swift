import Foundation

/// A chat the user can pick to continue, as the assistant lists it.
public struct ChatRef: Codable, Equatable, Sendable {
    public var id: String
    public var title: String
    public var updated: Date
    /// The folder the chat ran in (Claude only), so `claude --resume` can find it.
    public var folder: String?

    public init(id: String, title: String, updated: Date, folder: String?) {
        self.id = id; self.title = title; self.updated = updated; self.folder = folder
    }
}

/// What one Ask does about chats. Pure: the app reads files and passes the answers in.
public struct ChatPlan: Equatable, Sendable {
    /// The chat to continue (or to fork, when `fork`; Codex only); nil starts a new chat.
    public var continueId: String?
    public var fork: Bool
    /// Keep the chat (otherwise Claude and Codex are told not to save it).
    public var save: Bool
    /// Claude only: the name of a chat this Ask creates and keeps.
    public var name: String?
    /// Claude only: the folder to run in (the picked chat's own); nil means the ask folder.
    public var folder: String?
    /// Whether this call's earlier questions and answers must be sent again (the chat does not hold them).
    public var includeEarlier: Bool
    /// Claude only: the picked chat whose recent conversation goes into the prompt as text. This Ask starts a new
    /// chat instead of forking that one: a fork replays the chat's stored tool lists, and then the model writes tool
    /// calls out as text.
    public var excerptOf: String?

    /// A plain Ask: a new chat that is not kept, with earlier Asks sent again. What Ask did before chats existed.
    public static let plain = ChatPlan(continueId: nil, fork: false, save: false, name: nil, folder: nil, includeEarlier: true, excerptOf: nil)

    public init(continueId: String?, fork: Bool, save: Bool, name: String?, folder: String?, includeEarlier: Bool,
                excerptOf: String?) {
        self.continueId = continueId; self.fork = fork; self.save = save
        self.name = name; self.folder = folder; self.includeEarlier = includeEarlier; self.excerptOf = excerptOf
    }

    /// `callChat` is this call's own chat, once its first Ask reported an id (kept only when saving, except for
    /// Antigravity, which keeps every chat: for it the caller passes the id whatever the switch, and the picked
    /// chat's id once the call has added an Ask to it). `inPlace` continues a picked chat itself instead of a copy of
    /// it (Antigravity always does); that chat is the user's own, so it is kept and never renamed, whatever `save` says.
    public static func make(assistant: Assistant, callChat: String?, picked: ChatRef?, save: Bool, inPlace: Bool,
                            folderExists: (String) -> Bool, now: Date) -> ChatPlan {
        // Only a Claude chat continued in place is the user's own chat, and `claude --resume` finds that only from the
        // chat's own folder. A copy is a new chat made in the ask folder, so it and its later Asks run there.
        var folder: String?
        if assistant == .claude, inPlace, let path = picked?.folder, !path.isEmpty, folderExists(path) { folder = path }

        // Claude or Codex adding to the picked chat itself: that chat keeps the new turns whatever the switch.
        let inPlacePick = inPlace && picked != nil && assistant != .antigravity
        let keep = save || inPlacePick
        // Antigravity keeps every chat whatever the switch, so once the call has its conversation it stays in it.
        if let call = callChat, keep || assistant == .antigravity {
            return ChatPlan(continueId: call, fork: false, save: keep, name: nil, folder: folder, includeEarlier: false, excerptOf: nil)
        }
        if let picked {
            // A Claude copy is a new chat given the picked chat's recent conversation as text, not a fork of it.
            if assistant == .claude, !inPlace {
                return ChatPlan(continueId: nil, fork: false, save: keep, name: keep ? Self.name(assistant, now) : nil,
                                folder: nil, includeEarlier: true, excerptOf: picked.id)
            }
            let fork = assistant != .antigravity && !inPlace
            let earlier = fork || callChat == nil
            return ChatPlan(continueId: picked.id, fork: fork, save: keep,
                            name: keep && fork ? Self.name(assistant, now) : nil, folder: folder, includeEarlier: earlier,
                            excerptOf: nil)
        }
        return ChatPlan(continueId: nil, fork: false, save: save, name: save ? Self.name(assistant, now) : nil,
                        folder: nil, includeEarlier: true, excerptOf: nil)
    }

    /// The plan for an Ask that carries a screen picture. A picture must never be written into a chat that is kept, and
    /// the Ask is never the call's chat, so it is never saved or named and never continues a chat. When the presenter
    /// picked a chat (`picked`: its id for this assistant), the Ask is an unsaved copy that still knows that chat, so
    /// "pick one and every Ask sees its history" holds: Claude gets the chat's recent conversation as text (as for any
    /// Claude copy), Codex forks it, and a Codex fork with no save (`--ephemeral`) writes no chat file and keeps no
    /// copy of the picture (checked with a real run). With no picked chat it is a plain Ask with the call's earlier
    /// exchanges sent as text. Antigravity takes no pictures, so it has no plan here. This holds whether the picked
    /// chat was being continued in place or copied, and on the call's first Ask or a later one.
    public func forScreen(assistant: Assistant, picked: String?) -> ChatPlan {
        guard let picked, !picked.isEmpty else { return .plain }
        switch assistant {
        case .claude:
            return ChatPlan(continueId: nil, fork: false, save: false, name: nil, folder: nil, includeEarlier: true, excerptOf: picked)
        case .codex:
            return ChatPlan(continueId: picked, fork: true, save: false, name: nil, folder: nil, includeEarlier: true, excerptOf: nil)
        case .antigravity:
            return .plain
        }
    }

    /// "Cueline call, 12 Dec 14:05" for a chat Claude keeps; the others name their own chats.
    static func name(_ assistant: Assistant, _ now: Date) -> String? {
        guard assistant == .claude else { return nil }
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = .current
        f.dateFormat = "d MMM HH:mm"
        return "Cueline call, " + f.string(from: now)
    }

    /// The folder in single quotes, where nothing is special (not a quote, `$` or a backtick); a `'` in it is written `'\''`.
    static func shellQuoted(_ path: String) -> String {
        "'" + path.replacingOccurrences(of: "'", with: "'\\''") + "'"
    }

    /// The command to type in Terminal to open this call's chat later.
    public static func openLaterCommand(assistant: Assistant, id: String, folder: String?, askFolder: String) -> String {
        switch assistant {
        case .claude: return "cd \(shellQuoted(folder ?? askFolder)) && claude --resume \(id)"
        case .codex: return "codex resume \(id)"
        case .antigravity: return "agy --conversation \(id)"
        }
    }
}
