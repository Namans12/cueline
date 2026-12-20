import Foundation
import PresenterCore

/// Typing a follow-up on the strip (plan ruling R3). The field opens from the Type chip on an answer card, or with the
/// Type a follow-up key, which from idle opens a card that holds only the field. Return sends the text as a new Ask
/// (no listening) with the call's memory and the last words heard, and its answer replaces the card. Escape, the
/// card's x, 30 s with no key, a click into another app, hiding the strip or a new script closes it, and the strip
/// gives the keyboard back.
extension AskController {
    /// Seconds with no key in the field before it closes by itself, so a forgotten field never keeps the keyboard.
    static let typingIdleLimit = 30.0

    /// The Type chip or the Type a follow-up key. On an answer card the field opens there. From idle, an error card or
    /// a plugin card, a card that holds only the field opens in its place (pausing what runs, as any card does).
    /// Nothing while Ask listens or thinks, or while the strip is hidden.
    func openTyping() {
        // Not while the recap is written, and not on the recap card: a question typed there would start a new call from a
        // card that looks like part of this one.
        guard available, !recapping, history.shown?.recap != true else { return }
        let onAnswer: Bool
        switch flow.state {
        case .listening, .thinking: return
        case .answer where shown == nil: onAnswer = true
        case .idle, .answer, .error: onAnswer = false
        }
        guard page.beginTyping() else { return }
        typing = true
        typedAt = now()
        if onAnswer { render(); return }
        shown = nil
        history.stopViewing()
        recorded = false
        questionCard = true
        event(.typeCard)
    }

    /// Return in the field. An empty field does nothing and stays open. Otherwise the field closes and the text goes
    /// as a new Ask, like a chip on the card: the last words heard and the call's memory go with it, the question line
    /// shows the text (cut for the card), memory keeps all of it, and its answer goes into history. A question typed
    /// on the field-only card (opened from idle) goes with memory but no heard words: it is not about what was said last.
    func sendTyped(_ raw: String) {
        guard available, typing, let req = AskRequest.typedQuestion(raw) else { return }
        guard history.shown?.recap != true else { closeTyping(closeBlank: false); return }   // never from the recap card
        typing = false
        page.endTyping()
        typedFromIdle = questionCard   // a question asked from idle is not about the last words heard (ruling M1)
        questionCard = false
        request = req
        // Keep listening: a follow-up on an answer card goes with the window of what was heard since. Otherwise nothing
        // new is heard, so memory does not keep the last words a second time.
        let window = typedFromIdle ? nil : syncLive()
        reusesHeard = window?.isEmpty ?? true
        liveHeard = window
        event(.typed(now()))
        liveHeard = nil
    }

    /// Closes the field and gives the keyboard back: Escape, the idle limit, a click into another app, hiding the strip
    /// or a new script. A card that held only the field closes with it (`closeBlank`); an answer card stays up.
    /// `hiding`: the strip is hidden next (see `AskPage.endTyping`). `resume`: false when a new script is loading, so
    /// closing that card does not start the new script playing by itself.
    func closeTyping(closeBlank: Bool = true, hiding: Bool = false, resume: Bool = true) {
        guard typing else { return }
        typing = false
        page.endTyping(hiding: hiding)
        if closeBlank, questionCard, flow.state == .answer {
            event(.close, resume: resume)
            return
        }
        render()
    }

    /// The page saw a key in the field (it reports at most one a second).
    func typingActivity() {
        if typing { typedAt = now() }
    }

    /// Run with each tick of Ask's one-second clock, which runs while any card is up.
    func typingTick() {
        if typing, now() - typedAt >= Self.typingIdleLimit { closeTyping() }
    }
}
