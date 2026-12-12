import Foundation

/// What the Claude Code plugin's tools accept and say. The app does the work; these rules are pure, so they are checked.
public enum PluginTool {
    public static let maxText = 2000
    public static let busy = "Cueline is busy with an Ask. Try again in a moment."
    public static let tooLong = "That text is too long for the strip."
    public static let noText = "There is no text to show."
    public static let noName = "Give the script a file name, for example pitch.md."
    public static let notRunning = "Cueline is not running. Open Cueline and try again."

    /// show_on_strip's text, trimmed: refused when empty or longer than 2000 characters.
    public static func text(_ value: Any?) -> Result<String, String> {
        let t = (value as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        if t.isEmpty { return .failure(noText) }
        if t.count > maxText { return .failure(tooLong) }
        return .success(t)
    }

    /// load_script's rule: refused (with `busy`) only while Ask is listening or thinking. A card that is showing (a
    /// plugin card, an answer, an error) does not refuse it; the app closes the card first, as a click on it does.
    public static func loadRefusal(_ state: AskFlow.State) -> String? {
        switch state {
        case .listening, .thinking: return busy
        case .idle, .answer, .error: return nil
        }
    }

    /// load_script's name, as a drop would have it: only the file name, `.md` when it has no extension, and refused
    /// (with the drop's message) when its extension is not one Cueline opens.
    public static func scriptName(_ value: Any?) -> Result<String, String> {
        let raw = (value as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let name = (raw as NSString).lastPathComponent
        guard !name.isEmpty, name != "/" else { return .failure(noName) }
        let ext = (name as NSString).pathExtension.lowercased()
        if ext.isEmpty { return .success(name + ".md") }
        return ScriptFile.allowed.contains(ext) ? .success(name) : .failure(ScriptFile.typesMessage)
    }

    /// load_script's markdown ("" when it is missing, which the page refuses as having no lines).
    public static func markdown(_ value: Any?) -> String { value as? String ?? "" }

    /// strip_status: "<script name>, line <n> of <m>, <Steady pace|Follow my voice>, <playing|paused>". `line` counts
    /// from 0 as the page does; the line shown is clamped to the script.
    public static func status(name: String, line: Int, lines: Int, voice: Bool, playing: Bool) -> String {
        let m = max(1, lines)
        let n = min(m, max(1, line + 1))
        return "\(name), line \(n) of \(m), \(PanelState.modes[voice ? 1 : 0]), \(playing ? "playing" : "paused")"
    }
}

/// The app's socket for the helper: one JSON line `{"tool": ..., "args": {...}}` in, one line
/// `{"ok": true, "text": ...}` or `{"ok": false, "error": ...}` out.
public enum PluginWire {
    public static let socketName = "cueline.sock"
    public static let helperName = "cueline-mcp"
    public static let maxRequest = 1_048_576
    public static let tooBig = "That request is too big for Cueline."
    public static let unreadable = "Cueline gave an answer the helper could not read."

    /// `~/Library/Application Support/Cueline`, where the socket and the copied helper live.
    public static var folder: URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support")
        return base.appendingPathComponent("Cueline", isDirectory: true)
    }

    public static var socketPath: String { folder.appendingPathComponent(socketName).path }

    /// The request line, ending in a newline (nil if the arguments cannot be JSON).
    public static func request(tool: String, args: [String: Any]) -> Data? {
        line(["tool": tool, "args": args])
    }

    public static func parseRequest(_ data: Data) -> (tool: String, args: [String: Any])? {
        guard let o = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tool = o["tool"] as? String else { return nil }
        if o["args"] == nil || o["args"] is NSNull { return (tool, [:]) }
        guard let args = o["args"] as? [String: Any] else { return nil }
        return (tool, args)
    }

    /// The reply line, ending in a newline.
    public static func reply(_ r: Result<String, String>) -> Data {
        let o: [String: Any] = switch r {
        case .success(let t): ["ok": true, "text": t]
        case .failure(let e): ["ok": false, "error": e]
        }
        return line(o) ?? Data(#"{"ok":false,"error":"Cueline could not answer."}"#.utf8 + [0x0A])
    }

    public static func parseReply(_ data: Data) -> Result<String, String> {
        guard let o = try? JSONSerialization.jsonObject(with: data) as? [String: Any], let ok = o["ok"] as? Bool else {
            return .failure(unreadable)
        }
        if ok, let t = o["text"] as? String { return .success(t) }
        if !ok, let e = o["error"] as? String { return .failure(e) }
        return .failure(unreadable)
    }

    private static func line(_ o: [String: Any]) -> Data? {
        guard JSONSerialization.isValidJSONObject(o), var d = try? JSONSerialization.data(withJSONObject: o) else { return nil }
        d.append(0x0A)
        return d
    }
}
