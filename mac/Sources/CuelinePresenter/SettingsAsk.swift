import AppKit
import PresenterCore

/// The Ask section of the Settings window: which assistant answers, whether it is connected, what Ask hears, how
/// smart the answers are, and what is sent. The chat rows (which chat to continue, saving calls) are in
/// SettingsChats.swift. Hearing changes go through the same path as the strip's hear pill and the status menu, so all
/// three stay in step (`refresh()` brings the segments back in line).
extension SettingsWindow {
    func buildAsk() {
        section("Ask")
        guard #available(macOS 26, *) else {
            row("", wrapping("Ask needs macOS 26 or later", secondary: false))
            return
        }
        let current = hooks.get().askAssistant
        let assistantPopUp = chatRows.assistant
        assistantPopUp.addItems(withTitles: Assistant.allCases.map(\.displayName))
        assistantPopUp.selectItem(at: Assistant.allCases.firstIndex(of: current) ?? 0)
        assistantPopUp.target = self
        assistantPopUp.action = #selector(assistantChosen(_:))
        row("Assistant", assistantPopUp)
        connectButton.title = "Check connection"
        connectButton.bezelStyle = .rounded
        connectButton.target = self
        connectButton.action = #selector(checkConnection)
        row("", connectButton)
        assistantStatus.textColor = .secondaryLabelColor
        assistantStatus.preferredMaxLayoutWidth = 340
        row("", assistantStatus)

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
        buildListen()
        row("Answers", answers)
        buildMode()
        chatRows.sentNote.stringValue = Self.sentNote(for: current)
        chatRows.sentNote.textColor = .secondaryLabelColor
        chatRows.sentNote.preferredMaxLayoutWidth = 340
        chatRows.sentNote.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        row("", chatRows.sentNote)
        buildScreen()
        buildRecap()
        buildChats()
        lookForAssistant()
    }

    /// What is sent, in the chosen assistant's name. Claude Code's wording is the one Ask had from the start.
    static func sentNote(for a: Assistant) -> String {
        let through: String
        switch a {
        case .claude: through = "sent to Claude, through your own Claude Code"
        case .codex: through = "sent to Codex, through your own ChatGPT login"
        case .antigravity: through = "sent to Antigravity, through your own Google login"
        }
        return "When you press Ask, the words heard and the nearby lines of your script are \(through). Audio never leaves this Mac. "
            + "If you choose End Call and Write Recap, the call's questions, answers and heard words are sent the same way, each time you choose it."
    }

    /// A line of text that wraps instead of widening the window.
    func wrapping(_ t: String, secondary: Bool) -> NSTextField {
        let l = NSTextField(wrappingLabelWithString: t)
        if secondary { l.textColor = .secondaryLabelColor }
        l.preferredMaxLayoutWidth = 340
        l.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        return l
    }

    /// "Codex 0.166.0": the assistant's short name and its version number, when known.
    static func nameAndVersion(_ a: Assistant, _ version: String?) -> String {
        guard let number = version.flatMap(Assistant.versionNumber) else { return a.shortName }
        return "\(a.shortName) \(number)"
    }

    /// Fills the status line with whether the chosen assistant is installed, without sending anything.
    func lookForAssistant() {
        let a = hooks.get().askAssistant
        chatRows.statusEpoch += 1
        let mine = chatRows.statusEpoch
        assistantStatus.stringValue = "Looking for \(a.shortName)..."
        Task { [weak self] in
            let found = await AssistantRunner.find(a) != nil
            let version = found ? await AssistantRunner().version(a) : nil
            guard let self, self.chatRows.statusEpoch == mine else { return }
            self.assistantStatus.stringValue = found
                ? "\(Self.nameAndVersion(a, version)) found. Press Check connection to check it."
                : AskFailure.notInstalled.message(for: a)
        }
    }

    /// Asks the chosen assistant one tiny question on its own instance, so a live Ask is never cancelled by it.
    @objc func checkConnection() {
        guard connectButton.isEnabled else { return }
        let a = hooks.get().askAssistant
        chatRows.statusEpoch += 1
        let mine = chatRows.statusEpoch
        connectButton.isEnabled = false
        assistantStatus.stringValue = "Checking..."
        let runner = AssistantRunner()
        chatRows.checking = runner
        Task { [weak self] in
            let result = await runner.test(a)
            guard let self, self.chatRows.statusEpoch == mine else { return }   // the assistant changed meanwhile
            self.chatRows.checking = nil
            switch result {
            case .success(let version):
                var text = "Connected (\(Self.nameAndVersion(a, version)))"
                if a == .antigravity { text += ". The check made a short chat in Antigravity." }   // it keeps every chat
                self.assistantStatus.stringValue = text
            case .failure(let failure):
                self.assistantStatus.stringValue = failure.message(for: a)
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
        refreshListen()
        refreshMode()
        refreshScreen()
        refreshRecap()
        refreshChats()
    }
}
