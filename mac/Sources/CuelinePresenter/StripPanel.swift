import AppKit
import PresenterCore

@MainActor final class StripPanel: NSPanel {
    init(frame: NSRect) {
        super.init(contentRect: frame,
                   styleMask: [.borderless, .nonactivatingPanel, .resizable],
                   backing: .buffered, defer: false)
        sharingType = .none   // never shown in screen shares or recordings; no way to turn this off
        // One below the dragging window level: the window server routes file drags only to windows below it.
        level = AppWindows.stripLevel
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

    /// True only while the presenter types a follow-up in an Ask card (StripController+Typing.swift). At every other
    /// time the strip can never be key, so a click, a drag or a key never takes focus from the slides. Being key does
    /// not make the app active: the panel is non-activating, so Zoom or Keynote stays the active app.
    var allowsTyping = false

    override var canBecomeKey: Bool { allowsTyping }
    override var canBecomeMain: Bool { false }

    // While the panel is key, Escape and Command-W would reach these through the responder chain. The page handles
    // Escape itself (it closes the field), and the strip is never closed by a key, so both do nothing here.
    override func cancelOperation(_ sender: Any?) {}
    override func performClose(_ sender: Any?) {}
}
