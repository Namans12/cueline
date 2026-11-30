import Foundation

/// The voice mode's state, as the strip shows it. Every failure switches the strip back to steady pace.
public enum VoiceStatus: Error, Equatable, Sendable {
    case off
    case gettingReady
    case listening
    case needsMicrophone
    case needsSpeech
    /// The language's display name, e.g. "English (United States)".
    case noOnDeviceModel(String)
    /// macOS could not download the on-device speech model for this language.
    case downloadFailed(String)
    /// The microphone could not be started (no input device, or it is in use in a way we cannot share).
    case cannotListen
    /// Recognition stopped while listening (the model or the audio failed).
    case interrupted
    case unsupportedSystem

    public var message: String {
        switch self {
        case .off: return "Not listening"
        case .gettingReady: return "Getting speech ready…"
        case .listening: return "Listening"
        case .needsMicrophone: return "Microphone access is off. Turn it on in System Settings, Privacy, Microphone."
        case .needsSpeech: return "Speech recognition is off. Turn it on in System Settings, Privacy, Speech Recognition."
        case .noOnDeviceModel(let lang): return "No on-device speech for \(lang) on this Mac."
        case .downloadFailed(let lang):
            return "Could not get on-device speech for \(lang). macOS needs the internet once to download it."
        case .cannotListen: return "Could not start the microphone. Check Sound in System Settings."
        case .interrupted: return "Listening stopped. Choose Follow my voice to start again."
        case .unsupportedSystem: return "Following your voice needs a newer macOS."
        }
    }

    /// True when the voice mode cannot go on.
    public var isFailure: Bool {
        switch self {
        case .off, .gettingReady, .listening: return false
        default: return true
        }
    }
}

private func parts(_ l: Locale) -> (lang: String, region: String?) {
    let lang = l.language.languageCode?.identifier ?? l.identifier
    return (lang, l.language.region?.identifier ?? l.region?.identifier)
}

/// The default speech language: the system language when on-device speech supports it (the same language in
/// another region, its main region first, also counts), otherwise English (US).
public func chooseLocale(system: Locale, supported: [Locale]) -> Locale {
    let s = parts(system)
    if let exact = supported.first(where: { parts($0) == (s.lang, s.region) && s.region != nil }) { return exact }
    let sameLanguage = supported.filter { parts($0).lang == s.lang }
    if !sameLanguage.isEmpty {
        let main = Locale.Language(identifier: Locale.Language(identifier: s.lang).maximalIdentifier).region?.identifier
        return sameLanguage.first { parts($0).region == main } ?? sameLanguage[0]
    }
    return supported.first { parts($0) == ("en", "US") } ?? Locale(identifier: "en_US")
}

/// The speech language to use: the one chosen in Settings while it is still supported, else the default.
public func resolveLocale(stored: String?, system: Locale, supported: [Locale]) -> Locale {
    if let stored {
        let want = parts(Locale(identifier: stored))
        if let hit = supported.first(where: { parts($0) == want }) { return hit }
    }
    return chooseLocale(system: system, supported: supported)
}
