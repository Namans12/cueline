import Foundation
import PresenterCore

private let noDashes = ["\u{2014}", "\u{2013}"]

private let jsonSetting = #"{"alwaysThinkingEnabled":false}"#
private let callName = "Cueline call, 12 Dec 14:05"

private func plan(id: String? = nil, fork: Bool = false, save: Bool = false, name: String? = nil,
                  folder: String? = nil, earlier: Bool = true, excerptOf: String? = nil) -> ChatPlan {
    ChatPlan(continueId: id, fork: fork, save: save, name: name, folder: folder, includeEarlier: earlier, excerptOf: excerptOf)
}

private func claudeArgs(_ lead: [String], _ model: String, _ rules: String) -> [String] {
    ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose"] + lead
        + ["--tools", "", "--setting-sources", "", "--strict-mcp-config", "--settings", jsonSetting,
           "--model", model, "--append-system-prompt", rules]
}

/// Codex answers only: the user's own config.toml (MCP servers, notify hooks) and rules are not read, and every
/// feature that lets the model run something (shell, code mode, apps, plugins, hooks, browser, computer use,
/// helper agents, web search, images, goals) is off. Auth still works.
private let codexLockdown = [
    "--ignore-user-config", "--ignore-rules",
    "--disable", "shell_tool", "--disable", "unified_exec", "--disable", "code_mode_host",
    "--disable", "multi_agent", "--disable", "multi_agent_v2", "--disable", "sleep_tool",
    "--disable", "apps", "--disable", "browser_use", "--disable", "computer_use",
    "--disable", "image_generation", "--disable", "view_image", "--disable", "skill_search",
    "--disable", "tool_suggest", "--disable", "plugins", "--disable", "hooks", "--disable", "goals",
    "-c", "web_search=\"disabled\"",
]

/// Antigravity: strict tool permission, no workspace escape, terminal sandbox, and every file, command, web page
/// and MCP permission denied. This session only (`--settings` is never saved).
private let agySettings = #"{"agentMode":"","toolPermission":"strict","allowNonWorkspaceAccess":false,"# +
    #""enableTerminalSandbox":true,"permissions":{"deny":["command(*)","read_file(*)","write_file(*)","# +
    #""read_url(*)","execute_url(*)","download_url(*)","mcp(*)"]}}"#

private func codexArgs(_ effort: String, _ tail: [String]) -> [String] {
    ["exec", "--json", "--skip-git-repo-check", "-s", "read-only"] + codexLockdown
        + ["-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"\(effort)\""] + tail + ["-"]
}

private func agyArgs(_ prompt: String, _ model: String, _ seconds: Int, _ tail: [String]) -> [String] {
    ["-p", prompt, "--output-format", "stream-json", "--model", model, "--print-timeout", "\(seconds)s",
     "--disable-slash-commands", "--settings", agySettings] + tail
}

