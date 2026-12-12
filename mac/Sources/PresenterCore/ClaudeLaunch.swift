import Foundation

/// Why asking an assistant failed. `message` (the Claude wording) and `message(for:)` are what the strip shows,
/// in plain English.
public enum AskFailure: Error, Equatable, Sendable {
    case notInstalled, notSignedIn, limitReached
    case timedOut(seconds: Int)
    case other(String)

    public var message: String { message(for: .claude) }

    public func message(for assistant: Assistant) -> String {
        switch self {
        case .notInstalled:
            return "\(Self.name(assistant)) is not installed"
        case .notSignedIn:
            switch assistant {
            case .claude: return "Claude Code is not signed in. Open Terminal, run claude and type /login."
            case .codex: return "Codex is not signed in. Open Terminal and run codex login."
            case .antigravity: return "Antigravity is not signed in. Open Terminal, run agy and sign in."
            }
        case .limitReached:
            switch assistant {
            case .claude: return "Your Claude plan's limit is reached"
            case .codex: return "Your ChatGPT plan's limit is reached"
            case .antigravity: return "Your Antigravity limit is reached"
            }
        case .timedOut(let seconds): return "No answer in \(seconds) s"
        case .other(let text): return text
        }
    }

    /// "Claude Code", "Codex" or "Antigravity": the short names used in sentences.
    private static func name(_ assistant: Assistant) -> String {
        switch assistant {
        case .claude: return "Claude Code"
        case .codex: return "Codex"
        case .antigravity: return "Antigravity"
        }
    }

    /// Maps the text of a failed result (or the assistant's stderr) to a failure. Not signed in is read from these
    /// words, whatever the assistant: login, logged in, log in, authenticate, oauth, not signed in, unauthorized, 401.
    public init(failureText: String, assistant: Assistant = .claude) {
        let text = failureText.trimmingCharacters(in: .whitespacesAndNewlines)
        let lower = text.lowercased()
        let signIn = ["login", "logged in", "log in", "authenticate", "oauth", "not signed in", "unauthorized", "401"]
        if signIn.contains(where: lower.contains) {
            self = .notSignedIn
        } else if lower.contains("limit") {
            self = .limitReached
        } else {
            self = .other(text.isEmpty ? Self.stoppedText(for: assistant) : text)
        }
    }

    static func stoppedText(for assistant: Assistant) -> String { "\(name(assistant)) stopped without an answer" }

    /// The failure for an assistant that exited before any answer or error result: a sign-in or limit message
    /// on stderr, else stderr's last non-empty line (cut to about 120 characters), else a plain sentence.
    public static func afterExit(stderr: String, assistant: Assistant = .claude) -> AskFailure {
        let failure = AskFailure(failureText: stderr, assistant: assistant)
        if case .other = failure {
            let last = stderr.split(whereSeparator: \.isNewline)
                .map { $0.trimmingCharacters(in: .whitespaces) }.last { !$0.isEmpty } ?? ""
            let stopped = stoppedText(for: assistant)
            return .other(last.count > 120 ? String(last.prefix(120)) : (last.isEmpty ? stopped : last))
        }
        return failure
    }

    /// Maps a message (of any assistant) back to its failure (the stream carries messages as text).
    public init(message: String) {
        let known: [AskFailure] = [.notInstalled, .notSignedIn, .limitReached]
        for assistant in Assistant.allCases {
            if let same = known.first(where: { $0.message(for: assistant) == message }) { self = same; return }
        }
        if message.hasPrefix("No answer in "), message.hasSuffix(" s"),
           let seconds = Int(message.dropFirst("No answer in ".count).dropLast(2)) {
            self = .timedOut(seconds: seconds)
        } else {
            self = AskFailure(failureText: message)
        }
    }
}

/// The fixed parts of starting `claude -p`: arguments, environment and where to look for it.
public enum ClaudeLaunch {
    /// Every flag is its own argument (no shell). `--bare` is never used: it needs an API key.
    public static func arguments(model: String, rules: String) -> [String] {
        ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose",
         "--no-session-persistence", "--tools", "", "--setting-sources", "",
         "--strict-mcp-config", "--settings", #"{"alwaysThinkingEnabled":false}"#,
         "--model", model, "--append-system-prompt", rules]
    }

    static let droppedVariables = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN",
                                   "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX"]

    /// The app's environment without anything that would switch Claude Code away from the user's login.
    /// The usual install folders are added to PATH, since an app opened from Finder has a short one.
    public static func environment(from env: [String: String], home: String) -> [String: String] {
        var out = env
        for key in droppedVariables { out[key] = nil }
        var path = (out["PATH"] ?? "").split(separator: ":").map(String.init)
        for dir in ["\(home)/.local/bin", "/opt/homebrew/bin", "/usr/local/bin"] where !path.contains(dir) {
            path.append(dir)
        }
        out["PATH"] = path.joined(separator: ":")
        return out
    }

    public static func candidates(home: String) -> [String] {
        ["\(home)/.local/bin/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude"]
    }

    public static func askFolderPath(home: String) -> String {
        "\(home)/Library/Application Support/Cueline/ask"
    }

    /// The last line of a login shell's output, if it is an absolute path.
    public static func path(fromShell output: String) -> String? {
        let last = output.split(whereSeparator: \.isNewline).last.map(String.init)?
            .trimmingCharacters(in: .whitespaces)
        guard let last, last.hasPrefix("/") else { return nil }
        return last
    }
}
