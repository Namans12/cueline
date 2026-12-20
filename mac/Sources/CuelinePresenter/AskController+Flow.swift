import Foundation
import PresenterCore

/// How AskController turns key presses and flow events into effects: it feeds `AskFlow`, carries out what it decides,
/// and runs the one-second clock.
extension AskController {
    // MARK: input

    func keyDown() {
        guard available, !recapRefuses(), keys.down(at: now()) else { return }
        pressedAt = now()
        event(.keyDown(now()))
    }

    func keyUp() {
        guard available, keys.up() else { return }
        pressed(.keyUp(now()))
    }

    // MARK: the flow

    /// `resume`: false to close a card without giving back what it paused (a new script loading under the field-only card).
    func event(_ e: AskFlow.Event, resume: Bool = true) {
        perform(flow.handle(e, playbackWasRunning: resume && playback.wasRunning))
        switch flow.state {
        case .idle:
            dropScreen()
            playback.end()
            endAnswer()
            shown = nil
            request = nil
            reusesHeard = false
            history.stopViewing()
            recorded = false
            ticker?.cancel(); ticker = nil
        case .listening:
            endAnswer()
            shown = nil
            history.stopViewing()
            recorded = false
            startTicker()
        case .thinking:
            startTicker()
        case .answer, .error:
            dropScreen()   // a picture is for the listen that took it: a card or an error never keeps it
            startTicker()
        }
        // The field lives only on an answer card: any other state (a send, a new Ask, a close) ends typing.
        if flow.state != .answer {
            questionCard = false
            if typing { typing = false; page.endTyping() }
        }
        render()
    }

    func perform(_ effects: [AskFlow.Effect]) {
        for effect in effects {
            switch effect {
            case .pausePlayback: if playback.pause() != nil { voice.pauseForAsk() }
            case .resumePlayback: if playback.resume() != nil { voice.resumeForAsk() }
            case .startListening: startListening()
            case .stopListening: stopListen()
            case .keepListening: keepListeningOn()
            case .send: send()
            case .cancelAnswer: endAnswer()
            case .note(let text): show(note: text)
            }
        }
    }

    /// Stops the listen and keeps what it heard (the last words heard in this call, for a chip).
    func stopListen() {
        listenSession += 1
        heard = ears.stop()
        if heard.hasWords { lastHeard = heard.text }
    }

    /// Stops any assistant still running for an earlier or closed question; its events are dropped.
    func endAnswer() {
        runner.cancel()
        answer.drop()
        waitingForContext = nil
        contextTimeout?.cancel(); contextTimeout = nil
    }

    private func startTicker() {
        guard ticker == nil else { return }
        ticker = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                guard !Task.isCancelled, let self else { return }
                self.event(.tick(self.now()))
                self.typingTick()
            }
        }
    }
}
