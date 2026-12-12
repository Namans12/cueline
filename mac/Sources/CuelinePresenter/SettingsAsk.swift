import AppKit
import PresenterCore

/// The Ask Claude section of the Settings window: whether Claude Code is connected, what Ask hears, how smart the
/// answers are, and what is sent. Hearing changes go through the same path as the strip's hear pill and the status
/// menu, so all three stay in step (`refresh()` brings the segments back in line).
extension SettingsWindow {
    func buildAsk() {
        section("Ask Claude")
        guard #available(macOS 26, *) else {
            row("", wrapping("Ask needs macOS 26 or later", secondary: false))
            return
        }
        connectButton.title = "Connect to Claude"
        connectButton.bezelStyle = .rounded
        connectButton.target = self
        connectButton.action = #selector(connectClaude)
        row("Claude", connectButton)
        claudeStatus.textColor = .secondaryLabelColor
        claudeStatus.stringValue = "Looking for Claude Code..."
        row("", claudeStatus)

        for (control, labels) in [(hearing, ["Caller only", "Caller and me"]), (answers, ["Faster", "Smarter"])] {
            control.segmentCount = labels.count
            control.trackingMode = .selectOne
            control.target = self
            for (i, l) in labels.enumerated() { control.setLabel(l, forSegment: i) }
        }
        for (i, symbol) in ["phone.fill", "mic.fill"].enumerated() {
            hearing.setImage(NSImage(systemSymbolName: symbol, accessibilityDescription: nil), forSegment: i)
        }
        hearing.action = #selector(hearingChosen(_:))
        answers.action = #selector(answersChosen(_:))
        row("Hears", hearing)
        row("", wrapping("With the mic icon, Bluetooth earbuds switch to call quality while Ask listens.", secondary: true))
        row("Answers", answers)
        row("", wrapping("When you press Ask, the words heard and the nearby lines of your script are sent to Claude, through your own Claude Code. Audio never leaves this Mac.", secondary: true))

        Task { [weak self] in   // fills the label without sending anything
            let found = await AssistantRunner.find(.claude) != nil
            let version = found ? await AssistantRunner().version(.claude) : nil
            guard let self, !self.claudeChecked else { return }
            if !found {
                self.claudeStatus.stringValue = AskFailure.notInstalled.message
            } else {
                let name = version.map { "Claude Code \(Self.versionNumber($0))" } ?? "Claude Code"
                self.claudeStatus.stringValue = "\(name) found. Press Connect to Claude to check it."
            }
        }
    }

    /// A line of text that wraps instead of widening the window.
    func wrapping(_ t: String, secondary: Bool) -> NSTextField {
        let l = NSTextField(wrappingLabelWithString: t)
        if secondary { l.textColor = .secondaryLabelColor }
        l.preferredMaxLayoutWidth = 340
        l.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        return l
    }

    /// "2.1.292 (Claude Code)" is shown as "2.1.292".
    static func versionNumber(_ text: String) -> String {
        text.split(separator: " ").first.map(String.init) ?? text
    }

    /// Asks Claude Code one tiny question on its own instance, so a live Ask is never cancelled by it.
    @objc func connectClaude() {
        guard connectButton.isEnabled else { return }
        claudeChecked = true
        connectButton.isEnabled = false
        claudeStatus.stringValue = "Checking..."
        let claude = AssistantRunner()
        Task { [weak self] in
            let result = await claude.test()
            guard let self else { return }
            switch result {
            case .success(let version):
                let n = Self.versionNumber(version)
                self.claudeStatus.stringValue = "Connected (Claude Code \(n))"
            case .failure(let failure):
                self.claudeStatus.stringValue = failure.message
            }
            self.connectButton.isEnabled = true
        }
    }

    @objc func hearingChosen(_ c: NSSegmentedControl) {
        hooks.setHearing(c.selectedSegment == 0 ? .caller : .callerAndMe)
    }

    @objc func answersChosen(_ c: NSSegmentedControl) {
        var cur = hooks.get()
        cur.askModel = c.selectedSegment == 0 ? "haiku" : "sonnet"
        hooks.set(cur)
    }

    /// Called from `refresh()`: the hearing may have been switched from the strip or the menu.
    func refreshAsk() {
        let s = hooks.get()
        hearing.selectedSegment = s.askHearing == .caller ? 0 : 1
        answers.selectedSegment = s.askModel == "sonnet" ? 1 : 0
    }
}
