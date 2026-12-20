import Foundation
import PresenterCore

/// What `--ask-check` was told on the command line.
struct AskCheckOptions {
    var question: String
    var second: String?
    var model = "haiku"
    var assistant = Assistant.claude
    var chat: String?
    var save = false
    var inPlace = false
    var twice = false
    /// A picture file (PNG or JPEG) to send with the question, as a screen Ask does. Developer flag: it sends whatever
    /// file it is given, and never takes a picture itself.
    var image: String?

    /// `--ask-check "<question>" [--model sonnet] [--twice] [--second "<question>"] [--assistant claude|codex|antigravity]
    /// [--chat <id>] [--save] [--in-place] [--image <file>]`; nil if the question is missing or a value is not understood.
    init?(_ args: [String], at i: Int) {
        guard i + 1 < args.count else { return nil }
        func value(_ flag: String) -> String? { args.firstIndex(of: flag).flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil } }
        question = args[i + 1]
        second = value("--second")
        model = value("--model") ?? "haiku"
        if let name = value("--assistant") {
            guard let a = Assistant(rawValue: name) else { return nil }
            assistant = a
        }
        chat = value("--chat")
        save = args.contains("--save")
        inPlace = args.contains("--in-place")
        twice = args.contains("--twice")
        image = value("--image")
    }
}

/// "image/png" or "image/jpeg" by the file's first bytes; nil for anything else.
private func imageType(_ data: Data) -> String? {
    if data.starts(with: [0x89, 0x50, 0x4E, 0x47]) { return "image/png" }
    if data.starts(with: [0xFF, 0xD8, 0xFF]) { return "image/jpeg" }
    return nil
}

/// How many `screen-*` temp files are in the ask folder (a run deletes its own when it ends).
private func screenFilesLeft() -> Int {
    let names = (try? FileManager.default.contentsOfDirectory(atPath: ScreenTempFile.folder)) ?? []
    return names.filter { $0.hasPrefix("screen-") && ($0.hasSuffix(".jpg") || $0.hasSuffix(".png")) }.count
}

