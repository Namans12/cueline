import Foundation
import PresenterCore

private let env = ["PATH": "/usr/bin:/bin", "HOME": NSHomeDirectory()]

private func running(_ marker: String) -> Bool {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/usr/bin/pgrep")
    p.arguments = ["-f", marker]
    p.standardOutput = FileHandle.nullDevice
    try? p.run()
    p.waitUntilExit()
    return p.terminationStatus == 0
}

/// Checks for running a short command with a time limit that really stops it, and for finding a chat's folder.
func commandCaptureChecks() {
    check("command capture: output and exit status of a command that finishes") {
        let ok = CommandCapture.run("/bin/sh", ["-c", "echo hello; echo noise >&2"], environment: env, timeout: 5)
        precondition(ok?.status == 0 && ok?.text == "hello\n", "\(String(describing: ok))")
        let bad = CommandCapture.run("/bin/sh", ["-c", "echo x; exit 3"], environment: env, timeout: 5)
        precondition(bad?.status == 3 && bad?.text == "x\n", "\(String(describing: bad))")
        precondition(CommandCapture.run("/nonexistent/binary", [], environment: env, timeout: 1) == nil, "cannot start")
    }

    check("command capture: a timeout kills an interactive zsh (which ignores SIGTERM) and what it started") {
        let marker = "sleep 31.4159"
        let start = Date()
        let r = CommandCapture.run("/bin/zsh", ["-fic", "\(marker); echo survived"], environment: env, timeout: 1)
        let took = Date().timeIntervalSince(start)
        precondition(r == nil, "gave up")
        precondition(took < 2.5, "returned at the limit, not when the command ended (\(took) s)")
        usleep(300_000)
        precondition(!running(marker), "the sleep zsh started is gone")
    }

    check("command capture: a command that closes its output but keeps running is still stopped at the limit") {
        let marker = "sleep 31.4160"
        let start = Date()
        let r = CommandCapture.run("/bin/sh", ["-c", "exec >&-; \(marker)"], environment: env, timeout: 1)
        precondition(r == nil && Date().timeIntervalSince(start) < 2.5)
        usleep(300_000)
        precondition(!running(marker))
    }

    check("chat folder: the first cwd in the head of a Claude chat file") {
        let head = """
        {"type":"summary","summary":"x"}
        {"type":"user","cwd":"/Users/x/proj","message":{}}
        {"type":"user","cwd":"/Users/x/other"}
        {"type":"user","cwd":"/Users/x/cut
        """
        precondition(ChatFolder.firstCwd(inHead: head) == "/Users/x/proj")
        precondition(ChatFolder.firstCwd(inHead: "{\"cwd\":\"\"}\n{\"cwd\":\"/a\"}") == "/a", "an empty one is skipped")
        precondition(ChatFolder.firstCwd(inHead: "not json\n{\"cwd\":\"/cut") == nil)
        precondition(ChatFolder.firstCwd(inHead: "") == nil)
    }
}
