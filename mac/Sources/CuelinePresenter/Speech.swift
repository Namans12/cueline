import AVFoundation
import Speech
import os
import PresenterCore

let speechLog = Logger(subsystem: "app.cueline.presenter", category: "speech")

extension VoiceStatus: Error {}

/// Where the audio thread sends microphone buffers. Read under a lock because the session swaps it.
final class AudioSink: @unchecked Sendable {
    private let lock = NSLock()
    private var target: (@Sendable (AVAudioPCMBuffer) -> Void)?
    func set(_ t: (@Sendable (AVAudioPCMBuffer) -> Void)?) { lock.lock(); target = t; lock.unlock() }
    func send(_ b: AVAudioPCMBuffer) { lock.lock(); let t = target; lock.unlock(); t?(b) }
}

/// One recogniser run. Both kinds recognise on this Mac only.
@MainActor protocol SpeechSession: AnyObject {
    /// Checks the language and gets the on-device model ready. Throws a VoiceStatus.
    func prepare(locale: Locale, status: @escaping (VoiceStatus) -> Void) async throws
    /// Starts recognising whatever reaches `sink`.
    func begin(sink: AudioSink) async throws
    /// From now on, a new transcript: words heard before never count.
    func clear()
    func pause()
    func resume()
    func end()
}

/// On-device speech for the voice mode. Sends the running transcript (finalized text plus the current volatile
/// text, its last 200 characters) at most 10 times a second, and `onReset` whenever a new transcript begins.
@MainActor final class Speech {
    var onText: (String) -> Void = { _ in }
    var onReset: () -> Void = {}
    var onStatus: (VoiceStatus) -> Void = { _ in }

    private var engine = AVAudioEngine()
    private let sink = AudioSink()
    private var session: SpeechSession?
    private var generation = 0          // bumped by stop, so an older start that is still waiting gives up
    private(set) var running = false
    private var paused = false
    private var tapInstalled = false
    private var configObserver: NSObjectProtocol?

    private var pending: String?
    private var lastSent = ""
    private var lastSentAt: Double?
    private var flushScheduled = false

    static func languageName(_ l: Locale) -> String {
        Locale.current.localizedString(forIdentifier: l.identifier) ?? l.identifier
    }

    /// Languages this Mac can recognise on-device (some may need Apple's download on first use).
    static func onDeviceLocales() async -> [Locale] {
        if #available(macOS 26, *), SpeechTranscriber.isAvailable { return await SpeechTranscriber.supportedLocales }
        return SFSpeechRecognizer.supportedLocales().filter { SFSpeechRecognizer(locale: $0)?.supportsOnDeviceRecognition == true }
    }

