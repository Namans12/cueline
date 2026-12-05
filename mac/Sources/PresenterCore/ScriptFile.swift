import AppKit

struct ScriptFileError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

public enum ScriptFile {
    /// What Open and drops accept (the page's dropCheck in strip.js lists the same).
    public static let allowed = ["md", "markdown", "txt", "docx", "doc", "rtf", "srt", "vtt", "json"]
    public static let typesMessage = "Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts."

    /// Word and RTF files are converted to plain text with AppKit's own readers (no network, nothing installed).
    private static let documents: [String: NSAttributedString.DocumentType] = [
        "docx": .officeOpenXML, "doc": .docFormat, "rtf": .rtf,
    ]

    public static func read(_ url: URL) throws -> (name: String, text: String) {
        let ext = url.pathExtension.lowercased()
        guard allowed.contains(ext) else { throw ScriptFileError(message: typesMessage) }
        if let type = documents[ext] { return (url.lastPathComponent, try document(url, type)) }
        let data = try Data(contentsOf: url)
        let hasUTF16BOM = data.count >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF))
        var text: String?
        if let s = String(data: data, encoding: .utf8) {
            text = s
        } else if hasUTF16BOM, let s = String(data: data, encoding: .utf16) {
            text = s
        } else {
            text = String(data: data, encoding: .isoLatin1)
        }
        guard var t = text else {
            throw ScriptFileError(message: "That file could not be read as text.")
        }
        if t.hasPrefix("\u{FEFF}") { t.removeFirst() }
        return (url.lastPathComponent, t)
    }

    /// A Word or RTF document's text with one paragraph per line: line and paragraph separators and carriage
    /// returns become newlines, and attachments (pictures) are dropped.
    private static func document(_ url: URL, _ type: NSAttributedString.DocumentType) throws -> String {
        let s: NSAttributedString
        do {
            s = try NSAttributedString(url: url, options: [.documentType: type], documentAttributes: nil)
        } catch {
            throw ScriptFileError(message: "That file could not be read. Try saving it as .docx or .txt.")
        }
        return s.string
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
            .replacingOccurrences(of: "\u{2028}", with: "\n")
            .replacingOccurrences(of: "\u{2029}", with: "\n")
            .replacingOccurrences(of: "\u{000C}", with: "\n")
            .replacingOccurrences(of: "\u{FFFC}", with: "")
    }
}
