import Foundation
import PresenterCore

/// --ask-flow-check, step 14: the typed follow-up (plan ruling R3), with the stand-in page's keyboard standing in for
/// the strip becoming key. `prompts` reads the prompts sent so far; `advance` moves the check's clock.
extension AskFlowCheck {
    static func typingSteps(_ ask: AskController, _ page: StandInPage, _ ears: StandInEars,
                            prompts: () -> [String], advance: (Double) -> Void) async {
        print("== 14. Typed follow-up: the Type chip opens the field; Return sends a new Ask with memory and the last words heard")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "What does the kettle cost?")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        let started = ears.starts, historyBefore = ask.history.count, sent = prompts().count
        page.click("askType")
        await settle()
        expect(page.keyboard && page.lastInput && ask.state == .answer && page.typingBegun == 1, "the strip takes the keyboard and the field shows on the answer card")
        page.typeKey("p")
        page.type("   ")
        await settle()
        expect(page.keyboard && prompts().count == sent, "Return in an empty field sends nothing and the field stays open")
        page.type("And is there a student discount?")
        await waitForAnswer(ask, page)
        let p = prompts().last ?? ""
        expect(!page.keyboard && page.typingEnded == 1, "Return gives the keyboard back once")
        expect(prompts().count == sent + 1 && p.hasSuffix("\nHeard on the call:\nThem: What does the kettle cost?\n\nAsked for: And is there a student discount?\n")
               && p.contains("Earlier in this call:\nQ: What does the kettle cost?\n"),
               "one prompt, with the last words heard, the earlier exchange and the typed text as the Asked for line")
        expect(ears.starts == started && !ears.listening, "a typed follow-up does not listen")
        expect(page.lastAsk.contains("question=\"And is there a student discount?\"") && !page.lastInput, "the answer replaces the card, with the typed text as its question line")
        expect(ask.history.count == historyBefore + 1 && ask.memory.exchanges.last?.question == "And is there a student discount?"
               && ask.memory.exchanges.last?.heard == "", "history count +1, and memory keeps the question without the reused words")

        print("== 14b. The key opens the field on the card; a long question is cut on the card and kept whole in memory")
        let long = "Can you compare the kettle with the model we sold last year, including the price, the warranty, the colours, and the delivery times in each region?"
        ask.openTyping()
        await settle()
        expect(page.keyboard && page.lastInput, "the Type a follow-up key opens the field on the answer card")
        page.type(long)
        await waitForAnswer(ask, page)
        expect(page.lastAsk.contains("question=\"\(AskRequest.typed(long).label)\"") && AskRequest.typed(long).label.hasSuffix("\u{2026}")
               && AskRequest.typed(long).label.count <= 80, "the question line is cut to about 80 characters with an ellipsis")
        expect(ask.memory.exchanges.last?.question == long && prompts().last?.contains("Asked for: \(long)\n") == true, "memory and the prompt have all of it")

        print("== 14c. Escape, 30 s with no key, a click into another app and a new Ask each close the field")
        page.click("askType")
        await settle()
        page.typeKey("Escape")
        await settle()
        expect(!page.keyboard && !page.lastInput && ask.state == .answer, "Escape closes the field and the answer stays up")
        page.click("askType")
        await settle()
        advance(29)
        ask.typingTick()
        page.typeKey("x")
        advance(20)
        ask.typingTick()
        expect(page.keyboard, "29 s, then a key, then 20 s: still open (a key resets the 30 s)")
        advance(11)
        ask.typingTick()
        await settle()
        expect(!page.keyboard && !page.lastInput && ask.state == .answer, "30 s with no key closes the field")
        page.click("askType")
        await settle()
        ask.closeTyping()   // what AppDelegate.windowDidResignKey does when the user clicks into another app
        await settle()
        expect(!page.keyboard && ask.state == .answer, "losing key (a click in another app) closes the field and leaves the card")
        page.click("askType")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        expect(!page.keyboard && ears.listening && page.lastAsk.hasPrefix("listening"), "a new Ask press closes the field and listens")
        ask.openTyping()
        await settle()
        expect(!page.keyboard && ears.listening, "the key does nothing while Ask listens")
        page.click("askCancel")
        await settle()

        print("== 14d. From idle the key opens a card that holds only the field; Escape closes it and gives the strip back")
        page.set(mode: "steady", playing: true)
        ask.openTyping()
        await settle()
        expect(page.keyboard && page.lastAsk == "answer (type card) input" && !page.playing, "the Ask a question card, with the strip paused")
        page.typeKey("Escape")
        await settle()
        expect(!page.keyboard && ask.state == .idle && page.lastAsk == "idle" && page.playing, "Escape closes the card and the strip plays again")
        let fromIdle = ask.history.count
        ask.openTyping()
        await settle()
        page.type("What is the warranty?")
        await waitForAnswer(ask, page)
        expect(prompts().last?.hasSuffix("\nHeard on the call:\n\(AskPrompt.nothingNew)\n\nAsked for: What is the warranty?\n") == true,
               "a question typed from idle sends no heard words: the heard section says nothing new was heard")
        expect(page.lastAsk.contains("question=\"What is the warranty?\"") && ask.history.count == fromIdle + 1, "it is answered and lands in history")
        ask.openTyping()
        await settle()
        page.type("And the delivery time?")
        await waitForAnswer(ask, page)
        expect(prompts().last?.hasSuffix("\nHeard on the call:\nThem: What does the kettle cost?\n\nAsked for: And the delivery time?\n") == true,
               "a follow-up typed on an answer card still sends the last words heard")
        page.click("askClose")
        await settle()

        print("== 14e. A hidden strip cannot be typed into; a new script closes the field and its card")
        page.visible = false
        ask.openTyping()
        await settle()
        expect(ask.state == .idle && !page.keyboard, "with the strip hidden the key does nothing")
        page.visible = true
        ask.openTyping()
        await settle()
        ask.closeTyping(hiding: true)   // what Show or hide does before it hides the strip
        await settle()
        expect(!page.keyboard && page.hiddenOnEnd && ask.state == .idle, "hiding closes the field without putting the strip back first")
        page.set(mode: "steady", playing: true)
        ask.openTyping()
        await settle()
        expect(!page.playing, "the field-only card paused the strip")
        page.calls = []
        ask.scriptLoaded()
        await settle()
        expect(ask.state == .idle && !page.keyboard && page.lastAsk == "idle" && !page.hiddenOnEnd, "loading a script closes the field and the card that held it")
        expect(!page.playing && !page.calls.contains("play"), "and the new script does not start playing by itself")
        expect(page.typingBegun == page.typingEnded, "every time the strip took the keyboard it gave it back")
    }
}
