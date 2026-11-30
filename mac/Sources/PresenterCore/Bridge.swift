import Foundation

public enum Bridge {
    /// Builds a one-line JS call such as `presenter.load("a.md","text")`.
    public static func call(_ fn: String, _ args: [Any]) -> String {
        let parts = args.map { arg -> String in
            guard let data = try? JSONSerialization.data(withJSONObject: arg, options: [.fragmentsAllowed]),
                  let s = String(data: data, encoding: .utf8) else { return "null" }
            return s
        }
        let js = "presenter.\(fn)(\(parts.joined(separator: ",")))"
        return js
            .replacingOccurrences(of: "\u{2028}", with: "\\u2028")
            .replacingOccurrences(of: "\u{2029}", with: "\\u2029")
    }
}
