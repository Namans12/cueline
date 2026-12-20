import Foundation
import PresenterCore

// The stand-ins --ask-flow-check drives AskController with (see AskFlowCheck.swift).

/// The strip's page: prints each call; pause and play move it and it posts its position back, as strip.js does.
@MainActor final class StandInPage: AskPage {
    weak var ask: AskController?
    var mode = "steady", playing = false
    var answersContext = true
    var calls: [String] = []
    var lastAsk = "idle"
    var lastHistory: (index: Int, count: Int)?   // the `history` the last answer card carried (the pager)
    var status = ""
    var visible = true           // the strip is on screen, so typing can open
    var keyboard = false         // the strip has the keyboard (typing is open)
    var typingBegun = 0, typingEnded = 0
    var lastInput = false        // the last card carried an open follow-up field
    var lastRecap = false        // the last card was the recap (the page leaves the chips off it)
    var lastScreen = false       // the last card was a listening card with a picture waiting (the page shows a Screen tag)
    var lastLive = false         // the last state carried live: true (Keep listening's dot on the hear pill)
    var lastLivePaused = false   // and livePaused: true (the dot hollow: on, but not hearing right now)
    var listeningCards = 0       // listening cards drawn so far
    private var cardState = ""   // "answer" or "error" while that card is open, else empty

    func set(mode: String, playing: Bool) {
        self.mode = mode; self.playing = playing; calls = []
        print("  strip set to: \(mode), \(playing ? "running" : "paused")")
        post(["type": "position", "mode": mode, "playing": playing, "line": 3, "factor": 1.0])
    }

    func send(_ fn: String, _ args: Any...) {
        calls.append(fn)
        switch fn {
        case "pause", "play":
            print("  page: \(fn)")
            playing = fn == "play"
            post(["type": "position", "mode": mode, "playing": playing, "line": 3, "factor": 1.0])
        case "askContext":
            print("  page: askContext\(answersContext ? "" : " (no reply)")")
            if answersContext {
                post(["type": "askContext", "title": "Nimbus Kettle launch", "section": "Timeline",
                      "lines": ["Beta units ship in March.", "Public launch is the first week of June.", "Retail partners get stock two weeks prior."],
                      "current": 1])
            }
        case "ask":
            let a = args.first as? [String: Any] ?? [:]
            let state = a["state"] as? String ?? "?"
            cardState = state == "answer" || state == "error" ? state : ""
            var line = state
            for k in ["note", "question", "answer"] { if let v = a[k] as? String, !v.isEmpty { line += " \(k)=\"\(v)\"" } }
            lastInput = a["input"] as? Bool == true
            if a["typeCard"] as? Bool == true { line += " (type card)" }
            lastRecap = a["recap"] as? Bool == true
            if lastRecap { line += " (recap)" }
            lastScreen = a["screen"] as? Bool == true
            if lastScreen { line += " (screen)" }
            lastLive = a["live"] as? Bool == true
            if lastLive { line += " (live)" }
            lastLivePaused = a["livePaused"] as? Bool == true
            if lastLivePaused { line += " (not hearing)" }
            if state == "listening" { listeningCards += 1 }
            if lastInput { line += " input" }
            lastAsk = line
            lastHistory = (a["history"] as? [String: Int]).flatMap { h in h["index"].flatMap { i in h["count"].map { (i, $0) } } }
            print("  page: ask \(line)")
        default:
            print("  page: \(fn)")
        }
    }

    func setStatus(_ text: String, clearAfter: TimeInterval?) { status = text; print("  page: status \"\(text)\"") }

    func beginTyping() -> Bool {
        guard visible else { print("  strip: hidden, so typing does not open"); return false }
        keyboard = true; typingBegun += 1
        print("  strip: key, field focused (the app is not activated)")
        return true
    }

    var hiddenOnEnd = false   // the last endTyping was told the strip hides next

    func endTyping(hiding: Bool) {
        guard keyboard else { return }
        keyboard = false; typingEnded += 1; hiddenOnEnd = hiding
        print("  strip: gives the keyboard back" + (hiding ? " (and hides, so it is not put back first)" : ""))
    }

