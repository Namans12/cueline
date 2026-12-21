import Foundation
import PresenterCore

/// Keep listening (plan ruling R6): the listen runs on for the whole call. Every second it may cut the running
/// transcript into a new chunk, in a pause (`ListenRotation`): the chunk's lines go into `callTranscript`, the
/// running texts start again empty, and each speech session is cleared (`SpeechSession.clear()`), so no update
/// re-reads more than one chunk however long the call is. Everything stays in memory on this Mac.
extension AskListener {
    var uptime: Double { ProcessInfo.processInfo.systemUptime }

    /// The listen running now (the call's first Ask) carries on as keep listening, with no restart and no words lost.
    /// True when the call is heard or its session is still starting.
    func goLive() -> Bool {
        guard running else { return false }
        live = true
        lastChangeAt = uptime
        startRotation()
        return call != nil
    }

    /// Starts listening afresh for keep listening (after a wake, an unlock or a failure). True when the call is heard.
    /// A stop (or a lock, or sleep) that comes while it starts wins: the stop bumps the generation, the start gives up
    /// after its next wait, and this never turns live. Nothing waits between the last check and `live = true`.
    func startLive(hearing: Hearing, locale: Locale) async -> Bool {
        guard await open(hearing: hearing, locale: locale) else { return false }
        guard running, call != nil, tap != nil else { return false }
        live = true
        lastChangeAt = uptime
        startRotation()
        return true
    }

    /// Stops the listener, also one still starting (its start then gives up); what it heard stays in `callTranscript`
    /// until `clearCall`.
    func stopLive() {
        guard live || running else { return }
        stop()
    }

    /// Called by `stop()` while live: the current chunk is archived and the clock stops.
    func endLive() {
        archiveChunk()
        live = false
        rotation?.cancel()
        rotation = nil
    }

    /// An Ask was just sent from the window: what each speaker says from now on is a line of its own. The next window
    /// starts after this Ask (see `AskWindow`) only once it is answered (`answered`): an Ask that fails or is replaced
    /// leaves the window where it was, so its question goes again with the next press.
    func markAsked() {
        pendingAskedAt = uptime
        transcript.breakTurns()
    }

    /// The Ask sent last from the window was answered (or cut off with its text kept): the next window starts after it.
    func answered() {
        if let t = pendingAskedAt { lastAskedAt = t }
        pendingAskedAt = nil
    }

    /// The caller icon, whether or not the listener runs: the call's kept microphone words go.
    func dropCallMe() { callTranscript.dropMe() }

    /// The window for one press (`AskWindow`): archived and current lines, at most 4,000 characters.
    func recent() -> String {
        callTranscript.window(current: live ? chunkLines() : [], now: uptime, lastAskSentAt: lastAskedAt)
    }

    /// The whole call for the recap, at most `budget` characters, newest kept. A listen without keep listening is not
    /// part of it (its words go only with its own Ask).
    func callText(budget: Int) -> String { callTranscript.fullText(current: live ? chunkLines() : [], budget: budget) }

    /// Keep listening heard words in this call (End Call has something to recap).
    var callHasWords: Bool { callTranscript.hasWords(current: live ? chunkLines() : []) }

    /// End Call, a new script or quit: the call's words are forgotten.
    func clearCall() {
        callTranscript.clear()
        lastAskedAt = nil
        pendingAskedAt = nil
        guard live || !running else { return }   // a classic listen keeps its own words for its own Ask
        resetChunk()
        if live { call?.clear(); mic?.clear() }   // never archived: the chunk being heard is forgotten too
    }

    // MARK: chunks

    /// The chunk's lines on the uptime clock (AskTranscript's times count from `startedAt`).
    func chunkLines() -> [AskTranscript.TimedLine] {
        transcript.timedLines.map { l in
            AskTranscript.TimedLine(label: l.label, words: l.words, start: l.start + startedAt, end: l.end + startedAt)
        }
    }

    private func startRotation() {
        rotation?.cancel()
        rotation = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                guard !Task.isCancelled, let self, self.live else { return }
                self.liveTick()
            }
        }
    }

    /// Once a second: drop what is past the caps, and cut a chunk when `ListenRotation` says so.
    func liveTick() {
        let now = uptime
        callTranscript.trim(now: now)
        let chars = them.text.count + me.text.count
        if ListenRotation.shouldRotate(chunkAge: now - startedAt, chunkChars: chars, silentFor: now - lastChangeAt) {
            rotate()
        }
    }

    /// Archives the chunk and starts the next: fresh running texts, and each session cleared, so the recogniser's own
    /// running text starts again too. Done in a pause, so no word is cut.
    func rotate() {
        archiveChunk()
        rotations += 1
        call?.clear()
        mic?.clear()
    }

    private func archiveChunk() {
        callTranscript.archive(chunkLines())
        callTranscript.trim(now: uptime)
        resetChunk()
    }

    private func resetChunk() {
        transcript = AskTranscript()
        them = AskRunning()
        me = AskRunning()
        startedAt = uptime
    }
}

extension AskListener {
    /// --live-soak N: keep listening for N seconds, as a call would, and print once every 10 s how much it holds (counts
    /// only: no words are printed, and no audio is kept). For measuring CPU with `top`. Ends with the totals.
    static func liveSoak(seconds: Int) async {
        let l = AskListener()
        var fails = 0
        l.onLiveFailed = { fails += 1 }
        l.onNote = { print("note: \($0)") }
        let ok = await l.startLive(hearing: .callerAndMe, locale: Locale(identifier: "en_US"))
        print("pid \(ProcessInfo.processInfo.processIdentifier); keep listening started: \(ok ? "yes" : "no (the call tap did not start)")"
              + "; mic open: \(l.mic != nil ? "yes" : "no")")
        fflush(stdout)
        guard ok else { return }
        let start = l.uptime
        var next = 10
        while Int(l.uptime - start) < seconds {
            try? await Task.sleep(for: .seconds(1))
            let t = Int(l.uptime - start)
            guard t >= next else { continue }
            next += 10
            print("t=\(t)s chunks cut: \(l.rotations), archived lines: \(l.callTranscript.lines.count), archived characters: "
                  + "\(l.callTranscript.chars), current chunk characters: \(l.them.text.count + l.me.text.count), session failures: \(fails)")
            fflush(stdout)
        }
        l.stopLive()
        print("stopped; transcript characters: \(l.callText(budget: .max).count)")
        l.clearCall()
    }
}
