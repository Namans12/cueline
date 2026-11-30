import AppKit
import PresenterCore

/// A normal window (it may become key so the key recorder works). It is the only window besides Open that
/// activates the app; the owner reactivates the previous app from `onClose`.
@MainActor final class SettingsWindow: NSObject, NSWindowDelegate {
    struct Hooks {
        var get: () -> PresenterSettings
        var set: (PresenterSettings) -> Void
        var applyKeys: () -> [Action]       // registers the keys, returns the refused actions
        var pauseKeys: () -> Void           // while recording, global keys must not swallow the press
        var onClose: () -> Void
        /// Languages with on-device speech, and the one in use (the stored choice or the default).
        var speechLanguages: () async -> (all: [Locale], current: Locale)
    }

    private let hooks: Hooks
    let window: NSWindow
    private var valueLabels: [String: NSTextField] = [:]
    private var sliders: [String: NSSlider] = [:]
    private var keyButtons: [Action: NSButton] = [:]
    private var takenLabels: [Action: NSTextField] = [:]
    private var recording: Action?
    private var monitor: Any?

    private static let titles: [Action: String] = [
        .toggle: "Pause or resume", .back: "Back a line", .forward: "Forward a line",
        .slower: "Slower", .faster: "Faster", .showHide: "Show or hide the strip",
    ]

