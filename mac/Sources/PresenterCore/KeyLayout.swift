import Carbon.HIToolbox
import Foundation

/// Where the letters are on the user's keyboard. Global keys are registered by position, and on a French (AZERTY),
/// German (QWERTZ) or Dvorak keyboard a letter is not where a US keyboard has it.
public enum KeyLayout {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var letters = KeyCombo.letters

    /// Letter to key position. US positions until `refresh` has read the user's layout.
    public static var current: [String: UInt32] {
        lock.lock(); defer { lock.unlock() }
        return letters
    }

    /// Reads the layout in use. True when the letters moved, so the global keys must be registered again. With a layout
    /// that has no Latin letters (Hindi, Russian), macOS gives the Latin one it uses for shortcuts.
    @MainActor @discardableResult public static func refresh() -> Bool {
        guard let source = TISCopyCurrentASCIICapableKeyboardLayoutInputSource()?.takeRetainedValue() else { return false }
        return use(letters(of: source))
    }

    /// Letters the layout does not have keep their US position only if no other letter is there.
    @discardableResult public static func use(_ found: [String: UInt32]) -> Bool {
        guard !found.isEmpty else { return false }
        var new = found
        let taken = Set(found.values)
        for (letter, code) in KeyCombo.letters where new[letter] == nil && !taken.contains(code) { new[letter] = code }
        lock.lock(); defer { lock.unlock() }
        defer { letters = new }
        return new != letters
    }

    /// The letter each key types with no modifier, for one layout.
    @MainActor public static func letters(of source: TISInputSource) -> [String: UInt32] {
        guard let raw = TISGetInputSourceProperty(source, kTISPropertyUnicodeKeyLayoutData) else { return [:] }
        let data = Unmanaged<CFData>.fromOpaque(raw).takeUnretainedValue() as Data
        var out: [String: UInt32] = [:]
        data.withUnsafeBytes { bytes in
            guard let layout = bytes.baseAddress?.assumingMemoryBound(to: UCKeyboardLayout.self) else { return }
            for code in UInt16(0)..<51 {   // the typing keys; the keypad and function keys come later
                var dead: UInt32 = 0, length = 0
                var chars = [UniChar](repeating: 0, count: 4)
                let status = UCKeyTranslate(layout, code, UInt16(kUCKeyActionDisplay), 0, UInt32(LMGetKbdType()),
                                            OptionBits(kUCKeyTranslateNoDeadKeysMask), &dead, chars.count, &length, &chars)
                guard status == noErr, length == 1 else { continue }
                let key = String(utf16CodeUnits: chars, count: 1).lowercased()
                if KeyCombo.letters[key] != nil, out[key] == nil { out[key] = UInt32(code) }
            }
        }
        return out
    }
}
