import AppKit
import PresenterCore

/// The Keys section of the Settings window: one recorder per action.
extension SettingsWindow {
    static let keyTitles: [Action: String] = [
        .toggle: "Pause or resume", .back: "Back a line", .forward: "Forward a line",
        .slower: "Slower", .faster: "Faster", .showHide: "Show or hide the strip",
        .ask: "Ask", .history: "Show last answer", .type: "Type a follow-up",
        .askScreen: "Ask about my screen",
    ]

    func buildKeys() {
        let s = hooks.get()
        section("Keys")
        for a in Action.offered(askAvailable: AskController.supported) {
            let b = NSButton(title: s.combo(for: a).display, target: self, action: #selector(startRecording(_:)))
            b.bezelStyle = .rounded
            b.widthAnchor.constraint(equalToConstant: 140).isActive = true
            b.tag = Action.allCases.firstIndex(of: a)!
            keyButtons[a] = b
            let taken = NSTextField(labelWithString: "")
            taken.textColor = .systemRed
            takenLabels[a] = taken
            row(Self.keyTitles[a] ?? a.rawValue, b, taken)
        }
        let r = grid.addRow(with: [NSView(), hint("Click a key, then press the new combination. Escape cancels."), NSView()])
        r.mergeCells(in: NSRange(location: 1, length: 2))
    }

    static let screenKeyOffNote = "Off: turn on Ask can include my screen"
    static let screenKeyNoPictureNote = "Off: this assistant can't take a picture"

    /// Called after the owner re-registers keys so refusals show next to the right key.
    func showRefused(_ refused: [Action]) {
        let shared = hooks.get().keyConflicts(in: Action.offered(askAvailable: AskController.supported))
        for a in Action.allCases {
            takenLabels[a]?.textColor = .systemRed
            if let other = shared[a] {
                takenLabels[a]?.stringValue = "Same key as \(Self.keyTitles[other] ?? other.rawValue). Pick another."
            } else if a == .askScreen, !hooks.get().screenKeyOn {
                // Not held while the switch is off or the assistant cannot take a picture: say so, not as an error.
                takenLabels[a]?.textColor = .secondaryLabelColor
                takenLabels[a]?.stringValue = hooks.get().askIncludeScreen ? Self.screenKeyNoPictureNote : Self.screenKeyOffNote
            } else {
                takenLabels[a]?.stringValue = refused.contains(a) ? "This key is taken by another app" : ""
            }
        }
    }

    @objc func startRecording(_ sender: NSButton) {
        stopRecording()
        let a = Action.allCases[sender.tag]
        recording = a
        sender.title = "Press keys…"
        hooks.pauseKeys()
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            MainActor.assumeIsolated { self?.captured(e) ?? false } ? nil : e
        }
    }

    /// Returns true when the event was consumed.
    private func captured(_ e: NSEvent) -> Bool {
        guard let a = recording else { return false }
        if e.keyCode == 53 { stopRecording(); return true }   // Escape cancels
        let m = e.modifierFlags
        let combo = KeyCombo(keyCode: UInt32(e.keyCode), ctrl: m.contains(.control), opt: m.contains(.option),
                             shift: m.contains(.shift), cmd: m.contains(.command))
        guard let c = combo else {
            takenLabels[a]?.stringValue = (m.contains(.control) || m.contains(.command))
                ? "That key can't be used. Try a letter, number, arrow, Space or F key."
                : "Use Control or Command with this key"
            return true
        }
        var cur = hooks.get()
        cur.keys[a] = c.string
        hooks.set(cur)
        stopRecording()
        return true
    }

    func stopRecording() {
        if let m = monitor { NSEvent.removeMonitor(m); monitor = nil }
        if recording != nil {
            recording = nil
            showRefused(hooks.applyKeys())   // registers the keys again (with any new combo)
        }
        let s = hooks.get()
        for a in Action.allCases { keyButtons[a]?.title = s.combo(for: a).display }
        for (b, a) in zip(paceButtons, [Action.slower, .faster]) {
            b.toolTip = "\(Self.keyTitles[a] ?? "")   \(s.combo(for: a).display)"
        }
    }
}
