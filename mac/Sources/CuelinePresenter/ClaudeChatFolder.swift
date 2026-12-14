import Foundation
import PresenterCore

/// Where a Claude chat ran: the first `cwd` in `~/.claude/projects/*/<id>.jsonl`, for `--resume` to find it. Reads only
/// the first 64 KB and returns nothing else of the chat. (Settings' chat list will read the same files in full.)
enum ClaudeChatFolder {
    static func find(id: String, home: String = NSHomeDirectory()) -> String? {
        guard !id.isEmpty, !id.contains("/"), !id.contains("..") else { return nil }
        let root = "\(home)/.claude/projects"
        let fm = FileManager.default
        for folder in (try? fm.contentsOfDirectory(atPath: root)) ?? [] {
            let path = "\(root)/\(folder)/\(id).jsonl"
            guard fm.fileExists(atPath: path), let file = FileHandle(forReadingAtPath: path) else { continue }
            defer { try? file.close() }
            let head = (try? file.read(upToCount: 64 * 1024)) ?? Data()
            if let cwd = ChatFolder.firstCwd(inHead: String(decoding: head, as: UTF8.self)),
               fm.fileExists(atPath: cwd) { return cwd }
        }
        return nil
    }
}

extension ClaudeChatFolder {
    /// The newest part of a chat file read for its excerpt: the last 4 MB (a longer chat starts mid-file).
    static let excerptBytes = 4 * 1024 * 1024

    /// The recent conversation of a Claude chat as text (see `ClaudeChatExcerpt`), for a copy of it. Reads
    /// `~/.claude/projects/*/<id>.jsonl` read-only, at most the last 4 MB; the partial first line of a tail is dropped.
    /// Nil when the chat file is missing or holds no conversation: the Ask still runs, without the excerpt.
    static func excerpt(id: String, home: String = NSHomeDirectory()) -> String? {
        guard !id.isEmpty, !id.contains("/"), !id.contains("..") else { return nil }
        let root = "\(home)/.claude/projects"
        let fm = FileManager.default
        for folder in (try? fm.contentsOfDirectory(atPath: root)) ?? [] {
            let path = "\(root)/\(folder)/\(id).jsonl"
            guard fm.fileExists(atPath: path), let file = FileHandle(forReadingAtPath: path) else { continue }
            defer { try? file.close() }
            guard let size = try? file.seekToEnd() else { continue }
            let start = size > UInt64(excerptBytes) ? size - UInt64(excerptBytes) : 0
            guard (try? file.seek(toOffset: start)) != nil, var data = try? file.readToEnd() else { continue }
            if start > 0, let newline = data.firstIndex(of: 0x0A) { data = data[data.index(after: newline)...] }
            else if start > 0 { continue }
            return ClaudeChatExcerpt.make(jsonl: String(decoding: data, as: UTF8.self))
        }
        return nil
    }
}
