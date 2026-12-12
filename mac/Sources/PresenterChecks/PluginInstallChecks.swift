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

    check("plugin in Codex and Antigravity: the add and list commands") {
        let helper = "/Users/someone/Library/Application Support/Cueline/cueline-mcp"
        precondition(PluginInstall.addArguments(.codex, helper: helper) == ["mcp", "add", "cueline", "--", helper],
                     "Codex: the helper path stays one argument, after --")
        precondition(PluginInstall.addArguments(.antigravity, helper: helper) == ["mcp", "add", "cueline", helper],
                     "Antigravity: the helper path stays one argument")
        precondition(PluginInstall.addArguments(.claude, helper: helper) == nil, "Claude Code has its own plugin commands")
        precondition(PluginInstall.listArguments(.codex) == ["mcp", "list", "--json"])
        precondition(PluginInstall.listArguments(.antigravity) == ["mcp", "list"])
        precondition(PluginInstall.listArguments(.claude) == nil)
        precondition(PluginInstall.serverName == "cueline")
        precondition(PluginInstall.removeArguments(.codex) == ["mcp", "remove", "cueline"])
        precondition(PluginInstall.removeArguments(.antigravity) == ["mcp", "remove", "cueline"])
    }

    check("plugin in Codex: added is read from mcp list --json") {
        let some = #"[{"name":"docs","enabled":true,"transport":{"type":"stdio","command":"npx","args":["-y","x"]}},"#
            + #"{"name":"cueline","enabled":true,"transport":{"type":"stdio","command":"/h/cueline-mcp","args":[]}}]"#
        precondition(PluginInstall.isAdded(.codex, listOutput: some))
        let off = #"[{"name":"cueline","enabled":false,"disabled_reason":"user","transport":{"type":"stdio","command":"/h/cueline-mcp"}}]"#
        precondition(PluginInstall.isAdded(.codex, listOutput: off), "added, even if switched off")
        precondition(!PluginInstall.isAdded(.codex, listOutput: #"[{"name":"cueline2"},{"name":"my-cueline"},{"name":"Cueline"}]"#))
        precondition(!PluginInstall.isAdded(.codex, listOutput: #"[{"name":"docs","transport":{"command":"cueline"}}]"#),
                     "only the name counts")
        for bad in ["", "[]", "not json", "{}", #"{"name":"cueline"}"#, "[1,2]", "No MCP servers configured yet."] {
            precondition(!PluginInstall.isAdded(.codex, listOutput: bad), "not a list with cueline: \(bad)")
        }
    }

    check("plugin in Antigravity: added is read from the mcp list table") {
        let table = """
        NAME                 TYPE   STATUS   COMMAND/URL
        docs                 stdio  enabled  /opt/homebrew/bin/npx -y some-docs-server --header X-Key: made-up
        cueline              stdio  enabled  /Users/someone/Library/Application Support/Cueline/cueline-mcp

        """
        precondition(PluginInstall.isAdded(.antigravity, listOutput: table))
        precondition(PluginInstall.isAdded(.antigravity, listOutput: table.replacingOccurrences(of: "enabled  /Users", with: "disabled /Users")))
        let without = """
        NAME   TYPE   STATUS   COMMAND/URL
        docs   stdio  enabled  /opt/homebrew/bin/npx -y cueline-helper
        cueline2  stdio  enabled  /x
        """
        precondition(!PluginInstall.isAdded(.antigravity, listOutput: without), "the name column only, whole word")
        precondition(!PluginInstall.isAdded(.antigravity, listOutput: "NAME   TYPE   STATUS   COMMAND/URL"), "a header alone has none")
        for bad in ["", "\n\n", "No MCP servers configured.", "NAME"] {
            precondition(!PluginInstall.isAdded(.antigravity, listOutput: bad), "no cueline row: \(bad)")
        }
        precondition(PluginInstall.isAdded(.antigravity, listOutput: "NAME TYPE STATUS COMMAND/URL\r\ncueline stdio enabled /x\r\n"))
    }

    check("plugin in Codex and Antigravity: a command that could not start is told apart from a timeout") {
        precondition(PluginInstall.couldNotStart(.codex) == "Could not start Codex.")
        precondition(PluginInstall.couldNotStart(.antigravity) == "Could not start Antigravity.")
        precondition(PluginInstall.couldNotStart(.claude) == "Could not start Claude Code.")
        precondition(PluginInstall.didNotAnswer(.codex) == "Codex did not answer in 60 s.")
        precondition(PluginInstall.didNotAnswer(.claude) == "Claude Code did not answer in 60 s.")
        for a in Assistant.allCases {
            for text in [PluginInstall.couldNotStart(a), PluginInstall.didNotAnswer(a)] {
                precondition(!text.contains("\u{2014}") && !text.contains("\u{2013}"))
            }
        }
    }
}
