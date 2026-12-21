import Foundation

/// Where a Claude chat ran, read from the start of its file. Pure: the app reads the head of the file and passes it in.
public enum ChatFolder {
    /// The first `cwd` value in the head of a Claude chat file (JSON lines); a last line cut short is skipped.
    public static func firstCwd(inHead text: String) -> String? {
        for line in text.split(whereSeparator: \.isNewline) {
            guard let data = line.data(using: .utf8),
                  let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                  let cwd = object["cwd"] as? String, !cwd.isEmpty else { continue }
            return cwd
        }
        return nil
    }
}
