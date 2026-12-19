import Foundation
import PresenterCore

/// Reads the lines one assistant prints, with its own stream reader.
struct AnswerReader {
    private enum Kind { case claude(ClaudeStream), codex(CodexStream), antigravity(AntigravityStream) }
    private var kind: Kind

    init(_ assistant: Assistant, timeout: Int) {
        switch assistant {
        case .claude: kind = .claude(ClaudeStream())
        case .codex: kind = .codex(CodexStream())
        case .antigravity: kind = .antigravity(AntigravityStream(timeout: timeout))
        }
    }

    mutating func read(line: String) -> [ClaudeEvent] {
        switch kind {
        case .claude(var s): defer { kind = .claude(s) }; return s.read(line: line)
        case .codex(var s): defer { kind = .codex(s) }; return s.read(line: line)
        case .antigravity(var s): defer { kind = .antigravity(s) }; return s.read(line: line)
        }
    }
}

/// One ask: its process, its stream and the rule that the stream ends once. Safe to use from any thread.
final class AskRun: @unchecked Sendable {
    let child = AskChild()
    let assistant: Assistant
    /// Seconds before the run is stopped for taking too long (the assistant's usual limit unless the caller gave one).
    let timeoutSeconds: Int
    private let continuation: AsyncStream<ClaudeEvent>.Continuation
    private let lock = NSLock()
    private var finished = false
    private var errorText = ""
    private var tempFile: String?

    init(_ assistant: Assistant, _ continuation: AsyncStream<ClaudeEvent>.Continuation, timeout: Int? = nil) {
        self.assistant = assistant
        self.timeoutSeconds = timeout ?? assistant.timeoutSeconds
        self.continuation = continuation
    }

    var isFinished: Bool { lock.withLock { finished } }

    /// Passes events on until the first done or failed, then ends the stream. True once it has ended.
    @discardableResult
    func deliver(_ events: [ClaudeEvent]) -> Bool {
        lock.withLock {
            for event in events where !finished {
                switch event {
                case .text, .session: continuation.yield(event)
                case .done: end(with: .done)
                case .failed(let text):
                    end(with: .failed(AskFailure(failureText: text, assistant: assistant).message(for: assistant)))
                }
            }
            return finished
        }
    }

    func fail(_ failure: AskFailure) { lock.withLock { if !finished { end(with: .failed(failure.message(for: assistant))) } } }

    /// No answer in time: ends the stream with the failure and kills the process.
    func timeOut() {
        lock.withLock {
            guard !finished else { return }
            end(with: .failed(AskFailure.timedOut(seconds: timeoutSeconds).message(for: assistant)))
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

    /// Starts the process unless the ask already ended. Nil if it did not start.
    func launch(_ spec: AskChild.Spec) -> AskChild.Pipes? {
        lock.withLock {
            guard !finished else { return nil }
            if let pipes = child.start(spec) { return pipes }
            end(with: .failed(AskFailure.other("Could not start \(assistant.shortName)").message))
            return nil
        }
    }

    /// A file only this run needs (Codex's screen picture). It is deleted when the process has exited, or at once if
    /// the process never started (`removeTempFile`).
    func keep(tempFile path: String) { lock.withLock { tempFile = path } }

    func removeTempFile() {
        if let path = lock.withLock({ () -> String? in defer { tempFile = nil }; return tempFile }) { ScreenTempFile.delete(path) }
    }

    func addError(_ text: String) { lock.withLock { if errorText.count < 8000 { errorText += text } } }

    /// The process is gone. If it never gave an answer or an error, that is a failure now, not after the time limit.
    func exited() {
        removeTempFile()
        let text = lock.withLock { errorText }
        fail(AskFailure.afterExit(stderr: text, assistant: assistant))
    }

    private func end(with event: ClaudeEvent) {   // the lock is held
        continuation.yield(event)
        continuation.finish()
        finished = true
    }

    private func kill() { child.stop() }   // the lock is held: SIGTERM, then SIGKILL, to the whole process group

    /// Reads off the main thread: stdout line by line through the assistant's stream reader, stderr into the run.
    static func read(_ run: AskRun, stdout: FileHandle, stderr: FileHandle) {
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
            var reader = AnswerReader(run.assistant, timeout: run.timeoutSeconds)
            var buffer = Data()
            while true {
                let chunk = stdout.availableData
                if chunk.isEmpty { break }
                if run.isFinished { continue }   // after the answer ended: read and drop
                buffer.append(chunk)
                while let newline = buffer.firstIndex(of: 10) {
                    let line = String(decoding: buffer[buffer.startIndex..<newline], as: UTF8.self)
                    buffer.removeSubrange(buffer.startIndex...newline)
                    if run.deliver(reader.read(line: line)) { break }
                }
            }
            if !run.isFinished, !buffer.isEmpty { run.deliver(reader.read(line: String(decoding: buffer, as: UTF8.self))) }
            run.child.wait()
            errorsRead.wait()
            run.exited()
        }
    }
}

/// Runs a short command and gives its status and output, or nil if it did not start or did not finish in `timeout`
/// seconds (then it and what it started are killed: see `CommandCapture`).
func captureOutput(_ path: String, _ args: [String], environment: [String: String], timeout: Double) async -> (status: Int32, text: String)? {
    await withCheckedContinuation { continuation in
        DispatchQueue.global().async {
            continuation.resume(returning: CommandCapture.run(path, args, environment: environment, timeout: timeout))
        }
    }
}
