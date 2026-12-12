import Foundation
import PresenterCore

/// One ask: its process, its stream and the rule that the stream ends once. Safe to use from any thread.
private final class AskRun: @unchecked Sendable {
    let process = Process()
    private let continuation: AsyncStream<ClaudeEvent>.Continuation
    private let lock = NSLock()
    private var finished = false
    private var errorText = ""

    init(_ continuation: AsyncStream<ClaudeEvent>.Continuation) { self.continuation = continuation }

    var isFinished: Bool { lock.withLock { finished } }

    /// Passes events on until the first done or failed, then ends the stream. True once it has ended.
    @discardableResult
    func deliver(_ events: [ClaudeEvent]) -> Bool {
        lock.withLock {
            for event in events where !finished {
                switch event {
                case .text: continuation.yield(event)
                case .session: break   // not used yet
                case .done: end(with: .done)
                case .failed(let text): end(with: .failed(AskFailure(failureText: text).message))
                }
            }
            return finished
        }
    }

    func fail(_ failure: AskFailure) { lock.withLock { if !finished { end(with: .failed(failure.message)) } } }

    /// No answer in time: ends the stream with the failure and kills the process.
    func timeOut() {
        lock.withLock {
            guard !finished else { return }
            end(with: .failed(AskFailure.timedOut(seconds: Assistant.claude.timeoutSeconds).message))
            kill()
        }
    }

    /// Ends the stream with nothing more and kills the process (also after an answer, if it is still running).
    func cancel() {
        lock.withLock {
            if !finished { finished = true; continuation.finish() }
            kill()
        }
    }

    /// Starts the process unless the ask already ended. False if it did not start.
    func launch() -> Bool {
        lock.withLock {
            guard !finished else { return false }
            do { try process.run(); return true } catch {
                end(with: .failed(AskFailure.other("Could not start Claude Code: \(error.localizedDescription)").message))
                return false
            }
        }
    }

    func addError(_ text: String) { lock.withLock { if errorText.count < 8000 { errorText += text } } }

    /// The process is gone. If it never gave an answer or an error, that is a failure now, not after 30 s.
    func exited() {
        let text = lock.withLock { errorText }
        fail(AskFailure.afterExit(stderr: text))
    }

    private func end(with event: ClaudeEvent) {   // the lock is held
        continuation.yield(event)
        continuation.finish()
        finished = true
    }

    private func kill() {   // the lock is held
        guard process.isRunning else { return }
        process.terminate()
        let p = process
        DispatchQueue.global().asyncAfter(deadline: .now() + 2) {
            if p.isRunning { Darwin.kill(p.processIdentifier, SIGKILL) }
        }
    }
}

/// Runs the user's own `claude -p` (their Claude Code login, never an API key) and streams the answer.
@MainActor
final class ClaudeCode {
    private static var found: URL?
    private let override: URL?
    private var current: AskRun?
    private var timer: Task<Void, Never>?

    /// `override` is only for `--ask-check`; normal running always finds the binary itself.
    init(override: URL? = nil) {
        self.override = override
        signal(SIGPIPE, SIG_IGN)   // a Claude Code that exits early must not kill the app when we write to it
    }

    static func find() async -> URL? {
        if let found { return found }
        let fm = FileManager.default
        var path = ClaudeLaunch.candidates(home: NSHomeDirectory()).first(where: fm.isExecutableFile)
        if path == nil, let out = await capture("/bin/zsh", ["-lc", "command -v claude"], timeout: 2), out.status == 0 {
            path = ClaudeLaunch.path(fromShell: out.text).flatMap { fm.isExecutableFile(atPath: $0) ? $0 : nil }
        }
        found = path.map { URL(fileURLWithPath: $0) }
        return found
    }

    func version() async -> String? {
        guard let url = await resolve(),
              let out = await Self.capture(url.path, ["--version"], timeout: 5), out.status == 0 else { return nil }
        let text = out.text.trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty ? nil : text
    }

    /// A tiny question, to see that Claude Code is installed, signed in and answering. Gives the version.
    func test() async -> Result<String, AskFailure> {
        var failure: AskFailure?
        var done = false
        for await event in ask(user: "Reply with the single word OK", model: "haiku") {
            if case .failed(let message) = event { failure = AskFailure(message: message) }
            if case .done = event { done = true }
        }
        if let failure { return .failure(failure) }
        guard done else { return .failure(.other("The test was stopped.")) }
        return .success(await version() ?? "Claude Code")
    }

    /// Streams the answer to `user` (sent on stdin). A second ask stops the first. The stream ends at the first
    /// done or failed; with neither after 30 s the process is killed and it fails with "No answer in 30 s".
    func ask(user: String, model: String) -> AsyncStream<ClaudeEvent> {
        cancel()
        let (stream, continuation) = AsyncStream<ClaudeEvent>.makeStream()
        let run = AskRun(continuation)
        continuation.onTermination = { if case .cancelled = $0 { run.cancel() } }
        current = run
        timer = Task {
            try? await Task.sleep(for: .seconds(Assistant.claude.timeoutSeconds))
            if !Task.isCancelled { run.timeOut() }
        }
        Task { await start(run, user: user, model: model) }
        return stream
    }

    func cancel() {
        timer?.cancel()
        timer = nil
        current?.cancel()
        current = nil
    }

    private func resolve() async -> URL? {
        if let override { return override }
        return await Self.find()
    }

