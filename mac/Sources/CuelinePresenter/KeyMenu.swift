import AppKit

/// A hidden main menu so the usual editing keys (Command-C, V, X, A, Z) and Command-W work in the app's
/// windows. The app has no menu bar of its own (LSUIElement), so this menu is never shown.
@MainActor func makeKeyMenu() -> NSMenu {
    let main = NSMenu()
    func sub(_ title: String, _ items: [(String, Selector, String)]) {
        let top = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        let m = NSMenu(title: title)
        for (t, sel, key) in items {
            let it = NSMenuItem(title: t, action: sel, keyEquivalent: key)
            if key == "Z" { it.keyEquivalentModifierMask = [.command, .shift]; it.keyEquivalent = "z" }
            m.addItem(it)
        }
        top.submenu = m
        main.addItem(top)
    }
    sub("Cueline", [])
    sub("Edit", [("Undo", Selector(("undo:")), "z"), ("Redo", Selector(("redo:")), "Z"),
                 ("Cut", #selector(NSText.cut(_:)), "x"), ("Copy", #selector(NSText.copy(_:)), "c"),
                 ("Paste", #selector(NSText.paste(_:)), "v"), ("Select All", #selector(NSText.selectAll(_:)), "a")])
    sub("Window", [("Close", #selector(NSWindow.performClose(_:)), "w")])
    return main
}
