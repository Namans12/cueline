import Foundation
import PresenterCore

/// A request that is not a caller's question: for now, a chip's one-tap prompt. A tap while listening stops and sends
/// now; a tap on an answer card sends a new Ask on the words already heard, without listening again.
extension AskController {
    func requestPreset(_ preset: AskPreset) {
        guard available, shown == nil else { return }   // a plugin card has no call to work from
        let listening: Bool
        switch flow.state {
        case .listening: listening = true
        case .answer, .error: listening = false
        case .idle, .thinking: return
        }
        request = .preset(preset)
        reusesHeard = !listening
        event(.requested(now(), earlier: heard.hasWords || !lastHeard.isEmpty || !memory.exchanges.isEmpty))
        if case .error = flow.state { request = nil }   // nothing to work from: the error card says so, nothing was sent
    }
}
