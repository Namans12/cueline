import Foundation
import PresenterCore

/// Checks for the Install button's commands and how it reads their results.
func pluginInstallChecks() {
    check("plugin install: the commands") {
        precondition(PluginInstall.marketplaceSource == "Namans12/cueline#feat/presenter")
        precondition(PluginInstall.addMarketplace == ["plugin", "marketplace", "add", "Namans12/cueline#feat/presenter",
                                                      "--json", "--sparse", ".claude-plugin", "claude-plugin"])
        precondition(PluginInstall.installPlugin == ["plugin", "install", "cueline@cueline", "--json"])
        precondition(PluginInstall.listPlugins == ["plugin", "list", "--json"])
        precondition(PluginInstall.timeoutSeconds == 60)
    }

    check("plugin install: an existing install is found in the list") {
        let one = #"[{"id":"code-review@claude-plugins-official","enabled":true},{"id":"cueline@cueline","enabled":true}]"#
        precondition(PluginInstall.isInstalled(listJSON: one))
        precondition(!PluginInstall.isInstalled(listJSON: #"[{"id":"cueline@other"},{"id":"x@cueline"}]"#))
        precondition(!PluginInstall.isInstalled(listJSON: "[]"))
        for bad in ["", "not json", "{}", #"{"id":"cueline@cueline"}"#, "[1,2]"] {
            precondition(!PluginInstall.isInstalled(listJSON: bad), "not a list: \(bad)")
        }
    }

    check("plugin install: failure text") {
        precondition(PluginInstall.failureMessage(stdout: "", stderr: "\n  \nRemote branch x not found\nmore\n") == "Remote branch x not found")
        precondition(PluginInstall.failureMessage(stdout: "", stderr: "---\nreal reason\n") == "real reason", "skips lines with no words")
        precondition(PluginInstall.failureMessage(stdout: "", stderr: "\u{2718} Failed to install plugin \"x\"\n") == "Failed to install plugin \"x\"")
        let json = #"{"command":"marketplace-add","outcome":"failed","message":"Manifest is missing","failureCode":"manifest_missing"}"#
        precondition(PluginInstall.failureMessage(stdout: "log line\n" + json, stderr: " \n") == "Manifest is missing")
        precondition(PluginInstall.failureMessage(stdout: "", stderr: "") == "The install did not finish.")
        precondition(PluginInstall.failureMessage(stdout: "noise", stderr: "") == "The install did not finish.")
        let long = PluginInstall.failureMessage(stdout: "", stderr: String(repeating: "word ", count: 60))
        precondition(long.count <= 120 && long.hasPrefix("word word"))
        let dashes = PluginInstall.failureMessage(stdout: "", stderr: "Not found \u{2014} try again \u{2013} later")
        precondition(!dashes.contains("\u{2014}") && !dashes.contains("\u{2013}") && dashes == "Not found - try again - later")
    }
}
