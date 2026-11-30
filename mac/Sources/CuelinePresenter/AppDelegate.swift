import AppKit
import UniformTypeIdentifiers
import PresenterCore

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    var settings = PresenterSettings.load(.standard)
    let controller = StripController()
    var panel: StripPanel!
    private var hotKeys: HotKeys!
    private var statusMenu: StatusMenu!
    private var settingsWindow: SettingsWindow?
    private var promptWindow: ScriptPromptWindow?
    private var previousApp: NSRunningApplication?

    private enum Phase { case waitingForSample, restoring, live }
    private var phase = Phase.waitingForSample
    /// Position messages are ignored until they belong to the script we are tracking: not the built-in sample,
    /// and not the moment between loading the stored script and restoring its line.
    private var trustPositions = false
    private var pending: LastScript?
    private var refused: [Action] = []
    private var voice: VoiceMode!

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
        controller.onMessage = { [weak self] in self?.handle($0) }
        controller.onReadError = { [weak self] in self?.controller.send("setStatus", $0) }
        controller.onScript = { [weak self] name, text in self?.pending = LastScript(name: name, text: text, line: 0) }
        NSApp.mainMenu = makeKeyMenu()   // never shown; gives the windows Command-C, V, X, A, Z and W
        hotKeys = HotKeys { [weak self] in self?.perform($0) }
        refused = hotKeys.register(keyCombos())
        statusMenu = StatusMenu(hooks: .init(
            settings: { [weak self] in self?.settings ?? PresenterSettings() },
            stripVisible: { [weak self] in self?.panel.isVisible ?? false },
            voiceMode: { [weak self] in self?.voice.on ?? false },
            setVoice: { [weak self] in self?.voice.choose($0) },
            open: { [weak self] in self?.openScript() },
            paste: { [weak self] in self?.pasteScript() },
            writeScript: { [weak self] in self?.showScriptPrompt() },
            loadRecent: { [weak self] in self?.controller.load(name: $0.name, text: $0.text) },
            perform: { [weak self] in self?.perform($0) },
            showSettings: { [weak self] in self?.showSettings() },
            quit: { NSApp.terminate(nil) }))
        controller.start()
        panel.orderFrontRegardless()
    }

    private func keyCombos() -> [Action: KeyCombo] {
        Dictionary(uniqueKeysWithValues: Action.allCases.map { ($0, settings.combo(for: $0)) })
    }

    // MARK: actions

    func perform(_ a: Action) {
        switch a {
        case .toggle, .back, .forward, .slower, .faster: controller.send(a.rawValue)
        case .showHide:
            if panel.isVisible { panel.orderOut(nil) } else { panel.orderFrontRegardless() }
        }
    }

    // MARK: windows that may activate the app

    private func rememberFrontmost() {
        let f = NSWorkspace.shared.frontmostApplication
        previousApp = (f?.processIdentifier == ProcessInfo.processInfo.processIdentifier) ? previousApp : f
    }

    /// When one of our windows closes: back to the app that was in front, unless another of ours is still open.
    private func windowClosed(_ closing: NSWindow) {
        let open = [settingsWindow?.window, promptWindow?.window].contains { $0 != nil && $0 !== closing && $0!.isVisible }
        if !open { returnToPrevious() }
    }

    private func returnToPrevious() {
        previousApp?.activate()
        previousApp = nil
    }

    private func openScript() {
        rememberFrontmost()
        NSApp.activate()
        let open = NSOpenPanel()
        open.allowedContentTypes = ScriptFile.allowed.compactMap { UTType(filenameExtension: $0) }
        open.allowsMultipleSelection = false
        open.canChooseDirectories = false
        AppWindows.prepare(open)
        AppWindows.raise(open)
        DispatchQueue.main.async { AppWindows.raise(open) }   // runs inside the modal loop, once the panel is up
        if open.runModal() == .OK, let url = open.url { controller.loadScript(url) }
        returnToPrevious()
    }

    private func pasteScript() {
        if let text = NSPasteboard.general.string(forType: .string), !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            controller.load(name: "Pasted script.md", text: text)
        } else {
            controller.send("setStatus", "The clipboard has no text to use as a script.")
        }
    }

    private func showSettings() {
        rememberFrontmost()
        if let w = settingsWindow, w.window.isVisible { show(w.window); return }
        let w = makeSettingsWindow()
        settingsWindow = w
        w.showRefused(refused)
        show(w.window)
    }

    private func makeSettingsWindow() -> SettingsWindow {
        SettingsWindow(hooks: .init(
            get: { [weak self] in self?.settings ?? PresenterSettings() },
            set: { [weak self] in self?.apply($0) },
            applyKeys: { [weak self] in
                guard let self else { return [] }
                self.refused = self.hotKeys.register(self.keyCombos())
                return self.refused
            },
            pauseKeys: { [weak self] in self?.hotKeys.unregisterAll() },
            onClose: { [weak self] in if let self, let w = self.settingsWindow { self.windowClosed(w.window) } },
            speechLanguages: { [weak self] in await VoiceMode.languages(stored: self?.settings.speechLocale) }))
    }

    private func showScriptPrompt() {
        rememberFrontmost()
        let w = promptWindow ?? ScriptPromptWindow(onClose: { [weak self] in
            if let self, let w = self.promptWindow { self.windowClosed(w.window) }
        })
        promptWindow = w
        show(w.window)
    }

    /// Brings one of our windows to the front, above the strip, on the active Space, with the app active.
    private func show(_ w: NSWindow) {
        AppWindows.raise(w)
        NSApp.activate()
        w.makeKeyAndOrderFront(nil)
    }

    /// Applies changed settings live: the minimum height (top edge fixed), the look and the page configuration.
    private func apply(_ new: PresenterSettings) {
        let old = settings
        settings = new
        settings.save(.standard)
        if old.textSize != new.textSize { applyLayout() }
        if old.theme != new.theme { applyLook() }
        if old.speechLocale != new.speechLocale { voice.languageChanged() }
        configurePage()
    }

    private func configurePage() {
        controller.send("configure", ["theme": settings.theme, "textSize": settings.textSize,
                                      "opacity": settings.opacity, "defaultWpm": settings.defaultWpm])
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

    private func applyLook() { controller.glass.isHidden = settings.theme != "glass" }

    // MARK: messages from the page

    private func pageReady() {
        // The page's first "loaded" is the built-in sample; our script comes after it.
        configurePage()
        if let s = settings.lastScript {
            phase = .restoring
            pending = s
            controller.send("load", s.name, s.text)
        } else {
            phase = .live
            trustPositions = true
        }
    }

    private func handle(_ m: [String: Any]) {
        switch m["type"] as? String {
        case "loaded":
            switch phase {
            case .waitingForSample:
                pageReady()
            case .restoring:
                phase = .live
                pending = nil
                if let s = settings.lastScript {
                    // Positions posted before the restore runs belong to line 0; trust them only afterwards.
                    controller.send(then: { [weak self] in self?.trustPositions = true },
                                    "restore", ["line": s.line, "factor": settings.factor])
                }
            case .live:
                voice.scriptLoaded()
                guard let p = pending else { return }
                pending = nil
                settings.lastScript = p
                settings.recents = settings.addingRecent(p)
                trustPositions = true
                settings.save(.standard)
                controller.send("setStatus", "")
            }
        case "openSettings":
            showSettings()   // a click on the strip's logo or wordmark
        case "dropRequest":
            // A file dropped on the page: read in Swift and loaded exactly as Open does (recorded on "loaded").
            controller.loadDropped(pageName: m["name"] as? String ?? "")
        case "position":
            voice.pagePosition(mode: m["mode"] as? String, playing: m["playing"] as? Bool)
            guard trustPositions else { return }
            if let line = m["line"] as? Int, var s = settings.lastScript {
                s.line = line
                settings.lastScript = s
            }
            if let f = m["factor"] as? Double, f.isFinite { settings.factor = min(1.5, max(0.8, f)) }
            settings.save(.standard)
        case "log":
            dropLog.info("page: \(m["text"] as? String ?? "", privacy: .public)")
        case "error":
            let msg = m["message"] as? String ?? "Something went wrong with that script."
            dropLog.info("page error message: \(msg, privacy: .public)")
            if phase == .restoring { phase = .live }   // the stored script failed: no restore, positions stay ignored
            pending = nil
            controller.send("setStatus", msg)
        default: break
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
    func windowDidResize(_ n: Notification) {
        // While the grip or an edge is being dragged the frame is saved once, when the drag ends.
        if phase != .waitingForSample, !controller.webView.isResizing, n.object as? NSPanel === panel { saveFrame() }
    }

    func selfCheck() {
        let b = panel.collectionBehavior.rawValue
        print("sharingType=\(panel.sharingType == .none ? "none" : "other") canBecomeKey=\(panel.canBecomeKey) canBecomeMain=\(panel.canBecomeMain) level=\(panel.level.rawValue) draggingWindowLevel=\(CGWindowLevelForKey(.draggingWindow)) behavior=\(b) nonactivating=\(panel.styleMask.contains(.nonactivatingPanel))")
        let info = Bundle.main.infoDictionary ?? [:]
        let icon = (info["CFBundleIconFile"] as? String).flatMap { Bundle.main.url(forResource: $0, withExtension: "icns") } != nil
        print(AppWindows.describe("settings", makeSettingsWindow().window))
        print(AppWindows.describe("prompt", ScriptPromptWindow(onClose: {}).window))
        let open = NSOpenPanel()
        AppWindows.prepare(open)
        print(AppWindows.describe("open", open))
        print("name=\(info["CFBundleName"] as? String ?? "?") id=\(Bundle.main.bundleIdentifier ?? "?") icon=\(icon) menuIconTemplate=\(StatusMenu.logoMark().isTemplate)")
    }
}
