import Foundation
import PresenterCore

/// Runs the user's own Claude Code, Codex or Antigravity (their own login, never an API key) and streams the answer.
@MainActor
final class AssistantRunner {
    private static var found: [Assistant: URL] = [:]
    private static var missing: [Assistant: Date] = [:]   // when a lookup found nothing: not run again for a minute
    private let override: URL?
    private var current: AskRun?
    /// The rules of the latest `ask`, so --ask-flow-check can see that a mode's rules reached the runner.
    private(set) var lastRules: String?
    /// The arguments and the size of the stdin data of the latest run, so --ask-flow-check can see that a screen picture
    /// went along (the size only: the picture itself is never kept).
    private(set) var lastArguments: [String] = []
    private(set) var lastInputSize = 0
    private var timer: Task<Void, Never>?

    /// `override` swaps Claude's binary and is only for `--ask-check` and `--ask-flow-check`; normal running always
    /// finds each binary itself.
    init(override: URL? = nil) {
        self.override = override
        signal(SIGPIPE, SIG_IGN)   // an assistant that exits early must not kill the app when we write to it
    }

    /// Where the assistant is installed: the usual folders, then the user's own shell, then nvm's folders. The shell
    /// is interactive as well as login (`-lic`) because nvm is set up in ~/.zshrc, which a plain login shell skips:
    /// Codex from nvm is found only that way.
    static func find(_ assistant: Assistant) async -> URL? {
        let fm = FileManager.default
        if let known = found[assistant], fm.isExecutableFile(atPath: known.path) { return known }   // it can move in an update
        if let when = missing[assistant], Date().timeIntervalSince(when) < 60 { return nil }
        let home = NSHomeDirectory()
        var path = assistant.candidates(home: home).first(where: fm.isExecutableFile)
        if path == nil, let out = await captureOutput("/bin/zsh", ["-lic", assistant.shellLookup],
                                                      environment: ClaudeLaunch.environment(from: ProcessInfo.processInfo.environment, home: home),
                                                      timeout: 6), out.status == 0 {
            path = ClaudeLaunch.path(fromShell: out.text).flatMap { fm.isExecutableFile(atPath: $0) ? $0 : nil }
        }
        if path == nil { path = nvmInstall(assistant, home: home) }
        found[assistant] = path.map { URL(fileURLWithPath: $0) }
        missing[assistant] = path == nil ? Date() : nil
        return found[assistant]
    }

    /// The newest `~/.nvm/versions/node/*/bin/<command>`, if the shell could not say.
    private static func nvmInstall(_ assistant: Assistant, home: String) -> String? {
        let root = "\(home)/.nvm/versions/node"
        let versions = ((try? FileManager.default.contentsOfDirectory(atPath: root)) ?? [])
            .sorted { $0.compare($1, options: .numeric) == .orderedDescending }
        return versions.map { "\(root)/\($0)/bin/\(assistant.binaryName)" }.first(where: FileManager.default.isExecutableFile)
    }

    func version(_ assistant: Assistant) async -> String? {
        guard let url = await resolve(assistant),
              let out = await Self.capture(url, assistant, ["--version"], timeout: 5), out.status == 0 else { return nil }
        let line = out.text.split(whereSeparator: \.isNewline).first.map { $0.trimmingCharacters(in: .whitespaces) } ?? ""
        return line.isEmpty ? nil : line
    }

    /// A tiny question with the Faster model, to see that the assistant is installed, signed in and answering. It is
    /// never saved, except by Antigravity, which keeps every chat. Gives the version.
    func test(_ assistant: Assistant = .claude) async -> Result<String, AskFailure> {
        var failure: AskFailure?
        var done = false
        for await event in ask(user: "Reply with the single word OK", assistant: assistant, askModel: "haiku", plan: .plain) {
            if case .failed(let message) = event { failure = AskFailure(message: message) }
            if case .done = event { done = true }
        }
        if let failure { return .failure(failure) }
        guard done else { return .failure(.other("The test was stopped.")) }
        return .success(await version(assistant) ?? assistant.shortName)
    }

