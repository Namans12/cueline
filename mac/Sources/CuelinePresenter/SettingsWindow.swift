import AppKit
import PresenterCore

/// The Settings window, titled "Cueline": the control panel. Everything the menu bar offers is here too, in
/// sections from top to bottom: Script, Playback, Look, Speech, Ask and Keys (built in SettingsSections.swift,
/// SettingsAsk.swift and SettingsKeys.swift). A normal window (it may become key so the key recorder works),
/// above the strip and hidden from screen sharing (AppWindows); the owner reactivates the previous app from `onClose`.
@MainActor final class SettingsWindow: NSObject, NSWindowDelegate {
    struct Hooks {
        var get: () -> PresenterSettings
        var set: (PresenterSettings) -> Void
        var applyKeys: () -> [Action]       // registers the keys, returns the refused actions
        var pauseKeys: () -> Void           // while recording, global keys must not swallow the press
        var onClose: () -> Void
        /// Languages with on-device speech, and the one in use (the stored choice or the default).
        var speechLanguages: () async -> (all: [Locale], current: Locale)
        /// The script and playback state, as the menu and the strip show it.
        var state: () -> PanelState
        var open: () -> Void
        var paste: () -> Void
        var copyPrompt: () -> Void
        var loadRecent: (LastScript) -> Void
        var setVoice: (Bool) -> Void
        /// Ask's hearing, switched the way the strip's hear pill does it (applies at once while Ask listens).
        var setHearing: (Hearing) -> Void
        var perform: (Action) -> Void
        /// This call's saved chat, once Ask has kept one (and the settings are still the call's).
        var callChat: () -> CallChat?
    }

    let hooks: Hooks
    let window: NSWindow
    let grid = NSGridView(views: [])

    // Script and Playback controls, kept in step with the strip by `refresh()`.
    let scriptName = NSTextField(labelWithString: "")
    let recents = NSPopUpButton(frame: .zero, pullsDown: true)
    var recentScripts: [LastScript] = []
    let mode = NSSegmentedControl(labels: PanelState.modes, trackingMode: .selectOne, target: nil, action: nil)
    let paceValue = NSTextField(labelWithString: "")
    var paceButtons: [NSButton] = []
    let pauseButton = NSButton(title: "", target: nil, action: nil)
    let stripButton = NSButton(title: "", target: nil, action: nil)
    let look = DownPopUpButton(frame: .zero, pullsDown: false)   // also follows the strip's look pill

    // Ask section (the chat rows are in SettingsChats.swift)
    let connectButton = NSButton(title: "", target: nil, action: nil)
    let assistantStatus = NSTextField(wrappingLabelWithString: "")
    let chatRows = ChatRows()
    let modeRows = ModeRows()
    let recapRows = RecapRows()
    let screenRows = ScreenRows()
    let listenRows = ListenRows()
    let hearing = NSSegmentedControl()
    let answers = NSSegmentedControl()
    let pluginButton = NSButton(title: "", target: nil, action: nil)
    let pluginStatus = NSTextField(wrappingLabelWithString: "")
    var pluginBusy = false   // Install is running, so the first look-up must not overwrite its result
    let stripPlugins = [StripPluginRow(.codex), StripPluginRow(.antigravity)]   // SettingsStripPlugins.swift

    var sliders: [String: NSSlider] = [:]
    var sliderHandlers: [ObjectIdentifier: (Double) -> Void] = [:]
    var languageIds: [String] = []

    // Key recorder
    var keyButtons: [Action: NSButton] = [:]
    var takenLabels: [Action: NSTextField] = [:]
    var recording: Action?
    var monitor: Any?

