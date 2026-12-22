import Foundation
import PresenterCore

/// --ask-flow-check: drives AskController with a stand-in page, strip and listener, and the Claude Code named by
/// CUELINE_CLAUDE (a script that prints a recorded stream, and only its first lines when the prompt says CUTOFF, then
/// exits). Prints every page call and what the listener does.
@MainActor enum AskFlowCheck {
    private static var failures = 0

    static func expect(_ ok: Bool, _ what: String) {
        print(ok ? "  ok: \(what)" : "  FAILED: \(what)")
        if !ok { failures += 1 }
    }

    static func run(claude: URL) async -> Bool {
        var settings = PresenterSettings()
        let page = StandInPage()
        let voice = StandInVoice(page: page)
        let ears = StandInEars()
        let recapStandIn = RecapStandIn()
        defer { recapStandIn.remove() }
        let ask = AskController(controller: page, voice: voice, settings: { settings },
                                setSettings: { settings = $0; print("  settings saved: Ask hears \(name(of: $0.askHearing))") },
                                ears: ears, runner: AssistantRunner(override: claude),
                                recapRunner: AssistantRunner(override: recapStandIn.script))
        // Nothing in this check may ever take a picture of the real screen: the grabber and the permission are stand-ins
        // from the start (step 16 swaps in its own).
        ask.screenGrabber = { .failure(.denied) }
        ask.screenGranted = { false }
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

        print("== 9b. A script loaded while an Ask is answered: the card shows the answer, and the new call holds none of it")
        ask.scriptLoaded()
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Old client question")
        ask.handle(["type": "askPress"])
        ask.scriptLoaded()   // before the answer arrives
        await answered()
        expect(prompts.count == 1 && page.lastAsk.contains("answer=\"The Nimbus"), "the answer still shows on the card")
        expect(ask.memory.exchanges.isEmpty && ask.callLog.isEmpty && ask.history.count == 0 && !ask.streaming && !ask.canEndCall,
               "memory, the recap's log and history of the new call are empty")
        page.click("askClose")
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "New client question")
        ask.handle(["type": "askPress"])
        await answered()
        expect(prompts.count == 2 && !prompts[1].contains("Old client") && !prompts[1].contains("Earlier in this call:"),
               "the new call's first Ask carries nothing of the old call")
        expect(ask.memory.exchanges.map(\.question) == ["New client question"], "and it is remembered as ever")
        page.click("askClose")

