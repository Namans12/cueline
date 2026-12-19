import Foundation

/// The recap's text split into its two sections.
public struct RecapSections: Equatable, Sendable {
    public var summary: [String]
    public var actions: [String]

    public init(summary: [String], actions: [String]) {
        self.summary = summary
        self.actions = actions
    }
}

/// The Markdown file a recap can be written to (only when the presenter picked a folder). Pure except for `write`.
public enum RecapFile {
    /// The most characters of the script title in a file name.
    public static let titleLimit = 50
    static let titleBytes = 120

    /// "Cueline recap 2026-12-18 14.05 Launch plan.md". The title loses what a file name cannot hold (slashes, colons, quotes,
    /// control characters and the like), runs of spaces become one, leading dots and spaces go, and it is cut to `titleLimit`
    /// characters. No title leaves no trailing space. When `exists` says the name is taken the name gets " 2", " 3" and so on
    /// before ".md", so an earlier recap is never written over.
    public static func name(date: Date, title: String, timeZone: TimeZone = .current, exists: (String) -> Bool) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = timeZone
        f.dateFormat = "yyyy-MM-dd HH.mm"
        let safe = safeTitle(title)
        let base = "Cueline recap \(f.string(from: date))" + (safe.isEmpty ? "" : " " + safe)
        if !exists(base + ".md") { return base + ".md" }
        var n = 2
        while exists("\(base) \(n).md") { n += 1 }
        return "\(base) \(n).md"
    }

    static func safeTitle(_ title: String) -> String {
        let banned = CharacterSet(charactersIn: "/\\:*?\"<>|").union(.controlCharacters).union(.illegalCharacters)
        var out = ""
        for u in title.unicodeScalars {
            out.unicodeScalars.append(banned.contains(u) ? " " : u)
        }
        let words = out.split(whereSeparator: \.isWhitespace).joined(separator: " ")
        let trimmed = words.drop { $0 == "." || $0 == " " }
        var cut = String(trimmed.prefix(titleLimit))
        while cut.utf8.count > titleBytes { cut.removeLast() }   // a file name holds 255 bytes, and emoji sequences are long
        return cut.trimmingCharacters(in: CharacterSet(charactersIn: ". ")).trimmingCharacters(in: .whitespaces)
    }

    /// The recap's two sections, from plain lines "Summary" and "Action items" (a trailing colon, a leading # or ** and any case
    /// are tolerated). Nil when either heading is missing, so the caller keeps the whole text.
    public static func split(_ text: String) -> RecapSections? {
        func heading(_ line: String) -> String? {
            var t = line.trimmingCharacters(in: .whitespaces)
            while t.hasPrefix("#") { t.removeFirst() }
            t = t.replacingOccurrences(of: "**", with: "").trimmingCharacters(in: .whitespaces)
            if t.hasSuffix(":") { t.removeLast() }
            switch t.lowercased() {
            case RecapPrompt.summaryHeading.lowercased(): return "summary"
            case RecapPrompt.actionHeading.lowercased(): return "actions"
            default: return nil
            }
        }
        var summary: [String] = [], actions: [String] = []
        var current: String?
        var seen = Set<String>()
        for raw in text.split(omittingEmptySubsequences: false, whereSeparator: \.isNewline) {
            let line = String(raw).trimmingCharacters(in: .whitespaces)
            if let h = heading(line) {
                current = h
                seen.insert(h)
                continue
            }
            guard !line.isEmpty, let current else { continue }
            if current == "summary" { summary.append(line) } else { actions.append(line) }
        }
        guard seen.count == 2 else { return nil }
        return RecapSections(summary: summary, actions: actions)
    }

    /// The file's text: the script title, the date and time, the Summary and the Action items, then the questions and answers
    /// of the call. Never the words that were heard. With no title the heading is just "Recap". A recap that does not split
    /// is kept whole under "Recap".
    public static func markdown(title: String, date: Date, recap: String, log: CallLog, timeZone: TimeZone = .current) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = timeZone
        f.dateFormat = "d MMM yyyy, HH:mm"
        let shownTitle = title.trimmingCharacters(in: .whitespacesAndNewlines)
        var out = "# " + (shownTitle.isEmpty ? "Call recap" : "Call recap: " + oneLine(shownTitle)) + "\n\n"
        out += f.string(from: date) + "\n\n"
        if let s = split(recap) {
            out += "## Summary\n\n" + (s.summary.isEmpty ? "None.\n" : s.summary.map { "- " + dropBullet($0) }.joined(separator: "\n") + "\n") + "\n"
            out += "## Action items\n\n" + (s.actions.isEmpty ? RecapPrompt.noActions + "\n" : s.actions.joined(separator: "\n") + "\n") + "\n"
        } else {
            out += "## Recap\n\n" + recap.trimmingCharacters(in: .whitespacesAndNewlines) + "\n\n"
        }
        if !log.isEmpty {
            out += "## Questions and answers\n"
            if log.dropped > 0 { out += "\nThe first \(log.dropped) Asks of the call are left out, because the call was too long.\n" }
            for (i, e) in log.entries.enumerated() {
                out += "\n### \(log.dropped + i + 1). \(oneLine(e.question))\n\n\(e.answer)\n"
            }
        }
        return out
    }

    private static func dropBullet(_ line: String) -> String { line.hasPrefix("- ") ? String(line.dropFirst(2)) : line }

    private static func oneLine(_ text: String) -> String {
        text.split(whereSeparator: \.isNewline).joined(separator: " ")
    }

    public enum WriteError: Error, Equatable, Sendable {
        case noFolder
        case failed(String)

        public var message: String {
            switch self {
            case .noFolder: return "The folder is not there any more. Choose it again in Settings."
            case .failed(let why): return why
            }
        }
    }

    /// Writes `text` as a new file in `folder` (which must exist) named by `name(date:title:exists:)`, with mode 0600, and gives
    /// the file's path. The text goes to a hidden temporary file in the same folder first (made with O_EXCL, mode 0600),
    /// and that file is given its real name in one step that fails if the name is taken (`renamex_np` with RENAME_EXCL, or
    /// a hard link where the folder's disk has no such rename). So a crash or a force quit never leaves a half-written
    /// recap under its real name, and a file that is already there is never written over, even if it appears between the
    /// name check and the write: the next name is tried instead.
    public static func write(_ text: String, title: String, date: Date, folder: String) throws -> String {
        let fm = FileManager.default
        var isDirectory: ObjCBool = false
        guard fm.fileExists(atPath: folder, isDirectory: &isDirectory), isDirectory.boolValue else { throw WriteError.noFolder }
        let temp = (folder as NSString).appendingPathComponent(".cueline-recap-\(UUID().uuidString).tmp")
        let fd = open(temp, O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { throw WriteError.failed("Could not save the recap: \(String(cString: strerror(errno))).") }
        defer { unlink(temp) }   // gone after a link, or after a failure
        let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        do {
            try handle.write(contentsOf: Data(text.utf8))
            try handle.synchronize()
            try handle.close()
        } catch {
            throw WriteError.failed("Could not save the recap: \(error.localizedDescription)")
        }
        var taken = Set<String>()
        for _ in 0..<50 {
            let file = name(date: date, title: title) { taken.contains($0) || fm.fileExists(atPath: (folder as NSString).appendingPathComponent($0)) }
            let path = (folder as NSString).appendingPathComponent(file)
            var failed = renamex_np(temp, path, UInt32(RENAME_EXCL))
            if failed != 0, errno == ENOTSUP || errno == EINVAL { failed = link(temp, path) }
            if failed == 0 { return path }
            if errno == EEXIST { taken.insert(file); continue }
            throw WriteError.failed("Could not save the recap: \(String(cString: strerror(errno))).")
        }
        throw WriteError.failed("Could not find a free file name in the folder.")
    }
}
