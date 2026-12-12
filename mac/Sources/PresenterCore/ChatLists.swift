import Foundation

/// The chats Settings offers to continue: what each assistant keeps, as `[ChatRef]`, newest first. Pure (lines or
/// rows in, chats out); the app reads the files and the database.
public enum ChatLists {
    /// How many chats the picker lists, and how long a title may be.
    public static let limit = 25
    public static let titleLength = 60
    static let untitled = "Untitled chat"
    /// A date before this is an unset one (Antigravity writes year 1 for a chat that never ran).
    static let earliest = Date(timeIntervalSince1970: 946_684_800)

    // MARK: Claude

    /// One Claude chat from the start and the end of its `.jsonl` file (at most the first and last 64 KB). The title is
    /// the last `custom-title` or `summary` line (the end of the file wins), else the first real user message, else
    /// "Untitled chat"; a file with no user message and no title is not a chat to continue (nil). The folder is the
    /// first `cwd`. A line cut short, as the tail starts in the middle of one, is skipped.
    public static func claude(id: String, updated: Date, head: String, tail: String) -> ChatRef? {
        var named: String?
        var firstMessage: String?
        var sawUser = false
        for object in objects(head) + objects(tail) {
            switch object["type"] as? String {
            case "custom-title": if let t = clean(object["customTitle"] as? String) { named = t }
            case "summary": if let t = clean(object["summary"] as? String) { named = t }
            case "user":
                guard object["isSidechain"] as? Bool != true else { continue }
                sawUser = true
                guard firstMessage == nil, object["isMeta"] as? Bool != true,
                      let text = userText(object), !text.hasPrefix("<") else { continue }
                firstMessage = clean(text)
            default: continue
            }
        }
        guard named != nil || sawUser else { return nil }
        return ChatRef(id: id, title: named ?? firstMessage ?? untitled, updated: updated,
                       folder: ChatFolder.firstCwd(inHead: head))
    }

    /// The text of a user line: the message's content when it is a string, else its first text block.
    static func userText(_ object: [String: Any]) -> String? {
        guard let content = (object["message"] as? [String: Any])?["content"] else { return nil }
        if let text = content as? String { return text.trimmingCharacters(in: .whitespacesAndNewlines) }
        for block in content as? [[String: Any]] ?? [] where block["type"] as? String == "text" {
            if let text = block["text"] as? String { return text.trimmingCharacters(in: .whitespacesAndNewlines) }
        }
        return nil
    }

    // MARK: Codex

    /// The lines of `~/.codex/session_index.jsonl` (`{"id","thread_name","updated_at"}`). An id may repeat: the last
    /// line wins. Lines that are not whole, or have no id or no date, are skipped.
    public static func codex(lines: [String]) -> [ChatRef] {
        var byId: [String: ChatRef] = [:]
        for line in lines {
            guard let object = object(line), let id = object["id"] as? String, !id.isEmpty,
                  let updated = (object["updated_at"] as? String).flatMap(date) else { continue }
            byId[id] = ChatRef(id: id, title: clean(object["thread_name"] as? String) ?? untitled, updated: updated, folder: nil)
        }
        return newest(Array(byId.values))
    }

    // MARK: Antigravity

    /// A row of `conversation_summaries` (only the columns used). `lastModified` is the stored text.
    public struct AntigravityRow: Equatable, Sendable {
        public var id: String, title: String, preview: String, lastModified: String, parent: String, depth: Int

        public init(id: String, title: String, preview: String, lastModified: String, parent: String, depth: Int) {
            self.id = id; self.title = title; self.preview = preview
            self.lastModified = lastModified; self.parent = parent; self.depth = depth
        }
    }

    /// Title, else the start of the preview, else "Untitled chat". Conversations an agent started inside another
    /// (a parent or a depth) and ones that never ran (unset date) are not chats to continue.
    public static func antigravity(rows: [AntigravityRow]) -> [ChatRef] {
        newest(rows.compactMap { row in
            guard !row.id.isEmpty, row.parent.isEmpty, row.depth == 0,
                  let updated = date(row.lastModified), updated > earliest else { return nil }
            return ChatRef(id: row.id, title: clean(row.title) ?? clean(row.preview) ?? untitled, updated: updated, folder: nil)
        })
    }

    // MARK: shared

    /// Newest first, at most `limit`.
    public static func newest(_ refs: [ChatRef]) -> [ChatRef] {
        Array(refs.sorted { $0.updated != $1.updated ? $0.updated > $1.updated : $0.id < $1.id }.prefix(limit))
    }

    /// One line, whitespace collapsed, cut to 60 characters; nil when nothing is left.
    static func clean(_ text: String?) -> String? {
        guard let text else { return nil }
        let one = text.split(whereSeparator: \.isWhitespace).joined(separator: " ")
        let cut = String(one.prefix(titleLength)).trimmingCharacters(in: .whitespaces)
        return cut.isEmpty ? nil : cut
    }

    /// "2026-12-12 14:44:35.8526+00:00" (SQLite) or "2026-12-03T20:30:31.455832Z" (ISO), fractions and offsets optional.
    public static func date(_ text: String) -> Date? {
        var s = text.trimmingCharacters(in: .whitespaces)
        guard s.count >= 19 else { return nil }
        let space = s.index(s.startIndex, offsetBy: 10)
        if s[space] == " " { s.replaceSubrange(space...space, with: "T") }
        var fraction = 0.0
        if let dot = s.firstIndex(of: "."), let end = s[s.index(after: dot)...].firstIndex(where: { !$0.isNumber }) {
            fraction = Double("0" + s[dot..<end]) ?? 0
            s.removeSubrange(dot..<end)
        }
        let parser = ISO8601DateFormatter()
        parser.formatOptions = [.withInternetDateTime]
        return parser.date(from: s).map { $0.addingTimeInterval(fraction) }
    }

    /// "Launch plan, 12 Dec": how a chat reads in the picker.
    public static func label(_ ref: ChatRef, timeZone: TimeZone = .current) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = timeZone
        f.dateFormat = "d MMM"
        return "\(ref.title), \(f.string(from: ref.updated))"
    }

    /// What the picker lists: the recent chats, and the stored one first when it has fallen off the list.
    public static func choices(recent: [ChatRef], stored: ChatRef?) -> [ChatRef] {
        guard let stored, !recent.contains(where: { $0.id == stored.id }) else { return recent }
        return [stored] + recent
    }

    /// A Claude chat that Cueline's own "Check connection" made: it ran in the ask folder and is not a saved call
    /// (those are named "Cueline call, ..."). Not shown in the picker. (Claude's check is never saved, so this only
    /// guards against one left by another build.)
    public static func isCuelineCheck(_ ref: ChatRef, askFolder: String) -> Bool {
        guard let folder = ref.folder else { return false }
        let same = URL(fileURLWithPath: folder).standardizedFileURL.path == URL(fileURLWithPath: askFolder).standardizedFileURL.path
        return same && !ref.title.hasPrefix("Cueline call")
    }

    private static func object(_ line: String) -> [String: Any]? {
        guard let data = line.data(using: .utf8) else { return nil }
        return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
    }

    private static func objects(_ text: String) -> [[String: Any]] {
        text.split(whereSeparator: \.isNewline).compactMap { object(String($0)) }
    }
}
