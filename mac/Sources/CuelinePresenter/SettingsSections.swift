import AppKit
import PresenterCore

/// The Script, Playback, Look and Speech sections of the Settings window. Every control does what its menu item
/// does, through the same hooks.
extension SettingsWindow {
    // MARK: Script

    func buildScript() {
        section("Script")
        scriptName.font = .boldSystemFont(ofSize: NSFont.systemFontSize)
        scriptName.lineBreakMode = .byTruncatingMiddle
        scriptName.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        row("Showing", scriptName)
        row("", buttons([("Open Script…", #selector(openScript)), ("Paste Script", #selector(pasteScript))]))
        row("", buttons([("Copy AI Prompt", #selector(copyPrompt))]))
        recents.target = self
        recents.action = #selector(recentChosen(_:))
        recents.widthAnchor.constraint(greaterThanOrEqualToConstant: 220).isActive = true
        row("Recent", recents)
    }

    /// Up to 5, newest first, as the menu lists them. A pull-down: its first item is the button's own title.
    func fillRecents(_ list: [LastScript]) {
        guard list != recentScripts || recents.numberOfItems == 0 else { return }
        recentScripts = list
        recents.removeAllItems()
        recents.addItem(withTitle: list.isEmpty ? "No recent scripts" : "Recent Scripts")
        for r in list { recents.menu?.addItem(NSMenuItem(title: r.name, action: nil, keyEquivalent: "")) }   // no de-duplication
        recents.isEnabled = !list.isEmpty
    }

    @objc func openScript() { hooks.open() }
    @objc func pasteScript() { hooks.paste() }
    @objc func copyPrompt() { hooks.copyPrompt() }
    @objc func recentChosen(_ p: NSPopUpButton) {
        let i = p.indexOfSelectedItem - 1
        if recentScripts.indices.contains(i) { hooks.loadRecent(recentScripts[i]) }
    }

    // MARK: Playback

    func buildPlayback() {
        let s = hooks.get()
        section("Playback")
        mode.target = self
        mode.action = #selector(modeChosen(_:))
        row("Mode", mode)

        let slower = NSButton(title: "\u{2212}", target: self, action: #selector(slower))
        let faster = NSButton(title: "+", target: self, action: #selector(faster))
        for (b, name, a) in [(slower, "Slower", Action.slower), (faster, "Faster", .faster)] {
            b.bezelStyle = .rounded
            b.setAccessibilityLabel(name)
            b.toolTip = "\(name)   \(s.combo(for: a).display)"
            b.widthAnchor.constraint(equalToConstant: 36).isActive = true
        }
        paceButtons = [slower, faster]
        paceValue.alignment = .center
        paceValue.widthAnchor.constraint(equalToConstant: 130).isActive = true
        let pace = NSStackView(views: [slower, paceValue, faster])
        pace.spacing = 6
        row("Pace", pace)

        for (b, sel) in [(pauseButton, #selector(togglePlay)), (stripButton, #selector(showHide))] {
            b.target = self
            b.action = sel
            b.bezelStyle = .rounded
            b.widthAnchor.constraint(greaterThanOrEqualToConstant: 110).isActive = true
        }
        let bar = NSStackView(views: [pauseButton, stripButton])
        bar.spacing = 8
        row("", bar)
        row("Default pace", slider("wpm", 100, 200, Double(s.defaultWpm), format: { "\(Int($0.rounded())) wpm" }) { v, st in st.defaultWpm = Int(v.rounded()) })
    }

    @objc func modeChosen(_ c: NSSegmentedControl) { hooks.setVoice(c.selectedSegment == 1); refresh() }
    @objc func slower() { hooks.perform(.slower) }
    @objc func faster() { hooks.perform(.faster) }
    @objc func togglePlay() { hooks.perform(.toggle) }
    @objc func showHide() { hooks.perform(.showHide); refresh() }

    // MARK: Look

    func buildLook() {
        let s = hooks.get()
        section("Look")
        let look = NSPopUpButton(frame: .zero, pullsDown: false)
        look.addItems(withTitles: ["Cueline paper", "Glass"])
        look.selectItem(at: s.theme == "glass" ? 1 : 0)
        look.target = self
        look.action = #selector(lookChosen(_:))
        row("Look", look)
        // The background of the look in use (each look keeps its own value); the words always stay solid.
        row("Opacity", slider("opacity", 10, 100, s.lookOpacity * 100, format: { "\(Int($0.rounded()))%" }) { v, st in st.lookOpacity = v.rounded() / 100 })
        row("Text size", slider("size", 18, 48, s.textSize, format: { "\(Int($0.rounded())) pt" }) { v, st in st.textSize = v.rounded() })
    }

    func slider(_ id: String, _ lo: Double, _ hi: Double, _ value: Double,
                format: @escaping (Double) -> String, apply: @escaping (Double, inout PresenterSettings) -> Void) -> NSView {
        let s = NSSlider(value: value, minValue: lo, maxValue: hi, target: self, action: #selector(sliderMoved(_:)))
        s.widthAnchor.constraint(equalToConstant: 220).isActive = true
        let v = NSTextField(labelWithString: format(value))
        v.widthAnchor.constraint(equalToConstant: 70).isActive = true
        sliders[id] = s
        sliderHandlers[ObjectIdentifier(s)] = { [weak self, weak v] raw in
            guard let self else { return }
            var cur = self.hooks.get()
            apply(raw, &cur)
            self.hooks.set(cur)
            v?.stringValue = format(raw)
        }
        let box = NSStackView(views: [s, v])
        box.spacing = 8
        return box
    }

    @objc func sliderMoved(_ s: NSSlider) { sliderHandlers[ObjectIdentifier(s)]?(s.doubleValue) }

    @objc func lookChosen(_ p: NSPopUpButton) {
        var cur = hooks.get()
        cur.theme = p.indexOfSelectedItem == 1 ? "glass" : "paper"
        hooks.set(cur)
        if let o = sliders["opacity"] {   // the slider moves to the new look's own value
            o.doubleValue = cur.lookOpacity * 100
            sliderMoved(o)
        }
    }

    // MARK: Speech

    func buildSpeech() {
        section("Speech")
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
    }

    /// Only languages this Mac recognises on-device, by name, with the one in use selected.
    func fillLanguages(_ p: NSPopUpButton, _ all: [Locale], _ current: Locale) {
        p.removeAllItems()
        let named = all.map { (id: $0.identifier, name: Speech.languageName($0)) }
            .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
        guard !named.isEmpty else { p.addItem(withTitle: "No on-device speech on this Mac"); return }
        languageIds = named.map { $0.id }
        for n in named { p.menu?.addItem(NSMenuItem(title: n.name, action: nil, keyEquivalent: "")) }   // no de-duplication
        p.selectItem(at: languageIds.firstIndex(of: current.identifier) ?? 0)
        p.isEnabled = true
    }

    @objc func languageChosen(_ p: NSPopUpButton) {
        guard languageIds.indices.contains(p.indexOfSelectedItem) else { return }
        var cur = hooks.get()
        cur.speechLocale = languageIds[p.indexOfSelectedItem]
        hooks.set(cur)
    }
}
