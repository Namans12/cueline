import AppKit
import PresenterCore

/// What the recap rows of the Ask section hold.
@MainActor final class RecapRows {
    let folder = NSTextField(labelWithString: "")
    let choose = NSButton(title: "Choose\u{2026}", target: nil, action: nil)
    let clear = NSButton(title: "Clear", target: nil, action: nil)
}

/// "Save recaps to": the folder End Call and Write Recap writes a Markdown file in. None by default, so no file is written
/// unless the presenter picks one. The recap itself always shows on the strip.
extension SettingsWindow {
    static let recapNote = "Recaps are shown on the strip; a file is written only if you pick a folder."
    static let recapFileNote = "The file has the script title, the date, the Summary, the Action items and the call's questions and answers. "
        + "A spoken question's line is what the caller said, as heard. The rest of the words heard are not in it."
    static let noRecapFolder = "None"

    func buildRecap() {
        let rows = recapRows
        rows.folder.lineBreakMode = .byTruncatingMiddle
        rows.folder.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        rows.choose.bezelStyle = .rounded
        rows.choose.target = self
        rows.choose.action = #selector(chooseRecapFolder)
        rows.clear.bezelStyle = .rounded
        rows.clear.target = self
        rows.clear.action = #selector(clearRecapFolder)
        let buttons = NSStackView(views: [rows.choose, rows.clear])
        buttons.spacing = 8
        let stack = NSStackView(views: [rows.folder, buttons])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 4
        row("Save recaps to", stack)
        row("", wrapping(Self.recapNote, secondary: true))
        row("", wrapping(Self.recapFileNote, secondary: true))
    }

    @objc func chooseRecapFolder() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.canCreateDirectories = true
        panel.allowsMultipleSelection = false
        panel.prompt = "Choose"
        panel.message = "Choose where End Call and Write Recap saves its Markdown file."
        panel.beginSheetModal(for: window) { [weak self] response in
            guard response == .OK, let url = panel.url, let self else { return }
            var s = self.hooks.get()
            s.askRecapFolder = url.path
            self.hooks.set(s)
            self.refreshRecap()
        }
    }

    @objc func clearRecapFolder() {
        var s = hooks.get()
        s.askRecapFolder = nil
        hooks.set(s)
        refreshRecap()
    }

    /// Called from `refreshAsk()`: the folder shown (with `~` for the home folder), and Clear only when one is set.
    func refreshRecap() {
        let path = hooks.get().askRecapFolder
        recapRows.folder.stringValue = path.map { ($0 as NSString).abbreviatingWithTildeInPath } ?? Self.noRecapFolder
        recapRows.folder.toolTip = path
        recapRows.clear.isEnabled = path != nil
    }
}
