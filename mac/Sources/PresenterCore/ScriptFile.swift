import Foundation

struct ScriptFileError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

public enum ScriptFile {
    public static let allowed = ["md", "markdown", "txt", "srt", "vtt", "json"]

    public static func read(_ url: URL) throws -> (name: String, text: String) {
        let ext = url.pathExtension.lowercased()
        if ext == "docx" || ext == "doc" {
            throw ScriptFileError(message: "Word files are not supported here. Save it as .md or .txt, or open it in Cueline.")
        }
        guard allowed.contains(ext) else {
            throw ScriptFileError(message: "Cueline Presenter opens .md, .txt, .srt, .vtt and .json scripts.")
        }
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
}
