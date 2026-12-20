import AppKit
import PresenterCore

/// What the "Keep listening during a call" rows of the Ask section hold.
@MainActor final class ListenRows {
    let toggle = NSButton(checkboxWithTitle: "Keep listening during a call", target: nil, action: nil)
    let note = NSTextField(wrappingLabelWithString: "")
}

/// "Keep listening during a call" (plan ruling R6): off by default. It sits under Hears, which decides whether the
/// microphone is part of what is heard all call.
extension SettingsWindow {
    /// What is heard, where the words go and what macOS shows, in plain words.
    static let listenNote = "From your first Ask until End Call, a new script or quitting, the call audio and your microphone "
        + "(with Caller only, the call audio only) are heard the whole call while your script is loaded. "
        + "The words are turned into text on this Mac and kept only in memory until the call ends. "
        + "They leave the Mac only when you Ask, use a prompt, or End Call: one press then sends the last 90 seconds, "
        + "and the screen key sends them at once with one picture of your screen. If your assistant keeps the call as a "
        + "chat (Save calls as chats, The chat itself, or Antigravity), what is sent, the recap's call text included, is kept in that chat. "
        + "macOS keeps its purple and orange recording indicators on the whole time, and it uses more battery."

    func buildListen() {
        let rows = listenRows
        rows.toggle.target = self
        rows.toggle.action = #selector(listenToggled(_:))
        row("Listening", rows.toggle)
        rows.note.stringValue = Self.listenNote
        rows.note.textColor = .secondaryLabelColor
        rows.note.preferredMaxLayoutWidth = 340
        rows.note.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        row("", rows.note)
        refreshListen()
    }

    /// Turning it off stops listening at once (the words heard stay for the recap until the call ends).
    @objc func listenToggled(_ b: NSButton) {
        var s = hooks.get()
        s.askKeepListening = b.state == .on
        hooks.set(s)
    }

    func refreshListen() {
        listenRows.toggle.state = hooks.get().askKeepListening ? .on : .off
    }
}
