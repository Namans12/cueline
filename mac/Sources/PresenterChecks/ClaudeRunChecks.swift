import Foundation
import PresenterCore

/// Checks for the pure parts of running Claude Code: the arguments, the child environment, the
/// places to look for the binary and how a failure text becomes a message.
func claudeRunChecks() {
    check("claude arguments are the fixed flags, one per argument, rules last, never --bare") {
        let args = ClaudeLaunch.arguments(model: "sonnet", rules: "RULES TEXT")
        let expected = ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose",
                        "--no-session-persistence", "--tools", "", "--setting-sources", "",
                        "--strict-mcp-config", "--settings", #"{"alwaysThinkingEnabled":false}"#,
                        "--model", "sonnet", "--append-system-prompt", "RULES TEXT"]
        precondition(args == expected, "got \(args)")
        precondition(!args.contains("--bare"))
        precondition(ClaudeLaunch.arguments(model: "haiku", rules: "x")[14] == "haiku")
        let real = ClaudeLaunch.arguments(model: "haiku", rules: AskPrompt.rules)
        precondition(real.last == AskPrompt.rules, "the rules go in as one argument, unchanged")
    }

    check("claude child environment drops the API keys and Bedrock/Vertex switches, keeps the rest") {
        let env = ClaudeLaunch.environment(from: [
            "ANTHROPIC_API_KEY": "k", "ANTHROPIC_AUTH_TOKEN": "t", "CLAUDE_CODE_USE_BEDROCK": "1",
            "CLAUDE_CODE_USE_VERTEX": "1", "HOME": "/Users/x", "PATH": "/usr/bin:/bin", "LANG": "en_GB.UTF-8",
        ], home: "/Users/x")
        for key in ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX"] {
            precondition(env[key] == nil, "\(key) must not reach Claude Code")
        }
        precondition(env["HOME"] == "/Users/x" && env["LANG"] == "en_GB.UTF-8")
        let path = (env["PATH"] ?? "").split(separator: ":").map(String.init)
        precondition(Array(path.prefix(2)) == ["/usr/bin", "/bin"], "the app's own PATH comes first")
        for dir in ["/Users/x/.local/bin", "/opt/homebrew/bin", "/usr/local/bin"] {
            precondition(path.filter { $0 == dir }.count == 1, "\(dir) is on PATH once")
        }
        let noPath = ClaudeLaunch.environment(from: ["HOME": "/Users/x"], home: "/Users/x")
        precondition((noPath["PATH"] ?? "").hasPrefix("/Users/x/.local/bin"))
    }

    check("claude is looked for in the three usual places, in order") {
        precondition(ClaudeLaunch.candidates(home: "/Users/x") == [
            "/Users/x/.local/bin/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude",
        ])
        precondition(ClaudeLaunch.askFolderPath(home: "/Users/x") == "/Users/x/Library/Application Support/Cueline/ask")
    }

    check("shell output is read as a path only when it is absolute") {
        precondition(ClaudeLaunch.path(fromShell: "/Users/x/bin/claude\n") == "/Users/x/bin/claude")
        precondition(ClaudeLaunch.path(fromShell: "welcome back\n/opt/x/claude\n") == "/opt/x/claude", "the last line wins")
        precondition(ClaudeLaunch.path(fromShell: "claude: aliased to something\n") == nil)
        precondition(ClaudeLaunch.path(fromShell: "") == nil)
    }

    check("failure texts map to the right message") {
        precondition(AskFailure(failureText: "Not logged in · Please run /login") == .notSignedIn)
        precondition(AskFailure(failureText: "Invalid credentials. Please login again") == .notSignedIn)
        precondition(AskFailure(failureText: "Claude AI usage limit reached|1760000000") == .limitReached)
        precondition(AskFailure(failureText: "Rate LIMIT hit") == .limitReached)
        precondition(AskFailure(failureText: "boom") == .other("boom"))
        precondition(AskFailure(failureText: "  boom \n") == .other("boom"))
        precondition(AskFailure(failureText: "") == .other("Claude Code stopped without an answer"))
        precondition(AskFailure.notInstalled.message == "Claude Code is not installed")
        precondition(AskFailure.notSignedIn.message == "Claude Code is not signed in. Open Terminal, run claude and type /login.")
        precondition(AskFailure.limitReached.message == "Your Claude plan's limit is reached")
        precondition(AskFailure.timedOut(seconds: 30).message == "No answer in 30 s")
        precondition(AskFailure.other("oops").message == "oops")
    }

    check("a failure message maps back to the same failure, and none has a dash") {
        let all: [AskFailure] = [.notInstalled, .notSignedIn, .limitReached, .timedOut(seconds: 30), .other("oops")]
        for f in all {
            precondition(AskFailure(message: f.message) == f, "\(f) did not round-trip")
            for d in ["\u{2014}", "\u{2013}"] { precondition(!f.message.contains(d)) }
        }
    }

    check("a Claude Code that exits without an answer fails at once with stderr's last line") {
        let stopped = AskFailure.other("Claude Code stopped without an answer")
        precondition(AskFailure.afterExit(stderr: "") == stopped)
        precondition(AskFailure.afterExit(stderr: " \n\n  ") == stopped)
        precondition(AskFailure.afterExit(stderr: "Not logged in · Please run /login\n") == .notSignedIn)
        precondition(AskFailure.afterExit(stderr: "warming up\nClaude AI usage limit reached\n") == .limitReached)
        precondition(AskFailure.afterExit(stderr: "first\n  second line \n\n") == .other("second line"))
        let long = String(repeating: "x", count: 300)
        precondition(AskFailure.afterExit(stderr: "a\n" + long) == .other(String(repeating: "x", count: 120)))
        for d in ["\u{2014}", "\u{2013}"] { precondition(!stopped.message.contains(d)) }
    }
}
