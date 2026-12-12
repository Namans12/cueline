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
