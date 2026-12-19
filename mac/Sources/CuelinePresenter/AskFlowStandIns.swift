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
/// switched to the caller icon in this listen), through the real AskTranscript.
@MainActor final class StandInEars: AskEars {
    var onUpdate: (AskTranscript) -> Void = { _ in }
    var onNote: (String) -> Void = { _ in }
    private(set) var listening = false
    private(set) var micOpen = false
    private(set) var micOpened = false
    private(set) var starts = 0
    private var transcript = AskTranscript()
    private var them = "", me = ""
    private var at = 0.0

    func start(hearing: Hearing, locale: Locale) async {
        transcript = AskTranscript()
        them = ""; me = ""; at = 0
        listening = true
        starts += 1
        micOpen = hearing == .callerAndMe
        micOpened = micOpen
        print("  listener: started, hearing \(AskFlowCheck.name(of: hearing)); mic open: \(micOpen ? "yes" : "no")")
    }

    func setHearing(_ h: Hearing) {
        guard h == .caller, listening else { return }
        micOpen = false
        transcript.dropMe()
        me = ""
        print("  listener: caller icon; mic open: no; the mic's words so far dropped")
        onUpdate(transcript)
    }

    @discardableResult func stop() -> AskTranscript {
        if listening { print("  listener: stopped; mic open: no") }
        listening = false; micOpen = false
        return transcript
    }

    func hear(_ who: Speaker, _ words: String) {
        guard listening else { return print("  (not listening: \"\(words)\" not heard)") }
        guard who == .them || micOpen else { return print("  mic closed: \"\(words)\" not heard") }
        at += 2
        if who == .them { them += (them.isEmpty ? "" : " ") + words } else { me += (me.isEmpty ? "" : " ") + words }
        transcript.update(who, running: who == .them ? them : me, at: at)
        print("  heard \(who == .them ? "Them" : "Me"): \(words)")
        onUpdate(transcript)
    }
}
