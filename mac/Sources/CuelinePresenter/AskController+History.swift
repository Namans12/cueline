import Foundation
import PresenterCore

/// Paging back through this call's answers. Showing an old answer only changes the card: nothing is sent to the
/// assistant and nothing goes into memory or history again.
extension AskController {
    /// The answer card's state for the page: a plugin card, an old answer chosen by paging, or the live answer. A whole
    /// answer (and an old one) carries `history: {index, count}` so the page can draw the pager.
    func answerCard() -> [String: Any] {
        if let text = shown { return ["state": "answer", "answer": text] }
        // A card opened only to type a question (AskController+Type.swift): no question, no answer, just the field.
        if questionCard { return ["state": "answer", "typeCard": true, "input": typing] }
        var a: [String: Any]
        if let e = history.shown, let at = history.viewing {
            a = ["state": "answer", "question": e.question, "answer": e.answer, "history": ["index": at, "count": history.count]]
            if e.recap { a["recap"] = true }   // the page leaves the chips off the recap
        } else {
            a = ["state": "answer", "question": question, "answer": answer.text]
            if recorded, history.count > 0 { a["history"] = ["index": history.count - 1, "count": history.count] }
        }
        if typing { a["input"] = true }   // the follow-up field is open on this card
        return a
    }

    /// An answer is still arriving: it is not in history yet, and paging away would hide it (nor is the card that holds only
    /// the follow-up field one: no Ask is running for it).
    var streaming: Bool {
        if case .answer = flow.state { return shown == nil && !questionCard && history.viewing == nil && !recorded }
        return false
    }

    /// The page's Left or Right on an answer card (`askOlder` and `askNewer`, or the pager's clicks): one entry older
    /// (`dir` below 0) or newer. It stops at either end and never closes the card. Only an answer card pages.
    func pageHistory(_ dir: Int) {
        guard available, case .answer = flow.state, shown == nil, !questionCard, !streaming else { return }
        guard history.page(dir) else { return }
        // The recap card takes no typed follow-up (see `openTyping`): a field opened on an older card closes on it.
        if history.shown?.recap == true, typing { closeTyping(closeBlank: false); return }
        render()
    }

    /// The Show last answer key. With an answer card up it steps one older, like Left. Otherwise it opens the newest
    /// answer, over a plugin card, an error card or a card that holds only the follow-up field, and does nothing when there is no history, or while Ask listens
    /// or thinks or an answer is still arriving.
    func historyKey() {
        guard available, !recapping else { return }
        switch flow.state {
        case .listening, .thinking: return
        case .answer where shown == nil && !questionCard:
            pageHistory(-1)
        case .idle, .answer, .error:
            guard history.openNewest() else { return }
            closeTyping(closeBlank: false)   // over a card that held only the field, the answer takes its place
            questionCard = false
            shown = nil
            event(.show)
        }
    }
}
