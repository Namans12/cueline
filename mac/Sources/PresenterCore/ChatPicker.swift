import AppKit

/// Fills the Chat pop-up of Settings. Items are made as `NSMenuItem`s and added to the menu: `addItem(withTitle:)` on a
/// pop-up removes an existing item with the same title, which would drop chats that share a title and a day.
public enum ChatPicker {
    public static let newChat = "New chat each call"

    /// "New chat each call", a separator when there are chats, one item per chat in order ("Title, 12 Dec", its id as
    /// the represented object), then a disabled note while looking or when there are none.
    @MainActor public static func fill(_ popUp: NSPopUpButton, choices: [ChatRef], loading: Bool, timeZone: TimeZone = .current) {
        popUp.removeAllItems()
        guard let menu = popUp.menu else { return }
        popUp.autoenablesItems = false   // else AppKit enables the note, and picking it would silently clear the chat
        menu.addItem(NSMenuItem(title: newChat, action: nil, keyEquivalent: ""))
        if !choices.isEmpty { menu.addItem(.separator()) }
        for ref in choices {
            let item = NSMenuItem(title: ChatLists.label(ref, timeZone: timeZone), action: nil, keyEquivalent: "")
            item.representedObject = ref.id
            menu.addItem(item)
        }
        if choices.isEmpty || loading {
            let note = NSMenuItem(title: loading ? "Looking for chats..." : "No earlier chats found", action: nil, keyEquivalent: "")
            note.isEnabled = false
            menu.addItem(note)
        }
    }
}
