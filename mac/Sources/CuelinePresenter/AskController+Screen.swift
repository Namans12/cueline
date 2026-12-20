import Foundation
import PresenterCore

/// A picture being taken: the result is read once, when the Ask is sent.
typealias ScreenJob = Task<Result<ScreenShot, ScreenFailure>, Never>

/// Ask about my screen (plan ruling R5). The screen key does what the Ask key does, and the press that starts listening
/// also takes one picture of the screen under the mouse, in the background, so the caller's first words are not missed.
/// The next press (either key), or a chip on the listening card, sends it with the words heard. A listen that is
/// cancelled, closed or restarted drops it. A typed follow-up or a chip on an answer card never carries a picture.
/// If no picture could be taken, the Ask is not sent: the error card says so.
extension AskController {
    /// The switch is on and the assistant can take a picture.
    var screenAllowed: Bool { settings().screenKeyOn }

    /// The screen key coming up (its key down is the Ask key's `keyDown`, which also notes when the press began). A
    /// press that starts or ends a listen takes the picture when `ScreenAsk.capturesOnPress` says so.
    func screenKeyUp() {
        guard available, keys.up() else { return }
        let t = now()
        if ScreenAsk.capturesOnPress(screenKey: true, state: flow.state, hasShot: screenTask != nil, held: t - pressedAt) {
            guard screenAllowed else {
                page.setStatus(settings().askIncludeScreen ? ScreenAsk.antigravityNote : "Ask can include my screen is off. Turn it on in Settings.",
                               clearAfter: 5)
                return
            }
            // No permission: say so now, instead of listening for a question that could not go with its picture.
            guard screenGranted() else { event(.screenFailed(ScreenAsk.failureText)); return }
            // Keep listening sends at once from any state but listening: the picture is taken now, and the Ask waits for it.
            if case .listening = flow.state { startScreen() } else if liveOn, syncLive()?.isEmpty == false { startScreen() } else { screenArmed = true }
        }
        pressed(.keyUp(t))
        screenArmed = false
    }

    /// Starts taking the picture for the listen now going. A failure while still listening ends it at once with the
    /// error card; one that comes after the send is handled where the picture is read (`AskController.start`).
    func startScreen() {
        screenSeq += 1
        let mine = screenSeq
        let grab = screenGrabber
        let job = ScreenJob { await grab() }
        screenTask = job
        Task { [weak self] in
            let result = await job.value
            guard case .failure = result, let self, self.screenSeq == mine, self.screenTask != nil,
                  case .listening = self.flow.state else { return }
            self.event(.screenFailed(ScreenAsk.failureText))
        }
    }

    /// The picture is not wanted any more (the listen ended with no send, or another began). Never sent, never kept.
    func dropScreen() {
        screenSeq += 1
        screenTask?.cancel()
        screenTask = nil
        screenArmed = false
    }

    /// At `send()`: the picture the listen took goes with this Ask, if the switch is still on and the assistant can
    /// take it. Otherwise the Ask goes out as an ordinary one and the pill says why.
    func takeScreen() -> ScreenJob? {
        guard let job = screenTask else { return nil }
        screenTask = nil
        let s = settings()
        switch ScreenAsk.use(enabled: s.askIncludeScreen, assistant: s.askAssistant) {
        case .use:
            return job
        case .drop(let note):
            job.cancel()
            page.setStatus(note, clearAfter: 6)
            return nil
        }
    }
}
