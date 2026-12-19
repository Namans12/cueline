import AppKit
import PresenterCore

/// What the chat rows of the Ask section hold: the controls, the chats listed for the chosen assistant, and the counters
/// that drop the answer of a look-up the user has already moved on from.
@MainActor final class ChatRows {
    let assistant = DownPopUpButton(frame: .zero, pullsDown: false)
    let chat = DownPopUpButton(frame: .zero, pullsDown: false)
    let place = DownPopUpButton(frame: .zero, pullsDown: false)   // Continue in: a copy of the chat, or the chat itself
    let save = NSButton(checkboxWithTitle: "Save calls as chats", target: nil, action: nil)
    let callTitle = NSTextField(labelWithString: "This call is saved.")
    let command = NSTextField(wrappingLabelWithString: "")
    let copy = NSButton(title: "Copy", target: nil, action: nil)
    let sentNote = NSTextField(wrappingLabelWithString: "")
    var callRow: NSGridRow?
    var recent: [ChatRef] = []
    var choices: [ChatRef] = []   // what the picker lists after "New chat each call"
    var loading = false
    var listEpoch = 0     // bumps when the list is asked for again
    var statusEpoch = 0   // bumps when the connection line is asked for again
    var checking: AssistantRunner?
    var observer: NSObjectProtocol?
}

/// The "Chat" rows of the Ask section: which chat Ask continues, saving calls as chats, and the command to open this
/// call's chat later. The list is read when Settings opens and when the assistant changes (`ChatFinder`).
extension SettingsWindow {
    func buildChats() {
        let rows = chatRows
        rows.chat.target = self
        rows.chat.action = #selector(chatChosen(_:))
        rows.chat.lineBreakMode = .byTruncatingTail
        rows.chat.widthAnchor.constraint(equalToConstant: 340).isActive = true   // a long title never widens Settings
        row("Chat", rows.chat)

        rows.place.addItems(withTitles: ["A copy of the chat", "The chat itself"])
        rows.place.target = self
        rows.place.action = #selector(placeChosen(_:))
        rows.place.widthAnchor.constraint(equalToConstant: 340).isActive = true
        row("Continue in", rows.place)

        rows.save.target = self
        rows.save.action = #selector(saveChosen(_:))
        row("", rows.save)

        rows.callTitle.font = .boldSystemFont(ofSize: NSFont.smallSystemFontSize)
        rows.command.isSelectable = true
        rows.command.font = .monospacedSystemFont(ofSize: NSFont.smallSystemFontSize, weight: .regular)
        rows.command.preferredMaxLayoutWidth = 340
        rows.command.widthAnchor.constraint(lessThanOrEqualToConstant: 340).isActive = true
        rows.copy.bezelStyle = .rounded
        rows.copy.controlSize = .small
        rows.copy.target = self
        rows.copy.action = #selector(copyCommand)
        let saved = NSStackView(views: [rows.callTitle, rows.command, rows.copy])
        saved.orientation = .vertical
        saved.alignment = .leading
        saved.spacing = 4
        rows.callRow = grid.addRow(with: [NSView(), saved, NSView()])

        row("", wrapping("Continuing a chat sends that chat's history with each Ask, so answers can start slower and use more of your plan.", secondary: true))
        row("", wrapping("A copy leaves your chat as it was; the call's Asks go to a new chat, kept only when Save calls as chats is on. The chat itself adds your Asks to that chat, whatever the Save switch. Antigravity always adds to the chat itself.", secondary: true))
        loadChats()
    }

    // MARK: the list

    /// Reads the chosen assistant's recent chats, off the main thread. The stored chat shows meanwhile.
    func loadChats() {
        let a = hooks.get().askAssistant
        let rows = chatRows
        rows.listEpoch += 1
        let mine = rows.listEpoch
        rows.recent = []
        rows.loading = true
        rebuildChatMenu()
        Task { [weak self] in
            let list = await ChatFinder.recent(a)
            guard let self, self.chatRows.listEpoch == mine else { return }   // the assistant changed meanwhile
            self.chatRows.recent = list
            self.chatRows.loading = false
            self.rebuildChatMenu()
        }
    }

    /// "New chat each call", then the recent chats ("Title, 12 Dec"), the stored one included even when it has fallen
    /// off the list, with the stored one selected.
    func rebuildChatMenu() {
        let rows = chatRows
        let stored = hooks.get().askChat(for: hooks.get().askAssistant)
        rows.choices = ChatLists.choices(recent: rows.recent, stored: stored)
        ChatPicker.fill(rows.chat, choices: rows.choices, loading: rows.loading)
        selectStored()
    }

    private func selectStored() {
        let rows = chatRows
        let id = hooks.get().askChat(for: hooks.get().askAssistant)?.id
        if let id, let i = rows.chat.itemArray.firstIndex(where: { ($0.representedObject as? String) == id }) {
            rows.chat.selectItem(at: i)
        } else {
            rows.chat.selectItem(at: 0)
        }
        refreshPlace()
    }

