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

    /// Whether this assistant can be given a picture in a non-interactive run with every tool off: Claude Code through
    /// stream-json on stdin, Codex through `--image`. Antigravity has no way (its stream input takes text only).
    public var acceptsImage: Bool { self != .antigravity }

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

    /// What goes on stdin, as bytes. Claude with a screen picture gets one stream-json line (`--input-format stream-json`):
    /// the picture as a base64 image block, then the text block (`user`), one line ending in a new line. Every other case
    /// is `stdinText` as UTF-8, so a picture given to Codex (a file) or Antigravity (none) changes nothing here.
    public func stdinData(rules: String, user: String, screen: ScreenShot?) -> Data? {
        if self == .claude, let screen { return Self.claudeImageLine(user: user, screen: screen) }
        return stdinText(rules: rules, user: user).map { Data($0.utf8) }
    }

    /// `{"type":"user","message":{"role":"user","content":[image, text]}}` and a new line. Built with JSONSerialization,
    /// so a new line or quote inside the text is escaped and the line stays one line.
    static func claudeImageLine(user: String, screen: ScreenShot) -> Data {
        let image: [String: Any] = ["type": "image",
                                    "source": ["type": "base64", "media_type": screen.mediaType, "data": screen.data.base64EncodedString()]]
        let text: [String: Any] = ["type": "text", "text": user]
        let line: [String: Any] = ["type": "user", "message": ["role": "user", "content": [image, text]]]
        var out = (try? JSONSerialization.data(withJSONObject: line, options: [.sortedKeys, .withoutEscapingSlashes])) ?? Data()
        out.append(10)
        return out
    }

    static func withRules(_ rules: String, _ user: String) -> String { "Instructions:\n" + rules + "\n\n" + user }

    /// Codex answers only, as Claude does with `--tools ""`: the user's own config.toml (MCP servers, notify hooks) and
    /// rules are not read (the login still works), and every feature that lets the model run something is off: shell,
    /// code mode, helper agents, apps, plugins, hooks, browser, computer use, images, goals and web search.
    static let codexLockdown: [String] = ["--ignore-user-config", "--ignore-rules"]
        + ["shell_tool", "unified_exec", "code_mode_host", "multi_agent", "multi_agent_v2", "sleep_tool", "apps",
           "browser_use", "computer_use", "image_generation", "view_image", "skill_search", "tool_suggest", "plugins",
           "hooks", "goals"].flatMap { ["--disable", $0] }
        + ["-c", #"web_search="disabled""#]

    /// Antigravity for this run only (`--settings` is never saved): strict tool permission, no reach outside the
    /// workspace, the terminal sandbox on, and every command, file, web page and MCP permission denied, so a
    /// helper agent it starts is denied too. Its own server-side web search cannot be switched off.
    static let antigravitySettings = #"{"agentMode":"","toolPermission":"strict","allowNonWorkspaceAccess":false,"#
        + #""enableTerminalSandbox":true,"permissions":{"deny":["command(*)","read_file(*)","write_file(*)","#
        + #""read_url(*)","execute_url(*)","download_url(*)","mcp(*)"]}}"#

    /// The whole argument list (every flag its own argument, no shell). `prompt` is the user text; only Antigravity
    /// takes it as an argument. `timeout` is how many seconds the run may take when it is not this assistant's usual
    /// `timeoutSeconds` (the recap); only Antigravity has a flag for it. `screen`: how a picture goes along (see
    /// `ScreenAttachment`): Claude adds `--input-format stream-json` for `.stdin`, Codex adds `--image=<file>` for `.file`
    /// (the `=` form, so the final `-` is never read as another file), Antigravity ignores it. `.none` changes nothing.
    public func arguments(plan: ChatPlan, askModel: String, rules: String, prompt: String, timeout: Int? = nil,
                          screen: ScreenAttachment = .none) -> [String] {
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
            let input = screen == .stdin ? ["--input-format", "stream-json"] : []
            return ["-p"] + input + ["--output-format", "stream-json", "--include-partial-messages", "--verbose"] + chat
                + ["--tools", "", "--setting-sources", "", "--strict-mcp-config", "--settings",
                   #"{"alwaysThinkingEnabled":false}"#] + model + ["--append-system-prompt", rules]
        case .codex:
            var args = ["exec", "--json", "--skip-git-repo-check", "-s", "read-only"] + Self.codexLockdown + model
            if !plan.save { args.append("--ephemeral") }
            if let id = plan.continueId { args += [plan.fork ? "fork" : "resume", id] }
            if case .file(let path) = screen { args.append("--image=\(path)") }
            return args + ["-"]
        case .antigravity:
            var args = ["-p", Self.withRules(rules, prompt), "--output-format", "stream-json"] + model
                + ["--print-timeout", "\(timeout ?? timeoutSeconds)s", "--disable-slash-commands", "--settings", Self.antigravitySettings]
            if let id = plan.continueId { args += ["--conversation", id] }   // it adds to that chat: there is no fork
            return args
        }
    }
}
