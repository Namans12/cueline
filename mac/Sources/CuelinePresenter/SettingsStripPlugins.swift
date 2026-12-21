import AppKit
import PresenterCore

/// One "Codex plugin" or "Antigravity plugin" row of Settings: an Add button and a status line. Add runs the user's own
/// `codex mcp add` / `agy mcp add` so the assistant can put text and scripts on the strip through the Cueline helper.
/// Reading the list changes nothing; only pressing Add does.
@MainActor final class StripPluginRow: NSObject {
    let assistant: Assistant
    private let button = NSButton(title: "Add", target: nil, action: nil)
    private let status = NSTextField(wrappingLabelWithString: "")
    private var busy = false   // Add is running, so the first look-up must not overwrite its result

    init(_ assistant: Assistant) { self.assistant = assistant }

    func build(in window: SettingsWindow) {
        button.bezelStyle = .rounded
        button.target = self
        button.action = #selector(add)
        button.isEnabled = false
        window.row("\(assistant.shortName) plugin", button)
        status.textColor = .secondaryLabelColor
        status.preferredMaxLayoutWidth = 340
        status.stringValue = "Looking for \(assistant.shortName)..."
        window.row("", status)
        window.row("", window.wrapping("Lets \(assistant.shortName) put text and scripts on your strip while Cueline is open.", secondary: true))

        Task { [weak self] in
            guard let self else { return }
            let binary = await AssistantRunner.find(assistant)
            let added = if let binary { await PluginInstaller.isAdded(assistant, binary) } else { false }
            guard !busy else { return }
            if binary == nil {
                status.stringValue = AskFailure.notInstalled.message(for: assistant)
            } else if added {
                showAdded()
            } else {
                status.stringValue = "Not added"
                button.isEnabled = true
            }
        }
    }

    private func showAdded() {
        button.title = "Added"
        button.isEnabled = false
        status.stringValue = "Added. Start a new \(assistant.shortName) session to use it."
    }

    @objc private func add() {
        guard button.isEnabled, !busy else { return }
        busy = true
        button.isEnabled = false
        button.title = "Adding..."
        status.stringValue = "Adding..."
        Task { [weak self] in
            guard let self else { return }
            let binary = await AssistantRunner.find(assistant)
            let failure: String? = if let binary { await PluginInstaller.add(assistant, binary) }
                                   else { AskFailure.notInstalled.message(for: assistant) }
            busy = false
            if let failure {
                status.stringValue = failure
                button.title = "Add"
                button.isEnabled = binary != nil
            } else {
                showAdded()
            }
        }
    }
}