    init(hooks: Hooks) {
        self.hooks = hooks
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 700),
                          styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()
        window.title = "Cueline"
        window.isReleasedWhenClosed = false
        window.delegate = self
        AppWindows.prepare(window)
        build()
        refresh()
        window.center()
        startChatUpdates()
    }

    // MARK: layout

    func label(_ t: String) -> NSTextField {
        let l = NSTextField(labelWithString: t)
        l.alignment = .right
        return l
    }

    func row(_ title: String, _ view: NSView, _ extra: NSView? = nil) {
        grid.addRow(with: [label(title), view, extra ?? NSView()])
    }

    /// A section heading across the whole width, with room above it.
    func section(_ title: String) {
        let h = NSTextField(labelWithString: title)
        h.font = .boldSystemFont(ofSize: NSFont.systemFontSize + 1)
        let r = grid.addRow(with: [h, NSView(), NSView()])
        r.mergeCells(in: NSRange(location: 0, length: 3))
        r.cell(at: 0).xPlacement = .leading
        if grid.numberOfRows > 1 { r.topPadding = 14 }
    }

    func buttons(_ items: [(String, Selector)]) -> NSStackView {
        let views = items.map { (t, sel) -> NSButton in
            let b = NSButton(title: t, target: self, action: sel)
            b.bezelStyle = .rounded
            return b
        }
        let s = NSStackView(views: views)
        s.spacing = 8
        return s
    }

    func hint(_ t: String) -> NSTextField {
        let l = NSTextField(labelWithString: t)
        l.textColor = .secondaryLabelColor
        return l
    }

    private func build() {
        grid.rowSpacing = 9
        grid.columnSpacing = 12
        buildScript()
        buildPlayback()
        buildLook()
        buildSpeech()
        buildAsk()
        buildPlugin()
        buildKeys()
        grid.column(at: 0).xPlacement = .trailing
        grid.rowAlignment = .firstBaseline

        // The sections sit in a scroll view, so a screen shorter than Settings scrolls instead of cutting it off.
        let content = FlippedView()
        grid.translatesAutoresizingMaskIntoConstraints = false
        content.translatesAutoresizingMaskIntoConstraints = false
        content.addSubview(grid)
        let scroll = NSScrollView()
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.drawsBackground = false
        scroll.documentView = content
        window.contentView = scroll
        NSLayoutConstraint.activate([
            grid.topAnchor.constraint(equalTo: content.topAnchor, constant: 18),
            grid.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 20),
            grid.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -20),
            grid.bottomAnchor.constraint(equalTo: content.bottomAnchor, constant: -20),
            content.topAnchor.constraint(equalTo: scroll.contentView.topAnchor),
            content.leadingAnchor.constraint(equalTo: scroll.contentView.leadingAnchor),
            content.trailingAnchor.constraint(equalTo: scroll.contentView.trailingAnchor),
        ])
        fitToScreen(CGSize(width: grid.fittingSize.width + 40, height: grid.fittingSize.height + 38))
    }

    /// Opens at the full height of Settings when the screen has room, else as tall as the screen allows.
    /// The window can be made shorter or taller (never wider or narrower); the rest scrolls.
    func fitToScreen(_ full: CGSize) {
        window.styleMask.insert(.resizable)
        let chrome = window.frameRect(forContentRect: NSRect(x: 0, y: 0, width: 100, height: 100)).height - 100
        let room = (NSScreen.main?.visibleFrame.height ?? 800) - chrome - 20
        window.setContentSize(CGSize(width: full.width, height: min(full.height, room)))
        window.contentMinSize = CGSize(width: full.width, height: min(260, full.height))
        window.contentMaxSize = CGSize(width: full.width, height: full.height)
    }

    /// The sections' container in the scroll view; also what `--settings-snapshot` draws.
    var document: NSView? { (window.contentView as? NSScrollView)?.documentView }

    // MARK: in step with the strip

    /// Shows the current script, recents, mode, pace, pause state and strip visibility. The owner calls it
    /// whenever any of them changes (menu, global key, the strip's pill, a script load).
    func refresh() {
        let st = hooks.state()
        scriptName.stringValue = st.scriptTitle
        mode.selectedSegment = st.modeIndex
        paceValue.stringValue = st.paceText
        for b in paceButtons { b.isEnabled = st.paceEnabled }
        pauseButton.title = st.pauseTitle
        stripButton.title = st.stripTitle
        stripButton.isEnabled = st.stripUsable
        refreshAsk()
        let s = hooks.get()
        fillRecents(s.recents)
        let li = s.theme == "glass" ? 1 : 0
        if look.numberOfItems == 2, look.indexOfSelectedItem != li {   // switched from the strip's look pill
            look.selectItem(at: li)
            if let o = sliders["opacity"] { o.doubleValue = s.lookOpacity * 100; sliderMoved(o) }
        }
    }

    // MARK: closing

    func windowDidResignKey(_ n: Notification) { stopRecording() }   // never leave the global keys off

    func windowWillClose(_ n: Notification) {
        if modeRows.pending != nil { saveInstructions() }   // a save still waiting for the typing to pause
        stopRecording()
        stopChatUpdates()
        hooks.onClose()
    }
}

/// Lays out from the top, so Settings opens scrolled to Script rather than to Keys.
final class FlippedView: NSView {
    override var isFlipped: Bool { true }
}

/// A dropdown whose list always opens below it (a standard one opens over itself, so a list with the chosen item
/// lower down opens upward over the sections above). Choosing an item works as before: it selects and sends.
final class DownPopUpButton: NSPopUpButton {
    override func mouseDown(with event: NSEvent) { openBelow() }

    func openBelow() {
        guard isEnabled, let m = menu else { return }
        m.minimumWidth = bounds.width
        _ = m.popUp(positioning: nil, at: NSPoint(x: 0, y: isFlipped ? bounds.height + 3 : -3), in: self)
    }
}
