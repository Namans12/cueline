import AVFoundation
import CoreMedia
import Speech
import PresenterCore

/// Converts microphone buffers to the analyzer's format and hands them on. Runs on the audio thread.
@available(macOS 26, *)
final class AnalyzerFeeder: @unchecked Sendable {
    private let lock = NSLock()
    private let target: AVAudioFormat
    private let input: AsyncStream<AnalyzerInput>.Continuation
    private var converter: AVAudioConverter?
    private var frames: Int64 = 0

    init(target: AVAudioFormat, input: AsyncStream<AnalyzerInput>.Continuation) {
        self.target = target
        self.input = input
    }

    /// How much audio has been handed to the analyzer, on its own clock.
    var fed: CMTime {
        lock.lock(); defer { lock.unlock() }
        return CMTime(value: frames, timescale: CMTimeScale(target.sampleRate))
    }

    func feed(_ buffer: AVAudioPCMBuffer) {
        lock.lock(); defer { lock.unlock() }
        if converter?.inputFormat != buffer.format {
            converter = AVAudioConverter(from: buffer.format, to: target)
            converter?.primeMethod = .none
        }
        guard let converter, buffer.frameLength > 0 else { return }
        let ratio = target.sampleRate / buffer.format.sampleRate
        let capacity = AVAudioFrameCount((Double(buffer.frameLength) * ratio).rounded(.up)) + 32
        guard let out = AVAudioPCMBuffer(pcmFormat: target, frameCapacity: capacity) else { return }
        nonisolated(unsafe) var given = false
        nonisolated(unsafe) let source = buffer
        var error: NSError?
        let status = converter.convert(to: out, error: &error) { _, outStatus in
            if given { outStatus.pointee = .noDataNow; return nil }
            given = true
            outStatus.pointee = .haveData
            return source
        }
        guard status != .error, out.frameLength > 0 else { return }
        frames += Int64(out.frameLength)
        input.yield(AnalyzerInput(buffer: out))
    }

    func finish() { input.finish() }
}

/// macOS 26 and later: SpeechAnalyzer with SpeechTranscriber, which only ever runs on this Mac.
@available(macOS 26, *)
@MainActor final class AnalyzerSession: SpeechSession {
    private let emit: (String) -> Void
    private let reset: () -> Void
    private let failed: (VoiceStatus) -> Void
    private var transcriber: SpeechTranscriber?
    private var format: AVAudioFormat?
    private var analyzer: SpeechAnalyzer?
    private var feeder: AnalyzerFeeder?
    private var results: Task<Void, Never>?
    private var finalText = "", volatileText = ""
    private var ignoreBefore = CMTime.zero      // results from audio before this were heard before a clear
    private var language = ""

    init(emit: @escaping (String) -> Void, reset: @escaping () -> Void, failed: @escaping (VoiceStatus) -> Void) {
        self.emit = emit; self.reset = reset; self.failed = failed
    }

    func prepare(locale: Locale, status: @escaping (VoiceStatus) -> Void) async throws {
        language = Speech.languageName(locale)
        guard let l = await SpeechTranscriber.supportedLocale(equivalentTo: locale) else { throw VoiceStatus.noOnDeviceModel(language) }
        // Volatile results as words are heard; fastResults makes them arrive about every second instead of
        // every four seconds (measured on macOS 27 with a recorded read of the sample).
        let t = SpeechTranscriber(locale: l, transcriptionOptions: [], reportingOptions: [.volatileResults, .fastResults],
                                  attributeOptions: [])
        switch await AssetInventory.status(forModules: [t]) {
        case .unsupported: throw VoiceStatus.noOnDeviceModel(language)
        case .installed: break
        default:
            // Apple's own download of the on-device model, through the system (first use of a language only).
            status(.gettingReady)
            do {
                if let request = try await AssetInventory.assetInstallationRequest(supporting: [t]) {
                    try await request.downloadAndInstall()
                }
            } catch {
                speechLog.error("model download: \(error.localizedDescription, privacy: .public)")
                throw VoiceStatus.downloadFailed(language)
            }
            guard await AssetInventory.status(forModules: [t]) == .installed else { throw VoiceStatus.downloadFailed(language) }
        }
        guard let f = await SpeechAnalyzer.bestAvailableAudioFormat(compatibleWith: [t]) else {
            throw VoiceStatus.noOnDeviceModel(language)
        }
        transcriber = t
        format = f
    }

    func begin(sink: AudioSink) async throws {
        guard let t = transcriber, let f = format else { throw VoiceStatus.interrupted }
        let (stream, input) = AsyncStream<AnalyzerInput>.makeStream()
        let feeder = AnalyzerFeeder(target: f, input: input)
        // Kept loaded while the app runs, so pausing or a new language starts quickly.
        let analyzer = SpeechAnalyzer(modules: [t], options: .init(priority: .userInitiated, modelRetention: .lingering))
        self.feeder = feeder
        self.analyzer = analyzer
        results = Task { [weak self] in
            do {
                for try await r in t.results {
                    self?.take(String(r.text.characters), from: r.range.start, final: r.isFinal)
                }
            } catch is CancellationError {
            } catch {
                speechLog.error("results: \(error.localizedDescription, privacy: .public)")
                self?.failed(.interrupted)
            }
        }
        try await analyzer.prepareToAnalyze(in: f)
        try await analyzer.start(inputSequence: stream)
        reset()
        sink.set { feeder.feed($0) }
    }

