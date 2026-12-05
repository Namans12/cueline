import Foundation

/// The commands behind Settings, Claude plugin, Install, and how their results are read. Pure, so it is checked.
public enum PluginInstall {
    /// Where Claude Code finds the marketplace. It is the feat/presenter branch for now; once that branch is merged
    /// to main this becomes "Namans12/cueline" (and the same in the two READMEs).
    public static let marketplaceSource = "Namans12/cueline#feat/presenter"
    public static let pluginId = "cueline@cueline"

    /// Each command's arguments after `claude`; every flag is its own argument (no shell).
    public static let addMarketplace = ["plugin", "marketplace", "add", marketplaceSource, "--json",
                                        "--sparse", ".claude-plugin", "claude-plugin"]
    public static let installPlugin = ["plugin", "install", pluginId, "--json"]
    public static let listPlugins = ["plugin", "list", "--json"]

    public static let timeoutSeconds = 60.0
    public static let maxMessage = 120

    /// True when `claude plugin list --json` (a JSON array of `{"id": "name@marketplace", ...}`) holds the plugin.
    public static func isInstalled(listJSON: String) -> Bool {
        guard let data = listJSON.data(using: .utf8),
              let items = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else { return false }
        return items.contains { $0["id"] as? String == pluginId }
    }

    /// Why a command failed, in plain English: the first meaningful line of stderr (without a leading mark such as a cross), else the `message` of the JSON
    /// result line on stdout, else a plain sentence. Cut to about 120 characters; no em or en dashes.
    public static func failureMessage(stdout: String, stderr: String) -> String {
        let fromErrors = stderr.split(whereSeparator: \.isNewline)
            .map { String($0.drop { !$0.isLetter && !$0.isNumber }) }   // "✘ Failed ..." loses its mark
            .first { !$0.isEmpty }
        let fromJSON = stdout.split(whereSeparator: \.isNewline).reversed().lazy
            .compactMap { line -> String? in
                guard let object = try? JSONSerialization.jsonObject(with: Data(line.utf8)) as? [String: Any] else { return nil }
                return (object["message"] as? String ?? object["error"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
            }.first { !$0.isEmpty }
        let text = (fromErrors ?? fromJSON ?? "The install did not finish.")
            .replacingOccurrences(of: "\u{2014}", with: "-").replacingOccurrences(of: "\u{2013}", with: "-")
        return text.count > maxMessage ? String(text.prefix(maxMessage)).trimmingCharacters(in: .whitespaces) : text
    }
}
