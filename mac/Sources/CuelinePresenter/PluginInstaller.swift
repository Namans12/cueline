import Foundation
import PresenterCore

/// Runs the user's own `claude plugin ...`, `codex mcp ...` and `agy mcp ...` commands for Settings. Never on the main
/// thread; each command is given `timeout` seconds. The environment is the same as for Ask: no API key or switch that
/// would move the command off the user's login, and the command's own folder first on PATH (Codex is a node script).
enum PluginInstaller {
    struct Result { let status: Int32; let out: String; let err: String }
    enum Outcome {
        case ran(Result)
        case couldNotStart
        case timedOut
    }

    static func run(_ binary: URL, _ args: [String], assistant: Assistant = .claude,
                    timeout: Double = PluginInstall.timeoutSeconds) async -> Outcome {
        await withCheckedContinuation { continuation in
            DispatchQueue.global().async {
                let p = Process()
                p.executableURL = binary
                p.arguments = args
                p.environment = assistant.environment(from: ProcessInfo.processInfo.environment, home: NSHomeDirectory(),
                                                      binaryFolder: binary.deletingLastPathComponent().path)
                p.currentDirectoryURL = URL(fileURLWithPath: NSTemporaryDirectory())
                let out = Pipe(), err = Pipe()
                p.standardOutput = out
                p.standardError = err
                p.standardInput = FileHandle.nullDevice
                let exited = DispatchSemaphore(value: 0)
                let outRead = DispatchSemaphore(value: 0), errRead = DispatchSemaphore(value: 0)
                p.terminationHandler = { _ in exited.signal() }
                guard (try? p.run()) != nil else { continuation.resume(returning: .couldNotStart); return }
                nonisolated(unsafe) var outData = Data(), errData = Data()
                Thread.detachNewThread { outData = out.fileHandleForReading.readDataToEndOfFile(); outRead.signal() }
                Thread.detachNewThread { errData = err.fileHandleForReading.readDataToEndOfFile(); errRead.signal() }
                if exited.wait(timeout: .now() + timeout) == .timedOut {
                    p.terminate()
                    if exited.wait(timeout: .now() + 1) == .timedOut { kill(p.processIdentifier, SIGKILL) }
                    continuation.resume(returning: .timedOut)
                    return
                }
                _ = outRead.wait(timeout: .now() + 1)
                _ = errRead.wait(timeout: .now() + 1)
                continuation.resume(returning: .ran(Result(status: p.terminationStatus,
                                                           out: String(decoding: outData, as: UTF8.self),
                                                           err: String(decoding: errData, as: UTF8.self))))
            }
        }
    }

    /// Nil when the command ran and exited 0, else the plain reason (could not start, no answer in time, or its own message).
    private static func failure(_ outcome: Outcome, _ assistant: Assistant) -> (Result?, String?) {
        switch outcome {
        case .couldNotStart: return (nil, PluginInstall.couldNotStart(assistant))
        case .timedOut: return (nil, PluginInstall.didNotAnswer(assistant))
        case .ran(let r):
            return r.status == 0 ? (r, nil) : (r, PluginInstall.failureMessage(stdout: r.out, stderr: r.err))
        }
    }

    static func isInstalled(_ claude: URL) async -> Bool {
        guard case .ran(let r) = await run(claude, PluginInstall.listPlugins, timeout: 15), r.status == 0 else { return false }
        return PluginInstall.isInstalled(listJSON: r.out)
    }

    /// Adds the marketplace, then installs the plugin. Nil when both worked, else the plain reason.
    static func install(_ claude: URL) async -> String? {
        for args in [PluginInstall.addMarketplace, PluginInstall.installPlugin] {
            if let reason = failure(await run(claude, args), .claude).1 { return reason }
        }
        return nil
    }

    // MARK: the strip tools as an MCP server in Codex and Antigravity

    /// Where Cueline keeps the helper the app copies at launch.
    static var helperPath: String { PluginWire.folder.appendingPathComponent(PluginWire.helperName).path }

    /// Is `cueline` in the command's list of MCP servers? Reads the list only.
    static func isAdded(_ assistant: Assistant, _ binary: URL) async -> Bool {
        guard let args = PluginInstall.listArguments(assistant),
              case .ran(let r) = await run(binary, args, assistant: assistant, timeout: 15), r.status == 0 else { return false }
        return PluginInstall.isAdded(assistant, listOutput: r.out)
    }

    /// Adds the helper, then checks the list shows it. Nil when it is added, else the plain reason.
    static func add(_ assistant: Assistant, _ binary: URL) async -> String? {
        guard let args = PluginInstall.addArguments(assistant, helper: helperPath) else { return nil }
        guard FileManager.default.isExecutableFile(atPath: helperPath) else {
            return "The Cueline helper is missing. Quit Cueline and open it again."
        }
        if let reason = failure(await run(binary, args, assistant: assistant), assistant).1 { return reason }
        return await isAdded(assistant, binary) ? nil : "\(assistant.shortName) did not keep the change."
    }
}
