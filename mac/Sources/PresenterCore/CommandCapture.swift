import Foundation

/// Runs a short command and gives its output. The command runs in its own process group, and on a timeout the whole
/// group gets SIGKILL: an interactive zsh ignores SIGTERM, and `~/.zshrc` may start children of its own.
public enum CommandCapture {
    /// Status and standard output (standard error and input are /dev/null), or nil if the command could not start or
    /// did not finish within `timeout` seconds. Blocks; call it off the main thread.
    public static func run(_ path: String, _ args: [String], environment: [String: String], timeout: Double) -> (status: Int32, text: String)? {
        var fds: [Int32] = [0, 0]
        guard pipe(&fds) == 0 else { return nil }
        let (reading, writing) = (fds[0], fds[1])
        var actions: posix_spawn_file_actions_t?
        var attributes: posix_spawnattr_t?
        posix_spawn_file_actions_init(&actions)
        posix_spawnattr_init(&attributes)
        defer { posix_spawn_file_actions_destroy(&actions); posix_spawnattr_destroy(&attributes) }
        posix_spawn_file_actions_addopen(&actions, 0, "/dev/null", O_RDONLY, 0)
        posix_spawn_file_actions_adddup2(&actions, writing, 1)
        posix_spawn_file_actions_addopen(&actions, 2, "/dev/null", O_WRONLY, 0)
        posix_spawn_file_actions_addclose(&actions, reading)
        posix_spawn_file_actions_addclose(&actions, writing)
        // Only fds 0 to 2 reach the command: every other open fd of the app is closed on exec.
        posix_spawnattr_setflags(&attributes, Int16(POSIX_SPAWN_SETPGROUP | POSIX_SPAWN_CLOEXEC_DEFAULT))
        posix_spawnattr_setpgroup(&attributes, 0)   // a new group, led by the command

        var argv: [UnsafeMutablePointer<CChar>?] = ([path] + args).map { strdup($0) } + [nil]
        var envp: [UnsafeMutablePointer<CChar>?] = environment.map { strdup("\($0.key)=\($0.value)") } + [nil]
        defer { for p in argv + envp { free(p) } }
        var pid: pid_t = 0
        let started = posix_spawn(&pid, path, &actions, &attributes, &argv, &envp)
        close(writing)
        guard started == 0 else { close(reading); return nil }
        defer { close(reading); kill(-pid, SIGKILL) }   // nothing the command started outlives it

        let deadline = Date().addingTimeInterval(timeout)
        var data = Data()
        var buffer = [UInt8](repeating: 0, count: 4096)
        var status: Int32 = 0
        var eof = false
        while true {
            let left = deadline.timeIntervalSinceNow
            if left <= 0 { reap(pid, kill: true); return nil }
            if !eof {
                var p = pollfd(fd: reading, events: Int16(POLLIN), revents: 0)
                let ready = poll(&p, 1, Int32(min(left, 0.05) * 1000))
                if ready > 0 {
                    let n = read(reading, &buffer, buffer.count)
                    if n > 0 { data.append(contentsOf: buffer[0..<n]) } else if n == 0 { eof = true }
                }
            } else {
                usleep(10_000)
            }
            if waitpid(pid, &status, WNOHANG) == pid {
                // Gone: whatever it wrote is already in the pipe.
                var p = pollfd(fd: reading, events: Int16(POLLIN), revents: 0)
                while poll(&p, 1, 0) > 0 {
                    let n = read(reading, &buffer, buffer.count)
                    if n <= 0 { break }
                    data.append(contentsOf: buffer[0..<n])
                }
                let code = (status & 0x7f) == 0 ? (status >> 8) & 0xff : 128 + (status & 0x7f)
                return (code, String(decoding: data, as: UTF8.self))
            }
        }
    }

    private static func reap(_ pid: pid_t, kill group: Bool) {
        if group { kill(-pid, SIGKILL) }
        var status: Int32 = 0
        waitpid(pid, &status, 0)
    }
}
