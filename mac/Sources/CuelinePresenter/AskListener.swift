import AVFoundation
import PresenterCore

/// What Ask hears while it listens: the call (the system audio tap, "Them") and, with the mic icon only, the
/// microphone ("Me"), each through its own on-device speech session (macOS 26 and later). Every word stays on this
/// Mac and in memory. Each session's whole running text goes to `AskTranscript`, with times in seconds since `start`.
/// With Keep listening it runs on for the whole call (AskListener+Live.swift).
@MainActor final class AskListener {
    var onUpdate: (AskTranscript) -> Void = { _ in }
    var onNote: (String) -> Void = { _ in }
    /// Keep listening: a session or the audio stopped while it ran (LiveListener retries).
    var onLiveFailed: () -> Void = {}

    // Internal, not private, so AskListener+Live.swift can use them; nothing outside the listener touches them.
    var transcript = AskTranscript()
    /// The microphone was opened at some point since `start` (for --hear-check).
    private(set) var micOpened = false

    var hearing = Hearing.callerAndMe
    private var locale = Locale.current
    var running = false
    var micDropped = false              // switched to the caller icon while listening: no mic until the next start
    var generation = 0                  // bumped by stop: an older start still waiting gives up
    private var micGeneration = 0       // bumped whenever the mic closes: a mic start still waiting gives up
    var startedAt = 0.0
    var them = AskRunning()
    var me = AskRunning()

    // Keep listening (AskListener+Live.swift): the listen goes on until stopLive, cut into chunks in silence.
    var live = false
    var callTranscript = CallTranscript()   // the call's earlier chunks, in memory only
    var lastAskedAt: Double?                // when the last answered Ask was sent from the window (uptime)
    var pendingAskedAt: Double?             // when the Ask waiting for its answer was sent from the window
    var lastChangeAt = 0.0                  // when either running text last changed (uptime), to cut only in a pause
    var rotation: Task<Void, Never>?
    var rotations = 0                       // chunks cut so far (for --live-soak)

    var call: SpeechSession?
    var tap: CallAudioTap?
    var mic: SpeechSession?
    private var engine: AVAudioEngine?
    private var configObserver: NSObjectProtocol?
    private var reopens: [Double] = []      // when the mic engine was last reopened, to stop a loop
    // A new sink for each session: a session ended while it was starting can still point its sink at its dead
    // feeder, and that must never be the sink a later session or the audio feeds.
    private var callSink: AudioSink?
    private var micSink: AudioSink?

    func start(hearing: Hearing, locale: Locale) async { await open(hearing: hearing, locale: locale) }

    /// `start`, saying whether this start is still the current one when it returns (false: `stop` or another start came
    /// while it waited, and that already closed everything it opened).
    @discardableResult func open(hearing: Hearing, locale: Locale) async -> Bool {
        stop()
        generation += 1
        let gen = generation
        self.hearing = hearing
        self.locale = locale
        transcript = AskTranscript()
        them = AskRunning()
        me = AskRunning()
        micOpened = false
        micDropped = false; reopens = []
        running = true
        startedAt = ProcessInfo.processInfo.systemUptime
        guard #available(macOS 26, *) else { onNote("Ask needs macOS 26 or later"); return true }
        let hearsCall = await startCall(gen)
        guard gen == generation else { return false }
        if self.hearing == .callerAndMe { await startMic(gen) }
        guard gen == generation else { return false }
        if !hearsCall { onNote(mic != nil ? "Can't hear the call, using your microphone" : "Can't hear the call") }
        return true
    }

