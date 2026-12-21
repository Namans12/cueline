import AppKit
import PresenterCore

/// The menu bar item. The menu is rebuilt each time it opens so it always shows the current state. While it is
/// open the owner lowers the strip below it (`menuOpen`), so the menu never opens behind the strip.
@MainActor final class StatusMenu: NSObject, NSMenuDelegate {
    struct Hooks {
        var settings: () -> PresenterSettings
        /// The live state (mode, pace, strip shown), as Settings and the pill show it.
        var state: () -> PanelState
        var setVoice: (Bool) -> Void
        /// Ask Claude works on this Mac (macOS 26 or later), and who it hears.
        var askAvailable: () -> Bool
        var setHearing: (Hearing) -> Void
        /// End Call and Write Recap: whether the call has something to recap, whether a recap is being written, and the item.
        var canEndCall: () -> Bool
        var recapWriting: () -> Bool
        var endCall: () -> Void
        var open: () -> Void
        var paste: () -> Void
        var copyPrompt: () -> Void
        var loadRecent: (LastScript) -> Void
        var perform: (Action) -> Void
        var showSettings: () -> Void
        var quit: () -> Void
        /// True as the menu opens, false once it has closed (also when an item was chosen).
        var menuOpen: (Bool) -> Void
    }

    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let hooks: Hooks
    private var recentsByTag: [LastScript] = []
    private var copiedUntil = Date.distantPast   // the item reads "Copied" if the menu is reopened within 3 s

    init(hooks: Hooks) {
        self.hooks = hooks
        super.init()
        if let button = item.button {
            button.image = Self.logoMark()
        }
        let menu = NSMenu()
        menu.delegate = self
        item.menu = menu
    }

    /// Cueline's logo mark (src/styles.css .logo) as an 18 pt template image, so it follows light and dark
    /// menu bars: a rounded square outline with three bars, the middle one shorter. `live`: Keep listening is hearing
    /// the call, shown as a small filled dot at the top right corner, cut out of the outline so it reads at a glance.
    /// `hearing` false: Keep listening is on but not hearing right now (asleep, locked, starting again): a hollow dot.
    static func logoMark(live: Bool = false, hearing: Bool = true) -> NSImage {
        let image = NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
            NSColor.black.set()
            let box = NSBezierPath(roundedRect: NSRect(x: 1.75, y: 1.75, width: 14.5, height: 14.5), xRadius: 4.25, yRadius: 4.25)
            box.lineWidth = 1.5
            box.stroke()
            for (y, w) in [(5.4, 8.0), (8.25, 5.6), (11.1, 6.8)] as [(CGFloat, CGFloat)] {
                NSBezierPath(roundedRect: NSRect(x: 5, y: y, width: w, height: 1.5), xRadius: 0.75, yRadius: 0.75).fill()
            }
            if live {
                // A clear ring first, so the dot stands apart from the outline it sits on.
                NSGraphicsContext.current?.compositingOperation = .clear
                NSBezierPath(ovalIn: NSRect(x: 11, y: 0, width: 7, height: 7)).fill()
                NSGraphicsContext.current?.compositingOperation = .sourceOver
                let dot = NSBezierPath(ovalIn: NSRect(x: 12.5, y: 1.5, width: 4, height: 4))
                if hearing { dot.fill() } else { dot.lineWidth = 1.2; dot.stroke() }
            }
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = live ? (hearing ? Self.liveTip : Self.pausedTip) : "Cueline"
        return image
    }

    static let liveTip = "Cueline is listening to the call"
    static let pausedTip = "Keep listening is on, but not hearing the call right now"

    /// Keep listening went on or off, or stopped or started hearing: the logo gets, changes or loses its dot, and the
    /// tip says whether the call is being heard.
    func setLive(_ on: Bool, hearing: Bool) {
        item.button?.image = Self.logoMark(live: on, hearing: hearing)
        item.button?.toolTip = on ? (hearing ? Self.liveTip : Self.pausedTip) : nil
    }