    private func start(_ run: AskRun, user: String, model: String) async {
        guard let url = await resolve() else { run.fail(.notInstalled); return }
        let home = NSHomeDirectory()
        let folder = ClaudeLaunch.askFolderPath(home: home)
        let fm = FileManager.default
        try? fm.createDirectory(atPath: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        try? fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: folder)

        let p = run.process
        p.executableURL = url
        p.arguments = ClaudeLaunch.arguments(model: model, rules: AskPrompt.rules)
        p.environment = ClaudeLaunch.environment(from: ProcessInfo.processInfo.environment, home: home)
        p.currentDirectoryURL = URL(fileURLWithPath: folder)
        let input = Pipe(), output = Pipe(), errors = Pipe()
        p.standardInput = input
        p.standardOutput = output
        p.standardError = errors
        guard run.launch() else { return }

        let prompt = Data(user.utf8)
        let writer = input.fileHandleForWriting
        Thread.detachNewThread {
            try? writer.write(contentsOf: prompt)
            try? writer.close()
        }
        Self.read(run, stdout: output.fileHandleForReading, stderr: errors.fileHandleForReading)
    }

    /// Reads off the main thread: stdout line by line through `ClaudeStream`, stderr into the run.
    private nonisolated static func read(_ run: AskRun, stdout: FileHandle, stderr: FileHandle) {
        let errorsRead = DispatchSemaphore(value: 0)
        Thread.detachNewThread {
            while true {
                let chunk = stderr.availableData
                if chunk.isEmpty { break }
                run.addError(String(decoding: chunk, as: UTF8.self))
            }
            errorsRead.signal()
        }
        Thread.detachNewThread {
            var stream = ClaudeStream()
            var buffer = Data()
            while true {
                let chunk = stdout.availableData
                if chunk.isEmpty { break }
                if run.isFinished { continue }   // after the answer ended: read and drop
                buffer.append(chunk)
                while let newline = buffer.firstIndex(of: 10) {
                    let line = String(decoding: buffer[buffer.startIndex..<newline], as: UTF8.self)
                    buffer.removeSubrange(buffer.startIndex...newline)
                    if run.deliver(stream.read(line: line)) { break }
                }
            }
            if !run.isFinished, !buffer.isEmpty { run.deliver(stream.read(line: String(decoding: buffer, as: UTF8.self))) }
            run.process.waitUntilExit()
            errorsRead.wait()
            run.exited()
        }
    }

    /// Runs a short command and gives its status and output, or nil if it did not finish in `timeout` seconds.
    private nonisolated static func capture(_ path: String, _ args: [String], timeout: Double) async -> (status: Int32, text: String)? {
        await withCheckedContinuation { continuation in
            DispatchQueue.global().async {
                let p = Process()
                p.executableURL = URL(fileURLWithPath: path)
                p.arguments = args
                p.environment = ClaudeLaunch.environment(from: ProcessInfo.processInfo.environment, home: NSHomeDirectory())
                let out = Pipe()
                p.standardOutput = out
                p.standardError = FileHandle.nullDevice
                p.standardInput = FileHandle.nullDevice
                let exited = DispatchSemaphore(value: 0), read = DispatchSemaphore(value: 0)
                p.terminationHandler = { _ in exited.signal() }
                guard (try? p.run()) != nil else { continuation.resume(returning: nil); return }
                nonisolated(unsafe) var data = Data()
                Thread.detachNewThread {
                    data = out.fileHandleForReading.readDataToEndOfFile()
                    read.signal()
                }
                if exited.wait(timeout: .now() + timeout) == .timedOut {
                    p.terminate()
                    continuation.resume(returning: nil)
                    return
                }
                _ = read.wait(timeout: .now() + 1)
                continuation.resume(returning: (p.terminationStatus, String(decoding: data, as: UTF8.self)))
            }
        }
    }
}

extension ClaudeCode {
    /// `--ask-check "<question>" [--model sonnet] [--twice]`: prints what was found, the answer and the timings.
    /// `CUELINE_CLAUDE=/path` swaps the binary (used only here) and runs the question twice.
    /// True if every run gave an answer (the caller exits 0, else 1).
    static func askCheck(question: String, model: String, twice: Bool) async -> Bool {
        let env = ProcessInfo.processInfo.environment["CUELINE_CLAUDE"]
        let claude = ClaudeCode(override: env.map { URL(fileURLWithPath: $0) })
        guard let url = await claude.resolve() else { print(AskFailure.notInstalled.message); return false }
        print("claude: \(url.path)")
        print("version: \(await claude.version() ?? "unknown")")
        var allAnswered = true
        for n in 1...(twice || env != nil ? 2 : 1) {
            let start = Date()
            var first: Double?
            var answer = ""
            var failure: String?
            for await event in claude.ask(user: question, model: model) {
                switch event {
                case .text(let t):
                    if first == nil { first = Date().timeIntervalSince(start) }
                    answer += t
                case .failed(let message): failure = message
                case .done, .session: break
                }
            }
            let secs = { (t: Double?) in t.map { String(format: "%.2f s", $0) } ?? "none" }
            print("--- ask \(n) (model \(model))")
            if failure != nil || answer.isEmpty { allAnswered = false }
            if let failure { print(failure) } else { print("answer: \(answer)") }
            print("first word: \(secs(first))")
            print("total: \(secs(Date().timeIntervalSince(start)))")
        }
        claude.cancel()
        return allAnswered
    }
}
