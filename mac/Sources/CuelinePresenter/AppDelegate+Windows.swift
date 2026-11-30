import AppKit
import UniformTypeIdentifiers
import PresenterCore

/// The app's own windows (Open, Settings): each opens above the strip with the app active, and
/// closing the last one returns to the app that was in front. Plus the window checks run from the command line.
extension AppDelegate {
    // MARK: windows that may activate the app

    func rememberFrontmost() {
        let f = NSWorkspace.shared.frontmostApplication
        previousApp = (f?.processIdentifier == ProcessInfo.processInfo.processIdentifier) ? previousApp : f
    }

    /// When one of our windows closes: back to the app that was in front, unless another of ours is still open.
    func windowClosed(_ closing: NSWindow) {
        let open = [settingsWindow?.window].contains { $0 != nil && $0 !== closing && $0!.isVisible }
        if !open { returnToPrevious() }
    }

    func returnToPrevious() {
        previousApp?.activate()
        previousApp = nil
    }

    func openScript() {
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

    func pasteScript() {
        if let text = NSPasteboard.general.string(forType: .string), !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            controller.load(name: "Pasted script.md", text: text)
        } else {
            controller.send("setStatus", "The clipboard has no text to use as a script.")
        }
    }

    func showSettings() {
        rememberFrontmost()
        if let w = settingsWindow, w.window.isVisible { show(w.window); return }
        let w = makeSettingsWindow()
        settingsWindow = w
        w.showRefused(refused)
        show(w.window)
    }

    func makeSettingsWindow() -> SettingsWindow {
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
            speechLanguages: { [weak self] in await VoiceMode.languages(stored: self?.settings.speechLocale) },
            state: { [weak self] in self?.panelState() ?? PanelState(scriptName: nil, voice: false, playing: false, factor: 1, stripVisible: true) },
            open: { [weak self] in self?.openScript() },
            paste: { [weak self] in self?.pasteScript() },
            copyPrompt: { [weak self] in self?.copyAIPrompt() },
            loadRecent: { [weak self] in self?.controller.load(name: $0.name, text: $0.text) },
            setVoice: { [weak self] in self?.voice.choose($0) },
            perform: { [weak self] in self?.perform($0) }))
    }

    func panelState() -> PanelState {
        PanelState(scriptName: settings.lastScript?.name, voice: voice?.on ?? false, playing: pagePlaying,
                   factor: pageFactor, stripVisible: panel.isVisible)
    }

    /// Copies the AI prompt and says so on the strip for about 3 seconds (unless something else has taken the status line).
    func copyAIPrompt() {
        let board = NSPasteboard.general
        board.clearContents()
        board.setString(ScriptPrompt.build(), forType: .string)
        let msg = "AI prompt copied. Paste it into your AI agent."
        controller.send("setStatus", msg)
        statusClear?.cancel()
        let clear = DispatchWorkItem { [weak self] in self?.controller.send("setStatus", "") }
        statusClear = clear
        DispatchQueue.main.asyncAfter(deadline: .now() + 3, execute: clear)
    }

    /// Brings one of our windows to the front, above the strip, on the active Space, with the app active.
    func show(_ w: NSWindow) {
        AppWindows.raise(w)
        NSApp.activate()
        w.makeKeyAndOrderFront(nil)
    }

    // MARK: checks

    /// Draws the Settings window's content (never shown) into a PNG.
    func settingsSnapshot(to url: URL) {
        let w = makeSettingsWindow().window
        guard let v = w.contentView else { return }
        v.appearance = NSAppearance(named: .aqua)
        v.layoutSubtreeIfNeeded()
        guard let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return }
        v.cacheDisplay(in: v.bounds, to: rep)
        try? rep.representation(using: .png, properties: [:])?.write(to: url)
        print("settings \(Int(v.bounds.width))x\(Int(v.bounds.height)) -> \(url.path)")
    }

    func selfCheck() {
        let b = panel.collectionBehavior.rawValue
        print("sharingType=\(panel.sharingType == .none ? "none" : "other") canBecomeKey=\(panel.canBecomeKey) canBecomeMain=\(panel.canBecomeMain) level=\(panel.level.rawValue) draggingWindowLevel=\(CGWindowLevelForKey(.draggingWindow)) behavior=\(b) nonactivating=\(panel.styleMask.contains(.nonactivatingPanel))")
        let info = Bundle.main.infoDictionary ?? [:]
        let icon = (info["CFBundleIconFile"] as? String).flatMap { Bundle.main.url(forResource: $0, withExtension: "icns") } != nil
        print(AppWindows.describe("settings", makeSettingsWindow().window))
        let open = NSOpenPanel()
        AppWindows.prepare(open)
        print(AppWindows.describe("open", open))
        print("name=\(info["CFBundleName"] as? String ?? "?") id=\(Bundle.main.bundleIdentifier ?? "?") icon=\(icon) menuIconTemplate=\(StatusMenu.logoMark().isTemplate)")
    }
}
