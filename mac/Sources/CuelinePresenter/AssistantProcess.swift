import Foundation
import PresenterCore

/// Reads the lines one assistant prints, with its own stream reader.
struct AnswerReader {
    private enum Kind { case claude(ClaudeStream), codex(CodexStream), antigravity(AntigravityStream) }
    private var kind: Kind

    init(_ assistant: Assistant) {
        switch assistant {
        case .claude: kind = .claude(ClaudeStream())
        case .codex: kind = .codex(CodexStream())
        case .antigravity: kind = .antigravity(AntigravityStream())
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
    let process = Process()
    let assistant: Assistant
    private let continuation: AsyncStream<ClaudeEvent>.Continuation
    private let lock = NSLock()
    private var finished = false
    private var errorText = ""

    init(_ assistant: Assistant, _ continuation: AsyncStream<ClaudeEvent>.Continuation) {
        self.assistant = assistant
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
            end(with: .failed(AskFailure.timedOut(seconds: assistant.timeoutSeconds).message(for: assistant)))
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
                end(with: .failed(AskFailure.other("Could not start \(assistant.shortName): \(error.localizedDescription)").message))
                return false
            }
        }
    }

    func addError(_ text: String) { lock.withLock { if errorText.count < 8000 { errorText += text } } }

    /// The process is gone. If it never gave an answer or an error, that is a failure now, not after the time limit.
    func exited() {
        let text = lock.withLock { errorText }
        fail(AskFailure.afterExit(stderr: text, assistant: assistant))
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
            var reader = AnswerReader(run.assistant)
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
            run.process.waitUntilExit()
            errorsRead.wait()
            run.exited()
        }
    }
}

/// Runs a short command and gives its status and output, or nil if it did not finish in `timeout` seconds.
func captureOutput(_ path: String, _ args: [String], environment: [String: String], timeout: Double) async -> (status: Int32, text: String)? {
    await withCheckedContinuation { continuation in
        DispatchQueue.global().async {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: path)
            p.arguments = args
            p.environment = environment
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
