import Foundation
import PresenterCore

/// Runs the user's own `claude plugin ...` commands for Settings. Never on the main thread; each command is given
/// `timeout` seconds. The environment is the same as for Ask: nothing that would switch Claude Code off the user's login.
enum PluginInstaller {
    struct Result { let status: Int32; let out: String; let err: String }

    /// nil if the command could not start or did not finish in time.
    static func run(_ claude: URL, _ args: [String], timeout: Double = PluginInstall.timeoutSeconds) async -> Result? {
        await withCheckedContinuation { continuation in
            DispatchQueue.global().async {
                let p = Process()
                p.executableURL = claude
                p.arguments = args
                p.environment = ClaudeLaunch.environment(from: ProcessInfo.processInfo.environment, home: NSHomeDirectory())
                p.currentDirectoryURL = URL(fileURLWithPath: NSTemporaryDirectory())
                let out = Pipe(), err = Pipe()
                p.standardOutput = out
                p.standardError = err
                p.standardInput = FileHandle.nullDevice
                let exited = DispatchSemaphore(value: 0)
                let outRead = DispatchSemaphore(value: 0), errRead = DispatchSemaphore(value: 0)
                p.terminationHandler = { _ in exited.signal() }
                guard (try? p.run()) != nil else { continuation.resume(returning: nil); return }
                nonisolated(unsafe) var outData = Data(), errData = Data()
                Thread.detachNewThread { outData = out.fileHandleForReading.readDataToEndOfFile(); outRead.signal() }
                Thread.detachNewThread { errData = err.fileHandleForReading.readDataToEndOfFile(); errRead.signal() }
                if exited.wait(timeout: .now() + timeout) == .timedOut {
                    p.terminate()
                    continuation.resume(returning: nil)
                    return
                }
                _ = outRead.wait(timeout: .now() + 1)
                _ = errRead.wait(timeout: .now() + 1)
                continuation.resume(returning: Result(status: p.terminationStatus,
                                                      out: String(decoding: outData, as: UTF8.self),
                                                      err: String(decoding: errData, as: UTF8.self)))
            }
        }
    }

    static func isInstalled(_ claude: URL) async -> Bool {
        guard let r = await run(claude, PluginInstall.listPlugins, timeout: 15), r.status == 0 else { return false }
        return PluginInstall.isInstalled(listJSON: r.out)
    }

    /// Adds the marketplace, then installs the plugin. Nil when both worked, else the plain reason.
    static func install(_ claude: URL) async -> String? {
        for args in [PluginInstall.addMarketplace, PluginInstall.installPlugin] {
            guard let r = await run(claude, args) else { return "Claude Code did not answer in 60 s." }
            if r.status != 0 { return PluginInstall.failureMessage(stdout: r.out, stderr: r.err) }
        }
        return nil
    }
}
