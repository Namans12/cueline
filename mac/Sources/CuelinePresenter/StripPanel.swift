import AppKit
import PresenterCore

@MainActor final class StripPanel: NSPanel {
    init(frame: NSRect) {
        super.init(contentRect: frame,
                   styleMask: [.borderless, .nonactivatingPanel, .resizable],
                   backing: .buffered, defer: false)
        sharingType = .none   // never shown in screen shares or recordings; no way to turn this off
        // One below the dragging window level: the window server routes file drags only to windows below it.
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.draggingWindow)) - 1)
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        isMovableByWindowBackground = true
        hidesOnDeactivate = false
        acceptsMouseMovedEvents = true
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        isReleasedWhenClosed = false
        // Size limits are set by the owner from the text size (see AppDelegate.applyLayout).
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}