/// Checks for the assistants: names, models, timeouts, where to find them, their environment, their arguments
/// for every chat plan, the settings that remember the choice, and the failure wording.
func assistantChecks() {
    check("assistants have the three names, in order, and Claude is the default") {
        precondition(Assistant.allCases == [.claude, .codex, .antigravity])
        precondition(Assistant.claude.displayName == "Claude Code")
        precondition(Assistant.codex.displayName == "Codex (ChatGPT)")
        precondition(Assistant.antigravity.displayName == "Antigravity (Gemini)")
        precondition(Assistant.allCases.map(\.rawValue) == ["claude", "codex", "antigravity"])
        for a in Assistant.allCases { for d in noDashes { precondition(!a.displayName.contains(d)) } }
        precondition(Assistant.codex.binaryName == "codex" && Assistant.antigravity.binaryName == "agy")
    }

    check("Faster and Smarter map to each assistant's model flags") {
        precondition(Assistant.claude.modelArguments(askModel: "haiku") == ["--model", "haiku"])
        precondition(Assistant.claude.modelArguments(askModel: "sonnet") == ["--model", "sonnet"])
        precondition(Assistant.codex.modelArguments(askModel: "haiku")
                     == ["-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"low\""])
        precondition(Assistant.codex.modelArguments(askModel: "sonnet")
                     == ["-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"medium\""])
        precondition(Assistant.antigravity.modelArguments(askModel: "haiku") == ["--model", "gemini-4-hydrogen-low"])
        precondition(Assistant.antigravity.modelArguments(askModel: "sonnet") == ["--model", "gemini-4-hydrogen-medium"])
        precondition(Assistant.codex.modelArguments(askModel: "nonsense") == Assistant.codex.modelArguments(askModel: "haiku"),
                     "an unknown model means Faster")
    }

    check("no answer in time: 30, 45 and 60 seconds") {
        precondition(Assistant.claude.timeoutSeconds == 30)
        precondition(Assistant.codex.timeoutSeconds == 45)
        precondition(Assistant.antigravity.timeoutSeconds == 60)
    }

    check("each binary is looked for in three places, then in the login shell") {
        precondition(Assistant.claude.candidates(home: "/Users/x") == ClaudeLaunch.candidates(home: "/Users/x"))
        precondition(Assistant.codex.candidates(home: "/Users/x") == [
            "/Users/x/.local/bin/codex", "/opt/homebrew/bin/codex", "/usr/local/bin/codex"])
        precondition(Assistant.antigravity.candidates(home: "/Users/x") == [
            "/Users/x/.local/bin/agy", "/opt/homebrew/bin/agy", "/usr/local/bin/agy"])
        precondition(Assistant.claude.shellLookup == "command -v claude")
        precondition(Assistant.codex.shellLookup == "command -v codex")
        precondition(Assistant.antigravity.shellLookup == "command -v agy")
    }

    check("the environment drops every API key and switch, and puts the binary's folder first on PATH") {
        let all = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX",
                   "OPENAI_API_KEY", "OPENAI_BASE_URL", "GEMINI_API_KEY", "GOOGLE_API_KEY", "GOOGLE_GENAI_USE_VERTEXAI"]
        var input = ["HOME": "/Users/x", "PATH": "/usr/bin:/bin:/nvm/bin", "LANG": "en_GB.UTF-8"]
        for key in all { input[key] = "v" }
        for a in Assistant.allCases {
            let env = a.environment(from: input, home: "/Users/x", binaryFolder: "/nvm/bin")
            for key in all { precondition(env[key] == nil, "\(key) must not reach \(a)") }
            precondition(env["HOME"] == "/Users/x" && env["LANG"] == "en_GB.UTF-8")
            let path = (env["PATH"] ?? "").split(separator: ":").map(String.init)
            precondition(path.first == "/nvm/bin", "\(a): the binary's folder is first, got \(path)")
            precondition(path.filter { $0 == "/nvm/bin" }.count == 1, "and only once")
            for dir in ["/usr/bin", "/bin", "/Users/x/.local/bin", "/opt/homebrew/bin", "/usr/local/bin"] {
                precondition(path.contains(dir), "\(dir) stays on PATH")
            }
        }
        let none = Assistant.claude.environment(from: ["PATH": "/usr/bin"], home: "/Users/x", binaryFolder: nil)
        precondition((none["PATH"] ?? "").hasPrefix("/usr/bin:"), "no folder given: the app's own PATH stays first")
        let same = ClaudeLaunch.environment(from: input, home: "/Users/x")
        precondition(same["ANTHROPIC_API_KEY"] == nil, "Claude's own launcher still drops its keys")
    }

    check("Claude: the default plan gives exactly today's arguments") {
        for model in ["haiku", "sonnet"] {
            let now = Assistant.claude.arguments(plan: plan(), askModel: model, rules: "RULES", prompt: "ignored")
            let today = ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose",
                         "--no-session-persistence", "--tools", "", "--setting-sources", "",
                         "--strict-mcp-config", "--settings", jsonSetting,
                         "--model", model, "--append-system-prompt", "RULES"]
            precondition(now == today, "got \(now)")
            precondition(ClaudeLaunch.arguments(model: model, rules: "RULES") == today, "the old entry point is the same list")
        }
    }

    check("Claude: arguments for every plan, rules last, --no-session-persistence only when not saving, -n only with a name") {
        func args(_ p: ChatPlan) -> [String] { Assistant.claude.arguments(plan: p, askModel: "haiku", rules: "R", prompt: "U") }
        precondition(args(plan()) == claudeArgs(["--no-session-persistence"], "haiku", "R"))
        precondition(args(plan(save: true, name: callName))
                     == claudeArgs(["-n", callName], "haiku", "R"))
        precondition(args(plan(id: "c1", save: true))
                     == claudeArgs(["--resume", "c1"], "haiku", "R"))
        precondition(args(plan(id: "p1", fork: true))
                     == claudeArgs(["--no-session-persistence", "--resume", "p1", "--fork-session"], "haiku", "R"))
        precondition(args(plan(id: "p1", fork: true, save: true, name: callName))
                     == claudeArgs(["--resume", "p1", "--fork-session", "-n", callName], "haiku", "R"))
        let inPlace = args(plan(id: "p1", save: true))
        precondition(inPlace == claudeArgs(["--resume", "p1"], "haiku", "R"), "in place: \(inPlace)")
        precondition(!inPlace.contains("--fork-session") && !inPlace.contains("--no-session-persistence") && !inPlace.contains("-n"))
        for p in [plan(), plan(save: true), plan(id: "c", save: true), plan(id: "p", fork: true)] {
            precondition(args(p).last == "R" && !args(p).contains("-n"), "no name, no -n")
            precondition(args(p).contains("--no-session-persistence") == !p.save)
        }
    }

    check("Codex: arguments for every plan, --ephemeral only when not saving, prompt on stdin") {
        func args(_ p: ChatPlan, _ model: String = "haiku") -> [String] {
            Assistant.codex.arguments(plan: p, askModel: model, rules: "R", prompt: "U")
        }
        precondition(args(plan()) == codexArgs("low", ["--ephemeral"]))
        precondition(args(plan(save: true)) == codexArgs("low", []))
        precondition(args(plan(id: "c1", save: true)) == codexArgs("low", ["resume", "c1"]))
        precondition(args(plan(id: "p1", fork: true)) == codexArgs("low", ["--ephemeral", "fork", "p1"]))
        precondition(args(plan(id: "p1", fork: true, save: true)) == codexArgs("low", ["fork", "p1"]))
        precondition(args(plan(), "sonnet") == codexArgs("medium", ["--ephemeral"]))
        let inPlace = args(plan(id: "p1", save: true))
        precondition(Array(inPlace.suffix(3)) == ["resume", "p1", "-"] && !inPlace.contains("--ephemeral") && !inPlace.contains("fork"), "in place: \(inPlace)")
        precondition(!args(plan(save: true, name: callName)).contains("-n"), "Codex has no name flag")
        precondition(!args(plan()).contains("R") && !args(plan()).contains("U"), "the prompt is not an argument")
    }

    check("Codex and Antigravity Asks are answer only: no tools, no user config, no MCP (the lockdown is in every plan)") {
        for p in [plan(), plan(save: true), plan(id: "c", save: true), plan(id: "p", fork: true)] {
            let c = Assistant.codex.arguments(plan: p, askModel: "haiku", rules: "R", prompt: "U")
            for flag in ["--ignore-user-config", "--ignore-rules"] { precondition(c.contains(flag), "\(flag) in \(c)") }
            for f in ["shell_tool", "unified_exec", "code_mode_host", "multi_agent", "apps", "plugins", "hooks",
                      "browser_use", "computer_use"] {
                precondition(zip(c, c.dropFirst()).contains { $0 == "--disable" && $1 == f }, "--disable \(f) in \(c)")
            }
            precondition(c.contains("web_search=\"disabled\"") && !c.contains("--enable"), "web search off: \(c)")
            precondition(!c.contains("danger-full-access") && !c.contains("--dangerously-bypass-approvals-and-sandbox"))
            let a = Assistant.antigravity.arguments(plan: p, askModel: "haiku", rules: "R", prompt: "U")
            let i = a.firstIndex(of: "--settings")
            precondition(i != nil && a[i! + 1] == agySettings, "agy settings: \(a)")
            precondition(!a.contains("--dangerously-skip-permissions") && !a.contains("--mode"))
        }
        let obj = try! JSONSerialization.jsonObject(with: Data(agySettings.utf8)) as! [String: Any]
        let deny = (obj["permissions"] as! [String: Any])["deny"] as! [String]
        for kind in ["command", "read_file", "write_file", "read_url", "execute_url", "download_url", "mcp"] {
            precondition(deny.contains("\(kind)(*)"), "\(kind) is denied")
        }
        precondition(obj["toolPermission"] as? String == "strict")
        precondition(obj["permissions"] != nil && !deny.contains { $0.hasPrefix("unsandboxed") },
                     "agy ignores unsandboxed rules and warns, so there are none")
    }

    check("Antigravity: arguments for every plan, never a fork flag, the prompt is the -p value") {
        let both = "Instructions:\nR\n\nU"
        func args(_ p: ChatPlan, _ model: String = "haiku") -> [String] {
            Assistant.antigravity.arguments(plan: p, askModel: model, rules: "R", prompt: "U")
        }
        precondition(args(plan()) == agyArgs(both, "gemini-4-hydrogen-low", 60, []))
        precondition(args(plan(save: true)) == agyArgs(both, "gemini-4-hydrogen-low", 60, []))
        precondition(args(plan(id: "c1", save: true)) == agyArgs(both, "gemini-4-hydrogen-low", 60, ["--conversation", "c1"]))
        precondition(args(plan(id: "p1")) == agyArgs(both, "gemini-4-hydrogen-low", 60, ["--conversation", "p1"]))
        precondition(args(plan(id: "p1", save: true), "sonnet") == agyArgs(both, "gemini-4-hydrogen-medium", 60, ["--conversation", "p1"]))
        for p in [plan(id: "p1", fork: true), plan(id: "p1", fork: true, save: true, name: callName)] {
            let a = args(p)
            precondition(!a.contains("fork") && !a.contains("--fork-session") && !a.contains("-n"), "no fork, no name: \(a)")
            precondition(a == agyArgs(both, "gemini-4-hydrogen-low", 60, ["--conversation", "p1"]))
        }
    }

    check("stdin: Claude the user text only, Codex the instructions then the user text, Antigravity nothing (agy ignores stdin)") {
        precondition(Assistant.claude.stdinText(rules: "R", user: "U") == "U")
        precondition(Assistant.codex.stdinText(rules: "R", user: "U") == "Instructions:\nR\n\nU")
        precondition(Assistant.antigravity.stdinText(rules: "R", user: "U") == nil)
        precondition(Assistant.codex.stdinText(rules: AskPrompt.rules, user: "x")?.hasPrefix("Instructions:\n" + AskPrompt.rules) == true)
    }

    check("in place: ChatPlan.make for a picked chat gives Claude and Codex arguments that add to it, with no copy, no name, no discarding") {
        let pick = ChatRef(id: "p1", title: "T", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: nil)
        for save in [false, true] {
            let p = ChatPlan.make(assistant: .claude, callChat: nil, picked: pick, save: save, inPlace: true, folderExists: { _ in true }, now: Date())
            let c = Assistant.claude.arguments(plan: p, askModel: "haiku", rules: "R", prompt: "U")
            precondition(c == claudeArgs(["--resume", "p1"], "haiku", "R"), "claude save \(save): \(c)")
            let x = Assistant.codex.arguments(plan: ChatPlan.make(assistant: .codex, callChat: nil, picked: pick, save: save, inPlace: true,
                                                                  folderExists: { _ in true }, now: Date()), askModel: "haiku", rules: "R", prompt: "U")
            precondition(x == codexArgs("low", ["resume", "p1"]), "codex save \(save): \(x)")
        }
    }

    check("a Claude copy: ChatPlan.make gives arguments with no --resume and no --fork-session, saved or not") {
        let pick = ChatRef(id: "p1", title: "T", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: "/Users/x/proj")
        for save in [false, true] {
            let p = ChatPlan.make(assistant: .claude, callChat: nil, picked: pick, save: save, inPlace: false, folderExists: { _ in true },
                                  now: Date(timeIntervalSince1970: 1_800_000_000))
            let c = Assistant.claude.arguments(plan: p, askModel: "haiku", rules: "R", prompt: "U")
            precondition(!c.contains("--resume") && !c.contains("--fork-session") && !c.contains("p1"), "copy save \(save): \(c)")
            precondition(c.contains("--no-session-persistence") == !save && c.contains("-n") == save, "copy save \(save): \(c)")
        }
    }

    check("the session id is ignored by the answer, which keeps its text") {
        var a = AskAnswer()
        let q = a.begin()
        precondition(a.take(.session("abc"), for: q) == .ignore)
        precondition(a.take(.text("Hi"), for: q) == .text("Hi"))
        precondition(a.take(.session("abc"), for: q) == .ignore)
        precondition(a.take(.done, for: q) == .done("Hi"), "a session id does not end the answer")
        precondition(a.take(.session("abc"), for: q) == .ignore)
    }

    check("settings: assistant, save switch and picked chats default, save and load") {
        let s = PresenterSettings()
        precondition(s.askAssistant == .claude && s.askSaveChats == false && !s.askChatInPlace && s.askChats.isEmpty)
        let d = UserDefaults(suiteName: checkSuite)!
        defer { d.removePersistentDomain(forName: checkSuite) }
        var g = PresenterSettings()
        g.askAssistant = .codex
        g.askSaveChats = true
        g.askChatInPlace = true
        let ref = ChatRef(id: "t1", title: "Launch call", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: "/Users/x/p")
        g.askChats = ["codex": ref, "claude": ChatRef(id: "s1", title: "T", updated: Date(timeIntervalSince1970: 5), folder: nil)]
        g.save(d)
        let back = PresenterSettings.load(d)
        precondition(back.askAssistant == .codex && back.askSaveChats && back.askChatInPlace)
        precondition(back.askChats == g.askChats, "picked chats came back: \(back.askChats)")
        precondition(back.askChat(for: .codex) == ref && back.askChat(for: .antigravity) == nil)
    }

    check("settings: old data without the fields loads with the defaults, and bad values are lenient") {
        let old = #"{"theme":"glass","askModel":"sonnet","askHearing":"callerAndMe"}"#
        let s = try JSONDecoder().decode(PresenterSettings.self, from: Data(old.utf8))
        precondition(s.theme == "glass" && s.askModel == "sonnet")
        precondition(s.askAssistant == .claude && !s.askSaveChats && !s.askChatInPlace && s.askChats.isEmpty)
        let bad = #"{"askAssistant":"gemini-cli","askSaveChats":"yes","askChatInPlace":"yes","askChats":"nope"}"#
        let b = try JSONDecoder().decode(PresenterSettings.self, from: Data(bad.utf8))
        precondition(b.askAssistant == .claude, "an unknown assistant decodes as Claude")
        precondition(!b.askSaveChats && !b.askChatInPlace && b.askChats.isEmpty)
        let mixed = #"{"askChats":{"codex":{"id":"a","title":"T","updated":5},"claude":{"id":1},"robot":{"id":"z","title":"Z","updated":6}}}"#
        let m = try JSONDecoder().decode(PresenterSettings.self, from: Data(mixed.utf8))
        precondition(m.askChats.keys.sorted() == ["codex"], "a broken or unknown entry is dropped, the rest stays: \(m.askChats)")
    }
}
