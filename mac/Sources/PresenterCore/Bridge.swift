import Foundation

public enum Bridge {
    /// Replaces NaN and infinite numbers (anywhere inside the value) with NSNull, which JSON can hold.
    static func sanitize(_ v: Any) -> Any {
        if let d = v as? Double { return d.isFinite ? d : NSNull() }
        if let f = v as? Float { return f.isFinite ? f : NSNull() }
        if let a = v as? [Any] { return a.map(sanitize) }
        if let m = v as? [String: Any] { return m.mapValues(sanitize) }
        return v
    }

    /// Builds a one-line JS call such as `presenter.load("a.md","text")`.
    public static func call(_ fn: String, _ args: [Any]) -> String {
        let parts = args.map { arg -> String in
            guard let data = try? JSONSerialization.data(withJSONObject: sanitize(arg), options: [.fragmentsAllowed]),
                  let s = String(data: data, encoding: .utf8) else { return "null" }
            return s
        }
        let js = "presenter.\(fn)(\(parts.joined(separator: ",")))"
        return js
            .replacingOccurrences(of: "\u{2028}", with: "\\u2028")
            .replacingOccurrences(of: "\u{2029}", with: "\\u2029")
    }
}
