import Foundation
import PresenterCore

/// --ask-flow-check: drives AskController with a stand-in page, strip and listener, and the Claude Code named by
/// CUELINE_CLAUDE (a script that prints a recorded stream). Prints every page call and what the listener does.
@MainActor enum AskFlowCheck {
    private static var failures = 0

    private static func expect(_ ok: Bool, _ what: String) {
        print(ok ? "  ok: \(what)" : "  FAILED: \(what)")
        if !ok { failures += 1 }
    }

    static func run(claude: URL) async -> Bool {
        var settings = PresenterSettings()
        let page = StandInPage()
        let voice = StandInVoice(page: page)
        let ears = StandInEars()
        let ask = AskController(controller: page, voice: voice, settings: { settings },
                                setSettings: { settings = $0; print("  settings saved: Ask hears \(name(of: $0.askHearing))") },
                                ears: ears, claude: ClaudeCode(override: claude))
        var clock = 100.0
        ask.now = { clock }
        ask.locale = { _ in Locale(identifier: "en_US") }
        var prompts: [String] = []
        ask.onSend = { prompts.append($0); print("  prompt sent:\n" + $0.split(separator: "\n").map { "    | " + $0 }.joined(separator: "\n")) }
        page.ask = ask
        func answered() async { await waitForAnswer(ask, page) }
        func strip() -> String { "\(page.mode == "voice" ? "voice mode" : "steady pace"), \(page.playing ? (page.mode == "voice" ? "listening" : "playing") : "paused")" }
        guard ask.available else { print("Ask needs macOS 26 or later"); return false }

        print("== 1. Voice mode listening; Ask by key; the answer; close with a click")
        page.set(mode: "voice", playing: true)
        ask.keyDown(); clock += 0.2; ask.keyUp()
        await settle()
        ears.hear(.them, "So when does the Nimbus Kettle launch?")
        ask.handle(["type": "askPress"])
        await answered()
        expect(page.lastAsk.hasPrefix("answer"), "the answer card shows the whole answer")
        page.click("askClose")
        await settle()
        print("  strip: \(strip())")
        expect(page.mode == "voice" && page.playing, "voice mode is listening again after the close")

        print("== 2. Steady pace paused; Ask by the pill; close with the next-line key (Review Focus 4)")
        page.set(mode: "steady", playing: false)
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Who are the retail partners?")
        clock += 3
        ask.handle(["type": "askPress"])
        await answered()
        page.forward()
        await settle()
        print("  strip: \(strip())")
        expect(page.mode == "steady" && !page.playing && !page.calls.contains("play"), "the strip is still paused after the close")

        print("== 3. The page restarts mid-listen, steady pace playing (Review Focus 2)")
        page.set(mode: "steady", playing: true)
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "What about the beta?")
        ask.pageRestarted()
        await settle()
        expect(!ears.listening && ask.state == .idle, "Ask is idle and the listener stopped")
        expect(voice.restored == .steady, "steady pace comes back playing once the line is restored")

