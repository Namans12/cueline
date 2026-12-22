import AppKit
import AVFoundation
import Speech
import os
import PresenterCore

let speechLog = Logger(subsystem: "app.cueline.presenter", category: "speech")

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

    private var engine: AVAudioEngine?        // a new one each time the microphone starts
    private let sink = AudioSink()
    private var session: SpeechSession?
    private var generation = 0          // bumped by stop, so an older start that is still waiting gives up
    private(set) var running = false
    private var paused = false
    private var begun = false           // the session is recognising; until then a pause is only noted, for start to read
    private var tapInstalled = false
    private var configObserver: NSObjectProtocol?
    private var wakeObserver: NSObjectProtocol?

    private var pending: String?
    private var lastSent = ""
    private var lastSentAt: Double?
    private var flushScheduled = false

    static func languageName(_ l: Locale) -> String {
        Locale.current.localizedString(forIdentifier: l.identifier) ?? l.identifier
    }

    /// Languages this Mac can recognise on-device (some may need Apple's download on first use).
    static func onDeviceLocales() async -> [Locale] {
        if #available(macOS 26, *) { return await DictationTranscriber.supportedLocales }
        return SFSpeechRecognizer.supportedLocales().filter { SFSpeechRecognizer(locale: $0)?.supportsOnDeviceRecognition == true }
    }

    /// `paused`: get ready with the microphone off, until `setPaused(false)`.
    func start(locale: Locale, paused startPaused: Bool = false) async {
        stop()
        generation += 1
        let gen = generation
        running = true
        paused = startPaused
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
        if #available(macOS 26, *) {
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
            begun = true
            // Paused while it was starting (a model download can take minutes): the microphone stays off.
            if paused { s.pause() } else { try startAudio() }
        } catch let st as VoiceStatus {
            return fail(st, gen)
        } catch {
            speechLog.error("start failed: \(error.localizedDescription, privacy: .public)")
            return fail(.interrupted, gen)
        }
        if wakeObserver == nil {
            wakeObserver = NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification,
                                                                             object: nil, queue: nil) { [weak self] _ in
                Task { @MainActor in self?.restartAudio("the Mac woke") }
            }
        }
        onStatus(.listening)
    }

    func stop() {
        generation += 1
        running = false
        begun = false
        stopAudio()
        session?.end()
        session = nil
        pending = nil
        lastSent = ""
        if let o = wakeObserver { NSWorkspace.shared.notificationCenter.removeObserver(o); wakeObserver = nil }
    }

    /// Pausing stops the microphone; resuming starts it again.
    func setPaused(_ p: Bool) {
        guard running, p != paused else { return }
        paused = p
        guard begun else { return }   // still starting: `start` opens the microphone only if not paused by then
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

    /// Starts a fresh engine every time: after a route change (AirPods switching to call mode, a microphone
    /// plugged in) an old engine's formats can be stale, and a tap with a stale format crashes. The tap takes
    /// whatever format the input gives (format nil); the session converts it.
    private func startAudio() throws {
        let e = AVAudioEngine()
        engine = e
        let node = e.inputNode
        let hardware = node.inputFormat(forBus: 0)
        guard hardware.sampleRate > 0, hardware.channelCount > 0 else { throw VoiceStatus.cannotListen }
        Self.installTap(node, sink)
        tapInstalled = true
        configObserver = NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange,
                                                                object: e, queue: nil) { [weak self] _ in
            // A hop, never assumeIsolated: the change can be posted on any thread (a Bluetooth headset switching
            // profile does it during start), and the main queue is not always the main thread.
            Task { @MainActor in self?.restartAudio("the audio input changed") }
        }
        e.prepare()
        do { try e.start() } catch {
            speechLog.error("audio engine: \(error.localizedDescription, privacy: .public)")
            throw VoiceStatus.cannotListen
        }
    }

    private func stopAudio() {
        if let o = configObserver { NotificationCenter.default.removeObserver(o); configObserver = nil }
        guard let e = engine else { return }
        e.stop()
        if tapInstalled { e.inputNode.removeTap(onBus: 0); tapInstalled = false }
        engine = nil
    }

    /// The input changed or the Mac woke: listen again with a new engine. Words from before never count.
    private func restartAudio(_ why: String) {
        guard running, begun, !paused else { return }
        speechLog.info("restarting the microphone: \(why, privacy: .public)")
        stopAudio()
        session?.clear()
        do { try startAudio() } catch { fail(.cannotListen, generation) }
    }

    /// The tap block runs on the audio thread, so it is made outside the main actor.
    nonisolated private static func installTap(_ node: AVAudioInputNode, _ sink: AudioSink) {
        node.installTap(onBus: 0, bufferSize: 2048, format: nil) { buffer, _ in sink.send(buffer) }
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