    /// Streams the answer to `user`. A second ask stops the first. The stream ends at the first done or failed; with
    /// neither within the assistant's time limit the process is killed and it fails with "No answer in N s".
    /// `.session(id)` arrives once, as the assistant reports its chat. `askModel` is "haiku" (Faster) or "sonnet".
    /// `rules` is the system text for this Ask (the mode and the presenter's own instructions are in it); the default is
    /// the plain rules, for a connection test and the checks. `timeout` is the limit in seconds when it is not the
    /// assistant's usual one (the recap runs on its own runner with a longer one). `screen` is a picture of the screen:
    /// Claude gets it inside stdin, Codex through a temp file that is deleted when the run ends, Antigravity cannot take
    /// one and it is left out. The caller has already made `plan` and `rules` for a screen Ask (`ChatPlan.forScreen`).
    func ask(user: String, assistant: Assistant = .claude, askModel: String, plan: ChatPlan = .plain,
             rules: String = AskPrompt.rules, timeout: Int? = nil, screen: ScreenShot? = nil) -> AsyncStream<ClaudeEvent> {
        cancel()
        lastRules = rules
        let (stream, continuation) = AsyncStream<ClaudeEvent>.makeStream()
        let run = AskRun(assistant, continuation, timeout: timeout)
        continuation.onTermination = { if case .cancelled = $0 { run.cancel() } }
        current = run
        timer = Task {
            try? await Task.sleep(for: .seconds(run.timeoutSeconds))
            if !Task.isCancelled { run.timeOut() }
        }
        Task { await start(run, user: user, askModel: askModel, plan: plan, rules: rules, screen: screen) }
        return stream
    }

    func cancel() {
        timer?.cancel()
        timer = nil
        current?.cancel()
        current = nil
    }

    func resolve(_ assistant: Assistant) async -> URL? {
        if assistant == .claude, let override { return override }
        return await Self.find(assistant)
    }

    private func start(_ run: AskRun, user: String, askModel: String, plan: ChatPlan, rules: String, screen: ScreenShot?) async {
        let assistant = run.assistant
        guard let url = await resolve(assistant) else { run.fail(.notInstalled); return }
        let home = NSHomeDirectory()
        let askFolder = ClaudeLaunch.askFolderPath(home: home)
        let fm = FileManager.default
        try? fm.createDirectory(atPath: askFolder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        try? fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: askFolder)

        // The picture: inside stdin for Claude, a temp file for Codex that the run deletes when it ends.
        var attachment = ScreenAttachment.none
        if let screen, assistant.acceptsImage {
            if assistant == .claude { attachment = .stdin } else if let path = ScreenTempFile.write(screen, folder: askFolder) {
                attachment = .file(path)
                run.keep(tempFile: path)
            } else {
                run.fail(.other("Could not prepare the screen picture")); return
            }
        }
        let input = assistant.stdinData(rules: rules, user: user, screen: attachment == .stdin ? screen : nil)
        let arguments = assistant.arguments(plan: plan, askModel: askModel, rules: rules, prompt: user, timeout: run.timeoutSeconds,
                                            screen: attachment)
        // For the checks: the flags only. A long or multi-line value (Antigravity's -p prompt, which holds the heard words
        // and, for a recap, the call's text) is kept as its length, so no words outlive the run here.
        lastArguments = arguments.map { $0.count > 200 || $0.contains("\n") ? "<\($0.count) characters>" : $0 }
        lastInputSize = input?.count ?? 0
        let spec = AskChild.Spec(
            path: url.path,
            arguments: arguments,
            environment: assistant.environment(from: ProcessInfo.processInfo.environment, home: home,
                                               binaryFolder: url.deletingLastPathComponent().path),
            directory: plan.folder ?? askFolder,   // Claude resumes a picked chat in its own folder
            input: input)
        guard let pipes = run.launch(spec) else { run.removeTempFile(); return }

        if let data = spec.input, let writer = pipes.input {
            Thread.detachNewThread {
                try? writer.write(contentsOf: data)
                try? writer.close()
            }
        }
        AskRun.read(run, stdout: pipes.output, stderr: pipes.errors)
    }

    /// A short command run with the assistant's own environment (its folder first on PATH).
    private static func capture(_ url: URL, _ assistant: Assistant, _ args: [String], timeout: Double) async -> (status: Int32, text: String)? {
        let env = assistant.environment(from: ProcessInfo.processInfo.environment, home: NSHomeDirectory(),
                                        binaryFolder: url.deletingLastPathComponent().path)
        return await captureOutput(url.path, args, environment: env, timeout: timeout)
    }
}
