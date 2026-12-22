import Foundation
import os
import PresenterCore

let pluginLog = Logger(subsystem: "app.cueline.presenter", category: "plugin")

/// One parsed request on its way to the main actor (its arguments are plain JSON values, read nowhere else).
private struct Request: @unchecked Sendable {
    let tool: String
    let args: [String: Any]
}

/// The app's end of the Claude Code plugin: a Unix socket at `~/Library/Application Support/Cueline/cueline.sock`
/// (mode 600, in a folder of mode 700) that only this user's processes may use. Each connection carries one request
/// line and gets one reply line, then closes. Socket work runs on background queues; each tool runs on the main actor.
final class PluginSocket: @unchecked Sendable {
    typealias Handler = @MainActor @Sendable (String, [String: Any]) async -> Result<String, String>

    /// How long a client has to send its request.
    private static let requestLimit = 5

    private let handler: Handler
    private let queue = DispatchQueue(label: "app.cueline.presenter.plugin")
    private var source: DispatchSourceRead?
    private var listener: Int32 = -1
    private var file: SocketIO.FileID?   // the socket file this copy made

    init(handler: @escaping Handler) {
        self.handler = handler
    }

    /// Starts listening. False (and logged) when the socket could not be made: the plugin then says Cueline is not running.
    @discardableResult func start() -> Bool {
        let folder = PluginWire.folder, path = PluginWire.socketPath
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true,
                                                    attributes: [.posixPermissions: 0o700])
        } catch {
            pluginLog.error("could not make the plugin folder: \(error.localizedDescription, privacy: .public)")
            return false
        }
        chmod(folder.path, 0o700)
        unlink(path)   // a socket file left by an earlier run
        guard let address = SocketIO.address(path) else {
            pluginLog.error("the plugin socket path is too long")
            return false
        }
        let fd = socket(AF_UNIX, SOCK_STREAM, 0)
        guard fd >= 0 else { return fail("socket", fd) }
        _ = fcntl(fd, F_SETFD, FD_CLOEXEC)   // never inherited by a process the app starts (an assistant, a lookup)
        // Made with no access for others from the start, then set to exactly 600.
        let mask = umask(0o177)
        let bound = SocketIO.withAddress(address) { bind(fd, $0, $1) }
        umask(mask)
        guard bound == 0 else { return fail("bind", fd) }
        chmod(path, 0o600)
        file = SocketIO.fileID(path)
        guard listen(fd, 8) == 0 else { return fail("listen", fd) }
        _ = fcntl(fd, F_SETFL, fcntl(fd, F_GETFL) | O_NONBLOCK)
        listener = fd
        let s = DispatchSource.makeReadSource(fileDescriptor: fd, queue: queue)
        s.setEventHandler { [weak self] in self?.acceptWaiting() }
        s.setCancelHandler { close(fd) }
        source = s
        s.resume()
        pluginLog.notice("plugin socket listening")
        return true
    }

    /// Stops listening and removes the socket file, so a plugin call after quitting says Cueline is not running. If a
    /// second copy of Cueline has put its own socket there since, that one stays.
    func stop() {
        guard let s = source else { return }
        source = nil
        s.cancel()
        SocketIO.remove(PluginWire.socketPath, ifStill: file)
        file = nil
    }

    private func fail(_ step: String, _ fd: Int32) -> Bool {
        pluginLog.error("plugin socket \(step, privacy: .public) failed: errno \(errno)")
        if fd >= 0 { close(fd) }
        return false
    }

    private func acceptWaiting() {
        while true {
            let c = accept(listener, nil, nil)
            if c < 0 { return }
            _ = fcntl(c, F_SETFD, FD_CLOEXEC)
            var uid: uid_t = 0, gid: gid_t = 0
            guard getpeereid(c, &uid, &gid) == 0, uid == getuid() else {
                pluginLog.notice("plugin socket refused a connection from another user")
                close(c)
                continue
            }
            _ = fcntl(c, F_SETFL, fcntl(c, F_GETFL) & ~O_NONBLOCK)   // accepted sockets inherit the listener's flag
            SocketIO.configure(c, timeout: Self.requestLimit)
            DispatchQueue.global(qos: .userInitiated).async { [weak self] in self?.serve(c) }
        }
    }

    /// Reads the request, runs the tool on the main actor, writes the reply and closes.
    private func serve(_ c: Int32) {
        let request: Request
        switch SocketIO.readLine(c, limit: PluginWire.maxRequest) {
        case .failed:
            close(c)
            return
        case .tooBig:
            Self.finish(c, .failure(PluginWire.tooBig))
            return
        case .line(let data):
            guard let r = PluginWire.parseRequest(data) else {
                Self.finish(c, .failure("Cueline could not read that request."))
                return
            }
            request = Request(tool: r.tool, args: r.args)
        }
        let handler = self.handler
        Task { @MainActor in
            let result = await handler(request.tool, request.args)
            DispatchQueue.global(qos: .userInitiated).async { Self.finish(c, result) }
        }
    }

    private static func finish(_ c: Int32, _ result: Result<String, String>) {
        SocketIO.writeAll(c, PluginWire.reply(result))
        close(c)
    }

    // MARK: the helper

    /// Copies the bundled `cueline-mcp` (beside the app's executable) to `~/Library/Application Support/Cueline`,
    /// where the plugin runs it from. Replaced only when the bundled one differs in size or date; always mode 755.
    static func installHelper() {
        DispatchQueue.global(qos: .utility).async {
            let fm = FileManager.default
            guard let bundled = Bundle.main.executableURL?.deletingLastPathComponent()
                .appendingPathComponent(PluginWire.helperName),
                  let src = try? fm.attributesOfItem(atPath: bundled.path) else { return }
            let dest = PluginWire.folder.appendingPathComponent(PluginWire.helperName)
            if let have = try? fm.attributesOfItem(atPath: dest.path),
               (have[.size] as? NSNumber) == (src[.size] as? NSNumber),
               let a = have[.modificationDate] as? Date, let b = src[.modificationDate] as? Date,
               abs(a.timeIntervalSince(b)) < 1 {   // a copied date can lose its fraction of a second
                chmod(dest.path, 0o755)
                return
            }
            // Copied beside it and renamed over it, so a helper Claude Code is running keeps its own file.
            let temp = PluginWire.folder.appendingPathComponent(".\(PluginWire.helperName)-\(UUID().uuidString)")
            do {
                try fm.createDirectory(at: PluginWire.folder, withIntermediateDirectories: true,
                                       attributes: [.posixPermissions: 0o700])
                try fm.copyItem(at: bundled, to: temp)
                try fm.setAttributes([.posixPermissions: 0o755, .modificationDate: src[.modificationDate] ?? Date()],
                                     ofItemAtPath: temp.path)
                guard rename(temp.path, dest.path) == 0 else { throw CocoaError(.fileWriteUnknown) }
                pluginLog.notice("installed the plugin helper")
            } catch {
                try? fm.removeItem(at: temp)
                pluginLog.error("could not install the plugin helper: \(error.localizedDescription, privacy: .public)")
            }
        }
    }
}