    /// The caller icon closes the microphone at once and forgets what it heard. The mic icon opens it, unless the
    /// caller icon was chosen earlier in this listen: then it applies from the next `start`.
    func setHearing(_ h: Hearing) {
        guard h != hearing else { return }
        hearing = h
        guard running else { return }
        switch h {
        case .caller:
            micDropped = true
            closeMic()
            me = AskRunning()
            transcript.dropMe()
            if live { callTranscript.dropMe() }   // the caller icon forgets everything the microphone heard this call
            onUpdate(transcript)
        case .callerAndMe:
            if live, micDropped {
                // Keep listening runs all call: a fresh chunk (its microphone words are no longer ignored) and the mic opens.
                rotate()
                micDropped = false
            }
            if !micDropped, #available(macOS 26, *) {
                let gen = generation
                Task { await startMic(gen) }
            }
        }
    }

    /// Stops the call tap, the microphone and both sessions, and gives what was heard. Safe to call again. While Keep
    /// listening runs, the chunk being heard goes into the call's transcript first and the listen ends.
    @discardableResult func stop() -> AskTranscript {
        generation += 1
        running = false
        closeMic()
        closeCall()
        let heard = transcript
        if live { endLive() }
        return heard
    }

    // MARK: sessions

    @available(macOS 26, *)
    func startCall(_ gen: Int) async -> Bool {
        let s = session(.them, gen: gen, micGen: micGeneration)
        let sink = AudioSink()
        call = s
        callSink = sink
        do {
            try await s.prepare(locale: locale) { [weak self] st in if gen == self?.generation { self?.onNote(st.message) } }
            guard gen == generation else { return false }
            try await s.begin(sink: sink)
            guard gen == generation else { s.end(); return false }   // `stop` ended it already; ending again is safe
            let t = CallAudioTap(sink: sink)
            try t.start()
            tap = t
            return true
        } catch {
            speechLog.error("Ask call: \(String(describing: error), privacy: .public)")
            guard gen == generation else { return false }
            closeCall()
            // Keep listening took this listen over while its call session was still starting (a chip within a second
            // or two of the press): the listener is retried, as for any session that stops.
            if live { onLiveFailed() }
            return false
        }
    }

    /// Opens the microphone, only while the mic icon is chosen: checked again after every wait.
    @available(macOS 26, *)
    private func startMic(_ gen: Int) async {
        guard gen == generation, hearing == .callerAndMe, !micDropped, mic == nil else { return }
        let micGen = micGeneration
        let live = { [weak self] in
            gen == self?.generation && micGen == self?.micGeneration && self?.hearing == .callerAndMe && self?.micDropped == false
        }
        guard await Speech.microphoneAllowed() else { if live() { onNote(VoiceStatus.needsMicrophone.message) }; return }
        guard live(), mic == nil else { return }
        let s = session(.me, gen: gen, micGen: micGen)
        let sink = AudioSink()
        mic = s
        micSink = sink
        do {
            try await s.prepare(locale: locale) { _ in }
            guard live() else { return }
            try await s.begin(sink: sink)
            guard live() else { return }
            try openEngine()
        } catch {
            speechLog.error("Ask mic: \(String(describing: error), privacy: .public)")
            guard live() else { return }
            closeMic()
            onNote((error as? VoiceStatus ?? .cannotListen).message)
        }
    }

    @available(macOS 26, *)
    private func session(_ who: Speaker, gen: Int, micGen: Int) -> SpeechSession {
        let current = { [weak self] in
            gen == self?.generation && (who == .them || micGen == self?.micGeneration)
        }
        return AnalyzerSession(
            emit: { [weak self] text in if current() { self?.heard(who, text) } },
            reset: { [weak self] in if current() { self?.restarted(who) } },
            failed: { [weak self] st in if current() { self?.failed(who, st) } },
            limit: .max)
    }

    private func heard(_ who: Speaker, _ text: String) {
        let now = ProcessInfo.processInfo.systemUptime
        let at = now - startedAt
        switch who {
        case .them:
            let before = them.text
            them.update(text)
            let after = them.text
            if after != before { lastChangeAt = now }
            transcript.update(.them, running: after, at: at)
        case .me:
            let before = me.text
            me.update(text)
            let after = me.text
            if after != before { lastChangeAt = now }
            transcript.update(.me, running: after, at: at)
        }
        // While Keep listening runs nobody reads the running transcript until a press, so it is not handed on.
        if !live { onUpdate(transcript) }
    }

    /// A session began a new transcript: keep what it said before in front.
    private func restarted(_ who: Speaker) {
        if who == .them { them.restart() } else { me.restart() }
    }

    private func failed(_ who: Speaker, _ st: VoiceStatus) {
        if live {
            // Keep listening: the whole listener stops and LiveListener tries again; its note says so if it gives up.
            speechLog.error("Ask keep listening: \(who == .them ? "call" : "mic", privacy: .public) session stopped")
            onLiveFailed()
            return
        }
        if who == .them {
            closeCall()
            onNote(mic == nil ? "Can't hear the call" : "Can't hear the call, using your microphone")
        } else {
            closeMic()
            onNote(st.message)
        }
    }

    func closeCall() {
        tap?.stop()
        tap = nil
        callSink?.set(nil)
        callSink = nil
        call?.end()
        call = nil
    }

    // MARK: microphone

    /// A fresh engine each time, as `Speech` does; the tap takes the input's own format and the session converts it.
    private func openEngine() throws {
        let e = AVAudioEngine()
        let node = e.inputNode
        let hardware = node.inputFormat(forBus: 0)
        guard let sink = micSink, hardware.sampleRate > 0, hardware.channelCount > 0 else { throw VoiceStatus.cannotListen }
        Self.installTap(node, sink)
        engine = e
        // Posted on any thread, and when a Bluetooth headset switches to its call profile, even during start: always
        // a hop to the main actor, never assumeIsolated, and only for the engine that is still the current one.
        let id = ObjectIdentifier(e)
        configObserver = NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange,
                                                                object: e, queue: nil) { [weak self] _ in
            Task { @MainActor in self?.reopenEngine(id) }
        }
        e.prepare()
        do { try e.start() } catch { throw VoiceStatus.cannotListen }
        micOpened = true
    }

    /// The input changed (a headset plugged in): listen on with a new engine; the session keeps its words.
    private func reopenEngine(_ id: ObjectIdentifier) {
        guard running, hearing == .callerAndMe, mic != nil, let e = engine, ObjectIdentifier(e) == id else { return }
        let now = ProcessInfo.processInfo.systemUptime
        reopens = reopens.filter { now - $0 < 5 } + [now]
        guard reopens.count <= 3 else { return failed(.me, .cannotListen) }   // the input keeps changing: give up
        closeEngine()
        do { try openEngine() } catch { failed(.me, .cannotListen) }
    }

    /// Removes the input tap and stops the engine at once.
    private func closeEngine() {
        if let o = configObserver { NotificationCenter.default.removeObserver(o); configObserver = nil }
        guard let e = engine else { return }
        e.inputNode.removeTap(onBus: 0)
        e.stop()
        engine = nil
    }

    func closeMic() {
        micGeneration += 1
        closeEngine()
        micSink?.set(nil)
        micSink = nil
        mic?.end()
        mic = nil
    }

    nonisolated private static func installTap(_ node: AVAudioInputNode, _ sink: AudioSink) {
        node.installTap(onBus: 0, bufferSize: 2048, format: nil) { buffer, _ in sink.send(buffer) }
    }
}

