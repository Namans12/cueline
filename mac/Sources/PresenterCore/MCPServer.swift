import Foundation

/// Lets a plain message be a `Result` failure, as `MCPServer`'s `call` gives it.
extension String: @retroactive Error {}

/// The Claude Code plugin's MCP server (the `cueline-mcp` helper speaks it over stdio): JSON-RPC 2.0, one message per
/// line. It answers `initialize`, `ping` and `tools/list` itself and passes `tools/call` for the three tools to
/// `call`, which reaches the running app. Pure: it never reads, writes or crashes on any line it is given.
public struct MCPServer {
    public static let name = "cueline"
    public static let version = "1.0"
    static let defaultProtocol = "2025-06-18"

    private let call: (String, [String: Any]) -> Result<String, String>

    public init(call: @escaping (String, [String: Any]) -> Result<String, String>) {
        self.call = call
    }

    /// The tools, in the order Claude Code lists them.
    public static var tools: [[String: Any]] { [
        tool("show_on_strip",
             "Show a short text on the Cueline teleprompter strip, as a card the presenter can read during a call. The strip is hidden from screen share, so only the presenter sees it. The card stays until the presenter clicks it. Use plain sentences, at most 2000 characters.",
             ["text": ["type": "string", "description": "The text to show on the strip."]], required: ["text"]),
        tool("load_script",
             "Load a script into the Cueline teleprompter strip, replacing the one it shows, exactly as if the presenter dropped the file on the strip. Use Cueline's markdown format: an optional title in front matter, # headings for sections, one short spoken line per line, and lines starting with > for notes that are not read aloud.",
             ["name": ["type": "string", "description": "The script's file name, for example pitch.md."],
              "markdown": ["type": "string", "description": "The whole script, as markdown."]], required: ["name", "markdown"]),
        tool("strip_status",
             "Say what the Cueline strip is doing: the script's name, the line the presenter is on, the mode (Steady pace or Follow my voice) and whether it is playing or paused.",
             [:], required: []),
    ] }

    private static func tool(_ name: String, _ description: String, _ properties: [String: Any], required: [String]) -> [String: Any] {
        ["name": name, "description": description,
         "inputSchema": ["type": "object", "properties": properties, "required": required] as [String: Any]]
    }

    private static let toolNames = Set(tools.compactMap { $0["name"] as? String })

    /// One line in, at most one line out (no newline at its end). A notification (no `id`) gets no reply.
    public func handle(line: String) -> String? {
        let trimmed = line.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        guard let any = try? JSONSerialization.jsonObject(with: Data(trimmed.utf8), options: [.fragmentsAllowed]) else {
            return Self.error(nil, -32700, "Parse error")
        }
        guard let msg = any as? [String: Any] else { return Self.error(nil, -32600, "Invalid request") }
        let id = msg["id"]
        guard let method = msg["method"] as? String else {
            // A reply from the client (Claude Code sends none we asked for), or a broken request.
            if id != nil, msg["result"] != nil || msg["error"] != nil { return nil }
            return Self.error(Self.validID(id), -32600, "Invalid request")
        }
        guard let id, let rid = Self.validID(id) else {
            return id == nil ? nil : Self.error(nil, -32600, "Invalid request")   // a notification: never answered
        }
        let params = msg["params"] as? [String: Any] ?? [:]
        switch method {
        case "initialize":
            let asked = params["protocolVersion"] as? String
            return Self.result(rid, ["protocolVersion": asked ?? Self.defaultProtocol,
                                     "capabilities": ["tools": [String: Any]()],
                                     "serverInfo": ["name": Self.name, "version": Self.version]])
        case "ping":
            return Self.result(rid, [String: Any]())
        case "tools/list":
            return Self.result(rid, ["tools": Self.tools])
        case "tools/call":
            guard let name = params["name"] as? String, Self.toolNames.contains(name) else {
                return Self.error(rid, -32602, "Unknown tool")
            }
            let raw = params["arguments"]
            guard raw == nil || raw is NSNull || raw is [String: Any] else {
                return Self.error(rid, -32602, "The arguments must be an object")
            }
            let outcome = call(name, raw as? [String: Any] ?? [:])
            let (text, failed): (String, Bool) = switch outcome {
            case .success(let t): (t, false)
            case .failure(let m): (m, true)
            }
            return Self.result(rid, ["content": [["type": "text", "text": text]], "isError": failed])
        default:
            return Self.error(rid, -32601, "Method not found")
        }
    }

    /// JSON-RPC ids are strings or numbers (never true or false); anything else is an invalid request.
    private static func validID(_ id: Any?) -> Any? {
        if let s = id as? String { return s }
        if let n = id as? NSNumber, CFGetTypeID(n) != CFBooleanGetTypeID() { return n }
        return nil
    }

    private static func result(_ id: Any, _ result: [String: Any]) -> String {
        encode(["jsonrpc": "2.0", "id": id, "result": result])
    }

    private static func error(_ id: Any?, _ code: Int, _ message: String) -> String {
        encode(["jsonrpc": "2.0", "id": id ?? NSNull(), "error": ["code": code, "message": message]])
    }

    private static func encode(_ object: [String: Any]) -> String {
        guard JSONSerialization.isValidJSONObject(object),
              let data = try? JSONSerialization.data(withJSONObject: object, options: [.sortedKeys]),
              let s = String(data: data, encoding: .utf8) else {
            return #"{"error":{"code":-32603,"message":"Internal error"},"id":null,"jsonrpc":"2.0"}"#
        }
        return s
    }
}
