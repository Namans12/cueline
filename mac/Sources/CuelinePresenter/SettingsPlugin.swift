import AppKit
import PresenterCore

/// The Claude plugin row of the Settings window: installs the plugin that lets Claude Code put text and scripts on
/// the strip, by running the user's own `claude plugin` commands.
extension SettingsWindow {
    func buildPlugin() {
        pluginButton.title = "Install"
        pluginButton.bezelStyle = .rounded
        pluginButton.target = self
        pluginButton.action = #selector(installPlugin)
        pluginButton.isEnabled = false
        row("Claude plugin", pluginButton)
        pluginStatus.textColor = .secondaryLabelColor
        pluginStatus.preferredMaxLayoutWidth = 340
        pluginStatus.stringValue = "Looking for the plugin..."
        row("", pluginStatus)
        row("", wrapping("Lets Claude Code put text and scripts on your strip while Cueline is open.", secondary: true))
        for added in stripPlugins { added.build(in: self) }

        Task { [weak self] in   // only reads the list of installed plugins; changes nothing
            let claude = await AssistantRunner.find(.claude)
            let installed = if let claude { await PluginInstaller.isInstalled(claude) } else { false }
            guard let self, !self.pluginBusy else { return }
            if claude == nil {
                self.pluginStatus.stringValue = AskFailure.notInstalled.message
            } else if installed {
                self.showPluginInstalled()
            } else {
                self.pluginStatus.stringValue = "Not installed"
                self.pluginButton.isEnabled = true
            }
        }
    }

    private func showPluginInstalled() {
        pluginButton.title = "Installed"
        pluginButton.isEnabled = false
        pluginStatus.stringValue = "Installed. Start a new Claude Code session to use it."
    }

    @objc func installPlugin() {
        guard pluginButton.isEnabled, !pluginBusy else { return }
        pluginBusy = true
        pluginButton.isEnabled = false
        pluginButton.title = "Installing..."
        pluginStatus.stringValue = "Installing..."
        Task { [weak self] in
            let claude = await AssistantRunner.find(.claude)
            let failure: String? = if let claude { await PluginInstaller.install(claude) } else { AskFailure.notInstalled.message }
            guard let self else { return }
            self.pluginBusy = false
            if let failure {
                self.pluginStatus.stringValue = failure
                self.pluginButton.title = "Install"
                self.pluginButton.isEnabled = claude != nil
            } else {
                self.showPluginInstalled()
            }
        }
    }
}
