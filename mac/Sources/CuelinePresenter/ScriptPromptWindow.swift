import AppKit
import PresenterCore

/// "Write a Script with AI": a few optional fields and a Copy Prompt button. A normal window, so it activates the
/// app while open; the owner reactivates the previous app from `onClose`.
@MainActor final class ScriptPromptWindow: NSObject, NSWindowDelegate {
    let window: NSWindow
    private let onClose: () -> Void
    private let about = ScriptPromptWindow.field("A product demo for the sales team")
    private let audience = ScriptPromptWindow.field("Customers, new hires, my manager")
    private let minutes = ScriptPromptWindow.field("5", width: 56)
    private let tone = ScriptPromptWindow.field("Warm and direct")
    private let sections = ScriptPromptWindow.textArea(height: 90)
    private let material = ScriptPromptWindow.textArea(height: 140)
    private let copied = NSTextField(labelWithString: "")

    init(onClose: @escaping () -> Void) {
        self.onClose = onClose
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 520),
                          styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()
        window.title = "Write a Script with AI"
        window.isReleasedWhenClosed = false
        window.delegate = self
        AppWindows.prepare(window)
        build()
        window.center()
    }

    private static func field(_ placeholder: String, width: CGFloat = 380) -> NSTextField {
        let f = NSTextField(string: "")
        f.placeholderString = placeholder
        f.widthAnchor.constraint(equalToConstant: width).isActive = true
        return f
    }

    /// A plain-text box with a scroll bar (for one section per line, or pasted material).
    private static func textArea(height: CGFloat) -> (scroll: NSScrollView, text: NSTextView) {
        let scroll = NSTextView.scrollableTextView()
        let text = scroll.documentView as! NSTextView
        text.isRichText = false
        text.allowsUndo = true
        text.font = .systemFont(ofSize: NSFont.systemFontSize)
        text.isAutomaticQuoteSubstitutionEnabled = false
        text.isAutomaticDashSubstitutionEnabled = false
        scroll.borderType = .bezelBorder
        scroll.widthAnchor.constraint(equalToConstant: 380).isActive = true
        scroll.heightAnchor.constraint(equalToConstant: height).isActive = true
        return (scroll, text)
    }

    private func build() {
        let grid = NSGridView(views: [])
        grid.rowSpacing = 10
        grid.columnSpacing = 12
        func label(_ t: String) -> NSTextField {
            let l = NSTextField(labelWithString: t)
            l.alignment = .right
            return l
        }
        func hint(_ t: String) -> NSTextField {
            let l = NSTextField(wrappingLabelWithString: t)
            l.textColor = .secondaryLabelColor
            l.preferredMaxLayoutWidth = 380
            return l
        }
        let intro = hint("Fill in what you know; every field is optional. Copy the prompt and paste it into any chat AI or coding agent. It writes a script you can open in Cueline.")
        grid.addRow(with: [NSView(), intro])
        grid.addRow(with: [label("What is the talk about"), about])
        grid.addRow(with: [label("Who is listening"), audience])
        minutes.stringValue = "5"
        let mins = NSStackView(views: [minutes, NSTextField(labelWithString: "minutes")])
        grid.addRow(with: [label("How long"), mins])
        grid.addRow(with: [label("Tone"), tone])
        grid.addRow(with: [label("Slides or sections"), sections.scroll])
        grid.addRow(with: [NSView(), hint("One per line, in order.")])
        grid.addRow(with: [label("Material to use"), material.scroll])
        grid.addRow(with: [NSView(), hint("Paste notes, facts or an outline. The AI uses only this for claims and numbers.")])

        let copy = NSButton(title: "Copy Prompt", target: self, action: #selector(copyPrompt))
        copy.bezelStyle = .rounded
        copy.keyEquivalent = "\r"
        copied.textColor = .secondaryLabelColor
        grid.addRow(with: [NSView(), NSStackView(views: [copy, copied])])
        grid.rowAlignment = .firstBaseline
        for v in [sections.scroll, material.scroll] {
            guard let row = grid.cell(for: v)?.row else { continue }
            row.rowAlignment = .none
            row.yPlacement = .top
        }
        grid.column(at: 0).xPlacement = .trailing

        let content = NSView()
        grid.translatesAutoresizingMaskIntoConstraints = false
        content.addSubview(grid)
        NSLayoutConstraint.activate([
            grid.topAnchor.constraint(equalTo: content.topAnchor, constant: 20),
            grid.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 20),
            grid.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -20),
            grid.bottomAnchor.constraint(equalTo: content.bottomAnchor, constant: -20),
        ])
        window.contentView = content
        window.setContentSize(CGSize(width: grid.fittingSize.width + 40, height: grid.fittingSize.height + 40))
    }

    func fields() -> ScriptPrompt.Fields {
        var f = ScriptPrompt.Fields()
        f.about = about.stringValue
        f.audience = audience.stringValue
        f.minutes = Int(minutes.stringValue.trimmingCharacters(in: .whitespaces)).map { min(120, max(1, $0)) } ?? 5
        f.tone = tone.stringValue
        f.sections = sections.text.string
        f.material = material.text.string
        return f
    }

    @objc private func copyPrompt() {
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.setString(ScriptPrompt.build(fields()), forType: .string)
        copied.stringValue = "Copied"
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) { [weak self] in self?.copied.stringValue = "" }
    }

    func windowWillClose(_ n: Notification) { onClose() }
}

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
