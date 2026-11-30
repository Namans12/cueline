import Foundation
import PresenterCore

/// Checks for the voice mode's pure parts: status messages, the speech language, the transcript and the throttle.
func voiceChecks() {
    let dashChars = ["\u{2014}", "\u{2013}"]
    let l = { (id: String) in Locale(identifier: id) }
    let ids = { (locs: [Locale]) in locs.map { $0.identifier } }

    check("every voice status has a plain message") {
        let all: [VoiceStatus] = [.off, .gettingReady, .listening, .needsMicrophone, .needsSpeech,
                                  .noOnDeviceModel("English (United States)"), .downloadFailed("English (United States)"),
                                  .cannotListen, .interrupted, .unsupportedSystem]
        for s in all {
            precondition(!s.message.trimmingCharacters(in: .whitespaces).isEmpty, "\(s) has no message")
            for d in dashChars { precondition(!s.message.contains(d), "\(s) message has an em or en dash") }
        }
        precondition(VoiceStatus.listening.message == "Listening")
        precondition(VoiceStatus.needsMicrophone.message == "Microphone access is off. Turn it on in System Settings, Privacy, Microphone.")
        precondition(VoiceStatus.needsSpeech.message == "Speech recognition is off. Turn it on in System Settings, Privacy, Speech Recognition.")
        precondition(VoiceStatus.noOnDeviceModel("French (France)").message == "No on-device speech for French (France) on this Mac.")
        precondition(VoiceStatus.unsupportedSystem.message == "Following your voice needs a newer macOS.")
        precondition(VoiceStatus.gettingReady.message == "Getting speech ready…")
    }

    check("only listening and getting ready keep the voice mode on") {
        precondition(!VoiceStatus.listening.isFailure && !VoiceStatus.gettingReady.isFailure && !VoiceStatus.off.isFailure)
        for s in [VoiceStatus.needsMicrophone, .needsSpeech, .noOnDeviceModel("x"), .downloadFailed("x"), .cannotListen, .interrupted, .unsupportedSystem] {
            precondition(s.isFailure, "\(s) should switch back to steady")
        }
    }

    check("speech language: the system language when supported") {
        let supported = [l("en_US"), l("en_GB"), l("en_IN"), l("fr_FR"), l("de_DE")]
        precondition(chooseLocale(system: l("en_GB"), supported: supported).identifier == "en_GB")
        precondition(chooseLocale(system: l("en-IN"), supported: supported).identifier == "en_IN", "dash and underscore forms match")
        precondition(chooseLocale(system: l("fr_FR"), supported: supported).identifier == "fr_FR")
    }

    check("speech language: the same language in another region before English") {
        let supported = [l("en_US"), l("fr_CA"), l("fr_FR"), l("de_DE")]
        precondition(chooseLocale(system: l("fr_BE"), supported: supported).identifier == "fr_FR", "the language's main region first")
        precondition(chooseLocale(system: l("de"), supported: supported).identifier == "de_DE")
        precondition(chooseLocale(system: l("fr_BE"), supported: [l("en_US"), l("fr_CA")]).identifier == "fr_CA")
    }

    check("speech language: English (US) otherwise") {
        let supported = [l("en_GB"), l("en_US"), l("fr_FR")]
        precondition(chooseLocale(system: l("ja_JP"), supported: supported).identifier == "en_US")
        precondition(chooseLocale(system: l("ja_JP"), supported: []).identifier == "en_US")
    }

    check("speech language: a stored choice wins only while it is supported") {
        let supported = [l("en_US"), l("en_GB"), l("fr_FR")]
        precondition(resolveLocale(stored: "fr_FR", system: l("en_GB"), supported: supported).identifier == "fr_FR")
        precondition(resolveLocale(stored: "fr-FR", system: l("en_GB"), supported: supported).identifier == "fr_FR")
        precondition(resolveLocale(stored: "pt_BR", system: l("en_GB"), supported: supported).identifier == "en_GB")
        precondition(resolveLocale(stored: nil, system: l("en_GB"), supported: supported).identifier == "en_GB")
        precondition(ids(supported) == ["en_US", "en_GB", "fr_FR"])
    }

    check("running transcript is finalized plus volatile text") {
        precondition(Transcript.running(final: "", volatile: "") == "")
        precondition(Transcript.running(final: "your script", volatile: "floats here") == "your script floats here")
        precondition(Transcript.running(final: "your script ", volatile: " floats") == "your script floats")
        precondition(Transcript.running(final: "your script", volatile: "") == "your script")
        precondition(Transcript.running(final: "", volatile: "floats") == "floats")
    }

    check("running transcript keeps its last 200 characters, from a whole word") {
        let words = (1...80).map { "word\($0)" }.joined(separator: " ")
        let t = Transcript.running(final: words, volatile: "the end")
        precondition(t.count <= 200, "too long: \(t.count)")
        precondition(t.hasSuffix("word80 the end"))
        precondition(!t.hasPrefix(" "))
        let first = String(t.split(separator: " ").first ?? "")
        precondition(words.split(separator: " ").contains(Substring(first)), "cut inside a word: \(first)")
        precondition(t.count > 180, "kept too little: \(t.count)")
        let one = String(repeating: "a", count: 300)
        precondition(Transcript.tail(one, limit: 200).count == 200, "one long word is cut, not dropped")
        precondition(Transcript.tail("short text", limit: 200) == "short text")
    }

    check("speech reaches the strip at most 10 times a second") {
        precondition(Throttle.delay(now: 5, lastSent: nil) == 0, "the first one goes at once")
        precondition(Throttle.delay(now: 5.2, lastSent: 5) == 0)
        precondition(Throttle.delay(now: 5.1, lastSent: 5) == 0)
        let d = Throttle.delay(now: 5.04, lastSent: 5)
        precondition(abs(d - 0.06) < 1e-9, "waits the rest of the tenth: \(d)")
    }
}
