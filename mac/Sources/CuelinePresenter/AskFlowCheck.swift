import Foundation
import PresenterCore

/// --ask-flow-check: drives AskController with a stand-in page, strip and listener, and the Claude Code named by
/// CUELINE_CLAUDE (a script that prints a recorded stream, and only its first lines when the prompt says CUTOFF, then
/// exits). Prints every page call and what the listener does.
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
                                ears: ears, runner: AssistantRunner(override: claude))
        var clock = 100.0
        ask.now = { clock }
        ask.locale = { _ in Locale(identifier: "en_US") }
        var prompts: [String] = []
        ask.onSend = { prompts.append($0); print("  prompt sent:\n" + $0.split(separator: "\n").map { "    | " + $0 }.joined(separator: "\n")) }
        page.ask = ask
        func answered() async { await waitForAnswer(ask, page) }
        func strip() -> String { "\(page.mode == "voice" ? "voice mode" : "steady pace"), \(page.playing ? (page.mode == "voice" ? "listening" : "playing") : "paused")" }
        guard ask.available else { print("Ask needs macOS 26 or later"); return false }

        print("== 1. Voice mode listening; Ask by key; the answer; close with its x")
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

        print("== 2. Steady pace paused; Ask by the pill; the next-line key leaves the answer up; the pause key closes it (Review Focus 4)")
        page.set(mode: "steady", playing: false)
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Who are the retail partners?")
        clock += 3
        ask.handle(["type": "askPress"])
        await answered()
        page.forward()
        await settle()
        expect(ask.state == .answer, "the next-line key steps through the answer and leaves it up")
        page.toggleKey()
        await settle()
        expect(ask.state == .idle, "the pause key closes the card")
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

        print("== 9. Remember this call: a new script clears it; the second Ask carries the first exchange")
        ask.scriptLoaded()
        page.answersContext = true
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "When does it launch?")
        ask.handle(["type": "askPress"])
        await answered()
        let first = page.lastAsk
        page.click("askClose")
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "And in Europe?")
        ask.handle(["type": "askPress"])
        await answered()
        page.click("askClose")
        expect(prompts.count == 2 && !prompts[0].contains("Earlier in this call:"), "the first Ask after a new script has no earlier exchanges")
        expect(prompts.count == 2 && prompts[1].contains("Earlier in this call:\nQ: When does it launch?\nA: The Nimbus Kettle launches")
               && first.contains("answer=\"The Nimbus"), "the second prompt carries the first question and answer")

        print("== 10. A partial answer that stops is kept, marked as cut off, and remembered so")
        ask.scriptLoaded()
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "CUTOFF please stop part way")   // the stand-in Claude Code stops after a few words
        ask.handle(["type": "askPress"])
        await answered()
        expect(page.lastAsk.hasPrefix("answer") && page.lastAsk.hasSuffix(" (cut off)\""), "the answer card keeps the text with (cut off)")
        page.click("askClose")
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Say that again")
        ask.handle(["type": "askPress"])
        await answered()
        page.click("askClose")
        expect(prompts.count == 2 && prompts[1].contains("Earlier in this call:\nQ: CUTOFF please stop part way\nA: The Nimbus")
               && prompts[1].contains(" (cut off)\n\nHeard on the call:"),
               "the cut-off answer is remembered with its marker")

        print("== 11. A plugin card is on the strip; load_script closes it as its close x does (steady pace playing)")
        page.set(mode: "steady", playing: true)
        ask.closeCard()
        expect(page.playing, "closeCard with no card does nothing")
        expect(ask.show(text: "Hello from Claude") == nil, "a plugin card shows")
        await settle()
        expect(page.lastAsk.hasPrefix("answer") && !page.playing, "the card shows and playback is paused")
        expect(PluginTool.loadRefusal(ask.state) == nil, "load_script is not refused with a card up")
        ask.closeCard()
        await settle()
        expect(page.lastAsk == "idle" && page.playing, "the page is told the card is gone and the playback it paused resumes")
        expect(ask.state == .idle, "the flow is idle")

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