    /// Keys in the open field, as strip-ask.js typeKey posts them: Return sends the text, Escape closes, anything else is
    /// activity.
    func type(_ text: String) {
        print("  typed: \"\(text)\" and Return")
        post(["type": "askTyped", "text": text])
    }
    func typeKey(_ key: String) {
        print("  key in the field: \(key)")
        post(["type": key == "Escape" ? "askTypeClose" : "askTypeActivity"])
    }

    /// A click on the strip, as strip.js clickAt reports it.
    func click(_ act: String, preset: String = "") {
        print("  click: \(act)" + (preset.isEmpty ? "" : " (\(preset))"))
        switch act {
        case "askPreset": post(["type": "askPreset", "preset": preset])
        case "askType": post(["type": "askType"])
        case "askClose": closeCard()
        case "askOlder", "askNewer": post(["type": act])   // the pager's arrows
        case "hear": post(["type": "hearSwitch"])
        case "askCancel": post(["type": "askCancel"])
        default: post(["type": "askPress"])
        }
    }

    /// The next-line key, as strip.js forward does: on an answer it steps through the answer and never closes it; on an
    /// error card it closes the card.
    func forward() {
        print("  key: next line")
        if cardState == "error" { closeCard() }
    }

    /// The pace keys, as strip.js slower and faster do once the app says it pages: with an answer card up they ask the app
    /// for the older or newer answer, and pace stays as it was. With no card they would change pace (nothing to do here).
    func paceKey(older: Bool) {
        print("  key: \(older ? "slower" : "faster")")
        if cardState == "answer" { post(["type": older ? "askOlder" : "askNewer"]) }
    }

    /// The pause key, as strip.js toggle does: with a card up it closes the card (back to the script).
    func toggleKey() {
        print("  key: pause")
        if !cardState.isEmpty { closeCard() }
    }

    private func closeCard() { cardState = ""; post(["type": "askClose"]) }

    private func post(_ m: [String: Any]) { ask?.handle(m) }
}

/// Pauses and resumes through the page's pause and play, as VoiceMode does.
@MainActor final class StandInVoice: AskVoice {
    let page: StandInPage
    var restored: AskPlayback.Running?
    init(page: StandInPage) { self.page = page }
    func pauseForAsk() { page.send("pause") }
    func resumeForAsk() { page.send("play") }
    func askEndedByRestart(_ was: AskPlayback.Running) {
        restored = was
        print("  voice: the page restarted; \(was == .voice ? "voice mode comes back listening" : "steady pace plays once its line is restored")")
    }
}

/// A listener fed by the check: Them words always, Me words only while the mic is open (the mic icon, and not
/// switched to the caller icon in this listen), through the real AskTranscript. With Keep listening it keeps a real
/// CallTranscript, cut into a chunk at each `rotate()`, on its own clock (`clock`, seconds: each word heard moves it 2 s).
@MainActor final class StandInEars: AskEars {
    var onUpdate: (AskTranscript) -> Void = { _ in }
    var onNote: (String) -> Void = { _ in }
    var onLiveFailed: () -> Void = {}
    private(set) var listening = false
    private(set) var micOpen = false
    private(set) var micOpened = false
    private(set) var starts = 0
    private(set) var live = false
    private(set) var liveStarts = 0
    var failLiveStarts = 0           // the next this many startLive calls fail (the call cannot be heard)
    /// The next startLive waits (a speech model loading) until `releaseStart()`, so a stop or a lock can come meanwhile.
    var holdNextStart = false
    /// The held start comes up even after a stop (a listener that missed the stop), to check LiveListener tears it down.
    var startIgnoresStop = false
    private var heldStart: CheckedContinuation<Void, Never>?
    var startHeld: Bool { heldStart != nil }
    private var generation = 0       // bumped by stop and start: a start still waiting gives up
    private var pendingAskedAt: Double?
    private(set) var clock = 0.0
    private var startedAt = 0.0
    private var lastAskedAt: Double?
    private(set) var call = CallTranscript()
    private var transcript = AskTranscript()
    private var them = "", me = ""

    func start(hearing: Hearing, locale: Locale) async {
        if live { endLive() }
        generation += 1
        fresh()
        listening = true
        starts += 1
        micOpen = hearing == .callerAndMe
        micOpened = micOpen
        print("  listener: started, hearing \(AskFlowCheck.name(of: hearing)); mic open: \(micOpen ? "yes" : "no")")
    }

