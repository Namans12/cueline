import AppKit
import PresenterCore

@MainActor final class StripPanel: NSPanel {
    init(frame: NSRect) {
        super.init(contentRect: frame,
                   styleMask: [.borderless, .nonactivatingPanel, .resizable],
                   backing: .buffered, defer: false)
        sharingType = .none   // never shown in screen shares or recordings; no way to turn this off
        level = .screenSaver
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        isMovableByWindowBackground = true
        hidesOnDeactivate = false
        acceptsMouseMovedEvents = true
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        isReleasedWhenClosed = false
        minSize = NSSize(width: 360, height: frame.height)
        maxSize = NSSize(width: 10000, height: frame.height)
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}
