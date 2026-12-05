import Foundation
import PresenterCore

// cueline-mcp: the stdio MCP server Claude Code starts for the Cueline plugin. It reads JSON-RPC lines on stdin,
// answers them with MCPServer, and passes each tool call to the running app over its socket in
// ~/Library/Application Support/Cueline. Nothing but JSON-RPC lines goes to stdout; it never crashes on bad input.

signal(SIGPIPE, SIG_IGN)

/// How long a tool call may take in the app (a script load waits for the strip's page).
let answerLimit = 15

/// One tool call: one request line to the app's socket, one reply line back.
func callApp(_ tool: String, _ args: [String: Any]) -> Result<String, String> {
    guard let request = PluginWire.request(tool: tool, args: args) else {
        return .failure("Those arguments could not be sent to Cueline.")
    }
    guard request.count <= PluginWire.maxRequest else { return .failure(PluginWire.tooBig) }
    guard let address = SocketIO.address(PluginWire.socketPath) else { return .failure(PluginTool.notRunning) }
    let fd = socket(AF_UNIX, SOCK_STREAM, 0)
    guard fd >= 0 else { return .failure(PluginTool.notRunning) }
    defer { close(fd) }
    SocketIO.configure(fd, timeout: answerLimit)
    // No socket file, or a file left by a Cueline that quit: either way nothing is listening.
    guard SocketIO.withAddress(address, { connect(fd, $0, $1) }) == 0 else { return .failure(PluginTool.notRunning) }
    guard SocketIO.writeAll(fd, request) else { return .failure("Cueline did not take the request. Try again.") }
    switch SocketIO.readLine(fd, limit: PluginWire.maxRequest) {
    case .line(let reply): return PluginWire.parseReply(reply)
    case .tooBig, .failed: return .failure("Cueline did not answer in time. Try again.")
    }
}

let server = MCPServer(call: callApp)
while let line = readLine(strippingNewline: true) {
    guard let reply = server.handle(line: line) else { continue }
    // stdout closed: Claude Code has gone, so there is no one left to answer.
    guard SocketIO.writeAll(STDOUT_FILENO, Data((reply + "\n").utf8)) else { exit(0) }
}
exit(0)
