import Foundation

/// Which AI command line answers Ask. Always the user's own login, never an API key.
public enum Assistant: String, Codable, CaseIterable, Sendable {
    case claude, codex, antigravity

    public var displayName: String {
        switch self {
        case .claude: return "Claude Code"
        case .codex: return "Codex (ChatGPT)"
        case .antigravity: return "Antigravity (Gemini)"
        }
    }

    /// "Claude Code", "Codex" or "Antigravity": the short names used in sentences.
    public var shortName: String {
        switch self {
        case .claude: return "Claude Code"
        case .codex: return "Codex"
        case .antigravity: return "Antigravity"
        }
    }

    /// The command's file name.
    public var binaryName: String {
        switch self {
        case .claude: return "claude"
        case .codex: return "codex"
        case .antigravity: return "agy"
        }
    }

    /// Seconds to wait for an answer before failing with "No answer in N s".
    public var timeoutSeconds: Int {
        switch self {
        case .claude: return 30
        case .codex: return 45
        case .antigravity: return 60
        }
    }

    /// The model flags for Faster ("haiku") or Smarter ("sonnet"); anything else means Faster.
    public func modelArguments(askModel: String) -> [String] {
        let smarter = askModel == "sonnet"
        switch self {
        case .claude: return ["--model", smarter ? "sonnet" : "haiku"]
        case .codex: return ["-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"\(smarter ? "medium" : "low")\""]
        case .antigravity: return ["--model", smarter ? "gemini-4-hydrogen-medium" : "gemini-4-hydrogen-low"]
        }
    }

    /// Where to look first. Then run `/bin/zsh -lic <shellLookup>` (interactive: nvm lives in ~/.zshrc) and read its last line (`ClaudeLaunch.path(fromShell:)`).
    public func candidates(home: String) -> [String] {
        switch self {
        case .claude: return ClaudeLaunch.candidates(home: home)
        case .codex, .antigravity:
            return ["\(home)/.local/bin/\(binaryName)", "/opt/homebrew/bin/\(binaryName)", "/usr/local/bin/\(binaryName)"]
        }
    }

    /// The version number in the first line of `<command> --version`: "2.1.292 (Claude Code)" and "codex-cli 0.166.0"
    /// give "2.1.292" and "0.166.0". Nil when no word starts with a digit.
    public static func versionNumber(_ text: String) -> String? {
        text.split(whereSeparator: \.isWhitespace).first { $0.first?.isNumber == true }.map(String.init)
    }

    public var shellLookup: String { "command -v \(binaryName)" }

    /// The app's environment without any API key or provider switch, so only the user's own login is used. The folder of
    /// the binary that runs goes first on PATH (Codex from nvm is a node script that needs the node beside it).
    public func environment(from env: [String: String], home: String, binaryFolder: String?) -> [String: String] {
        var out = ClaudeLaunch.environment(from: env, home: home)
        for key in Self.droppedVariables { out[key] = nil }
        if let folder = binaryFolder, !folder.isEmpty {
            let rest = (out["PATH"] ?? "").split(separator: ":").map(String.init).filter { $0 != folder }
            out["PATH"] = ([folder] + rest).joined(separator: ":")
        }
        return out
    }

    static let droppedVariables = ["OPENAI_API_KEY", "OPENAI_BASE_URL", "GEMINI_API_KEY", "GOOGLE_API_KEY",
                                   "GOOGLE_GENAI_USE_VERTEXAI"]

    /// What goes on stdin. Codex and Antigravity have no rules flag, so the rules lead the prompt. Antigravity
    /// (`agy -p -` was checked) does not read stdin, so it gets nothing there: its prompt is an argument.
    public func stdinText(rules: String, user: String) -> String? {
        switch self {
        case .claude: return user
        case .codex: return Self.withRules(rules, user)
        case .antigravity: return nil
        }
    }

    static func withRules(_ rules: String, _ user: String) -> String { "Instructions:\n" + rules + "\n\n" + user }

    /// The whole argument list (every flag its own argument, no shell). `prompt` is the user text; only Antigravity
    /// takes it as an argument.
    public func arguments(plan: ChatPlan, askModel: String, rules: String, prompt: String) -> [String] {
        let model = modelArguments(askModel: askModel)
        switch self {
        case .claude:
            var chat: [String] = []
            if !plan.save { chat.append("--no-session-persistence") }
            if let id = plan.continueId {
                chat += ["--resume", id]
                if plan.fork { chat.append("--fork-session") }
            }
            if let name = plan.name { chat += ["-n", name] }
            return ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose"] + chat
                + ["--tools", "", "--setting-sources", "", "--strict-mcp-config", "--settings",
                   #"{"alwaysThinkingEnabled":false}"#] + model + ["--append-system-prompt", rules]
        case .codex:
            var args = ["exec", "--json", "--skip-git-repo-check", "-s", "read-only"] + model
            if !plan.save { args.append("--ephemeral") }
            if let id = plan.continueId { args += [plan.fork ? "fork" : "resume", id] }
            return args + ["-"]
        case .antigravity:
            var args = ["-p", Self.withRules(rules, prompt), "--output-format", "stream-json"] + model
                + ["--print-timeout", "\(timeoutSeconds)s", "--disable-slash-commands"]
            if let id = plan.continueId { args += ["--conversation", id] }   // it adds to that chat: there is no fork
            return args
        }
    }
}
