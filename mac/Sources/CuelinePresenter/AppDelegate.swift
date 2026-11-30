import AppKit
import PresenterCore

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    var settings = PresenterSettings.load(.standard)
    let controller = StripController()
    var panel: StripPanel!
    private var ready = false
    private var pending: LastScript?

    override init() {
        super.init()
        buildPanel()
    }

    private func initialFrame() -> NSRect {
        let h = Geometry.height(visible: settings.visible, textSize: settings.textSize)
        if let stored = Geometry.validFrame(settings.frame, screens: NSScreen.screens.map { $0.frame }) {
            return NSRect(x: stored.minX, y: stored.minY, width: max(360, stored.width), height: h)
        }
        let visibleFrame = (NSScreen.screens.first ?? NSScreen.main)?.visibleFrame ?? CGRect(x: 0, y: 0, width: 1440, height: 900)
        return Geometry.defaultFrame(in: visibleFrame, height: h)
    }

    private func buildPanel() {
        panel = StripPanel(frame: initialFrame())
        panel.delegate = self
        let content = NSView(frame: NSRect(origin: .zero, size: panel.frame.size))
        content.autoresizingMask = [.width, .height]
        controller.webView.frame = content.bounds
        controller.dropView.frame = content.bounds
        content.addSubview(controller.webView)
        content.addSubview(controller.dropView)
        panel.contentView = content
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        controller.onMessage = { [weak self] in self?.handle($0) }
        controller.onDropError = { NSLog("Cueline Presenter: \($0)") }
        controller.onScript = { [weak self] name, text in self?.pending = LastScript(name: name, text: text, line: 0) }
        controller.start()
        panel.orderFrontRegardless()
    }

    private func pageReady() {
        // Called when the page has posted its first "loaded" (the built-in sample), so our load comes after it.
        ready = true
        controller.send("configure", ["visible": settings.visible, "textSize": settings.textSize,
                                      "opacity": settings.opacity, "defaultWpm": settings.defaultWpm])
        if let s = settings.lastScript {
            pending = s
            controller.send("load", s.name, s.text)
            controller.send("restore", ["line": s.line, "factor": settings.factor])
        }
    }

    private func handle(_ m: [String: Any]) {
        switch m["type"] as? String {
        case "loaded":
            if !ready { pageReady(); return }
            if let p = pending {
                settings.lastScript = p
                pending = nil
                settings.save(.standard)
            }
        case "position":
            if let line = m["line"] as? Int, var s = settings.lastScript {
                s.line = line
                settings.lastScript = s
            }
            if let f = m["factor"] as? Double, f.isFinite { settings.factor = min(1.5, max(0.8, f)) }
            settings.save(.standard)
        case "error":
            NSLog("Cueline Presenter page error: \(m["message"] as? String ?? "unknown")")
        default: break
        }
    }

    private func saveFrame() {
        let f = panel.frame
        settings.frame = [f.minX, f.minY, f.width, f.height]
        settings.save(.standard)
    }
    func windowDidMove(_ n: Notification) { if ready { saveFrame() } }
    func windowDidResize(_ n: Notification) { if ready { saveFrame() } }

    func selfCheck() {
        let b = panel.collectionBehavior.rawValue
        print("sharingType=\(panel.sharingType == .none ? "none" : "other") canBecomeKey=\(panel.canBecomeKey) canBecomeMain=\(panel.canBecomeMain) level=\(panel.level.rawValue) behavior=\(b) nonactivating=\(panel.styleMask.contains(.nonactivatingPanel))")
    }
}
