import Carbon.HIToolbox
import Foundation
import PresenterCore

/// Letter keys on keyboards that are not US ones, and the plugin's socket file with two copies of Cueline open.
@MainActor func keyLayoutChecks() {
    func layout(_ id: String) -> [String: UInt32] {
        let filter = [kTISPropertyInputSourceID as String: id] as CFDictionary
        let list = TISCreateInputSourceList(filter, true)?.takeRetainedValue() as? [TISInputSource] ?? []
        return list.first.map(KeyLayout.letters(of:)) ?? [:]
    }
    func press(_ code: UInt32) -> String? { KeyCombo(keyCode: code, ctrl: true, opt: true, shift: false, cmd: false)?.display }

    check("keys: letters follow the keyboard layout") {
        let us = layout("com.apple.keylayout.US"), french = layout("com.apple.keylayout.French")
        let german = layout("com.apple.keylayout.German"), dvorak = layout("com.apple.keylayout.Dvorak")
        precondition(us.count == 26 && us["a"] == 0 && us["q"] == 12 && us["m"] == 46, "\(us)")
        defer { KeyLayout.use(us) }
        KeyLayout.use(us)
        let ask = KeyCombo("ctrl+opt+a")!
        precondition(ask.keyCode == 0 && press(0) == "\u{2303}\u{2325}A")
        precondition(KeyLayout.use(french) && !KeyLayout.use(french), "says when the letters moved")
        precondition(french["a"] == 12 && ask.keyCode == 12, "the key marked A on a French keyboard, with the same stored key")
        precondition(press(12) == "\u{2303}\u{2325}A" && press(0) == "\u{2303}\u{2325}Q" && press(41) == "\u{2303}\u{2325}M")
        KeyLayout.use(german)
        precondition(KeyCombo("ctrl+opt+z")?.keyCode == 16 && press(6) == "\u{2303}\u{2325}Y")
        KeyLayout.use(dvorak)
        precondition(KeyCombo("ctrl+opt+s")?.keyCode == 41 && KeyCombo("ctrl+opt+up")?.keyCode == 126 && KeyCombo("ctrl+opt+1")?.keyCode == 18)
        precondition(!KeyLayout.use([:]), "an unreadable layout changes nothing")
        precondition(KeyCombo("ctrl+opt+s")?.keyCode == 41)
    }

    check("plugin socket: a copy that quits leaves another copy's socket file alone") {
        let path = NSTemporaryDirectory() + "cueline-check-\(getpid()).sock"
        func open() -> Int32 {
            unlink(path)
            let fd = socket(AF_UNIX, SOCK_STREAM, 0)
            precondition(SocketIO.withAddress(SocketIO.address(path)!) { bind(fd, $0, $1) } == 0)
            return fd
        }
        let first = open(), mine = SocketIO.fileID(path)
        let second = open(), theirs = SocketIO.fileID(path)
        defer { close(first); close(second); unlink(path) }
        precondition(mine != nil && theirs != nil && mine != theirs)
        precondition(!SocketIO.remove(path, ifStill: mine) && SocketIO.fileID(path) == theirs, "the newer copy stays reachable")
        precondition(SocketIO.remove(path, ifStill: theirs) && SocketIO.fileID(path) == nil, "its own file goes")
        precondition(!SocketIO.remove(path, ifStill: nil))
    }
}
