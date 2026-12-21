import AppKit
import PresenterCore

/// What the "Ask can include my screen" rows of the Ask section hold.
@MainActor final class ScreenRows {
    let toggle = NSButton(checkboxWithTitle: "Ask can include my screen", target: nil, action: nil)
    let note = NSTextField(wrappingLabelWithString: "")
    let permission = NSTextField(wrappingLabelWithString: "")
    let openSettings = NSButton(title: "Open Screen Recording Settings", target: nil, action: nil)
    /// The grid row that holds the permission text and its button, hidden whole (a row of hidden cells keeps its height).
    var permissionRow = 0
}

/// "Ask can include my screen": off by default. Turning it on asks macOS for Screen Recording permission and makes the
/// screen key work; with Antigravity, which cannot be given a picture, it is disabled with a note.
extension SettingsWindow {
    static let screenPermissionNote = "Screen Recording is not allowed for Cueline yet. Allow it in System Settings, Privacy & Security, Screen Recording, then press the screen key again. If it still fails, quit and open Cueline again."

    /// What is sent, in the chosen assistant's name; for Antigravity, why the switch is off.
    static func screenNote(for a: Assistant, key: String) -> String {
        let through: String
        switch a {
        case .claude: through = "Claude, through your own Claude Code"
        case .codex: through = "Codex, through your own ChatGPT login"
        case .antigravity: return ScreenAsk.antigravityNote
        }
        return "When you use the screen key (\(key)), one picture of the screen under your mouse is sent to \(through), "
            + "with the words heard and the nearby lines of your script. Only then. Cueline's own windows are not in it, "
            + "but other windows and notifications on that screen are. The picture is never saved. "
            + "With Keep listening running, one press of the screen key takes the picture and sends it at once with the "
            + "last 90 seconds heard, with no listening card to cancel; if nothing was heard, no picture is taken."
    }

    func buildScreen() {
        let rows = screenRows
        rows.toggle.target = self
        rows.toggle.action = #selector(screenToggled(_:))
        row("Screen", rows.toggle)
        rows.note.textColor = .secondaryLabelColor
        rows.note.preferredMaxLayoutWidth = 340
        rows.note.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        row("", rows.note)
        rows.permission.textColor = .systemOrange
        rows.permission.preferredMaxLayoutWidth = 340
        rows.permission.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        rows.permission.stringValue = Self.screenPermissionNote
        rows.openSettings.bezelStyle = .rounded
        rows.openSettings.target = self
        rows.openSettings.action = #selector(openScreenRecordingSettings)
        let stack = NSStackView(views: [rows.permission, rows.openSettings])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 6
        row("", stack)
        rows.permissionRow = grid.numberOfRows - 1
        refreshScreen()
    }

    /// Turning it on asks for Screen Recording (macOS asks once; a refused app must be allowed in System Settings).
    @objc func screenToggled(_ b: NSButton) {
        var s = hooks.get()
        s.askIncludeScreen = b.state == .on
        hooks.set(s)
        if s.askIncludeScreen { ScreenPermission.request() }
        refreshScreen()
    }

    @objc func openScreenRecordingSettings() { NSWorkspace.shared.open(ScreenPermission.settingsURL) }

    /// Called from `refreshAsk()` and when the assistant changes. The permission is looked at only while the switch is on.
    func refreshScreen() {
        let rows = screenRows
        let s = hooks.get()
        let on = s.askIncludeScreen
        rows.toggle.state = on ? .on : .off
        rows.toggle.isEnabled = s.askAssistant.acceptsImage
        rows.note.stringValue = Self.screenNote(for: s.askAssistant, key: s.combo(for: .askScreen).display)
        let missing = on && s.askAssistant.acceptsImage && !ScreenPermission.granted
        grid.row(at: rows.permissionRow).isHidden = !missing
    }
}
