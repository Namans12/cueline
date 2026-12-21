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

    /// What reading a chat for its excerpt found.
    enum Excerpt: Equatable, Sendable {
        case notFound            // no chat file with that id
        case noConversation      // the file exists but holds nothing said
        case text(String)

        var text: String? { if case .text(let t) = self { return t } else { return nil } }
    }

    /// The recent conversation of a Claude chat as text (see `ClaudeChatExcerpt`), for a copy of it. Reads
    /// `~/.claude/projects/*/<id>.jsonl` read-only, at most the last 4 MB. A tail that starts mid-line loses that
    /// partial first line; a tail with no line break at all is tried whole, as one line. A missing file or an empty
    /// conversation is no excerpt: the Ask still runs without it.
    static func excerpt(id: String, home: String = NSHomeDirectory()) -> Excerpt {
        guard !id.isEmpty, !id.contains("/"), !id.contains("..") else { return .notFound }
        let root = "\(home)/.claude/projects"
        let fm = FileManager.default
        for folder in (try? fm.contentsOfDirectory(atPath: root)) ?? [] {
            let path = "\(root)/\(folder)/\(id).jsonl"
            guard fm.fileExists(atPath: path), let file = FileHandle(forReadingAtPath: path) else { continue }
            defer { try? file.close() }
            guard let size = try? file.seekToEnd() else { return .noConversation }
            // One byte before the tail tells whether the tail starts on a line start.
            let start = size > UInt64(excerptBytes) ? size - UInt64(excerptBytes) - 1 : 0
            guard (try? file.seek(toOffset: start)) != nil, var data = try? file.readToEnd() else { return .noConversation }
            if start > 0 {
                let onLineStart = data.first == 0x0A
                data = data.dropFirst()
                if !onLineStart, let newline = data.firstIndex(of: 0x0A) { data = data[data.index(after: newline)...] }
            }
            return ClaudeChatExcerpt.make(jsonl: String(decoding: data, as: UTF8.self)).map { .text($0) } ?? .noConversation
        }
        return .notFound
    }
}
