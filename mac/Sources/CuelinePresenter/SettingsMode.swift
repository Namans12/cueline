import AppKit
import PresenterCore

/// What the Mode and My instructions controls of the Ask section hold.
@MainActor final class ModeRows {
    let mode = DownPopUpButton(frame: .zero, pullsDown: false)
    let text = NSTextView()
    let scroll = NSScrollView()
    let count = NSTextField(labelWithString: "")
    var pending: Task<Void, Never>?   // a save waiting for the typing to pause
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
        row("", wrapping("The mode and your instructions are sent with every Ask, to the assistant you chose, along with the words heard. Cueline saves only these two settings. If your assistant keeps the call as a chat (Antigravity always does), they are in that chat too.", secondary: true))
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
        // While a save is waiting the box holds newer text than the settings, so it is left alone.
        if rows.pending == nil, rows.text.string != s.askInstructions { rows.text.string = s.askInstructions }
        rows.count.stringValue = Self.countText(rows.text.string.count)
    }
}

extension SettingsWindow: NSTextViewDelegate {
    /// A change that would pass the limit is cut to what still fits, through `insertText`, so undo keeps working. A
    /// change while an input method is composing is left alone: cutting it would end the composition.
    func textView(_ textView: NSTextView, shouldChangeTextIn range: NSRange, replacementString: String?) -> Bool {
        guard textView === modeRows.text, let new = replacementString, !textView.hasMarkedText() else { return true }
        let room = AskPrompt.customLimit - (textView.string.count - (textView.string as NSString).substring(with: range).count)
        if new.count <= room { return true }
        if room > 0 { textView.insertText(String(new.prefix(room)), replacementRange: range) }
        return false
    }

    func textDidChange(_ n: Notification) {
        guard let text = n.object as? NSTextView, text === modeRows.text else { return }
        modeRows.count.stringValue = Self.countText(text.string.count)
        // Saving applies the settings to the page, so it waits for a pause in the typing (and runs at once on leaving
        // the box or closing Settings).
        modeRows.pending?.cancel()
        modeRows.pending = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(400))
            if !Task.isCancelled { self?.saveInstructions() }
        }
    }

    func textDidEndEditing(_ n: Notification) {
        if let text = n.object as? NSTextView, text === modeRows.text { saveInstructions() }
    }

    /// Writes the box's text (cut to the limit as a last resort) to the settings.
    func saveInstructions() {
        let rows = modeRows
        rows.pending?.cancel()
        rows.pending = nil
        let text = String(rows.text.string.prefix(AskPrompt.customLimit))
        var cur = hooks.get()
        guard cur.askInstructions != text else { return }
        cur.askInstructions = text
        hooks.set(cur)
    }
}