        print("== 9c. The assistant chosen sets how long an Ask waits")
        settings.askAssistant = .antigravity
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "A slow one")
        ask.handle(["type": "askPress"])
        ask.event(.tick(ask.now() + 59))
        expect(page.lastAsk == "thinking", "Antigravity is still waited for after 59 s")
        ask.event(.tick(ask.now() + 61))
        expect(page.lastAsk.hasPrefix("error note=\"No answer in 60 s\""), "and given up after 60 s")
        page.click("askClose")
        settings.askAssistant = .claude
        await settle()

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

        print("== 12. One-tap chips: a chip while listening sends now; a chip on the answer card sends a new Ask without listening")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        let started = ears.starts
        ears.hear(.them, "Our price is five dollars a month.")
        page.click("askPreset", preset: "check")
        await answered()
        expect(!ears.listening && ears.starts == started && prompts.count == 1, "the chip stopped the listener and sent once")
        expect(prompts.count == 1 && prompts[0].contains("\nHeard on the call:\nThem: Our price is five dollars a month.\n\nAsked for: \(AskPreset.check.instruction)\n"),
               "the prompt has the call text and the Asked for line after it")
        expect(page.lastAsk.hasPrefix("answer") && page.lastAsk.contains("question=\"Fact check\""), "the answer card's question line is the chip's label")
        page.click("askPreset", preset: "sumup")
        await answered()
        expect(ears.starts == started && !ears.listening, "a chip on the answer card does not listen again")
        expect(prompts.count == 2 && prompts[1].contains("Asked for: \(AskPreset.sumup.instruction)\n")
               && prompts[1].contains("Earlier in this call:\nQ: Fact check\nA: The Nimbus")
               && prompts[1].contains("\nHeard on the call:\nThem: Our price is five dollars a month.\n"),
               "the new Ask has the instruction, the earlier exchange and the last heard text")
        expect(page.lastAsk.hasPrefix("answer") && page.lastAsk.contains("question=\"Sum up\""), "and its question line is Sum up")
        expect(ask.memory.exchanges.map(\.heard) == ["Them: Our price is five dollars a month.", ""], "the reused words are kept once")
        page.click("askClose")
        await settle()
        expect(page.playing, "closing the card gives the paused strip back")

        print("== 12b. A chip while listening with no new words works on the last words heard and on memory (Sum up works without new words)")
        ask.handle(["type": "askPress"])
        await settle()
        page.click("askPreset", preset: "followups")
        await answered()
        expect(prompts.count == 3 && prompts[2].contains("\nHeard on the call:\nThem: Our price is five dollars a month.\n\nAsked for: \(AskPreset.followups.instruction)\n")
               && !prompts[2].contains("Heard earlier in this call"),
               "this listen heard nothing, so the last words heard are the call text, and are not sent twice")
        page.click("askClose")
        await settle()

        print("== 12c. A chip with nothing heard and nothing remembered is the error card; a plugin card has no chips")
        ask.scriptLoaded()
        ask.handle(["type": "askPress"])
        await settle()
        page.click("askPreset", preset: "say")
        await settle()
        expect(ask.state == .error(AskFlow.nothingHeardYet) && !ears.listening && prompts.count == 3
               && page.lastAsk == "error note=\"Nothing heard yet. Press Ask and let the caller speak first.\"",
               "the error card says nothing was heard yet, and nothing was sent")
        page.click("askClose")
        await settle()
        expect(ask.state == .idle && page.playing, "closing it gives the strip back")
        expect(ask.show(text: "Hello from Claude") == nil, "a plugin card shows")
        page.click("askPreset", preset: "say")
        await settle()
        expect(prompts.count == 3 && ask.state == .answer, "a chip on it does nothing")
        ask.closeCard()
        await settle()

        print("== 13. Two Asks, then page back to the first and forward again (nothing is sent or remembered by paging)")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        prompts = []
        for words in ["What does the kettle cost?", "When does it ship?"] {
            ask.handle(["type": "askPress"])
            await settle()
            ears.hear(.them, words)
            ask.handle(["type": "askPress"])
            await answered()
            if words.hasPrefix("What") { page.click("askClose"); await settle() }
        }
        expect(prompts.count == 2 && ask.memory.exchanges.count == 2 && ask.history.count == 2, "two Asks were answered and kept")
        expect(page.lastHistory?.index == 1 && page.lastHistory?.count == 2 && page.lastAsk.contains("question=\"When does it ship?\""),
               "the card shows the second answer with the pager at 2 of 2")
        page.paceKey(older: false)
        await settle()
        expect(page.lastHistory?.index == 1 && page.lastAsk.contains("question=\"When does it ship?\""), "Right on the newest stays on it")
        page.paceKey(older: true)
        await settle()
        expect(page.lastHistory?.index == 0 && page.lastAsk.contains("question=\"What does the kettle cost?\""), "Left pages to the first answer, 1 of 2")
        page.paceKey(older: true)
        await settle()
        expect(page.lastHistory?.index == 0 && ask.state == .answer, "Left at the oldest stays on it and never closes the card")
        page.click("askNewer")
        await settle()
        expect(page.lastHistory?.index == 1 && page.lastAsk.contains("question=\"When does it ship?\""), "the pager's arrow pages forward again")
        page.paceKey(older: true)
        await settle()
        expect(prompts.count == 2 && ask.memory.exchanges.count == 2 && ask.history.count == 2 && !ears.listening,
               "paging sent nothing, recorded nothing again and did not listen")
        page.paceKey(older: false)
        await settle()
        expect(page.lastHistory?.index == 1, "and forward again")
        page.click("askClose")
        await settle()
        expect(ask.state == .idle && page.playing, "the x closes a paged card and gives the strip back")

        print("== 13b. The Show last answer key opens the newest answer, steps older on a card, does nothing with no history")
        ask.historyKey()
        await settle()
        expect(ask.state == .answer && page.lastHistory?.index == 1 && !page.playing && page.lastAsk.contains("question=\"When does it ship?\""),
               "from idle it opens the newest answer and pauses the strip")
        ask.historyKey()
        await settle()
        expect(page.lastHistory?.index == 0, "with a card up it pages one older, like Left")
        page.click("askClose")
        await settle()
        expect(page.playing && prompts.count == 2, "closing gives the strip back; still nothing was sent")
        ask.scriptLoaded()
        ask.historyKey()
        await settle()
        expect(ask.state == .idle && page.lastAsk == "idle", "a new call clears the history, so the key does nothing")

        print("== 13c. Paging is refused while Ask listens or thinks, and a plugin card is paged over by the key")
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Is it dishwasher safe?")
        ask.handle(["type": "askPress"])
        await answered()
        page.click("askClose")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        ask.historyKey()
        ask.handle(["type": "askOlder"])
        await settle()
        expect(ears.listening && ask.state != .idle && page.lastAsk.hasPrefix("listening"), "the key and the arrows do nothing while listening")
        ask.handle(["type": "askCancel"])
        await settle()
        expect(ask.show(text: "Hello from Claude") == nil, "a plugin card shows")
        ask.historyKey()
        await settle()
        expect(ask.state == .answer && page.lastAsk.contains("question=\"Is it dishwasher safe?\"") && page.lastHistory?.count == 1,
               "the key replaces it with the newest answer")
        ask.closeCard()
        await settle()
        expect(ask.state == .idle, "closed")

        print("== 13d. A mode and My instructions change the rules, not the prompt text")
        settings.askMode = .sales
        settings.askInstructions = "Mention the free trial."
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Is there a trial?")
        ask.handle(["type": "askPress"])
        await answered()
        expect(prompts.last?.contains("Mode:") == false && prompts.last?.contains("free trial") == false && page.lastAsk.hasPrefix("answer"),
               "the rules travel apart from the prompt (a check of the arguments is in PresenterChecks)")
        let sent = ask.runner.lastRules ?? ""
        expect(sent == AskPrompt.rules(mode: .sales, custom: "Mention the free trial.") && sent.contains("Mode: Sales. ")
               && sent.contains("The presenter's own instructions: Mention the free trial."),
               "the runner received the Sales rules and the presenter's own text")
        ask.handle(["type": "askOlder"])
        await settle()
        expect(page.lastHistory?.index == 0, "paged back to an older answer")
        ask.scriptLoaded()
        await settle()
        expect(ask.state == .answer && page.lastAsk.hasPrefix("answer") && page.lastHistory == nil && !page.lastAsk.contains("question="),
               "a new script leaves the paged card as plain text at once (no pager, no switch to the live answer)")
        ask.closeCard()
        await settle()
        settings.askMode = .general
        settings.askInstructions = ""
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "Is there a trial?")
        ask.handle(["type": "askPress"])
        await answered()
        expect(ask.runner.lastRules == AskPrompt.rules, "with General and no text the runner gets the plain rules")
        page.click("askClose")
        await settle()

        print("== 12d. Words heard in a listen that was cancelled still count: a later chip with no new words works on them")
        ask.scriptLoaded()
        prompts = []
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "The budget is ten thousand dollars.")
        page.click("askCancel")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        page.click("askPreset", preset: "check")
        await answered()
        expect(prompts.count == 1 && prompts[0].contains("\nHeard on the call:\nThem: The budget is ten thousand dollars.\n\nAsked for: \(AskPreset.check.instruction)\n"),
               "the chip used the last words heard in this call, though this listen heard nothing")
        page.click("askClose")
        await settle()

        prompts = []
        await typingSteps(ask, page, ears, prompts: { prompts }, advance: { clock += $0 })

        prompts = []
        await recapSteps(ask, page, ears, standIn: recapStandIn, prompts: { prompts }, configure: { $0(&settings) })

        prompts = []
        await screenSteps(ask, page, ears, prompts: { prompts }, advance: { clock += $0 }, configure: { $0(&settings) })

        prompts = []
        await liveSteps(ask, page, ears, prompts: { prompts }, advance: { clock += $0 }, configure: { $0(&settings) })   // last: it ends with quit

        print(failures == 0 ? "ask-flow-check: all ok" : "ask-flow-check: \(failures) FAILED")
        return failures == 0
    }

    static func name(of h: Hearing) -> String { h == .caller ? "the caller only" : "the caller and me" }

    static func settle(_ seconds: Double = 0.2) async { try? await Task.sleep(for: .seconds(seconds)) }

    /// Until an answer or error card shows and Claude's stream has gone quiet (10 s at most).
    static func waitForAnswer(_ ask: AskController, _ page: StandInPage) async {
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