    func menuWillOpen(_ menu: NSMenu) { if menu === item.menu { hooks.menuOpen(true) } }
    func menuDidClose(_ menu: NSMenu) { if menu === item.menu { hooks.menuOpen(false) } }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let s = hooks.settings(), st = hooks.state()
        menu.addItem(action("Open Script…", #selector(openScript)))
        menu.addItem(action("Paste Script", #selector(pasteScript)))

        let recent = NSMenuItem(title: "Recent Scripts", action: nil, keyEquivalent: "")
        let sub = NSMenu()
        recentsByTag = s.recents
        if s.recents.isEmpty {
            let none = NSMenuItem(title: "No recent scripts", action: nil, keyEquivalent: "")
            none.isEnabled = false
            sub.addItem(none)
        }
        for (i, r) in s.recents.enumerated() {
            let it = action(r.name, #selector(openRecent(_:)))
            it.tag = i
            sub.addItem(it)
        }
        recent.submenu = sub
        menu.addItem(recent)
        menu.addItem(action(Date() < copiedUntil ? "Copied" : "Copy AI Prompt", #selector(copyPrompt)))
        menu.addItem(.separator())

        let voice = st.voice
        let mode = NSMenuItem(title: "Mode", action: nil, keyEquivalent: "")
        let modes = NSMenu()
        let steady = action("Steady pace", #selector(chooseSteady))
        steady.state = voice ? .off : .on
        modes.addItem(steady)
        let follow = action("Follow my voice", #selector(chooseVoice))
        follow.state = voice ? .on : .off
        modes.addItem(follow)
        mode.submenu = modes
        menu.addItem(mode)

        if hooks.askAvailable() {
            let hears = NSMenuItem(title: "Ask Hears", action: nil, keyEquivalent: "")
            let who = NSMenu()
            let caller = action("Caller only", #selector(hearCaller))
            caller.state = s.askHearing == .caller ? .on : .off
            who.addItem(caller)
            let both = action("Caller and me", #selector(hearBoth))
            both.state = s.askHearing == .callerAndMe ? .on : .off
            who.addItem(both)
            hears.submenu = who
            menu.addItem(hears)
            // Disabled (no action) with nothing to recap, and while a recap is being written.
            let writing = hooks.recapWriting()
            let end = action(writing ? "Writing Recap\u{2026}" : "End Call and Write Recap", #selector(endCall))
            if writing || !hooks.canEndCall() { end.action = nil }
            menu.addItem(end)
        }

        // Voice mode moves with the voice, so pace does not apply: the pace items are disabled there.
        let pace = NSMenuItem(title: st.paceTitle, action: nil, keyEquivalent: "")
        pace.isEnabled = false
        menu.addItem(pace)
        for (title, a) in [("Slower", Action.slower), ("Faster", .faster)] {
            let it = keyed(title, a, s)
            if voice { it.action = nil }   // the menu enables items by their action, so no action means disabled
            menu.addItem(it)
        }
        menu.addItem(.separator())

        let strip = keyed(st.stripTitle, .showHide, s)
        if !st.stripUsable { strip.action = nil }   // disabled: the strip cannot be shown in this run
        menu.addItem(strip)
        menu.addItem(action("Cueline Settings…", #selector(showSettings)))
        menu.addItem(.separator())
        menu.addItem(action("Quit Cueline", #selector(quit)))
    }

    private func action(_ title: String, _ sel: Selector) -> NSMenuItem {
        let it = NSMenuItem(title: title, action: sel, keyEquivalent: "")
        it.target = self
        return it
    }

    private func keyed(_ title: String, _ a: Action, _ s: PresenterSettings) -> NSMenuItem {
        let it = action("\(title)   \(s.combo(for: a).display)", #selector(performAction(_:)))
        it.representedObject = a.rawValue
        return it
    }

    @objc private func openScript() { hooks.open() }
    @objc private func pasteScript() { hooks.paste() }
    @objc private func copyPrompt() {
        hooks.copyPrompt()
        copiedUntil = Date().addingTimeInterval(3)
    }
    @objc private func showSettings() { hooks.showSettings() }
    @objc private func quit() { hooks.quit() }
    @objc private func chooseSteady() { hooks.setVoice(false) }
    @objc private func chooseVoice() { hooks.setVoice(true) }
    @objc private func hearCaller() { hooks.setHearing(.caller) }
    @objc private func hearBoth() { hooks.setHearing(.callerAndMe) }
    @objc private func endCall() { hooks.endCall() }
    @objc private func openRecent(_ sender: NSMenuItem) {
        if recentsByTag.indices.contains(sender.tag) { hooks.loadRecent(recentsByTag[sender.tag]) }
    }
    @objc private func performAction(_ sender: NSMenuItem) {
        if let raw = sender.representedObject as? String, let a = Action(rawValue: raw) { hooks.perform(a) }
    }
}
