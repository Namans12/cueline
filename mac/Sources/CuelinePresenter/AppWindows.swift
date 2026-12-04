import AppKit
import PresenterCore

/// The app's own windows (Settings, the AI prompt, Open): just above the strip while Cueline is the active app,
/// opened on the active Space (also over a full-screen slideshow), and never shown in screen shares, so opening
/// one mid-talk never shows the script or the controls to the audience. When another app comes to the front they
/// drop to the normal level, so they never cover that app; the strip stays where it is.
@MainActor enum AppWindows {
    private static var dragging: Int { Int(CGWindowLevelForKey(.draggingWindow)) }
    static var stripLevel: NSWindow.Level { .init(rawValue: WindowLevels.strip(draggingWindow: dragging)) }
    static var aboveStrip: NSWindow.Level { .init(rawValue: WindowLevels.appWindow(draggingWindow: dragging)) }
    /// The strip while the menu bar menu is open, so the menu opens above it.
    static var stripWhileMenuOpen: NSWindow.Level {
        .init(rawValue: WindowLevels.stripWhileMenuOpen(popUpMenu: NSWindow.Level.popUpMenu.rawValue))
    }

    private final class Weak { weak var window: NSWindow?; init(_ w: NSWindow) { window = w } }
    private static var windows: [Weak] = []
    private static var observing = false

    /// Call once when the window is made; Open panels on each use.
    static func prepare(_ w: NSWindow) {
        w.sharingType = .none
        w.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
        w.level = NSApp.isActive ? aboveStrip : .normal
        windows.removeAll { $0.window == nil || $0.window === w }
        windows.append(Weak(w))
        observe()
    }

    /// Dropdown lists, menus and tooltips are separate windows AppKit makes on the fly (a Settings dropdown is an
    /// NSPopupMenuWindow), so they would show in a screen share even though Settings does not. Call once at launch:
    /// every window Cueline has is hidden from capture as a menu opens (before and just after its window is up) and
    /// after each event (tooltips).
    static func hideMenusAndTips() {
        let nc = NotificationCenter.default
        nc.addObserver(forName: NSMenu.didBeginTrackingNotification, object: nil, queue: nil) { _ in
            MainActor.assumeIsolated { hideAllFromCapture() }
            DispatchQueue.main.async { hideAllFromCapture() }   // the menu's window is up by then
        }
        nc.addObserver(forName: NSApplication.didUpdateNotification, object: nil, queue: nil) { _ in
            MainActor.assumeIsolated { hideAllFromCapture() }
        }
    }

    static func hideAllFromCapture() {
        for w in NSApp.windows where w.sharingType != .none { w.sharingType = .none }
    }

    /// For `--self-check`: opens each kind of dropdown Settings has (the standard one, as Recent Scripts, and the
    /// one that opens below, as Look and Speech language) for a moment and reads, as the window server reports it to
    /// screen sharing apps, whether its list window is hidden from capture.
    static func dropdownCheck() -> String {
        hideMenusAndTips()
        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 200, height: 40), styleMask: [.borderless], backing: .buffered, defer: false)
        prepare(w)
        w.orderFrontRegardless()
        let standard = NSPopUpButton(frame: NSRect(x: 0, y: 0, width: 180, height: 30), pullsDown: true)
        let below = DownPopUpButton(frame: NSRect(x: 0, y: 0, width: 180, height: 30), pullsDown: false)
        var out: [String] = []
        for (name, p, open) in [("standard", standard as NSPopUpButton, { standard.performClick(nil) }),
                                ("opensBelow", below, { below.openBelow() })] {
            p.addItems(withTitles: ["One", "Two"])
            w.contentView?.subviews.forEach { $0.removeFromSuperview() }
            w.contentView?.addSubview(p)
            out.append("\(name) " + listWindowSharing(of: p, open: open))
        }
        w.orderOut(nil)
        return "dropdown: " + out.joined(separator: ", ")
    }

    private static func listWindowSharing(of p: NSPopUpButton, open: () -> Void) -> String {
        final class Box: @unchecked Sendable { var states: [Int] = [] }
        let box = Box()
        let me = ProcessInfo.processInfo.processIdentifier
        let menuLevel = Int(NSWindow.Level.popUpMenu.rawValue)
        let t = Timer(timeInterval: 0.3, repeats: false) { _ in
            let info = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
            box.states = info.filter { ($0[kCGWindowOwnerPID as String] as? Int32) == me && ($0[kCGWindowLayer as String] as? Int) == menuLevel }
                .compactMap { $0[kCGWindowSharingState as String] as? Int }
            MainActor.assumeIsolated { p.menu?.cancelTracking() }
        }
        RunLoop.main.add(t, forMode: .common)
        open()
        let hidden = !box.states.isEmpty && box.states.allSatisfy { $0 == 0 }
        return "listWindows=\(box.states.count) sharingType=\(hidden ? "none" : "other")"
    }

    /// Before showing a window: the app is about to be active, so the window goes above the strip now.
    static func raise(_ w: NSWindow) { w.level = aboveStrip }

    private static func observe() {
        guard !observing else { return }
        observing = true
        let nc = NotificationCenter.default
        nc.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { setLevel(aboveStrip) }
        }
        nc.addObserver(forName: NSApplication.didResignActiveNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { setLevel(.normal) }
        }
        // Also when another app comes forward while Cueline never became active (activation can be refused).
        let me = ProcessInfo.processInfo.processIdentifier
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification,
                                                          object: nil, queue: .main) { n in
            let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            let other = app.map { $0.processIdentifier != me } ?? false
            MainActor.assumeIsolated { if other { setLevel(.normal) } }
        }
    }

    private static func setLevel(_ level: NSWindow.Level) {
        windows.removeAll { $0.window == nil }
        for w in windows.compactMap({ $0.window }) { w.level = level }
    }

    /// One line for `--self-check`.
    static func describe(_ name: String, _ w: NSWindow) -> String {
        let b = w.collectionBehavior
        return "\(name): sharingType=\(w.sharingType == .none ? "none" : "other") levelWhenActive=\(aboveStrip.rawValue) stripLevel=\(stripLevel.rawValue) moveToActiveSpace=\(b.contains(.moveToActiveSpace)) fullScreenAuxiliary=\(b.contains(.fullScreenAuxiliary))"
    }
}