    // MARK: choices

    @objc func assistantChosen(_ p: NSPopUpButton) {
        guard p.indexOfSelectedItem >= 0, p.indexOfSelectedItem < Assistant.allCases.count else { return }
        let a = Assistant.allCases[p.indexOfSelectedItem]
        var s = hooks.get()
        guard s.askAssistant != a else { return }
        s.askAssistant = a
        hooks.set(s)
        refreshPlace()
        chatRows.checking?.cancel()   // a check of the one just left would only show under the new name
        chatRows.checking = nil
        connectButton.isEnabled = true
        chatRows.sentNote.stringValue = Self.sentNote(for: a)
        refreshScreen()
        lookForAssistant()
        loadChats()
        refreshCallLine()
    }

    @objc func chatChosen(_ p: NSPopUpButton) {
        var s = hooks.get()
        let key = s.askAssistant.rawValue
        if let id = p.selectedItem?.representedObject as? String, let ref = chatRows.choices.first(where: { $0.id == id }) {
            s.askChats[key] = ref
        } else {
            s.askChats[key] = nil   // "New chat each call"
        }
        hooks.set(s)
        refreshPlace()
        refreshCallLine()
    }

    @objc func placeChosen(_ p: NSPopUpButton) {
        var s = hooks.get()
        s.askChatInPlace = p.indexOfSelectedItem == 1
        hooks.set(s)
        refreshCallLine()
    }

    /// Shows the stored choice; Antigravity always adds to the chat itself, and with no chat picked there is nothing to
    /// choose, so the pop-up is off in both cases (the stored value is not changed).
    func refreshPlace() {
        let s = hooks.get()
        let rows = chatRows
        let antigravity = s.askAssistant == .antigravity
        rows.place.selectItem(at: antigravity || s.askChatInPlace ? 1 : 0)
        rows.place.isEnabled = !antigravity && s.askChat(for: s.askAssistant) != nil
    }

    @objc func saveChosen(_ b: NSButton) {
        var s = hooks.get()
        s.askSaveChats = b.state == .on
        hooks.set(s)
        refreshCallLine()
    }

    // MARK: this call's chat

    /// Called from `refresh()`: the switch and the picked chat follow the stored settings.
    func refreshChats() {
        guard chatRows.callRow != nil else { return }
        let s = hooks.get()
        chatRows.save.state = s.askSaveChats ? .on : .off
        refreshPlace()
        if let i = Assistant.allCases.firstIndex(of: s.askAssistant), chatRows.assistant.indexOfSelectedItem != i {
            chatRows.assistant.selectItem(at: i)
        }
        refreshCallLine()
    }

    /// Shows "This call is saved." with the command to open it later while the call has a chat, else nothing.
    func refreshCallLine() {
        guard let callRow = chatRows.callRow else { return }
        let call = hooks.callChat()
        let hidden = call == nil
        if let call { chatRows.command.stringValue = call.openLater(askFolder: ClaudeLaunch.askFolderPath(home: NSHomeDirectory())) }
        guard callRow.isHidden != hidden else { return }
        callRow.isHidden = hidden
        refit()
    }

    @objc func copyCommand() {
        let board = NSPasteboard.general
        board.clearContents()
        board.setString(chatRows.command.stringValue, forType: .string)
        chatRows.copy.title = "Copied"
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in self?.chatRows.copy.title = "Copy" }
    }

    /// The window is as tall as its content when the screen allows; a row that shows or hides changes that, unless the
    /// user had made the window shorter.
    private func refit() {
        let size = window.contentRect(forFrameRect: window.frame).size
        let wasFull = size.height >= window.contentMaxSize.height - 1
        grid.layoutSubtreeIfNeeded()
        fitToScreen(CGSize(width: grid.fittingSize.width + 40, height: grid.fittingSize.height + 38))
        if !wasFull { window.setContentSize(CGSize(width: size.width, height: min(size.height, window.contentMaxSize.height))) }
    }

    // MARK: updates from Ask

    /// Ask keeps a chat for the call after its first answer, and forgets it when another script is loaded.
    func startChatUpdates() {
        guard chatRows.callRow != nil else { return }
        chatRows.observer = NotificationCenter.default.addObserver(forName: AskController.callChatChanged, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshCallLine() }
        }
    }

    func stopChatUpdates() {
        stopConnectionCheck()
        if let o = chatRows.observer { NotificationCenter.default.removeObserver(o) }
        chatRows.observer = nil
    }

    /// Settings is closing: a running "Check connection" is stopped (its process killed), not left to finish unseen.
    func stopConnectionCheck() {
        guard let runner = chatRows.checking else { return }
        runner.cancel()
        chatRows.checking = nil
        chatRows.statusEpoch += 1   // its answer, if one still arrives, is not shown
        connectButton.isEnabled = true
        assistantStatus.stringValue = "The check was stopped."
    }
}
