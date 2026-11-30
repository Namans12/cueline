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
    private var previousApp: NSRunningApplication?

    private enum Phase { case waitingForSample, restoring, live }
    private var phase = Phase.waitingForSample
    /// Position messages are ignored until they belong to the script we are tracking: not the built-in sample,
    /// and not the moment between loading the stored script and restoring its line.
    private var trustPositions = false
    private var pending: LastScript?
    private var refused: [Action] = []

    override init() {
        super.init()
        buildPanel()
    }

    private func visibleFrames() -> [CGRect] { NSScreen.screens.map { $0.visibleFrame } }

    private func initialFrame() -> NSRect {
        let h = Geometry.height(visible: settings.visible, textSize: settings.textSize)
        if let stored = Geometry.validFrame(settings.frame, screens: visibleFrames()) {
            // Keep the top edge where the user left it; only the height follows the settings.
            return NSRect(x: stored.minX, y: stored.maxY - h, width: max(360, stored.width), height: h)
        }
        let visibleFrame = (NSScreen.screens.first ?? NSScreen.main)?.visibleFrame ?? CGRect(x: 0, y: 0, width: 1440, height: 900)
        return Geometry.defaultFrame(in: visibleFrame, height: h)
    }

    private func buildPanel() {
        panel = StripPanel(frame: initialFrame())
        panel.delegate = self
        let content = controller.container
        content.frame = NSRect(origin: .zero, size: panel.frame.size)
        content.autoresizingMask = [.width, .height]
        controller.grip.textSize = { [weak self] in self?.settings.textSize ?? 28 }
        controller.grip.onVisibleLines = { [weak self] n in
            guard let self else { return }
            var s = self.settings
            s.visible = n
            self.apply(s)
        }
        controller.webView.frame = content.bounds
        content.addSubview(controller.webView)
        controller.grip.frame = NSRect(x: content.bounds.width - 16, y: 0, width: 16, height: 16)
        controller.grip.autoresizingMask = [.minXMargin, .maxYMargin]
        content.addSubview(controller.grip)   // above the web view
        panel.contentView = content
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        controller.onMessage = { [weak self] in self?.handle($0) }
        controller.onDropError = { [weak self] in self?.controller.send("setStatus", $0) }
        controller.onScript = { [weak self] name, text in self?.pending = LastScript(name: name, text: text, line: 0) }
        hotKeys = HotKeys { [weak self] in self?.perform($0) }
        refused = hotKeys.register(keyCombos())
        statusMenu = StatusMenu(hooks: .init(
            settings: { [weak self] in self?.settings ?? PresenterSettings() },
            stripVisible: { [weak self] in self?.panel.isVisible ?? false },
            open: { [weak self] in self?.openScript() },
            paste: { [weak self] in self?.pasteScript() },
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
        if let w = settingsWindow, w.window.isVisible { w.window.makeKeyAndOrderFront(nil); return }
        rememberFrontmost()
        let w = SettingsWindow(hooks: .init(
            get: { [weak self] in self?.settings ?? PresenterSettings() },
            set: { [weak self] in self?.apply($0) },
            applyKeys: { [weak self] in
                guard let self else { return [] }
                self.refused = self.hotKeys.register(self.keyCombos())
                return self.refused
            },
            pauseKeys: { [weak self] in self?.hotKeys.unregisterAll() },
            onClose: { [weak self] in self?.returnToPrevious() }))
        settingsWindow = w
        w.showRefused(refused)
        NSApp.activate()
        w.window.makeKeyAndOrderFront(nil)
    }

    /// Applies changed settings live: new height (top edge fixed) and page configuration.
    private func apply(_ new: PresenterSettings) {
        let old = settings
        settings = new
        settings.save(.standard)
        if old.visible != new.visible || old.textSize != new.textSize { applyLayout() }
        controller.send("configure", ["visible": new.visible, "textSize": new.textSize,
                                      "opacity": new.opacity, "defaultWpm": new.defaultWpm])
    }

    private func applyLayout() {
        let h = Geometry.height(visible: settings.visible, textSize: settings.textSize)
        let f = panel.frame
        panel.minSize = NSSize(width: 360, height: h)
        panel.maxSize = NSSize(width: 10000, height: h)
        panel.setFrame(NSRect(x: f.minX, y: f.maxY - h, width: f.width, height: h), display: true)
    }

    // MARK: messages from the page

    private func pageReady() {
        // The page's first "loaded" is the built-in sample; our script comes after it.
        controller.send("configure", ["visible": settings.visible, "textSize": settings.textSize,
                                      "opacity": settings.opacity, "defaultWpm": settings.defaultWpm])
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
                guard let p = pending else { return }
                pending = nil
                settings.lastScript = p
                settings.recents = settings.addingRecent(p)
                trustPositions = true
                settings.save(.standard)
                controller.send("setStatus", "")
            }
        case "position":
            guard trustPositions else { return }
            if let line = m["line"] as? Int, var s = settings.lastScript {
                s.line = line
                settings.lastScript = s
            }
            if let f = m["factor"] as? Double, f.isFinite { settings.factor = min(1.5, max(0.8, f)) }
            settings.save(.standard)
        case "error":
            let msg = m["message"] as? String ?? "Something went wrong with that script."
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
    func windowDidMove(_ n: Notification) { if phase != .waitingForSample, n.object as? NSPanel === panel { saveFrame() } }
    func windowDidResize(_ n: Notification) { if phase != .waitingForSample, n.object as? NSPanel === panel { saveFrame() } }

    func selfCheck() {
        let b = panel.collectionBehavior.rawValue
        print("sharingType=\(panel.sharingType == .none ? "none" : "other") canBecomeKey=\(panel.canBecomeKey) canBecomeMain=\(panel.canBecomeMain) level=\(panel.level.rawValue) draggingWindowLevel=\(CGWindowLevelForKey(.draggingWindow)) behavior=\(b) nonactivating=\(panel.styleMask.contains(.nonactivatingPanel))")
    }
}