    init(hooks: Hooks) {
        self.hooks = hooks
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 520, height: 520),
                          styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()
        window.title = "Cueline Settings"
        window.isReleasedWhenClosed = false
        window.delegate = self
        AppWindows.prepare(window)
        build()
        window.center()
    }

    private func label(_ t: String) -> NSTextField {
        let l = NSTextField(labelWithString: t)
        l.alignment = .right
        return l
    }

    private func slider(_ id: String, _ lo: Double, _ hi: Double, _ value: Double, ticks: Int = 0,
                        format: @escaping (Double) -> String, apply: @escaping (Double, inout PresenterSettings) -> Void) -> NSView {
        let s = NSSlider(value: value, minValue: lo, maxValue: hi, target: nil, action: nil)
        if ticks > 0 { s.numberOfTickMarks = ticks; s.allowsTickMarkValuesOnly = true }
        s.widthAnchor.constraint(equalToConstant: 220).isActive = true
        let v = NSTextField(labelWithString: format(value))
        v.widthAnchor.constraint(equalToConstant: 70).isActive = true
        valueLabels[id] = v
        sliders[id] = s
        let box = NSStackView(views: [s, v])
        box.spacing = 8
        s.target = self
        s.action = #selector(sliderMoved(_:))
        sliderHandlers[ObjectIdentifier(s)] = { [weak self, weak v] raw in
            guard let self else { return }
            var cur = self.hooks.get()
            apply(raw, &cur)
            self.hooks.set(cur)
            v?.stringValue = format(raw)
        }
        return box
    }
    private var sliderHandlers: [ObjectIdentifier: (Double) -> Void] = [:]
    @objc private func sliderMoved(_ s: NSSlider) { sliderHandlers[ObjectIdentifier(s)]?(s.doubleValue) }

    private func build() {
        let s = hooks.get()
        let grid = NSGridView(views: [])
        grid.rowSpacing = 10
        grid.columnSpacing = 12
        func row(_ title: String, _ view: NSView, _ extra: NSView? = nil) {
            grid.addRow(with: [label(title), view, extra ?? NSView()])
        }
        let look = NSPopUpButton(frame: .zero, pullsDown: false)
        look.addItems(withTitles: ["Cueline paper", "Glass"])
        look.selectItem(at: s.theme == "glass" ? 1 : 0)
        look.target = self
        look.action = #selector(lookChosen(_:))
        row("Look", look)
        row("Text size", slider("size", 18, 48, s.textSize, format: { "\(Int($0.rounded())) pt" }) { v, st in st.textSize = v.rounded() })
        row("Opacity", slider("opacity", 30, 100, s.opacity * 100, format: { "\(Int($0.rounded()))%" }) { v, st in st.opacity = v.rounded() / 100 })
        row("Default pace", slider("wpm", 100, 200, Double(s.defaultWpm), format: { "\(Int($0.rounded())) wpm" }) { v, st in st.defaultWpm = Int(v.rounded()) })

        sliders["opacity"]?.isEnabled = s.theme == "glass"   // Cueline paper is always solid

        let sep = NSBox(); sep.boxType = .separator
        grid.addRow(with: [NSView(), sep, NSView()])

        for a in Action.allCases {
            let b = NSButton(title: s.combo(for: a).display, target: self, action: #selector(startRecording(_:)))
            b.bezelStyle = .rounded
            b.widthAnchor.constraint(equalToConstant: 140).isActive = true
            b.tag = Action.allCases.firstIndex(of: a)!
            keyButtons[a] = b
            let taken = NSTextField(labelWithString: "")
            taken.textColor = .systemRed
            takenLabels[a] = taken
            row(Self.titles[a] ?? a.rawValue, b, taken)
        }

        let hint = NSTextField(labelWithString: "Click a key, then press the new combination. Escape cancels.")
        hint.textColor = .secondaryLabelColor
        grid.addRow(with: [NSView(), hint, NSView()])

        let lang = NSPopUpButton(frame: .zero, pullsDown: false)
        lang.addItem(withTitle: "Finding languages…")
        lang.widthAnchor.constraint(greaterThanOrEqualToConstant: 220).isActive = true   // names arrive later
        lang.isEnabled = false
        lang.target = self
        lang.action = #selector(languageChosen(_:))
        row("Speech language", lang)
        let find = hooks.speechLanguages
        Task { [weak self, weak lang] in
            let langs = await find()
            guard let self, let lang else { return }
            self.fillLanguages(lang, langs.all, langs.current)
        }

        let content = NSView(frame: window.contentRect(forFrameRect: window.frame))
        grid.translatesAutoresizingMaskIntoConstraints = false
        content.addSubview(grid)
        NSLayoutConstraint.activate([
            grid.topAnchor.constraint(equalTo: content.topAnchor, constant: 20),
            grid.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 20),
            grid.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -20),
            grid.bottomAnchor.constraint(equalTo: content.bottomAnchor, constant: -20),
        ])
        window.contentView = content
        window.setContentSize(CGSize(width: grid.fittingSize.width + 40, height: grid.fittingSize.height + 40))
    }

    private var languageIds: [String] = []

    /// Only languages this Mac recognises on-device, by name, with the one in use selected.
    private func fillLanguages(_ p: NSPopUpButton, _ all: [Locale], _ current: Locale) {
        p.removeAllItems()
        let named = all.map { (id: $0.identifier, name: Speech.languageName($0)) }
            .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
        guard !named.isEmpty else { p.addItem(withTitle: "No on-device speech on this Mac"); return }
        languageIds = named.map { $0.id }
        for n in named { p.menu?.addItem(NSMenuItem(title: n.name, action: nil, keyEquivalent: "")) }   // no de-duplication
        p.selectItem(at: languageIds.firstIndex(of: current.identifier) ?? 0)
        p.isEnabled = true
    }

    @objc private func languageChosen(_ p: NSPopUpButton) {
        guard languageIds.indices.contains(p.indexOfSelectedItem) else { return }
        var cur = hooks.get()
        cur.speechLocale = languageIds[p.indexOfSelectedItem]
        hooks.set(cur)
    }

    @objc private func lookChosen(_ p: NSPopUpButton) {
        var cur = hooks.get()
        cur.theme = p.indexOfSelectedItem == 1 ? "glass" : "paper"
        hooks.set(cur)
        sliders["opacity"]?.isEnabled = cur.theme == "glass"
    }

    /// Called after the owner re-registers keys so refusals show next to the right key.
    func showRefused(_ refused: [Action]) {
        for a in Action.allCases { takenLabels[a]?.stringValue = refused.contains(a) ? "This key is taken by another app" : "" }
    }

    // MARK: key recorder

    @objc private func startRecording(_ sender: NSButton) {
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
            let m = e.modifierFlags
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

    private func stopRecording() {
        if let m = monitor { NSEvent.removeMonitor(m); monitor = nil }
        if recording != nil {
            recording = nil
            showRefused(hooks.applyKeys())   // registers the keys again (with any new combo)
        }
        let s = hooks.get()
        for a in Action.allCases { keyButtons[a]?.title = s.combo(for: a).display }
    }

    func windowDidResignKey(_ n: Notification) { stopRecording() }   // never leave the global keys off

    func windowWillClose(_ n: Notification) {
        stopRecording()
        hooks.onClose()
    }
}