    private func take(_ text: String, from start: CMTime, final: Bool) {
        guard CMTimeCompare(start, ignoreBefore) >= 0 else { return }
        if final {
            finalText = Transcript.running(final: finalText, volatile: text, limit: 1000)
            volatileText = ""
        } else {
            volatileText = text
        }
        emit(Transcript.running(final: finalText, volatile: volatileText))
    }

    func clear() {
        finalText = ""; volatileText = ""
        let now = feeder?.fed ?? .zero
        ignoreBefore = now
        reset()
        // Settle what was being said, so the next results start after it.
        if let analyzer { Task { try? await analyzer.finalize(through: now) } }
    }

    func pause() {
        let now = feeder?.fed ?? .zero
        if let analyzer { Task { try? await analyzer.finalize(through: now) } }
    }

    func resume() {}

    func end() {
        feeder?.finish()
        results?.cancel()
        if let analyzer { Task { await analyzer.cancelAndFinishNow() } }
        analyzer = nil
        feeder = nil
    }
}

/// Before macOS 26: SFSpeechRecognizer, only where it recognises on this Mac, and every request requires it.
@MainActor final class LegacySession: SpeechSession {
    private let emit: (String) -> Void
    private let reset: () -> Void
    private let failed: (VoiceStatus) -> Void
    private var recognizer: SFSpeechRecognizer?
    private var request: SFSpeechAudioBufferRecognitionRequest?
    private var task: SFSpeechRecognitionTask?
    private var sink: AudioSink?
    private var id = 0
    private var startedAt = 0.0
    private var quickFailures = 0
    private var paused = false
    private var language = ""

    init(emit: @escaping (String) -> Void, reset: @escaping () -> Void, failed: @escaping (VoiceStatus) -> Void) {
        self.emit = emit; self.reset = reset; self.failed = failed
    }

    func prepare(locale: Locale, status: @escaping (VoiceStatus) -> Void) async throws {
        language = Speech.languageName(locale)
        guard let r = SFSpeechRecognizer(locale: locale) else { throw VoiceStatus.noOnDeviceModel(language) }
        // Without on-device support a request would need a server: refuse instead.
        guard r.supportsOnDeviceRecognition else { throw VoiceStatus.noOnDeviceModel(language) }
        recognizer = r
    }

    func begin(sink: AudioSink) async throws {
        self.sink = sink
        try newRequest()
    }

    /// Ends the current request (if any) and starts a new, on-device-only one: a new transcript.
    private func newRequest() throws {
        guard let r = recognizer, r.supportsOnDeviceRecognition else { throw VoiceStatus.noOnDeviceModel(language) }
        task?.cancel()
        request?.endAudio()
        let req = SFSpeechAudioBufferRecognitionRequest()
        req.requiresOnDeviceRecognition = true
        req.shouldReportPartialResults = true
        guard req.requiresOnDeviceRecognition else { throw VoiceStatus.noOnDeviceModel(language) }
        id += 1
        startedAt = ProcessInfo.processInfo.systemUptime
        request = req
        reset()
        nonisolated(unsafe) let audioTarget = req   // append is meant to be called from the audio thread
        sink?.set { audioTarget.append($0) }
        task = r.recognitionTask(with: req, resultHandler: Self.handler(id) { [weak self] id, text, done in
            self?.handle(id, text, done)
        })
    }

    /// The result block runs on the recogniser's queue: it copies out what it needs and hops to the main actor.
    nonisolated private static func handler(_ id: Int, _ deliver: @escaping @MainActor (Int, String?, Bool) -> Void)
        -> @Sendable (SFSpeechRecognitionResult?, (any Error)?) -> Void {
        { result, error in
            let text = result?.bestTranscription.formattedString
            let done = error != nil || result?.isFinal == true
            Task { @MainActor in deliver(id, text, done) }
        }
    }

    private func handle(_ reqId: Int, _ text: String?, _ done: Bool) {
        guard reqId == id, recognizer != nil else { return }
        if let text { emit(Transcript.tail(text)) }
        guard done, !paused else { return }
        // A request ends after silence or a time limit: start the next one. Ending again and again at once means
        // the on-device model is not working.
        let quick = ProcessInfo.processInfo.systemUptime - startedAt < 1.5
        quickFailures = quick ? quickFailures + 1 : 0
        if quickFailures >= 3 { failed(.noOnDeviceModel(language)); return }
        do { try newRequest() } catch { failed(.noOnDeviceModel(language)) }
    }

    func clear() { if !paused { try? newRequest() } }

    func pause() {
        paused = true
        id += 1                  // results of the ended request no longer count
        sink?.set(nil)
        task?.cancel()
        request?.endAudio()
    }

    func resume() {
        paused = false
        quickFailures = 0
        do { try newRequest() } catch { failed(.noOnDeviceModel(language)) }
    }

    func end() {
        id += 1
        sink?.set(nil)
        task?.cancel()
        request?.endAudio()
        task = nil; request = nil; recognizer = nil
    }
}
