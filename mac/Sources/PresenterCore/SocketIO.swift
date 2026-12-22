import Foundation

/// The few Unix socket steps the app and the `cueline-mcp` helper share. Blocking calls: never on the main thread.
public enum SocketIO {
    public enum Read: Equatable { case line(Data), tooBig, failed }

    /// The address for `path`, or nil when the path is too long for a Unix socket.
    public static func address(_ path: String) -> sockaddr_un? {
        var a = sockaddr_un()
        a.sun_family = sa_family_t(AF_UNIX)
        let bytes = Array(path.utf8)
        let room = MemoryLayout.size(ofValue: a.sun_path)
        guard !bytes.isEmpty, bytes.count < room else { return nil }
        withUnsafeMutableBytes(of: &a.sun_path) { raw in
            raw.copyBytes(from: bytes)
            raw[bytes.count] = 0
        }
        a.sun_len = UInt8(MemoryLayout<sockaddr_un>.size)
        return a
    }

    /// Runs `body` with the address as the `sockaddr` that bind and connect take.
    public static func withAddress<T>(_ a: sockaddr_un, _ body: (UnsafePointer<sockaddr>, socklen_t) -> T) -> T {
        var a = a
        return withUnsafePointer(to: &a) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { body($0, socklen_t(MemoryLayout<sockaddr_un>.size)) }
        }
    }

    /// Which file is at `path` right now (a file put there later by another copy of the app is a different one).
    public struct FileID: Equatable, Sendable { let device: dev_t, inode: ino_t }

    public static func fileID(_ path: String) -> FileID? {
        var s = stat()
        return lstat(path, &s) == 0 ? FileID(device: s.st_dev, inode: s.st_ino) : nil
    }

    /// Removes the socket file at `path` only if it is still the one this copy made.
    @discardableResult public static func remove(_ path: String, ifStill mine: FileID?) -> Bool {
        guard let mine, fileID(path) == mine else { return false }
        return unlink(path) == 0
    }

    /// No SIGPIPE when the other side has gone, and a time limit on each read and write.
    public static func configure(_ fd: Int32, timeout seconds: Int) {
        var on: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &on, socklen_t(MemoryLayout<Int32>.size))
        var tv = timeval(tv_sec: seconds, tv_usec: 0)
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
    }

    /// Reads up to the first newline (or the end, if the other side stopped writing). More than `limit` bytes
    /// before a newline is `.tooBig`; a timeout, an error or nothing at all is `.failed`.
    public static func readLine(_ fd: Int32, limit: Int) -> Read {
        var data = Data()
        var buffer = [UInt8](repeating: 0, count: 65_536)
        while true {
            let n = buffer.withUnsafeMutableBytes { read(fd, $0.baseAddress, $0.count) }
            if n < 0, errno == EINTR { continue }
            if n < 0 { return .failed }
            if n == 0 { return data.isEmpty ? .failed : .line(data) }
            let chunk = buffer[0..<n]
            if let nl = chunk.firstIndex(of: 0x0A) {
                data.append(contentsOf: chunk[..<nl])
                return data.count > limit ? .tooBig : .line(data)
            }
            data.append(contentsOf: chunk)
            if data.count > limit { return .tooBig }
        }
    }

    /// Writes all of `data`; false if the other side went away or the write timed out.
    @discardableResult public static func writeAll(_ fd: Int32, _ data: Data) -> Bool {
        data.withUnsafeBytes { raw -> Bool in
            guard let base = raw.baseAddress else { return true }
            var sent = 0
            while sent < raw.count {
                let n = write(fd, base + sent, raw.count - sent)
                if n < 0, errno == EINTR { continue }
                if n <= 0 { return false }
                sent += n
            }
            return true
        }
    }
}
