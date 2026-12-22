import AppKit
import PresenterCore

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    var settings = PresenterSettings.load(.standard)
    let controller = StripController()
    var panel: StripPanel!
    var hotKeys: HotKeys!
    private var statusMenu: StatusMenu!
    var settingsWindow: SettingsWindow?
    var previousApp: NSRunningApplication?
    /// Set while Settings closes for Open Script: closing it must not hand focus back yet (see openScriptFromSettings).
    var holdReturn = false
    /// The "strip stopped working" alert has been shown in this run.
    var failureShown = false

    private var phase = PagePhase.waitingForSample
    /// Counts page starts, so a restore's completion from before a restart cannot trust the new page's sample.
    private var generation = 0
    private var restarts = RestartBudget()
    /// Position messages are ignored until they belong to the script we are tracking: not the built-in sample,
    /// and not the moment between loading the stored script and restoring its line.
    private var trustPositions = false
    private var pending: LastScript?
    var refused: [Action] = []
    var voice: VoiceMode!
    var ask: AskController!
    var plugin: PluginActions!
    /// The page's latest playback state (every position message, trusted or not), for the Settings panel.
    var pagePlaying = false
    lazy var pageFactor = settings.factor

    override init() {
        super.init()
        buildPanel()
    }

    private func visibleFrames() -> [CGRect] { NSScreen.screens.map { $0.visibleFrame } }

    private func initialFrame() -> NSRect {
        if let stored = Geometry.validFrame(settings.frame, screens: visibleFrames()) {
            // The size the user dragged to, never below the minimum for the text size; the top edge stays put.
            let h = max(Geometry.minHeight(textSize: settings.textSize), stored.height)
            return NSRect(x: stored.minX, y: stored.maxY - h, width: max(360, stored.width), height: h)
        }
        let visibleFrame = (NSScreen.screens.first ?? NSScreen.main)?.visibleFrame ?? CGRect(x: 0, y: 0, width: 1440, height: 900)
        return Geometry.defaultFrame(in: visibleFrame, height: Geometry.defaultHeight(textSize: settings.textSize))
    }

    private func buildPanel() {
        panel = StripPanel(frame: initialFrame())
        panel.delegate = self
        let content = controller.container
        content.frame = NSRect(origin: .zero, size: panel.frame.size)
        content.autoresizingMask = [.width, .height]
        controller.glass.frame = content.bounds
        controller.webView.frame = content.bounds
        controller.webView.textSize = { [weak self] in self?.settings.textSize ?? 28 }
        controller.webView.onResizeEnded = { [weak self] in self?.saveFrame() }
        panel.contentView = content
        applyLayout()
        applyLook()
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        voice = VoiceMode(controller: controller, storedLocale: { [weak self] in self?.settings.speechLocale })
        voice.onChange = { [weak self] in self?.settingsWindow?.refresh() }
        ask = AskController(controller: controller, voice: voice, settings: { [weak self] in self?.settings ?? PresenterSettings() },
                            setSettings: { [weak self] in self?.apply($0); self?.settingsWindow?.refresh() })
        plugin = PluginActions(app: self)
        plugin.start()   // the Claude Code plugin's socket, and its helper copied to Application Support
        controller.onMessage = { [weak self] in self?.handle($0) }
        controller.onReadError = { [weak self] in self?.controller.setStatus($0) }
        controller.onScript = { [weak self] name, text in self?.pending = LastScript(name: name, text: text, line: 0) }
        controller.onTerminated = { [weak self] in self?.pageDied() }
        controller.onUnusable = { [weak self] in
            self?.panel.orderOut(nil)
            self?.settingsWindow?.refresh()
            DispatchQueue.main.async { self?.showStripFailure() }   // not from inside WebKit's callback
        }
        NSApp.mainMenu = makeKeyMenu()   // never shown; gives the windows Command-C, V, X, A, Z and W
        AppWindows.hideMenusAndTips()
        hotKeys = HotKeys { [weak self] action, down in
            guard let self else { return }
            switch action {
            case .ask: down ? self.ask.keyDown() : self.ask.keyUp()
            case .askScreen: down ? self.ask.keyDown() : self.ask.screenKeyUp()   // the same press as Ask, and it takes a picture
            default: if down { self.perform(action) }
            }
        }
        KeyLayout.refresh()
        refused = hotKeys.register(keyCombos())
        watchKeyboardLayout()
        ScreenTempFile.sweep()   // a screen picture's temp file left by a run that was killed (Codex only)
        statusMenu = StatusMenu(hooks: .init(
            settings: { [weak self] in self?.settings ?? PresenterSettings() },
            state: { [weak self] in self?.panelState() ?? PanelState(scriptName: nil, voice: false, playing: false, factor: 1, stripVisible: false) },
            setVoice: { [weak self] in self?.voice.choose($0) },
            askAvailable: { [weak self] in self?.ask.available ?? false },
            setHearing: { [weak self] in self?.ask.setHearing($0) },
            canEndCall: { [weak self] in self?.ask.canEndCall ?? false },
            recapWriting: { [weak self] in self?.ask.recapping ?? false },
            endCall: { [weak self] in self?.ask.endCall() },
            open: { [weak self] in self?.openScript() },
            paste: { [weak self] in self?.pasteScript() },
            copyPrompt: { [weak self] in self?.copyAIPrompt() },
            loadRecent: { [weak self] in self?.controller.load(name: $0.name, text: $0.text) },
            perform: { [weak self] in self?.perform($0) },
            showSettings: { [weak self] in self?.showSettings() },
            quit: { NSApp.terminate(nil) },
            menuOpen: { [weak self] open in self?.panel.level = open ? AppWindows.stripWhileMenuOpen : AppWindows.stripLevel }))
        ask.onLiveChange = { [weak self] in self?.statusMenu.setLive($0, hearing: $1) }   // Keep listening's dot on the menu bar logo
        ask.live.observeSystem()   // Keep listening pauses for sleep and a locked screen
        controller.start()
        if controller.usable { panel.orderFrontRegardless() }
    }

    func applicationWillTerminate(_ n: Notification) {
        ask.quit()      // stops the listener and any running claude
        plugin.stop()   // closes and removes the plugin socket
    }

    // MARK: actions

    func perform(_ a: Action) {
        switch a {
        case .toggle, .back, .forward, .slower, .faster: controller.send(a.rawValue)
        case .showHide:
            if panel.isVisible {
                ask.closeTyping(hiding: true)   // a hidden strip cannot be typed into; the keyboard goes back first
                panel.orderOut(nil)
            } else if controller.usable { panel.orderFrontRegardless() }
            settingsWindow?.refresh()
        case .ask:
            ask.handle(["type": "askPress"])
        case .history:
            ask.historyKey()
        case .type:
            ask.openTyping()
        case .askScreen:
            break   // only its global key does anything: it needs the key up as well (see the hot key handler)
        }
    }

    /// Applies changed settings live: the minimum height (top edge fixed), the look and the page configuration.
    func apply(_ new: PresenterSettings) {
        let old = settings
        settings = new
        settings.save(.standard)
        if old.textSize != new.textSize { applyLayout() }
        let lookChanged = new.lookDiffers(from: old)
        if lookChanged { applyLook() }
        if old.speechLocale != new.speechLocale { voice.languageChanged() }
        if old.askKeepListening != new.askKeepListening { ask?.keepListeningSwitched(new.askKeepListening) }
        // The screen key is held only while the switch is on and the assistant can take a picture.
        if old.screenKeyOn != new.screenKeyOn, let hotKeys {
            refused = hotKeys.register(keyCombos())
            settingsWindow?.showRefused(refused)
        }
        configurePage(redrawShadow: lookChanged)
    }

    /// Sends the settings to the page. `redrawShadow`: the look changed, so once the page has applied it (its
    /// call has run, then one more turn of the run loop for it to draw) the panel's shadow is made again from it.
    private func configurePage(redrawShadow: Bool = false) {
        let cfg: [String: Any] = ["theme": settings.theme, "textSize": settings.textSize, "opacity": settings.opacity,
                                  "paperOpacity": settings.paperOpacity, "defaultWpm": settings.defaultWpm,
                                  "ask": ask?.pageConfig ?? ["available": false]]
        guard redrawShadow else { controller.send("configure", cfg); return }
        controller.send(then: { [weak self] in
            DispatchQueue.main.async { self?.panel.invalidateShadow() }
        }, "configure", cfg)
    }

    /// The height is the user's; it only grows when the text size needs more room than the strip has.
    private func applyLayout() {
        let minH = Geometry.minHeight(textSize: settings.textSize)
        panel.minSize = NSSize(width: 360, height: minH)
        panel.maxSize = NSSize(width: 100_000, height: 100_000)
        let f = panel.frame
        if f.height < minH {
            panel.setFrame(NSRect(x: f.minX, y: f.maxY - minH, width: f.width, height: minH), display: true)
        }
    }

    /// Glass's real blur fades with its opacity below 85%, so a see-through Glass strip shows the screen behind.
    private func applyLook() {
        controller.glass.isHidden = settings.theme != "glass"
        controller.glass.alphaValue = CGFloat(settings.glassBlurAlpha)
    }

    // MARK: messages from the page

    private func pageReady() {
        // The page's first "loaded" is the built-in sample; our script comes after it.
        configurePage(redrawShadow: true)
        voice.pageStarted()
        if let s = settings.lastScript {
            phase = .restoring
            pending = s
            controller.send("load", s.name, s.text)
        } else {
            phase = .live
            trustPositions = true
            voice.scriptRestored()
        }
    }

    /// The page shows the stored script (or the sample) and is not between loads.
    var pageLive: Bool { phase == .live }

    private func handle(_ m: [String: Any]) {
        switch m["type"] as? String {
        case "loaded":
            plugin.pageLoaded(m)
            switch loadedStep(phase: phase, hasPending: pending != nil) {
            case .pageReady:
                pageReady()
            case .restart:
                // The page started again by itself and this is its sample: bring the look and the script back.
                startOver()
                ask.pageRestarted()
                plugin.pageRestarted()
                pageReady()
            case .finishRestore:
                phase = .live
                pending = nil
                if let s = settings.lastScript {
                    // Positions posted before the restore runs belong to line 0; trust them only afterwards, and
                    // only if the page has not started again since.
                    let gen = generation
                    controller.send(then: { [weak self] in
                        guard let self, self.generation == gen else { return }
                        self.trustPositions = true
                        self.voice.scriptRestored()
                    },
                                    "restore", ["line": s.line, "factor": settings.factor])
                }
            case .record:
                voice.scriptLoaded()
                ask.scriptLoaded()
                guard let p = pending else { return }
                pending = nil
                settings.lastScript = p
                settings.recents = settings.addingRecent(p)
                trustPositions = true
                settings.save(.standard)
                controller.setStatus("")
                settingsWindow?.refresh()
                plugin.scriptRecorded(name: p.name)
            }
        case "openSettings":
            showSettings()   // a click on the strip's logo or wordmark
        case "switchLook":
            var s = settings   // a click on the strip's look pill: Paper or Glass, each at its own opacity
            s.switchLook()
            apply(s)
            settingsWindow?.refresh()
        case "dropRequest":
            // A file dropped on the page: read in Swift and loaded exactly as Open does (recorded on "loaded").
            controller.loadDropped()
        case "position":
            voice.pagePosition(mode: m["mode"] as? String, playing: m["playing"] as? Bool)
            ask.handle(m)
            plugin.position(m)
            if let p = m["playing"] as? Bool { pagePlaying = p }
            if let f = m["factor"] as? Double, f.isFinite { pageFactor = f }
            defer { settingsWindow?.refresh() }
            guard trustPositions else { return }
            if let line = m["line"] as? Int, var s = settings.lastScript {
                s.line = line
                settings.lastScript = s
            }
            if let f = m["factor"] as? Double, f.isFinite { settings.factor = min(1.5, max(0.8, f)) }
            settings.save(.standard)
        case "askPress", "hearSwitch", "askCancel", "askClose", "askContext", "askPreset", "askOlder", "askNewer",
             "askType", "askTyped", "askTypeClose", "askTypeActivity":
            ask.handle(m)
        case "askTypeBox":
            controller.setTypingBox(m)   // where the follow-up field is, so a click in it reaches it
        case "log":
            dropLog.info("page: \(m["text"] as? String ?? "", privacy: .public)")
        case "error":
            let msg = m["message"] as? String ?? "Something went wrong with that script."
            dropLog.info("page error message: \(msg, privacy: .private)")
            if phase == .restoring { phase = .live }   // the stored script failed: no restore, positions stay ignored
            pending = nil
            controller.setStatus(msg)
            plugin.scriptFailed(msg)
        default: break
        }
    }

    // MARK: page restarts

    /// Back to waiting for the page's sample: nothing it posts is saved until the stored script is restored.
    private func startOver() {
        phase = .waitingForSample
        trustPositions = false
        pending = nil
        generation += 1
    }

    /// The page's web process died (the strip would be a clear window that still takes clicks): load the page
    /// again, and `pageReady` restores the look and the script at its line. Dying over and over hides the strip.
    private func pageDied() {
        startOver()
        ask.pageRestarted()
        plugin.pageRestarted()
        if restarts.allow(at: ProcessInfo.processInfo.systemUptime) {
            NSLog("Cueline: the strip's web content stopped; loading it again")
            controller.reload()
        } else {
            controller.giveUp("its web content stopped 3 times within a minute")
        }
    }

    // MARK: window frame

    private func saveFrame() {
        let f = panel.frame
        settings.frame = [f.minX, f.minY, f.width, f.height]
        settings.save(.standard)
    }
    func windowDidMove(_ n: Notification) {
        // A left-edge drag moves the origin too; like resizing, it is saved once when the drag ends.
        if phase != .waitingForSample, !controller.webView.isResizing, n.object as? NSPanel === panel { saveFrame() }
    }
    /// The strip stopped being key while a follow-up was typed: the user clicked into another app (which now has the
    /// keyboard), so the field closes. Also posted when the strip gives up key itself; typing is already closed then.
    func windowDidResignKey(_ n: Notification) {
        if n.object as? NSPanel === panel { ask?.closeTyping() }
    }
    func windowDidResize(_ n: Notification) {
        // While the grip or an edge is being dragged the frame is saved once, when the drag ends.
        if phase != .waitingForSample, !controller.webView.isResizing, n.object as? NSPanel === panel { saveFrame() }
    }
}
