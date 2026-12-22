import Foundation
import PresenterCore

/// --ask-flow-check, step 17: Keep listening (plan ruling R6) with the stand-in ears. The first Ask listens as ever and
/// then the listener carries on; the call transcript fills; one press sends the window at once; chips and a typed
/// follow-up send it too, and a press with their card up is a plain Ask; failures are retried and then given up; End Call
/// sends the transcript; the screen key sends at once with one picture; the caller icon forgets the microphone's words in
/// any state; a new script, the switch and quit stop it. It runs last, because it ends with quit.
extension AskFlowCheck {
    static func liveSteps(_ ask: AskController, _ page: StandInPage, _ ears: StandInEars, prompts: () -> [String],
                          advance: (Double) -> Void, configure: ((inout PresenterSettings) -> Void) -> Void) async {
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
        func plainPress(_ words: String, _ card: String) async {
            ears.wait(30)
            hear(words)
            ask.handle(["type": "askPress"])   // the card stays up: no askClose first
            await waitForAnswer(ask, page)
            let p = prompts().last ?? ""
            expect(p.contains("Heard on the call:\nThem: \(words)\n") && !p.contains("\nAsked for: ") && page.lastAsk.contains("question=\"\(words)\""),
                   "a press with the \(card) card up sends a plain Ask: the new words under their own question, no old instruction")
            expect(ask.memory.exchanges.last?.question == words && ask.memory.exchanges.last?.heard == "Them: \(words)"
                   && ask.callLog.entries.last?.heard == "Them: \(words)", "and the call's memory and log keep the press's words")
        }
        await plainPress("Does that include shipping?", "chip")
        ears.wait(30)
        hear("We need it by Friday.")
        page.click("askType")
        await settle()
        page.type("Can we do Friday?")
        await waitForAnswer(ask, page)
        expect(prompts().last?.contains("Heard on the call:\nThem: We need it by Friday.\n\nAsked for: Can we do Friday?\n") == true,
               "the typed follow-up sent the window with the question")
        await plainPress("And the warranty?", "typed answer")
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

        print("== 17g. The window moves on only when an Ask is answered: a failed or cancelled Ask's question goes again")
        configure { $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        await firstAsk("Are you there?")
        page.click("askClose")
        await settle()
        ears.wait(30)
        hear("Can you send the contract today?")
        ask.handle(["type": "askPress"])
        expect(page.lastAsk == "thinking (live)", "one press: thinking")
        ask.event(.tick(ask.now() + ask.flow.answerLimit + 1))   // as if no answer came in 30 s
        await settle()
        expect(page.lastAsk.hasPrefix("error note=\"No answer in 30 s\""), "the Ask failed (no answer in 30 s)")
        page.click("askClose")
        await settle()
        ears.wait(20)
        hear("Hello?")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        expect(prompts().last?.contains("Them: Can you send the contract today?") == true,
               "the next press sends the failed Ask's question again (the window did not move on)")
        page.click("askClose")
        await settle()
        ears.wait(30)
        hear("Which plan suits you?")
        ask.handle(["type": "askPress"])
        page.click("askCancel")   // cancelled while thinking
        await settle()
        ears.wait(20)
        hear("Still there?")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        let afterCancel = prompts().last ?? ""
        expect(afterCancel.contains("Them: Which plan suits you?") && !afterCancel.contains("Them: Can you send the contract today?"),
               "a cancelled Ask's question goes again too; the answered Ask's does not")
        ears.wait(20)
        ask.handle(["type": "askPress"])
        await settle()
        expect(page.status == AskWindow.nothingHeard && page.lastAsk.hasPrefix("answer"),
               "a press on the answer card with nothing new heard says Nothing heard in the last 90 s, and the card stays")
        page.click("askClose")
        await settle()

        print("== 17h. A stop while keep listening starts again wins: no audio runs with the dots off")
        await waitUntil { ask.live.hearing }
        ears.holdNextStart = true
        ears.failSession()
        await waitUntil { ears.startHeld }
        expect(ears.startHeld && ears.listening && ask.liveOn && page.lastLivePaused, "starting again; the dot is hollow (not hearing yet)")
        configure { $0.askKeepListening = false }
        ask.keepListeningSwitched(false)   // the switch is turned off while it starts
        ears.releaseStart()
        await settle()
        expect(!ears.listening && !ears.live && !ask.liveOn && !page.lastLive, "the stop wins: the listener is off, and so is the dot")

        configure { $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        await firstAsk("Back again")
        page.click("askClose")
        await settle()
        ears.holdNextStart = true
        ears.failSession()
        await waitUntil { ears.startHeld }
        ask.live.send(.lock)   // the screen locks while it starts
        ears.releaseStart()
        await settle()
        expect(!ears.listening && !ears.live && ask.liveOn && page.lastLivePaused, "a lock while it starts wins too: nothing heard, the dot hollow")
        ask.live.send(.unlock)
        await waitUntil { ears.live }
        await settle()
        expect(ears.listening && ears.live && ask.live.hearing && page.lastLive && !page.lastLivePaused, "unlocked: it starts again, the dot solid")
        ask.live.send(.switchedOut)
        await settle()
        ask.live.send(.unlock)   // the screen's unlock does not end another user's turn on the Mac
        await settle()
        expect(!ears.listening && ask.liveOn && page.lastLivePaused, "a user switch and a lock are held apart")
        ask.live.send(.switchedIn)
        await waitUntil { ears.live }
        await settle()
        expect(ears.live && ask.live.hearing, "switched back: it starts again")

        print("== 17i. A stop while it first starts wins; a start that comes up after a stop is torn down; a start that hangs is retried")
        ask.scriptLoaded()
        await settle()
        ears.holdNextStart = true
        ask.live.send(.start(ask.live.now()))   // a chip on an answer card starts it
        await waitUntil { ears.startHeld }
        ask.scriptLoaded()   // a new script while it starts
        ears.releaseStart()
        await settle()
        expect(!ears.listening && !ears.live && !ask.liveOn && !page.lastLive, "a new script while it starts: off, nothing heard")
        ears.holdNextStart = true
        ears.startIgnoresStop = true
        ask.live.send(.start(ask.live.now()))
        await waitUntil { ears.startHeld }
        ask.scriptLoaded()
        ears.releaseStart()
        await settle()
        expect(!ears.listening && !ears.live && !ask.liveOn, "a listener that came up after the stop is stopped at once")
        let hung = ears.liveStarts
        ask.live.startTimeout = 0.3
        ears.holdNextStart = true
        ask.live.send(.start(ask.live.now()))
        await waitUntil { ears.startHeld }
        await waitUntil({ ears.liveStarts > hung + 1 && ears.live }, 5)
        expect(ears.liveStarts > hung + 1 && ears.live && ask.live.hearing, "a start that never finishes times out and is tried again")
        ears.releaseStart()   // the hung start finishes late: it gives up, and the new listener runs on
        await settle()
        expect(ears.live && ears.listening && ask.live.hearing, "the late start changed nothing")
        ask.live.startTimeout = 20
        ask.scriptLoaded()
        await settle()

        print("== 17j. The switch turned off while a listening card is up: the 60 s limit ends the listen, and nothing carries on")
        configure { $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        ask.handle(["type": "askPress"])
        await settle()
        hear("Is the price final?")
        configure { $0.askKeepListening = false }
        ask.keepListeningSwitched(false)
        ask.event(.tick(ask.now() + AskFlow.listenLimit + 1))
        await waitForAnswer(ask, page)
        expect(!ears.listening && !ears.live && !ask.liveOn && !page.lastLive, "the listen stopped as ever; keep listening never began")
        page.click("askClose")
        await settle()

        print("== 17k. The screen key with keep listening running: one press takes one picture and sends it with the window; with nothing heard it takes none")
        var grabs = 0
        let shot = ScreenShot(data: Data([0xFF, 0xD8, 0xFF]) + Data(repeating: 0x55, count: 3000), mediaType: "image/jpeg", width: 1600, height: 1000)
        ask.screenGrabber = { grabs += 1; return .success(shot) }   // the stand-in grabber: a made-up picture, never the screen
        ask.screenGranted = { true }
        configure { $0.askIncludeScreen = true; $0.askAssistant = .claude; $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        await firstAsk("Shall we look at the chart?")
        page.click("askClose")
        await settle()
        ears.wait(30)
        hear("What does this chart show?")
        let screenCards = page.listeningCards, screenSent = prompts().count
        ask.keyDown(); advance(0.1); ask.screenKeyUp()
        await waitForAnswer(ask, page)
        expect(grabs == 1 && prompts().count == screenSent + 1 && page.listeningCards == screenCards
               && ask.runner.lastArguments.contains("--input-format") && ask.runner.lastInputSize > 4000
               && prompts().last?.contains("Heard on the call:\nThem: What does this chart show?\n") == true,
               "one press of the screen key: one picture, sent at once with the window, no listening card")
        expect(page.lastAsk.contains("question=\"\(ScreenAsk.label("What does this chart show?"))\""), "the card says it was a screen Ask")
        page.click("askClose")
        await settle()
        ears.wait(100)
        let noGrab = grabs, noSend = prompts().count
        ask.keyDown(); advance(0.1); ask.screenKeyUp()
        await settle()
        expect(grabs == noGrab && prompts().count == noSend && page.status == AskWindow.nothingHeard && ask.screenTask == nil,
               "nothing heard in the last 90 s: no picture is taken, nothing is sent, and the pill says so")
        configure { $0.askIncludeScreen = false }

        print("== 17l. The caller icon forgets the microphone's words also when keep listening is switched off or has given up")
        ask.scriptLoaded()
        await settle()
        configure { $0.askKeepListening = true; $0.askHearing = .callerAndMe }
        ask.keepListeningSwitched(true)
        await firstAsk("Can you see the figures?")
        page.click("askClose")
        await settle()
        hear("My private aside here", .me)
        hear("Please send the slides.")
        configure { $0.askKeepListening = false }
        ask.keepListeningSwitched(false)
        await settle()
        expect(!ears.live && ears.callText(budget: .max).contains("Me: My private aside here"), "switched off: the words stay for the recap, the microphone's too")
        ask.setHearing(.caller)
        expect(!ears.callText(budget: .max).contains("private aside") && ears.callText(budget: .max).contains("Please send the slides."),
               "the caller icon forgets the microphone's words while switched off, and keeps the caller's")
        ask.setHearing(.callerAndMe)
        configure { $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        await firstAsk("Are the numbers final?")
        page.click("askClose")
        await settle()
        hear("Another private aside", .me)
        ears.failLiveStarts = 100
        ears.failSession()
        await waitUntil({ !ask.liveOn }, 5)
        await settle(0.3)
        expect(!ask.liveOn && ears.callText(budget: .max).contains("Another private aside"), "given up: the words stay")
        ask.setHearing(.caller)
        ears.failLiveStarts = 0
        expect(!ears.callText(budget: .max).contains("private aside"), "the caller icon forgets them after keep listening gave up too")
        ask.endCall()
        await settle()
        let lastRecap = prompts().last ?? ""
        expect(lastRecap.contains("Call text, oldest first:") && lastRecap.contains("Please send the slides.") && !lastRecap.contains("private aside"),
               "End Call's recap has no word the microphone heard")
        await finishRecap()
        ask.pageHistory(-1)
        await settle()
        ask.openTyping()
        await settle()
        let fieldOpened = ask.typing
        ask.pageHistory(1)
        await settle()
        expect(fieldOpened && !ask.typing && page.lastAsk.contains("question=\"Recap\""),
               "a field opened on an older card closes when paging onto the recap card, so nothing is typed from it")
        page.click("askClose")
        await settle()
        ask.setHearing(.callerAndMe)

        print("== 17m. Quit stops it and forgets the words")
        configure { $0.askKeepListening = true }
        ask.keepListeningSwitched(true)
        await firstAsk("One last thing")
        page.click("askClose")
        await settle()
        expect(ask.liveOn && ears.live, "on")
        ask.quit()
        expect(!ears.live && !ears.listening && !ears.callHasWords, "quit stops listening and the call's words are gone")
    }
}
