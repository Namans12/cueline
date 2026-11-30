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