extension AskListener {
    /// --hear-check: four listens on one listener while `say` speaks, each printed. Run 3 first plays a sound inside
    /// Cueline, which the call tap must leave out, then `say` again, which it must hear. Run 4 switches to the caller
    /// icon partway through.
    static func hearCheck() async {
        print("own process object: \(CallAudioTap.ownProcess().map { String($0) } ?? "none")")
        let l = AskListener()
        let own = FileManager.default.temporaryDirectory.appendingPathComponent("cueline-hear-\(UUID().uuidString).aiff")
        await runTool("/usr/bin/say", ["-o", own.path, "this is cueline talking"])
        await l.hearRun(1, .callerAndMe, ownSound: nil)
        await l.hearRun(2, .caller, ownSound: nil)
        await l.hearRun(3, .caller, ownSound: own)
        await l.hearRun(4, .callerAndMe, ownSound: nil, switchToCaller: true)
        try? FileManager.default.removeItem(at: own)
    }

    private func hearRun(_ n: Int, _ h: Hearing, ownSound: URL?, switchToCaller: Bool = false) async {
        var notes: [String] = []
        onNote = { notes.append($0) }
        await start(hearing: h, locale: Locale(identifier: "en_US"))
        print("run \(n) (\(h == .caller ? "caller icon" : "mic icon")): call tap \(tap.map { "on, \($0.streamInfo)" } ?? "off")")
        try? await Task.sleep(for: .seconds(1))
        if let ownSound, !FileManager.default.fileExists(atPath: ownSound.path) {
            print("  SKIPPED the own-sound proof: say -o made no file")
        } else if let ownSound, let player = try? AVAudioPlayer(contentsOf: ownSound), player.play() {
            print("  Cueline plays \"this is cueline talking\" itself (\(String(format: "%.1f", player.duration)) s)")
            while player.isPlaying { try? await Task.sleep(for: .milliseconds(100)) }
            try? await Task.sleep(for: .seconds(2))
            print("  heard so far: \(transcript.text.isEmpty ? "(nothing)" : transcript.text)")
        }
        await Self.runTool("/usr/bin/say", ["what is the launch timeline"])
        try? await Task.sleep(for: .seconds(6))
        print("  microphone running anywhere: \(CallAudioTap.defaultInputRunning().map { $0 ? "yes" : "no" } ?? "unknown")"
              + " (Ask's mic engine running: \(engine?.isRunning == true ? "yes" : "no"))")
        if switchToCaller {
            let before = me.text
            setHearing(.caller)
            print("  switched to the caller icon: mic words \"\(before)\" before, \"\(me.text)\" after; mic engine open: "
                  + "\(engine == nil && mic == nil ? "no" : "yes")")
            setHearing(.callerAndMe)
            try? await Task.sleep(for: .seconds(2))
            print("  switched back to the mic icon: mic engine open: \(engine == nil && mic == nil ? "no" : "yes")")
        }
        let callSeconds = tap?.secondsHeard ?? 0
        let heard = stop()
        precondition(stop().text == heard.text, "a second stop changed the transcript")
        print("  mic opened: \(micOpened ? "yes" : "no"); call audio received: \(String(format: "%.1f", callSeconds)) s")
        for note in notes { print("  note: \(note)") }
        print("  call session heard: \(them.text)\n  mic session heard: \(me.text)\n  transcript:")
        print(heard.text.split(separator: "\n").map { "  " + $0 }.joined(separator: "\n"))
    }

    private static func runTool(_ path: String, _ args: [String]) async {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: path)
        p.arguments = args
        await withCheckedContinuation { (c: CheckedContinuation<Void, Never>) in
            p.terminationHandler = { _ in c.resume() }
            do { try p.run() } catch { p.terminationHandler = nil; c.resume() }
        }
    }
}
