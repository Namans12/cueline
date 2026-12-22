import AppKit
import Carbon.HIToolbox
import UniformTypeIdentifiers
import PresenterCore

/// The app's own windows (Open, Settings): each opens above the strip with the app active, and
/// closing the last one returns to the app that was in front. Plus the window checks run from the command line.
extension AppDelegate {
    /// The user switched keyboard layout: letters may have moved, so the global keys follow them.
    func watchKeyboardLayout() {
        DistributedNotificationCenter.default().addObserver(
            forName: Notification.Name(kTISNotifySelectedKeyboardInputSourceChanged as String), object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, KeyLayout.refresh(), self.settingsWindow?.recording == nil else { return }   // recording registers them when it ends
                self.refused = self.hotKeys.register(self.keyCombos())
                self.settingsWindow?.showRefused(self.refused)
            }
        }
    }

    // MARK: windows that may activate the app

    func rememberFrontmost() {
        let f = NSWorkspace.shared.frontmostApplication
        previousApp = (f?.processIdentifier == ProcessInfo.processInfo.processIdentifier) ? previousApp : f
    }

    /// When one of our windows closes: back to the app that was in front, unless another of ours is still open.
    func windowClosed(_ closing: NSWindow) {
        let open = [settingsWindow?.window].contains { $0 != nil && $0 !== closing && $0!.isVisible }
        if !open && !holdReturn { returnToPrevious() }
    }

    func returnToPrevious() {
        previousApp?.activate()
        previousApp = nil
    }

    func openScript(rememberFront: Bool = true) {
        if rememberFront { rememberFrontmost() }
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

    /// Open Script in Settings goes straight to the strip: Settings closes first, without handing focus back, then
    /// the Open panel shows above the strip. After it (a file chosen or not) there is one return, to the app that was
    /// in front before Settings opened, with the new script on the strip. Settings stays closed.
    func openScriptFromSettings() {
        let back = previousApp
        holdReturn = true
        settingsWindow?.window.close()
        holdReturn = false
        previousApp = back
        openScript(rememberFront: false)
    }

    func pasteScript() {
        if let text = NSPasteboard.general.string(forType: .string), !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            controller.load(name: "Pasted script.md", text: text)
        } else {
            controller.setStatus("The clipboard has no text to use as a script.")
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
            open: { [weak self] in self?.openScriptFromSettings() },
            paste: { [weak self] in self?.pasteScript() },
            copyPrompt: { [weak self] in self?.copyAIPrompt() },
            loadRecent: { [weak self] in self?.controller.load(name: $0.name, text: $0.text) },
            setVoice: { [weak self] in self?.voice.choose($0) },
            setHearing: { [weak self] in self?.ask.setHearing($0) },
            perform: { [weak self] in self?.perform($0) },
            callChat: { [weak self] in self?.ask?.currentCallChat }))
    }

    /// The keys to register: every action's own combo, but no Ask key where Ask is not available, no screen key unless the
    /// switch is on and the assistant can take a picture, and no action whose combo an earlier action already has
    /// (Settings says which one it shares with).
    func keyCombos() -> [Action: KeyCombo] {
        let actions = Action.offered(askAvailable: AskController.supported).filter { $0 != .askScreen || settings.screenKeyOn }
        let shared = settings.keyConflicts(in: actions)
        return Dictionary(uniqueKeysWithValues: actions.filter { shared[$0] == nil }.map { ($0, settings.combo(for: $0)) })
    }

    func panelState() -> PanelState {
        PanelState(scriptName: settings.lastScript?.name, voice: voice?.on ?? false, playing: pagePlaying,
                   factor: pageFactor, stripVisible: panel.isVisible, stripUsable: controller.usable)
    }

    /// Tells the user, once, that the strip is gone for this run and how to get it back. Above everything and
    /// hidden from screen shares; focus goes back to the app that was in front when it closes.
    func showStripFailure() {
        guard !failureShown else { return }
        failureShown = true
        rememberFrontmost()
        let a = NSAlert()
        a.alertStyle = .warning
        a.messageText = StripFailure.title
        a.informativeText = StripFailure.message
        a.addButton(withTitle: "OK")
        a.addButton(withTitle: "Quit Cueline")
        AppWindows.prepare(a.window)
        AppWindows.raise(a.window)
        NSApp.activate()
        DispatchQueue.main.async { AppWindows.raise(a.window) }   // runs inside the modal loop, once the alert is up
        if a.runModal() == .alertSecondButtonReturn { NSApp.terminate(nil); return }
        if !(settingsWindow?.window.isVisible ?? false) { returnToPrevious() }
    }

    /// Copies the AI prompt and says so on the strip for about 3 seconds. Any other status set in that time
    /// replaces the message and cancels the timed clear, so the clear only ever removes the copy message.
    func copyAIPrompt() {
        let board = NSPasteboard.general
        board.clearContents()
        board.setString(ScriptPrompt.build(), forType: .string)
        controller.setStatus("AI prompt copied. Paste it into your AI agent.", clearAfter: 3)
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
        let s = makeSettingsWindow()
        s.window.contentView?.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date().addingTimeInterval(6))   // lets the plugin rows finish looking at what is installed
        guard let v = s.document else { return }   // all of Settings, not only the part that fits the window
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
        // The one exception to "never key": only while a follow-up is typed. Not made key here, so the check takes no focus.
        let rest = panel.canBecomeKey
        panel.allowsTyping = true
        let whileTyping = panel.canBecomeKey
        panel.allowsTyping = false
        print("typing: canBecomeKey=\(rest) at rest, \(whileTyping) while typing a follow-up, \(panel.canBecomeKey) after")
        let info = Bundle.main.infoDictionary ?? [:]
        let icon = (info["CFBundleIconFile"] as? String).flatMap { Bundle.main.url(forResource: $0, withExtension: "icns") } != nil
        print(AppWindows.describe("settings", makeSettingsWindow().window))
        let open = NSOpenPanel()
        AppWindows.prepare(open)
        print(AppWindows.describe("open", open))
        print(AppWindows.dropdownCheck())
        print("name=\(info["CFBundleName"] as? String ?? "?") id=\(Bundle.main.bundleIdentifier ?? "?") icon=\(icon) menuIconTemplate=\(StatusMenu.logoMark().isTemplate)")
    }
}