extension AssistantRunner {
    /// Asks one question (or two) and prints the plan, the chat id, the answer and the timings. `CUELINE_CLAUDE=/path`
    /// swaps Claude's binary (used only here) and runs the question twice. With `--save` the second run continues
    /// the first run's chat, as Ask does during a call;
    /// `--in-place` continues the `--chat` itself (Claude, Codex) instead of a copy of it. True if every run gave an answer (the caller exits 0, else 1).
    static func askCheck(_ options: AskCheckOptions) async -> Bool {
        let env = ProcessInfo.processInfo.environment["CUELINE_CLAUDE"]
        let runner = AssistantRunner(override: env.map { URL(fileURLWithPath: $0) })
        let assistant = options.assistant
        guard let url = await runner.resolve(assistant) else { print(AskFailure.notInstalled.message(for: assistant)); return false }
        print("\(assistant.binaryName): \(url.path)")
        print("version: \(await runner.version(assistant) ?? "unknown")")
        let home = ProcessInfo.processInfo.environment["HOME"] ?? NSHomeDirectory()
        let picked = options.chat.map {
            ChatRef(id: $0, title: "", updated: Date(), folder: assistant == .claude ? ClaudeChatFolder.find(id: $0, home: home) : nil)
        }
        var calls = CallChats()
        var allAnswered = true
        // The picture of a screen Ask, from a file given on the command line (never a capture).
        var shot: ScreenShot?
        if let path = options.image {
            guard let data = FileManager.default.contents(atPath: path), let type = imageType(data) else {
                print("cannot read a PNG or JPEG at \(path)")
                return false
            }
            guard assistant.acceptsImage else { print(ScreenAsk.antigravityNote); return false }
            shot = ScreenShot(data: data, mediaType: type, width: 0, height: 0)
            print("image: \((path as NSString).lastPathComponent) (\(data.count) bytes, \(type))")
        }
        let runs = options.twice || env != nil ? 2 : 1
        for n in 1...runs {
            let question = n == 2 ? (options.second ?? options.question) : options.question
            var plan = calls.plan(assistant: assistant, picked: picked, save: options.save, inPlace: options.inPlace,
                                  folderExists: { FileManager.default.fileExists(atPath: $0) }, now: Date())
            let callPlan = plan
            if shot != nil { plan = plan.forScreen(assistant: assistant, picked: picked?.id) }   // a picture is never written into a kept chat
            print("--- ask \(n) (\(assistant.shortName), model \(options.model))")
            // A Claude copy gets the picked chat's recent conversation as text, as the app does.
            var excerpt: String?
            var planText = plan.continueId.map { (plan.fork ? "fork " : "continue ") + $0 } ?? "new chat"
            if let source = plan.excerptOf {
                let found = ClaudeChatFolder.excerpt(id: source, home: home)
                excerpt = found.text
                switch found {
                case .text(let t): planText = "copy of \(source) as text (\(t.count) characters)"
                case .noConversation: planText = "copy of \(source) as text (no conversation)"
                case .notFound: planText = "copy of \(source) as text (chat not found)"
                }
            }
            // A copy runs in the ask folder: the picked chat's folder matters only when the chat itself is continued.
            if let folder = plan.folder { print("chat folder: \(folder)") }
            print("plan: \(planText), "
                  + "\(plan.save ? "saved" : "not saved")" + (plan.name.map { ", named \"\($0)\"" } ?? ""))
            let start = Date()
            var first: Double?
            var session: String?
            var answer = AskAnswer()
            let id = answer.begin()
            var outcome = AskAnswer.Outcome.ignore
            let prompt = excerpt != nil || shot != nil
                ? AskPrompt.user(heard: "Them: \(question)", script: ScriptContext(title: "", section: "", lines: [], current: 0),
                                 pickedChat: excerpt, screenAttached: shot != nil)
                : question
            let rules = AskPrompt.rules(mode: .general, custom: "", screen: shot != nil)
            for await event in runner.ask(user: prompt, assistant: assistant, askModel: options.model, plan: plan, rules: rules, screen: shot) {
                if case .text = event, first == nil { first = Date().timeIntervalSince(start) }
                if case .session(let s) = event { session = s }
                let o = answer.take(event, for: id, assistant: assistant)
                if o != .ignore { outcome = o }
                if o != .ignore, answer.stoppedToolCall { runner.cancel(); break }   // as the app does: stop the process
            }
            if answer.stoppedToolCall { print("tool call stopped") }
            let secs = { (t: Double?) in t.map { String(format: "%.2f s", $0) } ?? "none" }
            print("session: \(session ?? "none")")
            if shot == nil { calls.finished(outcome, session: session, plan: callPlan) }   // a screen Ask is never the call's chat
            if shot != nil {
                let attached = runner.lastArguments.contains("--input-format") ? "inside stdin (stream-json)"
                    : runner.lastArguments.contains { $0.hasPrefix("--image=") } ? "as a temp file (--image)" : "NOT ATTACHED"
                // The run deletes its own file when the process has exited, a moment after the answer: wait for that.
                var left = screenFilesLeft()
                for _ in 0..<50 where left > 0 { try? await Task.sleep(for: .milliseconds(100)); left = screenFilesLeft() }
                print("picture: \(attached); temp files in the ask folder once the run ended: \(left)")
            }
            switch outcome {
            case .done(let text): print("answer: \(text)")
            case .cutOff(let text): print("answer: \(text)")
            case .failed(let message): print(message); allAnswered = false
            case .ignore, .text: print("no answer"); allAnswered = false
            }
            print("first word: \(secs(first))")
            print("total: \(secs(Date().timeIntervalSince(start)))")
        }
        if let chat = calls.current(assistant: assistant, pickedId: options.chat, save: options.save, inPlace: options.inPlace) {
            print("open later: \(chat.openLater(askFolder: ClaudeLaunch.askFolderPath(home: NSHomeDirectory())))")
        }
        runner.cancel()
        return allAnswered
    }
}
