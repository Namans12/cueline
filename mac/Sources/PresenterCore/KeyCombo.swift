import Carbon.HIToolbox
import Foundation

public enum Action: String, CaseIterable, Codable, Sendable {
    case toggle, back, forward, slower, faster, showHide, ask, history, type, askScreen

    /// The actions that only mean something with Ask.
    public var needsAsk: Bool { self == .ask || self == .history || self == .type || self == .askScreen }

    /// The actions that get a global key and a Settings row. Ask's are left out where it is not available (macOS before 26).
    public static func offered(askAvailable: Bool) -> [Action] {
        allCases.filter { askAvailable || !$0.needsAsk }
    }
}

public struct KeyCombo: Equatable, Codable, Sendable {
    public let string: String
    /// The key's position. A letter's position depends on the keyboard layout, so it is looked up each time.
    public var keyCode: UInt32 { letter.map { KeyLayout.current[$0] ?? usCode } ?? usCode }
    private let usCode: UInt32
    private let letter: String?
    public let carbonModifiers: UInt32
    private let keyLabel: String
    private let flags: [Bool] // ctrl, opt, shift, cmd

    private static let named: [String: (UInt32, String)] = [
        "space": (49, "Space"), "up": (126, "↑"), "down": (125, "↓"),
        "left": (123, "←"), "right": (124, "→"),
    ]
    static let letters: [String: UInt32] = [   // on a US keyboard
        "a": 0, "s": 1, "d": 2, "f": 3, "h": 4, "g": 5, "z": 6, "x": 7, "c": 8, "v": 9,
        "b": 11, "q": 12, "w": 13, "e": 14, "r": 15, "y": 16, "t": 17, "o": 31, "u": 32,
        "i": 34, "p": 35, "l": 37, "j": 38, "k": 40, "n": 45, "m": 46,
    ]
    private static let digits: [String: UInt32] = [
        "1": 18, "2": 19, "3": 20, "4": 21, "5": 23, "6": 22, "7": 26, "8": 28, "9": 25, "0": 29,
    ]
    private static let functionKeys: [UInt32] = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111]

    public init?(_ string: String) {
        let parts = string.lowercased().split(separator: "+", omittingEmptySubsequences: false).map(String.init)
        guard parts.count >= 2, let key = parts.last else { return nil }
        var flags = [false, false, false, false]
        for m in parts.dropLast() {
            switch m {
            case "ctrl": flags[0] = true
            case "opt": flags[1] = true
            case "shift": flags[2] = true
            case "cmd": flags[3] = true
            default: return nil
            }
        }
        // Control or Command is required: Shift or Option alone would take ordinary typing from every app.
        guard flags[0] || flags[3] else { return nil }

        if let (code, label) = Self.named[key] {
            usCode = code; keyLabel = label; letter = nil
        } else if let code = Self.letters[key] {
            usCode = code; keyLabel = key.uppercased(); letter = key
        } else if let code = Self.digits[key] {
            usCode = code; keyLabel = key; letter = nil
        } else if key.hasPrefix("f"), let n = Int(key.dropFirst()), (1...12).contains(n),
                  String(n) == key.dropFirst() {
            usCode = Self.functionKeys[n - 1]; keyLabel = "F\(n)"; letter = nil
        } else {
            return nil
        }

        var mods: UInt32 = 0
        if flags[0] { mods |= UInt32(controlKey) }
        if flags[1] { mods |= UInt32(optionKey) }
        if flags[2] { mods |= UInt32(shiftKey) }
        if flags[3] { mods |= UInt32(cmdKey) }
        carbonModifiers = mods
        self.flags = flags
        var canonical: [String] = []
        if flags[0] { canonical.append("ctrl") }
        if flags[1] { canonical.append("opt") }
        if flags[2] { canonical.append("shift") }
        if flags[3] { canonical.append("cmd") }
        canonical.append(key)
        self.string = canonical.joined(separator: "+")
    }

    /// Builds a combo from a pressed key (as the key recorder sees it); nil if the key or modifiers are not usable.
    public init?(keyCode: UInt32, ctrl: Bool, opt: Bool, shift: Bool, cmd: Bool) {
        var key: String?
        if let n = Self.named.first(where: { $0.value.0 == keyCode })?.key { key = n }
        else if let n = KeyLayout.current.first(where: { $0.value == keyCode })?.key { key = n }
        else if let n = Self.digits.first(where: { $0.value == keyCode })?.key { key = n }
        else if let i = Self.functionKeys.firstIndex(of: keyCode) { key = "f\(i + 1)" }
        guard let k = key else { return nil }
        var parts: [String] = []
        if ctrl { parts.append("ctrl") }
        if opt { parts.append("opt") }
        if shift { parts.append("shift") }
        if cmd { parts.append("cmd") }
        parts.append(k)
        self.init(parts.joined(separator: "+"))
    }

    public var display: String {
        var s = ""
        if flags[0] { s += "⌃" }
        if flags[1] { s += "⌥" }
        if flags[2] { s += "⇧" }
        if flags[3] { s += "⌘" }
        return s + keyLabel
    }

    public init(from decoder: Decoder) throws {
        let s = try decoder.singleValueContainer().decode(String.self)
        guard let c = KeyCombo(s) else {
            throw DecodingError.dataCorrupted(.init(codingPath: decoder.codingPath, debugDescription: "Bad key \(s)"))
        }
        self = c
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(string)
    }
}
