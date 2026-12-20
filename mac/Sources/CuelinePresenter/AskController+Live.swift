import Foundation
import PresenterCore

/// Keep listening during a call (plan ruling R6). Off by default. With the switch on, the listen that sends the call's
/// first Ask (or a chip, the first time) carries on until the switch is turned off, End Call, a new script or quit. From
/// then on one press of the Ask key sends at once the last 90 s heard (`AskWindow`), with no listening card, and chips
/// and a typed follow-up on an answer card send that window too. The words stay in memory on this Mac; they leave it only
/// when the presenter asks, uses a prompt, or chooses End Call (the recap gets the last 40,000 characters).
extension AskController {
    /// The switch is on and Ask works here.
    var keepListening: Bool { available && settings().askKeepListening }

    /// Keep listening runs for this call (also while it is being started again after a wake or a failure: the words
    /// already heard are still there to send).
    var liveOn: Bool { live.engaged }

    func wireLive() {
        ears.onLiveFailed = { [weak self] in
            guard let self else { return }
            self.live.send(.sessionFailed(self.live.now()))
        }
        live.startListener = { [weak self] in
            guard let self else { return false }
            let s = self.settings()
            let locale = await self.locale(s)
            guard self.live.engaged else { return false }   // stopped while the language was looked up
            return await self.ears.startLive(hearing: self.settings().askHearing, locale: locale)
        }
        live.stopListener = { [weak self] in self?.ears.stopLive() }
        live.note = { [weak self] in self?.page.setStatus($0, clearAfter: 8) }
        live.changed = { [weak self] in
            guard let self else { return }
            self.render()
            self.onLiveChange(self.liveOn)
        }
    }

    /// Before a press, a chip or a typed follow-up: tells the flow whether keep listening runs and whether its window
    /// has words, and gives that window (nil when keep listening is not running).
    @discardableResult func syncLive() -> String? {
        flow.keepOnSend = keepListening
        let window = liveOn ? ears.recent() : nil
        flow.setLive(on: window != nil, hasWords: window?.isEmpty == false)
        return window
    }

    /// The press of the Ask key or pill, or the screen key, with keep listening's window ready for `send()`.
    func pressed(_ e: AskFlow.Event) {
        liveHeard = syncLive()
        event(e)
        liveHeard = nil
    }

    /// The `.keepListening` effect: the listen that sent this Ask carries on for the rest of the call.
    func keepListeningOn() {
        if heard.hasWords { lastHeard = heard.text }
        live.send(.adopted(ok: ears.goLive(), live.now()))
    }

    /// A chip on an answer card was the call's first Ask with the switch on: listening starts now, for the rest of the call.
    func startKeepListening() {
        guard keepListening, !liveOn else { return }
        live.send(.start(live.now()))
    }

    /// The switch was turned on or off in Settings. Off stops listening; what was heard stays for the recap until the call
    /// ends. On starts nothing by itself: the next Ask does.
    func keepListeningSwitched(_ on: Bool) {
        if !on { live.send(.stop) }
        render()
    }

    /// End Call, a new script or quit: listening stops and the call's words are forgotten.
    func endKeepListening(clear: Bool = true) {
        live.send(.stop)
        if clear { ears.clearCall() }
    }
}
