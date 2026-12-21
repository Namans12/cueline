import Foundation
import PresenterCore

/// Prints which of the fds 3 to 40 are open in the process that runs it (each is duplicated and the copy closed at once).
private let openFds = #"use POSIX; for my $n (3..40) { my $d = POSIX::dup($n); if (defined $d) { print "$n "; POSIX::close($d) } } print q(|)"#
private let env = ["PATH": "/usr/bin:/bin", "HOME": NSHomeDirectory()]

/// Checks that an assistant, or a short command, does not inherit the app's own open files and sockets.
func spawnChecks() {
    check("spawn: an Ask process and a short command see only fds 0 to 2, not the app's sockets and pipes") {
        let leaked = socket(AF_UNIX, SOCK_STREAM, 0)          // like the plugin's listening socket: no close-on-exec
        var pair: [Int32] = [0, 0]
        precondition(leaked >= 3 && pipe(&pair) == 0)
        defer { close(leaked); close(pair[0]); close(pair[1]) }
        precondition(fcntl(leaked, F_GETFD) & FD_CLOEXEC == 0 && fcntl(pair[0], F_GETFD) & FD_CLOEXEC == 0, "set up: they would leak")

        let captured = CommandCapture.run("/usr/bin/perl", ["-e", openFds], environment: env, timeout: 10)
        precondition(captured?.text == "|", "a short command inherited fds: \(String(describing: captured))")

        let child = AskChild()
        let spec = AskChild.Spec(path: "/usr/bin/perl", arguments: ["-e", openFds], environment: env,
                                 directory: NSTemporaryDirectory(), input: Data("x".utf8))
        guard let pipes = child.start(spec) else { preconditionFailure("could not start") }
        try? pipes.input?.close()
        let text = String(decoding: pipes.output.readDataToEndOfFile(), as: UTF8.self)
        child.wait()
        precondition(text == "|", "an Ask process inherited fds: \(text)")
    }
}
