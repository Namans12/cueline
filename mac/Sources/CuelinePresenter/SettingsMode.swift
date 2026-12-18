import AppKit
import PresenterCore

/// What the Mode and My instructions controls of the Ask section hold.
@MainActor final class ModeRows {
    let mode = DownPopUpButton(frame: .zero, pullsDown: false)
    let text = NSTextView()
    let scroll = NSScrollView()
    let count = NSTextField(labelWithString: "")
}

/// The "Mode" and "My instructions" rows of the Ask section: a kind of call, and the presenter's own words, both sent
/// with each Ask in the rules (see `AskPrompt.rules(mode:custom:)`). Saved as they change; the text stops at 1,000
/// characters.
extension SettingsWindow {
    func buildMode() {
        let rows = modeRows
        rows.mode.addItems(withTitles: AskMode.allCases.map(\.displayName))
        rows.mode.target = self
        rows.mode.action = #selector(callModeChosen(_:))
        rows.mode.widthAnchor.constraint(equalToConstant: 140).isActive = true
        row("Mode", rows.mode)

        let text = rows.text
        text.isRichText = false
        text.allowsUndo = true
        text.isAutomaticQuoteSubstitutionEnabled = false
        text.isAutomaticDashSubstitutionEnabled = false
        text.font = .systemFont(ofSize: NSFont.systemFontSize)
        text.textContainerInset = NSSize(width: 4, height: 4)
        text.isVerticallyResizable = true
        text.isHorizontallyResizable = false
        text.autoresizingMask = [.width]
        text.textContainer?.widthTracksTextView = true
        text.delegate = self
        let scroll = rows.scroll
        scroll.documentView = text
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.borderType = .bezelBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false
        scroll.widthAnchor.constraint(equalToConstant: 340).isActive = true
        scroll.heightAnchor.constraint(equalToConstant: 70).isActive = true
        row("My instructions", scroll)

        rows.count.textColor = .secondaryLabelColor
        rows.count.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        row("", rows.count)
        row("", wrapping("The mode and your instructions are sent with every Ask, to the assistant you chose, along with the words heard. Nothing is saved by Cueline except these two settings.", secondary: true))
    }

    @objc func callModeChosen(_ c: NSPopUpButton) {
        var cur = hooks.get()
        cur.askMode = AskMode.allCases[max(0, min(c.indexOfSelectedItem, AskMode.allCases.count - 1))]
        hooks.set(cur)
    }

    /// The count under the text: characters used of the 1,000 allowed.
    static func countText(_ used: Int) -> String { "\(used) of \(AskPrompt.customLimit) characters" }

    /// Called from `refresh()`. The text is written back only when it differs, so a refresh while the user types
    /// (every position message refreshes) never moves the caret.
    func refreshMode() {
        let s = hooks.get()
        let rows = modeRows
        rows.mode.selectItem(at: AskMode.allCases.firstIndex(of: s.askMode) ?? 0)
        if rows.text.string != s.askInstructions { rows.text.string = s.askInstructions }
        rows.count.stringValue = Self.countText(s.askInstructions.count)
    }
}

extension SettingsWindow: NSTextViewDelegate {
    func textDidChange(_ n: Notification) {
        guard let text = n.object as? NSTextView, text === modeRows.text else { return }
        if text.string.count > AskPrompt.customLimit {   // a paste past the limit keeps the first 1,000 characters
            text.string = String(text.string.prefix(AskPrompt.customLimit))
            text.setSelectedRange(NSRange(location: (text.string as NSString).length, length: 0))
        }
        var cur = hooks.get()
        cur.askInstructions = text.string
        hooks.set(cur)
        modeRows.count.stringValue = Self.countText(text.string.count)
    }
}