    func setHearing(_ h: Hearing) {
        guard listening else { return }
        if h == .callerAndMe, live, !micOpen { rotate(); micOpen = true; print("  listener: mic icon while keep listening; mic open: yes"); return }
        guard h == .caller else { return }
        micOpen = false
        transcript.dropMe()
        if live { call.dropMe() }
        me = ""
        print("  listener: caller icon; mic open: no; the mic's words so far dropped")
        if !live { onUpdate(transcript) }
    }

    @discardableResult func stop() -> AskTranscript {
        if listening { print("  listener: stopped; mic open: no") }
        generation += 1
        listening = false; micOpen = false
        let heard = transcript
        if live { endLive() }
        return heard
    }

    func hear(_ who: Speaker, _ words: String) {
        guard listening else { return print("  (not listening: \"\(words)\" not heard)") }
        guard who == .them || micOpen else { return print("  mic closed: \"\(words)\" not heard") }
        clock += 2
        if who == .them { them += (them.isEmpty ? "" : " ") + words } else { me += (me.isEmpty ? "" : " ") + words }
        transcript.update(who, running: who == .them ? them : me, at: clock - startedAt)
        print("  heard \(who == .them ? "Them" : "Me"): \(words)")
        if !live { onUpdate(transcript) }
    }

    /// Time passes with nothing said.
    func wait(_ seconds: Double) { clock += seconds; print("  (\(Int(seconds)) s pass in silence)") }

    // MARK: keep listening

    func goLive() -> Bool {
        guard listening else { return false }
        live = true
        print("  listener: carries on as keep listening")
        return true
    }

    func startLive(hearing: Hearing, locale: Locale) async -> Bool {
        liveStarts += 1
        if failLiveStarts > 0 {
            failLiveStarts -= 1
            print("  listener: keep listening could not start (the call is not heard)")
            return false
        }
        await start(hearing: hearing, locale: locale)
        let mine = generation
        if holdNextStart {
            holdNextStart = false
            print("  listener: keep listening is starting (the speech model is loading)")
            await withCheckedContinuation { heldStart = $0 }
        }
        if startIgnoresStop, !listening {
            // A listener that missed the stop: it comes up anyway, as the bug the review found would have left it.
            startIgnoresStop = false
            listening = true
            live = true
            print("  listener: keep listening came up after the stop")
            return true
        }
        guard mine == generation, listening else {
            print("  listener: the start gave up (stopped while it was starting)")
            return false
        }
        live = true
        print("  listener: keep listening started")
        return true
    }

    /// The held start goes on.
    func releaseStart() {
        let c = heldStart
        heldStart = nil
        c?.resume()
    }

    func stopLive() {
        guard live || listening else { return }
        stop()
    }

    func markAsked() {
        pendingAskedAt = clock
        transcript.breakTurns()
    }

    func dropCallMe() { call.dropMe() }

    func answered() {
        if let t = pendingAskedAt { lastAskedAt = t }
        pendingAskedAt = nil
    }

    func recent() -> String { call.window(current: live ? chunk() : [], now: clock, lastAskSentAt: lastAskedAt) }
    func callText(budget: Int) -> String { call.fullText(current: live ? chunk() : [], budget: budget) }
    var callHasWords: Bool { call.hasWords(current: live ? chunk() : []) }

    func clearCall() {
        call.clear()
        lastAskedAt = nil
        pendingAskedAt = nil
        if live || !listening { fresh() }   // the chunk being heard is forgotten, never archived (as AskListener does)
    }

    /// A chunk ends, as AskListener does in a pause.
    func rotate() {
        call.archive(chunk())
        fresh()
        print("  listener: chunk archived (\(call.lines.count) lines kept)")
    }

    /// A speech session stops while keep listening runs.
    func failSession() {
        print("  listener: a session stopped")
        onLiveFailed()
    }

    private func endLive() {
        call.archive(chunk())
        fresh()
        live = false
        print("  listener: keep listening stopped (\(call.lines.count) lines kept)")
    }

    private func chunk() -> [AskTranscript.TimedLine] {
        transcript.timedLines.map { .init(label: $0.label, words: $0.words, start: $0.start + startedAt, end: $0.end + startedAt) }
    }

    private func fresh() {
        transcript = AskTranscript()
        them = ""; me = ""
        startedAt = clock
    }
}
