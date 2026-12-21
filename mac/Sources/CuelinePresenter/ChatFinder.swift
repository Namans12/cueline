import Foundation
import PresenterCore
import SQLite3

/// Lists the user's recent chats for the picker in Settings. Reads only (the stores are opened read-only), off the main
/// thread, once when Settings opens and when the assistant changes. Nothing is sent anywhere, and a store that is
/// missing or cannot be read gives an empty list. The parsing is `ChatLists`; this reads the files and the database.
enum ChatFinder {
    static func recent(_ assistant: Assistant, home: String = NSHomeDirectory()) async -> [ChatRef] {
        await Task.detached(priority: .utility) { list(assistant, home: home) }.value
    }

    /// For `--chat-list-check`: how many chats each assistant lists. Prints counts, never titles.
    static func printCounts() async {
        for a in Assistant.allCases {
            let start = Date()
            let list = await recent(a)
            let ms = Int(Date().timeIntervalSince(start) * 1000)
            let sorted = zip(list, list.dropFirst()).allSatisfy { $0.updated >= $1.updated }
            print("\(a.rawValue): \(list.count) chats, \(list.filter { $0.folder != nil }.count) with a folder, "
                  + "\(list.filter { $0.title == "Untitled chat" }.count) untitled, newest first \(sorted), \(ms) ms")
        }
    }

    static func list(_ assistant: Assistant, home: String) -> [ChatRef] {
        switch assistant {
        case .claude: return claude(home: home)
        case .codex: return codex(home: home)
        case .antigravity: return antigravity(home: home)
        }
    }

    // MARK: Claude: ~/.claude/projects/<folder>/<id>.jsonl

    /// Only the first and last 64 KB of a file are read. Newest files first, until 25 chats are found (a file with no
    /// user message is not a chat), looking at no more than 150 files.
    static func claude(home: String) -> [ChatRef] {
        let root = URL(fileURLWithPath: "\(home)/.claude/projects")
        let fm = FileManager.default
        var files: [(url: URL, date: Date)] = []
        for folder in (try? fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)) ?? [] {
            let keys: [URLResourceKey] = [.contentModificationDateKey, .isRegularFileKey]
            for file in (try? fm.contentsOfDirectory(at: folder, includingPropertiesForKeys: keys)) ?? []
            where file.pathExtension == "jsonl" {
                let values = try? file.resourceValues(forKeys: Set(keys))
                if values?.isRegularFile == true, let date = values?.contentModificationDate { files.append((file, date)) }
            }
        }
        files.sort { $0.date > $1.date }
        let askFolder = ClaudeLaunch.askFolderPath(home: home)
        var out: [ChatRef] = []
        for file in files.prefix(150) {
            guard let (head, tail) = ends(of: file.url),
                  let ref = ChatLists.claude(id: file.url.deletingPathExtension().lastPathComponent,
                                             updated: file.date, head: head, tail: tail),
                  !ChatLists.isCuelineCheck(ref, askFolder: askFolder) else { continue }
            out.append(ref)
            if out.count == ChatLists.limit { break }
        }
        return out
    }

    /// The first and the last 64 KB of the file as text (the tail is empty when the head already has the whole file).
    private static func ends(of url: URL) -> (head: String, tail: String)? {
        guard let file = try? FileHandle(forReadingFrom: url) else { return nil }
        defer { try? file.close() }
        let size = 64 * 1024
        guard let head = try? file.read(upToCount: size) else { return nil }
        var tail = Data()
        if head.count == size, let end = try? file.seekToEnd(), end > UInt64(size) {
            try? file.seek(toOffset: max(UInt64(size), end - UInt64(size)))
            tail = (try? file.readToEnd()) ?? Data()
        }
        return (String(decoding: head, as: UTF8.self), String(decoding: tail, as: UTF8.self))
    }

    // MARK: Codex: ~/.codex/session_index.jsonl

    static func codex(home: String) -> [ChatRef] {
        guard let data = FileManager.default.contents(atPath: "\(home)/.codex/session_index.jsonl") else { return [] }
        return ChatLists.codex(lines: String(decoding: data, as: UTF8.self).split(whereSeparator: \.isNewline).map(String.init))
    }

    // MARK: Antigravity: ~/.gemini/antigravity-cli/conversation_summaries.db

    static func antigravity(home: String) -> [ChatRef] {
        let path = "\(home)/.gemini/antigravity-cli/conversation_summaries.db"
        guard FileManager.default.fileExists(atPath: path) else { return [] }
        // Read-only first. If that cannot be opened or read (a write-ahead database in a folder we may not write to),
        // open it as an unchanging file, which touches nothing.
        let immutable = URL(fileURLWithPath: path).absoluteString + "?immutable=1"
        for (target, flags) in [(path, SQLITE_OPEN_READONLY),
                                (immutable, SQLITE_OPEN_READONLY | SQLITE_OPEN_URI)] {
            if let rows = rows(target, flags: flags) { return ChatLists.antigravity(rows: rows) }
        }
        return []
    }

    private static func rows(_ target: String, flags: Int32) -> [ChatLists.AntigravityRow]? {
        var db: OpaquePointer?
        guard sqlite3_open_v2(target, &db, flags, nil) == SQLITE_OK else { sqlite3_close(db); return nil }
        defer { sqlite3_close(db) }
        sqlite3_busy_timeout(db, 500)
        let sql = """
            SELECT conversation_id, substr(title, 1, 200), substr(preview, 1, 200), last_modified_time,
                   parent_conversation_id, nesting_depth FROM conversation_summaries
            """
        var statement: OpaquePointer?
        guard sqlite3_prepare_v2(db, sql, -1, &statement, nil) == SQLITE_OK else { sqlite3_finalize(statement); return nil }
        defer { sqlite3_finalize(statement) }
        func text(_ column: Int32) -> String {
            sqlite3_column_text(statement, column).map { String(cString: $0) } ?? ""
        }
        var out: [ChatLists.AntigravityRow] = []
        var code = sqlite3_step(statement)
        while code == SQLITE_ROW {
            out.append(.init(id: text(0), title: text(1), preview: text(2), lastModified: text(3),
                             parent: text(4), depth: Int(sqlite3_column_int(statement, 5))))
            code = sqlite3_step(statement)
        }
        return code == SQLITE_DONE ? out : nil
    }
}
