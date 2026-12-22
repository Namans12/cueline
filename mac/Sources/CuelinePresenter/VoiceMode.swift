import AVFoundation
import Speech
import PresenterCore

/// Follow my voice: starts and stops on-device speech, and keeps the strip's mode in step with it. Any failure
/// puts the strip back in steady pace with the reason in its pill.
@MainActor final class VoiceMode {
    private let speech = Speech()
    private let controller: StripController
    private let storedLocale: () -> String?
    /// The user chose Follow my voice and it has not failed since.
    private(set) var on = false { didSet { if on != oldValue { onChange() } } }
    /// Called when `on` changes (a choice, or a failure that puts the strip back in steady pace).
    var onChange: () -> Void = {}
    private var pageVoice = false       // the page's mode, from its position messages
    private var pagePlaying = true      // in voice mode: listening, not paused
    private var playAfterRestore = false   // the page restarted while Ask held steady pace paused
    private static var known: [Locale]?

    init(controller: StripController, storedLocale: @escaping () -> String?) {
        self.controller = controller
        self.storedLocale = storedLocale
        speech.onText = { [weak controller] in controller?.send("speech", $0) }
        speech.onReset = { [weak controller] in controller?.send("speechReset") }
        speech.onStatus = { [weak self] in self?.status($0) }
    }

    static var systemLocale: Locale { Locale(identifier: Locale.preferredLanguages.first ?? "en-US") }

    /// Languages with on-device speech (looked up once) and the one to use.
    static func languages(stored: String?) async -> (all: [Locale], current: Locale) {
        let all: [Locale]
        if let known { all = known } else {
            all = await Speech.onDeviceLocales()
            known = all
        }
        return (all, resolveLocale(stored: stored, system: systemLocale, supported: all))
    }

    /// The Mode menu: true for Follow my voice, false for Steady pace.
    func choose(_ voice: Bool) {
        guard voice != on else { return }
        on = voice
        controller.setStatus("")
        if voice { startSpeech() } else {
            speech.stop()
            controller.send("setMode", "steady")
        }
    }

    /// Settings changed the speech language: listen again in the new one.
    func languageChanged() { if on { startSpeech() } }

    /// The page started (at launch, or again after it stopped) and is in steady pace: put voice mode back, paused
    /// if it was paused, so the microphone stays off until the user resumes.
    func pageStarted() {
        guard on else { return }
        speech.clearTranscript()
        controller.send("setMode", "voice", !pagePlaying)
        controller.send("speechReset")
    }

    /// A new script in the strip: the transcript starts again, so earlier words never count against it.
    func scriptLoaded() { if on { speech.clearTranscript() } }

    /// The page's position messages: in voice mode, pausing stops the microphone and resuming starts it.
    func pagePosition(mode: String?, playing: Bool?) {
        guard let mode else { return }
        pageVoice = mode == "voice"
        guard pageVoice, let playing else { return }
        pagePlaying = playing
        if on { speech.setPaused(!playing) }
    }

    // MARK: Ask

    /// Ask pauses the strip while it listens and while a card shows, through the page's pause and play (never its
    /// toggle), so the chosen mode never changes: in voice mode the pause stops the microphone, as the pill does.
    func pauseForAsk() { controller.send("pause") }
    func resumeForAsk() { controller.send("play") }

    /// The page started again while Ask held the strip paused: it comes back as it was before the Ask. Voice mode
    /// comes back listening (`pageStarted` sends it); steady pace plays once the script's line is restored.
    func askEndedByRestart(_ was: AskPlayback.Running) {
        switch was {
        case .voice: pagePlaying = true
        case .steady: playAfterRestore = true
        }
    }

    /// The page's script is back at its line after a start (or the page is live with the sample).
    func scriptRestored() {
        guard playAfterRestore else { return }
        playAfterRestore = false
        if !pageVoice { controller.send("play") }
    }

    private func startSpeech() {
        let stored = storedLocale()
        Task {
            let locale = await Self.languages(stored: stored).current
            guard on else { return }
            await speech.start(locale: locale, paused: pageVoice && !pagePlaying)
        }
    }

    private func status(_ st: VoiceStatus) {
        guard on else { return }
        if st.isFailure {
            on = false
            controller.send("setMode", "steady")
            controller.setStatus(st.message, clearAfter: 8)   // also cleared by pausing or resuming
            return
        }
        switch st {
        case .gettingReady:
            controller.setStatus(st.message)
        case .listening:
            // Entering voice mode (setMode starts it listening): old words never count. Started again for a new
            // language while the strip was paused, the microphone stays off until it resumes.
            let stillPaused = pageVoice && !pagePlaying
            controller.send("setMode", "voice")
            controller.send("speechReset")
            controller.setStatus("")
            if stillPaused { speech.setPaused(true) }
        default: break
        }
    }

    /// `--speech-check`: what voice mode would use on this Mac, without asking for any permission.
    static func speechCheck() async {
        let (all, current) = await languages(stored: nil)
        var line = "system=\(systemLocale.identifier) default=\(current.identifier) onDeviceLanguages=\(all.count)"
        if #available(macOS 26, *) {
            let t = DictationTranscriber(locale: current, preset: .progressiveLongDictation)
            line = "backend=SpeechAnalyzer(DictationTranscriber) " + line + " model=\(await AssetInventory.status(forModules: [t]))"
        } else {
            line = "backend=SFSpeechRecognizer(on-device only) " + line
        }
        let mic = AVCaptureDevice.authorizationStatus(for: .audio).rawValue
        let sp = SFSpeechRecognizer.authorizationStatus().rawValue
        print(line + " micAuth=\(mic) speechAuth=\(sp)")
    }
}
