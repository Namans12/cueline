import Foundation
import PresenterCore

/// Cards that are not an answer to Ask: the plugin's show_on_strip card, and closing any card from outside.
extension AskController {
    /// A card from Claude Code (the plugin's show_on_strip): an answer card with no question, closed like any card.
    /// Refused while Ask listens or thinks; it replaces an answer or error card. Nil when shown, else why not.
    func show(text: String) -> String? {
        guard available else { return "Showing text on the strip needs macOS 26 or later." }
        if case .listening = flow.state { return PluginTool.busy }
        if case .thinking = flow.state { return PluginTool.busy }
        if recapping { return Self.recapBusy }   // the recap's card is up and its answer is on the way
        put(text: text)
        return nil
    }

    /// Puts a plain card (no question, no chips) on the strip, in place of any card. The caller has checked that Ask is
    /// not listening or thinking (`event(.show)` does nothing then).
    func put(text: String) {
        endAnswer()   // an answer still streaming in must not write over it
        closeTyping(closeBlank: false)   // this card replaces the card the field was on
        questionCard = false
        history.stopViewing()
        recorded = false
        shown = text
        event(.show)
    }

    /// Closes a card that is showing (an answer, an error or a plugin card) exactly as its close x does: what the
    /// card paused resumes, and the page is told the card is gone. Does nothing in any other state.
    func closeCard() {
        switch flow.state {
        case .answer, .error: event(.close)
        case .idle, .listening, .thinking: break
        }
    }
}
