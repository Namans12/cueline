import Foundation
import PresenterCore

/// --ask-flow-check, step 17: Keep listening (plan ruling R6) with the stand-in ears. The first Ask listens as ever and
/// then the listener carries on; the call transcript fills; one press sends the window at once; chips and a typed
/// follow-up send it too; failures are retried and then given up; End Call sends the transcript; a new script, the switch
/// and quit stop it. It runs last, because it ends with quit.
extension AskFlowCheck {
    static func liveSteps(_ ask: AskController, _ page: StandInPage, _ ears: StandInEars, prompts: () -> [String],
                          configure: ((inout PresenterSettings) -> Void) -> Void) async {
        func finishRecap() async {
            let start = Date()
            while ask.recapping, Date().timeIntervalSince(start) < 10 { await settle(0.1) }
            await settle(0.2)
        }
        func waitUntil(_ ok: () -> Bool, _ seconds: Double = 3) async {
            let start = Date()
            while !ok(), Date().timeIntervalSince(start) < seconds { await settle(0.05) }
        }
        // Words, then a few seconds before the presenter acts, as on a real call (the window leaves out lines that began
        // more than 3 s before the previous Ask).
        func hear(_ words: String, _ who: Speaker = .them) { ears.hear(who, words); ears.wait(5) }
        func firstAsk(_ words: String) async {
            ask.handle(["type": "askPress"])
            await settle()
            hear(words)
            ask.handle(["type": "askPress"])
            await waitForAnswer(ask, page)
        }
        ask.live.waitScale = 0.01   // retries in hundredths of their real waits

        print("== 17. Keep listening: the first Ask listens, then the listener carries on; one press sends the last 90 s at once")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        configure { $0.askKeepListening = true; $0.askHearing = .callerAndMe }
        ask.keepListeningSwitched(true)
        await settle()
        expect(!ask.liveOn && !ears.live && !page.lastLive, "turning the switch on starts nothing by itself")
        let starts = ears.starts
        await firstAsk("What does the kettle cost?")
        expect(ears.starts == starts + 1 && ears.listening && ears.live && ask.liveOn, "the first Ask listened, and its listener carries on")
        expect(prompts().last?.contains("Heard on the call:\nThem: What does the kettle cost?\n") == true && page.lastAsk.hasPrefix("answer"),
               "the first Ask was answered as ever")
        expect(page.lastLive, "the hear pill has the live dot")
        page.click("askClose")
        await settle()
        expect(page.lastAsk == "idle (live)" && page.playing, "the card closes, the strip plays, the dot stays")
        ears.wait(20)
        ears.hear(.them, "And when does it ship?")
        hear("Good question", .me)
        let cards = page.listeningCards, sent = prompts().count
        ask.handle(["type": "askPress"])
        expect(ask.state != .idle && page.lastAsk == "thinking (live)" && page.listeningCards == cards && !page.playing,
               "one press: straight to thinking, no listening card, the strip paused")
        await waitForAnswer(ask, page)
        let window = prompts().last ?? ""
        expect(prompts().count == sent + 1 && window.contains("Heard on the call:\nThem: And when does it ship?\nMe: Good question\n"),
               "the window was sent")
        expect(!window.contains("Heard on the call:\nThem: What does the kettle cost?"),
               "the question the first Ask answered is not in the window (it began before the previous Ask)")
        expect(window.contains("Earlier in this call:\nQ: What does the kettle cost?"), "it is in the call's memory instead")
        expect(page.lastAsk.contains("question=\"And when does it ship?\"") && ears.starts == starts + 1, "the caller's line is the question; the listener never restarted")
        let text = ears.callText(budget: RecapPrompt.transcriptLimit)
        expect(ears.callHasWords && text.hasPrefix("Them: What does the kettle cost? And when does it ship?\nMe: Good question"),
               "the call transcript fills (a speaker's lines on either side of an Ask read as one)")
        page.click("askClose")
        await settle()

        print("== 17b. Nothing new in the last 90 s sends nothing; a cut chunk still counts; the hear pill switches while live")
        ears.wait(100)
        let before = prompts().count
        ask.handle(["type": "askPress"])
        await settle()
        expect(prompts().count == before && ask.state == .idle && page.status == AskWindow.nothingHeard, "the pill says Nothing heard in the last 90 s")
        ears.hear(.them, "The budget is ten thousand.")
        ears.rotate()
        hear("My private aside", .me)
        page.click("hear")
        await settle()
        expect(!ears.callText(budget: .max).contains("private aside") && ears.live, "the caller icon forgets the microphone's words, and listening goes on")
        ears.hear(.me, "not heard now")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        expect(prompts().last?.contains("Heard on the call:\nThem: The budget is ten thousand.\n") == true && prompts().last?.contains("Me:") == false,
               "a line from an archived chunk is in the window; no Me words")
        page.click("hear")
        await settle()
        expect(ears.micOpen && ears.live, "the mic icon opens the microphone again, still keep listening")

        print("== 17c. A chip and a typed follow-up on the answer card send the window too")
        ears.wait(30)
        hear("Is there a discount for schools?")
        page.click("askPreset", preset: "check")
        await waitForAnswer(ask, page)
        expect(prompts().last?.contains("Heard on the call:\nThem: Is there a discount for schools?\n\nAsked for: \(AskPreset.check.instruction)\n") == true
               && page.lastAsk.contains("question=\"Fact check\""), "the chip sent the new words with its instruction")
        expect(ask.memory.exchanges.last?.heard == "Them: Is there a discount for schools?", "and memory keeps them with it")
        ears.wait(30)
        hear("We need it by Friday.")
        page.click("askType")
        await settle()
        page.type("Can we do Friday?")
        await waitForAnswer(ask, page)
        expect(prompts().last?.contains("Heard on the call:\nThem: We need it by Friday.\n\nAsked for: Can we do Friday?\n") == true,
               "the typed follow-up sent the window with the question")
        page.click("askClose")
        await settle()

        print("== 17d. A page restart leaves it on; a session failure is retried; too many failures stop it with a note")
        ask.pageRestarted()
        await settle()
        expect(ask.liveOn && ears.live && ears.listening, "the page restarting does not stop keep listening")
        let liveStarts = ears.liveStarts
        ears.failSession()
        await waitUntil { ears.liveStarts > liveStarts && ears.live }
        expect(ears.liveStarts == liveStarts + 1 && ears.live && ask.liveOn && ears.callHasWords, "it started again, with the words kept")
        ears.failLiveStarts = 100
        ears.failSession()
        await waitUntil({ !ask.liveOn }, 5)
        await settle(0.5)
        expect(!ask.liveOn && !ears.live && page.status == LiveListening.stoppedNote && !page.lastLive,
               "after the retries it stops, says Keep listening stopped, and the dot goes")
        let tries = ears.liveStarts - liveStarts - 1
        expect(tries >= 1 && tries < LiveListening.maxQuickFailures, "it tried a bounded number of times (\(tries)), and no more after it stopped")
        ears.failLiveStarts = 0
        let cardsBefore = page.listeningCards
        await firstAsk("Can you hear me again?")
        expect(page.listeningCards > cardsBefore && ears.live && ask.liveOn, "the next Ask listens as a first Ask and starts it again")
        page.click("askClose")
        await settle()

        print("== 17e. End Call sends the transcript (at most 40,000 characters) and stops listening; the words go once the recap is in")
        expect(ask.canEndCall, "End Call is on")
        ask.endCall()
        await settle()
        expect(!ask.liveOn && !ears.live && !page.lastLive, "End Call stops listening")
        let recap = prompts().last ?? ""
        expect(recap.contains("Call text, oldest first:\nThem: What does the kettle cost? And when does it ship? The budget is ten thousand.")
               && recap.contains("We need it by Friday.") && !recap.contains("Me: Good question\nWhat the presenter"),
               "the recap prompt has the call transcript (without the microphone's words, which the caller icon forgot)")
        await finishRecap()
        expect(page.lastAsk.hasPrefix("answer question=\"Recap\"") && !ears.callHasWords && ask.callLog.isEmpty, "the recap is in and the call's words are gone")
        page.click("askClose")
        await settle()

        print("== 17f. With only keep listening's words (no answered Ask) End Call is on; a new script and the switch stop it")
        await firstAsk("Shall we start?")
        page.click("askClose")
        await settle()
        hear("Let us talk about pricing.")
        ask.handle(["type": "askPress"])
        page.click("askCancel")   // the Ask is cancelled while thinking: nothing answered from this window
        await settle()
        ask.callLog.clear()
        expect(ask.liveOn && ears.callHasWords && ask.canEndCall, "End Call is on with words heard and no answered Ask")
        ask.scriptLoaded()
        await settle()
        expect(!ask.liveOn && !ears.live && !ears.callHasWords && !ask.canEndCall, "a new script stops it and forgets the call's words")
        await firstAsk("Hello again")
        expect(ask.liveOn, "on again for the new call")
        page.click("askClose")
        await settle()
        configure { $0.askKeepListening = false }
        ask.keepListeningSwitched(false)
        await settle()
        expect(!ask.liveOn && !ears.live && ears.callHasWords && !page.lastLive, "the switch off stops it; the words stay for the recap")
        let classic = page.listeningCards
        ask.handle(["type": "askPress"])
        await settle()
        expect(page.listeningCards == classic + 1, "with the switch off a press listens as ever")
        page.click("askCancel")
        await settle()

        print("== 17g. Quit stops it and forgets the words")
        configure { $0.askKeepListening = true }
        await firstAsk("One last thing")
        page.click("askClose")
        await settle()
        expect(ask.liveOn && ears.live, "on")
        ask.quit()
        expect(!ears.live && !ears.listening && !ears.callHasWords, "quit stops listening and the call's words are gone")
    }
}
