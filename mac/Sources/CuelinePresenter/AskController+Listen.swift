import Foundation
import PresenterCore

/// Listening to the call for a question, and what the listening card says while it does.
extension AskController {
    func startListening() {
        listenSession += 1
        let session = listenSession
        let screen = screenArmed   // the screen key began this press
        dropScreen()               // a picture from an earlier listen is not this one's
        if screen { startScreen() }
        note = ""
        heardCallSent = false
        heard = AskTranscript()
        request = nil
        reusesHeard = false
        let s = settings()
        Task { [weak self] in
            guard let self else { return }
            let locale = await self.locale(s)
            // Stopped (or started again) while the language was looked up: never start a listener nobody will stop.
            guard session == self.listenSession, case .listening = self.flow.state else { return }
            await self.ears.start(hearing: self.settings().askHearing, locale: locale)
        }
    }

    func heardUpdate(_ t: AskTranscript) {
        guard case .listening = flow.state else { return }
        heard = t
        event(.sendable(t.hasWords))
        if t.heardCall, !heardCallSent {
            heardCallSent = true
            event(.heardCall)
        }
    }

    /// A note goes on the listening card; with no card it shows in the strip's pill for a few seconds.
    func show(note text: String) {
        if case .listening = flow.state {
            note = text
            render()
        } else if case .idle = flow.state {
            page.setStatus(text, clearAfter: 5)
        } else if text == AskWindow.nothingHeard {
            page.setStatus(text, clearAfter: 5)   // keep listening: a press on a card with nothing new heard says so
        }
    }
}
