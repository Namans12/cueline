import Foundation

/// One assistant process, started with `posix_spawn` in its own process group so that everything it starts dies with
/// it: Codex is a node script that starts a native program, and a plain `kill` of the script would leave that running.
/// The reader thread is the only one that waits for it (`wait`); `stop` is safe from any thread.
public final class AskChild: @unchecked Sendable {
    public struct Spec {
        public var path: String
        public var arguments: [String]
        public var environment: [String: String]
        public var directory: String
        public var input: Data?    // written to its standard input; nil means /dev/null

        public init(path: String, arguments: [String], environment: [String: String], directory: String, input: Data?) {
            self.path = path; self.arguments = arguments; self.environment = environment
            self.directory = directory; self.input = input
        }
    }

    public struct Pipes {
        public let output: FileHandle
        public let errors: FileHandle
        public let input: FileHandle?
    }

    private let lock = NSLock()
    private var pid: pid_t = 0
    private var reaped = false

    /// Every child that is running, so the app can stop them all when it quits.
    nonisolated(unsafe) private static var liveChildren: [ObjectIdentifier: AskChild] = [:]
    private static let liveLock = NSLock()

    public init() {}

    public var isRunning: Bool { lock.withLock { pid > 0 && !reaped } }

    /// Starts the process, or nil if it could not start.
    public func start(_ spec: Spec) -> Pipes? {
        var out: [Int32] = [0, 0], err: [Int32] = [0, 0], inp: [Int32] = [0, 0]
        guard pipe(&out) == 0 else { return nil }
        guard pipe(&err) == 0 else { out.forEach { close($0) }; return nil }
        let wantsInput = spec.input != nil
        if wantsInput, pipe(&inp) != 0 { (out + err).forEach { close($0) }; return nil }
        for fd in out + err + (wantsInput ? inp : []) { _ = fcntl(fd, F_SETFD, FD_CLOEXEC) }   // no other child inherits them

        var actions: posix_spawn_file_actions_t?
        var attributes: posix_spawnattr_t?
        posix_spawn_file_actions_init(&actions)
        posix_spawnattr_init(&attributes)
        defer { posix_spawn_file_actions_destroy(&actions); posix_spawnattr_destroy(&attributes) }
        if wantsInput { posix_spawn_file_actions_adddup2(&actions, inp[0], 0) } else {
            posix_spawn_file_actions_addopen(&actions, 0, "/dev/null", O_RDONLY, 0)
        }
        posix_spawn_file_actions_adddup2(&actions, out[1], 1)
        posix_spawn_file_actions_adddup2(&actions, err[1], 2)
        posix_spawn_file_actions_addchdir_np(&actions, spec.directory)
        // A new group, led by the assistant, with every signal back at its default and none blocked: the app ignores
        // SIGPIPE, and an ignored signal would stay ignored in the child.
        var defaults = sigset_t(), none = sigset_t()
        sigfillset(&defaults)
        sigemptyset(&none)
        posix_spawnattr_setsigdefault(&attributes, &defaults)
        posix_spawnattr_setsigmask(&attributes, &none)
        posix_spawnattr_setflags(&attributes, Int16(POSIX_SPAWN_SETPGROUP | POSIX_SPAWN_SETSIGDEF | POSIX_SPAWN_SETSIGMASK
                                                       | POSIX_SPAWN_CLOEXEC_DEFAULT))   // only 0 to 2 are inherited
        posix_spawnattr_setpgroup(&attributes, 0)

        var argv: [UnsafeMutablePointer<CChar>?] = ([spec.path] + spec.arguments).map { strdup($0) } + [nil]
        var envp: [UnsafeMutablePointer<CChar>?] = spec.environment.map { strdup("\($0.key)=\($0.value)") } + [nil]
        defer { for p in argv + envp { free(p) } }
        var child: pid_t = 0
        let started = posix_spawn(&child, spec.path, &actions, &attributes, &argv, &envp)
        close(out[1]); close(err[1])
        if wantsInput { close(inp[0]) }
        guard started == 0 else {
            close(out[0]); close(err[0])
            if wantsInput { close(inp[1]) }
            return nil
        }
        lock.withLock { pid = child }
        Self.liveLock.withLock { Self.liveChildren[ObjectIdentifier(self)] = self }
        return Pipes(output: FileHandle(fileDescriptor: out[0], closeOnDealloc: true),
                     errors: FileHandle(fileDescriptor: err[0], closeOnDealloc: true),
                     input: wantsInput ? FileHandle(fileDescriptor: inp[1], closeOnDealloc: true) : nil)
    }

    /// Waits for the process to end. Called by the reader thread only.
    public func wait() {
        let id = lock.withLock { pid }
        guard id > 0 else { return }
        var status: Int32 = 0
        while waitpid(id, &status, 0) < 0 && errno == EINTR {}
        lock.withLock { reaped = true }
        Self.liveLock.withLock { _ = Self.liveChildren.removeValue(forKey: ObjectIdentifier(self)) }
    }

    /// SIGTERM to the whole group, then SIGKILL two seconds later if the process is still there.
    public func stop() {
        let id: pid_t = lock.withLock { (pid > 0 && !reaped) ? pid : 0 }
        guard id > 0 else { return }
        kill(-id, SIGTERM)
        DispatchQueue.global().asyncAfter(deadline: .now() + 2) { [self] in
            if lock.withLock({ !reaped }) { kill(-id, SIGKILL) }
        }
    }

    /// The app is quitting: every assistant still running is killed at once, with what it started.
    public static func killAll() {
        let all = liveLock.withLock { Array(liveChildren.values) }
        for child in all {
            let id = child.lock.withLock { (child.pid > 0 && !child.reaped) ? child.pid : 0 }
            if id > 0 { kill(-id, SIGKILL) }
        }
    }
}
