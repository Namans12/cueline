import AppKit
import PresenterCore

/// The menu bar item. The menu is rebuilt each time it opens so it always shows the current state.
@MainActor final class StatusMenu: NSObject, NSMenuDelegate {
    struct Hooks {
        var settings: () -> PresenterSettings
        var stripVisible: () -> Bool
        var open: () -> Void
        var paste: () -> Void
        var loadRecent: (LastScript) -> Void
        var perform: (Action) -> Void
        var showSettings: () -> Void
        var quit: () -> Void
    }

    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let hooks: Hooks
    private var recentsByTag: [LastScript] = []

    init(hooks: Hooks) {
        self.hooks = hooks
        super.init()
        if let button = item.button {
            let image = NSImage(systemSymbolName: "text.alignleft", accessibilityDescription: "Cueline Presenter")
            image?.isTemplate = true
            button.image = image
        }
        let menu = NSMenu()
        menu.delegate = self
        item.menu = menu
    }

    var exists: Bool { item.button != nil }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let s = hooks.settings()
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
        menu.addItem(.separator())

        let mode = NSMenuItem(title: "Mode", action: nil, keyEquivalent: "")
        let modes = NSMenu()
        let steady = NSMenuItem(title: "Steady pace", action: nil, keyEquivalent: "")
        steady.state = .on
        steady.isEnabled = true
        modes.addItem(steady)
        let voice = NSMenuItem(title: "Follow my voice (Coming soon)", action: nil, keyEquivalent: "")
        voice.isEnabled = false
        modes.addItem(voice)
        mode.submenu = modes
        menu.addItem(mode)

        let pace = NSMenuItem(title: String(format: "Pace: %.2fx", s.factor), action: nil, keyEquivalent: "")
        pace.isEnabled = false
        menu.addItem(pace)
        menu.addItem(keyed("Slower", .slower, s))
        menu.addItem(keyed("Faster", .faster, s))
        menu.addItem(.separator())

        menu.addItem(keyed(hooks.stripVisible() ? "Hide Strip" : "Show Strip", .showHide, s))
        menu.addItem(action("Settings…", #selector(showSettings)))
        menu.addItem(.separator())
        menu.addItem(action("Quit Cueline Presenter", #selector(quit)))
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
    @objc private func showSettings() { hooks.showSettings() }
    @objc private func quit() { hooks.quit() }
    @objc private func openRecent(_ sender: NSMenuItem) {
        if recentsByTag.indices.contains(sender.tag) { hooks.loadRecent(recentsByTag[sender.tag]) }
    }
    @objc private func performAction(_ sender: NSMenuItem) {
        if let raw = sender.representedObject as? String, let a = Action(rawValue: raw) { hooks.perform(a) }
    }
}