    func start(locale: Locale) async {
        stop()
        generation += 1
        let gen = generation
        running = true
        paused = false
        guard await Self.microphoneAllowed() else { return fail(.needsMicrophone, gen) }
        guard gen == generation else { return }
        guard await Self.speechAllowed() else { return fail(.needsSpeech, gen) }
        guard gen == generation else { return }

        let emit: (String) -> Void = { [weak self] in self?.queue($0) }
        let reset: () -> Void = { [weak self] in self?.newTranscript() }
        let failed: (VoiceStatus) -> Void = { [weak self] st in
            guard let self, gen == self.generation else { return }
            self.fail(st, gen)
        }
        let s: SpeechSession
        if #available(macOS 26, *), SpeechTranscriber.isAvailable {
            s = AnalyzerSession(emit: emit, reset: reset, failed: failed)
        } else {
            s = LegacySession(emit: emit, reset: reset, failed: failed)
        }
        session = s
        speechLog.info("starting \(String(describing: type(of: s)), privacy: .public) for \(locale.identifier, privacy: .public)")
        do {
            try await s.prepare(locale: locale) { [weak self] st in if gen == self?.generation { self?.onStatus(st) } }
            guard gen == generation else { return }
            try await s.begin(sink: sink)
            guard gen == generation else { return }
            try startAudio()
        } catch let st as VoiceStatus {
            return fail(st, gen)
        } catch {
            speechLog.error("start failed: \(error.localizedDescription, privacy: .public)")
            return fail(.interrupted, gen)
        }
        onStatus(.listening)
    }

    func stop() {
        generation += 1
        running = false
        stopAudio()
        session?.end()
        session = nil
        pending = nil
        lastSent = ""
        if let o = configObserver { NotificationCenter.default.removeObserver(o); configObserver = nil }
    }

    /// Pausing stops the microphone; resuming starts it again.
    func setPaused(_ p: Bool) {
        guard running, session != nil, p != paused else { return }
        paused = p
        if p { stopAudio(); session?.pause() } else {
            session?.resume()
            do { try startAudio() } catch { fail(.cannotListen, generation) }
        }
    }

    /// A new transcript from here on (a script was loaded): what was heard so far never counts.
    func clearTranscript() { if running { session?.clear() } }

    private func fail(_ st: VoiceStatus, _ gen: Int) {
        guard gen == generation else { return }
        speechLog.info("voice failed: \(st.message, privacy: .public)")
        stop()
        onStatus(st)
    }

    // MARK: audio

    private func startAudio() throws {
        let node = engine.inputNode
        let format = node.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else { throw VoiceStatus.cannotListen }
        if !tapInstalled { Self.installTap(node, format, sink); tapInstalled = true }
        engine.prepare()
        do { try engine.start() } catch {
            speechLog.error("audio engine: \(error.localizedDescription, privacy: .public)")
            throw VoiceStatus.cannotListen
        }
        if configObserver == nil {
            // A microphone plugged in or out stops the engine: start it again with the new input.
            configObserver = NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange,
                                                                    object: engine, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.audioChanged() }
            }
        }
    }

    private func stopAudio() {
        engine.stop()
        if tapInstalled { engine.inputNode.removeTap(onBus: 0); tapInstalled = false }
    }

    private func audioChanged() {
        guard running, !paused else { return }
        speechLog.info("audio configuration changed; restarting the microphone")
        stopAudio()
        do { try startAudio() } catch { fail(.cannotListen, generation) }
    }

    /// The tap block runs on the audio thread, so it is made outside the main actor.
    nonisolated private static func installTap(_ node: AVAudioInputNode, _ format: AVAudioFormat, _ sink: AudioSink) {
        node.installTap(onBus: 0, bufferSize: 2048, format: format) { buffer, _ in sink.send(buffer) }
    }

    // MARK: permissions (asked on first use; the callbacks come on other threads)

    nonisolated static func microphoneAllowed() async -> Bool {
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: return true
        case .notDetermined: return await AVCaptureDevice.requestAccess(for: .audio)
        default: return false
        }
    }

    nonisolated static func speechAllowed() async -> Bool {
        switch SFSpeechRecognizer.authorizationStatus() {
        case .authorized: return true
        case .notDetermined:
            let s = await withCheckedContinuation { c in SFSpeechRecognizer.requestAuthorization { c.resume(returning: $0) } }
            return s == .authorized
        default: return false
        }
    }

    // MARK: sending to the strip

    private func newTranscript() {
        pending = nil
        lastSent = ""
        onReset()
    }

    private func queue(_ text: String) {
        pending = text
        guard !flushScheduled else { return }
        let wait = Throttle.delay(now: ProcessInfo.processInfo.systemUptime, lastSent: lastSentAt)
        if wait == 0 { flush(); return }
        flushScheduled = true
        DispatchQueue.main.asyncAfter(deadline: .now() + wait) { [weak self] in
            MainActor.assumeIsolated {
                self?.flushScheduled = false
                self?.flush()
            }
        }
    }

    private func flush() {
        guard running, let text = pending else { return }
        pending = nil
        guard text != lastSent else { return }
        lastSent = text
        lastSentAt = ProcessInfo.processInfo.systemUptime
        onText(text)
    }
}
