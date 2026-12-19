import AppKit

/// Typing a follow-up into an Ask card (plan ruling R3): the only time the strip takes the keyboard. The panel becomes
/// key without the app ever becoming active (`NSApp.activate` is never called), so Zoom or Keynote stays the active app
/// and stays full screen; only its window stops getting keys until typing ends.
extension StripController {
    private var stripPanel: StripPanel? { webView.window as? StripPanel }

    /// Makes the strip key and the page view first responder, so the page's field gets the keys once the page focuses
    /// it (it does so when it draws the field). False when the strip is hidden: there is nowhere to type.
    func beginTyping() -> Bool {
        guard let panel = stripPanel, panel.isVisible else { return false }
        panel.allowsTyping = true
        panel.makeKey()
        panel.makeFirstResponder(webView)
        return true
    }

    /// Gives the keyboard back. With the flag cleared the panel can no longer be key. If it still is (Return, Escape,
    /// the x, the idle limit, a new Ask), it is taken off screen and put straight back: a window that is ordered out
    /// gives up key, and since Cueline never became the active app, the keys go back to the window of the app that is
    /// still active (Zoom or Keynote), with no app or Space change. (`resignKey()` is only AppKit's notice that key
    /// status went away; calling it does not move key status, so it is not used.) If the panel is no longer key (the
    /// user clicked another app, or the strip was hidden) nothing is ordered. `hiding`: the caller hides the strip next,
    /// so it is only ordered out, never back in (no blink before it goes).
    func endTyping(hiding: Bool) {
        webView.setTypingBox(nil)
        guard let panel = stripPanel, panel.allowsTyping else { return }
        panel.allowsTyping = false
        let wasKey = panel.isKeyWindow
        panel.makeFirstResponder(nil)
        guard wasKey, panel.isVisible else { return }
        panel.orderOut(nil)
        if !hiding { panel.orderFrontRegardless() }
    }

    /// The page's `askTypeBox`: where its field is, in page pixels. Ignored unless typing is open, and dropped when it
    /// is not a sensible rectangle.
    func setTypingBox(_ m: [String: Any]) {
        guard stripPanel?.allowsTyping == true else { return }
        let n = ["x", "y", "w", "h"].map { ($0, (m[$0] as? NSNumber)?.doubleValue ?? .nan) }
        let v = Dictionary(uniqueKeysWithValues: n)
        guard let x = v["x"], let y = v["y"], let w = v["w"], let h = v["h"],
              [x, y, w, h].allSatisfy(\.isFinite), w > 0, h > 0, w < 100_000, h < 100_000 else { return }
        webView.setTypingBox(CGRect(x: x, y: y, width: w, height: h))
    }
}
