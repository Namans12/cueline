import Foundation
import PresenterCore

/// A request that is not a caller's question: for now, a chip's one-tap prompt. A tap while listening stops and sends
/// now; a tap on an answer card sends a new Ask on the words already heard, without listening again. With Keep
/// listening running, a tap on an answer card sends the window of what was heard last (AskController+Live.swift).
extension AskController {
    func requestPreset(_ preset: AskPreset) {
        guard available, shown == nil else { return }   // a plugin card has no call to work from
        let listening: Bool
        switch flow.state {
        case .listening: listening = true
        case .answer, .error: listening = false
        case .idle, .thinking: return
        }
        let window = syncLive()
        request = .preset(preset)
        // New words in the window are kept with this Ask; with none it works on the last words heard, kept once already.
        reusesHeard = window.map { $0.isEmpty } ?? !listening
        liveHeard = window
        event(.requested(now(), earlier: heard.hasWords || !lastHeard.isEmpty || !memory.exchanges.isEmpty || window?.isEmpty == false))
        liveHeard = nil
        if case .error = flow.state { request = nil; return }   // nothing to work from: the error card says so, nothing was sent
        if !listening, case .thinking = flow.state { startKeepListening() }   // the call's first Ask was this chip
    }
}