        print("== 3b. The page restarts while the answer card shows, voice mode listening (Review Focus 2)")
        page.set(mode: "voice", playing: true)
        voice.restored = nil
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "How many testers are there?")
        ask.handle(["type": "askPress"])
        await answered()
        ask.pageRestarted()
        await settle()
        expect(ask.state == .idle && voice.restored == .voice, "Ask is idle and voice mode comes back listening")

        print("== 4. Switch to the caller icon mid-listen (Review Focus 1)")
        page.set(mode: "steady", playing: false)
        settings.askHearing = .callerAndMe
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "What does the kettle cost?")
        ears.hear(.me, "Let me check that for you")
        page.click("hear")
        await settle()
        ears.hear(.me, "it is in the notes somewhere")
        ask.handle(["type": "askPress"])
        await answered()
        expect(settings.askHearing == .caller, "the caller icon is saved")
        expect(prompts.count == 1 && !prompts[0].contains("Me:"), "no Me: line in the sent prompt")
        page.click("askClose")
        await settle()

        print("== 5. The caller icon from the start (Review Focus 1)")
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Is there a warranty?")
        ears.hear(.me, "Yes two years")
        ask.handle(["type": "askPress"])
        await answered()
        print("  mic opened: \(ears.micOpened ? "yes" : "no")")
        expect(!ears.micOpened && prompts.count == 1 && !prompts[0].contains("Me:"), "the mic never opened and no Me: line was sent")
        page.click("askClose")
        await settle()

        print("== 6. Holding the key cancels (with auto-repeat); nothing heard sends nothing")
        prompts = []
        ask.keyDown(); clock += 0.1; ask.keyUp()          // a press: listening
        await settle()
        ears.hear(.them, "Can you hear me?")
        ask.keyDown(); clock += 0.4; ask.keyDown(); clock += 0.4; ask.keyDown(); clock += 0.1; ask.keyUp()   // held 0.9 s
        await settle()
        expect(ask.state == .idle && prompts.isEmpty && !ears.listening, "the hold cancelled without sending")
        ask.handle(["type": "askPress"])
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        expect(page.status == "Nothing heard" && prompts.isEmpty, "Nothing heard shows in the pill and nothing is sent")

        print("== 7. Cancel while thinking: the stopped answer changes no card")
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "And the price in Europe?")
        ask.handle(["type": "askPress"])
        expect(ask.state != .idle && page.lastAsk == "thinking", "thinking, with Claude Code started")
        page.click("askCancel")
        await settle(1)
        expect(ask.state == .idle && page.lastAsk == "idle", "still idle after the cancelled answer")

        print("== 8. The page does not reply with its script lines: sent after 0.5 s without them")
        page.answersContext = false
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "One more question")
        ask.handle(["type": "askPress"])
        await answered()
        expect(prompts.count == 1 && prompts[0].contains("Talk: \n"), "sent with an empty script context")
        page.click("askClose")
        await settle()

        print(failures == 0 ? "ask-flow-check: all ok" : "ask-flow-check: \(failures) FAILED")
        return failures == 0
    }

    static func name(of h: Hearing) -> String { h == .caller ? "the caller only" : "the caller and me" }

    private static func settle(_ seconds: Double = 0.2) async { try? await Task.sleep(for: .seconds(seconds)) }

    /// Until an answer or error card shows and Claude's stream has gone quiet (10 s at most).
    private static func waitForAnswer(_ ask: AskController, _ page: StandInPage) async {
        let start = Date()
        var quiet = 0
        while Date().timeIntervalSince(start) < 10 {
            let count = page.calls.count
            try? await Task.sleep(for: .milliseconds(100))
            let card: Bool
            switch ask.state { case .answer, .error: card = true; default: card = false }
            quiet = card && page.calls.count == count ? quiet + 1 : 0
            if quiet >= 5 { return }
        }
        print("  (no answer within 10 s)")
    }
}

/// The strip's page: prints each call; pause and play move it and it posts its position back, as strip.js does.
@MainActor private final class StandInPage: AskPage {
    weak var ask: AskController?
    var mode = "steady", playing = false
    var answersContext = true
    var calls: [String] = []
    var lastAsk = "idle"
    var status = ""
    private var cardShown = false   // an answer or error card is open (keys and clicks close it)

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
            cardShown = state == "answer" || state == "error"
            var line = state
            for k in ["note", "question", "answer"] { if let v = a[k] as? String, !v.isEmpty { line += " \(k)=\"\(v)\"" } }
            lastAsk = line
            print("  page: ask \(line)")
        default:
            print("  page: \(fn)")
        }
    }

    func setStatus(_ text: String, clearAfter: TimeInterval?) { status = text; print("  page: status \"\(text)\"") }

    /// A click on the strip, as strip.js clickAt reports it.
    func click(_ act: String) {
        print("  click: \(act)")
        switch act {
        case "askClose": closeCard()
        case "hear": post(["type": "hearSwitch"])
        case "askCancel": post(["type": "askCancel"])
        default: post(["type": "askPress"])
        }
    }

    /// The next-line key: closes an open card first, as strip.js forward does.
    func forward() {
        print("  key: next line")
        if cardShown { closeCard() }
    }

    private func closeCard() { cardShown = false; post(["type": "askClose"]) }

    private func post(_ m: [String: Any]) { ask?.handle(m) }
}

/// Pauses and resumes through the page's pause and play, as VoiceMode does.
@MainActor private final class StandInVoice: AskVoice {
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
@MainActor private final class StandInEars: AskEars {
    var onUpdate: (AskTranscript) -> Void = { _ in }
    var onNote: (String) -> Void = { _ in }
    private(set) var listening = false
    private(set) var micOpen = false
    private(set) var micOpened = false
    private var transcript = AskTranscript()
    private var them = "", me = ""
    private var at = 0.0

    func start(hearing: Hearing, locale: Locale) async {
        transcript = AskTranscript()
        them = ""; me = ""; at = 0
        listening = true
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
