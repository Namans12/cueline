import Foundation
import PresenterCore

/// A flow already listening since `t`, with playback paused by Ask.
private func listening(_ t: Double = 0) -> AskFlow {
    var f = AskFlow()
    _ = f.handle(.keyDown(t), playbackWasRunning: true)
    _ = f.handle(.keyUp(t + 0.1), playbackWasRunning: true)
    return f
}

private func thinking(since t: Double) -> AskFlow {
    var f = listening(t)
    _ = f.handle(.sendable(true), playbackWasRunning: true)
    _ = f.handle(.pillClick(t), playbackWasRunning: true)
    return f
}

private func showing(_ end: AskFlow.Event) -> AskFlow {
    var f = thinking(since: 0)
    _ = f.handle(end, playbackWasRunning: true)
    return f
}

/// Checks for the Ask settings, the Ask key and the Ask state machine.
func askChecks() {
    check("settings: Ask fields default and decode from old JSON") {
        let s = PresenterSettings()
        precondition(s.askHearing == .callerAndMe && s.askModel == "haiku")
        precondition(s.keys[.ask] == "ctrl+opt+a" && s.combo(for: .ask) == KeyCombo("ctrl+opt+a")!)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"theme":"glass"}"#.utf8))
        precondition(old.askHearing == .callerAndMe && old.askModel == "haiku" && old.keys[.ask] == "ctrl+opt+a")
        let odd = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askModel":"opus","askHearing":"x"}"#.utf8))
        precondition(odd.askModel == "haiku" && odd.askHearing == .callerAndMe)
        let kept = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askModel":"sonnet","askHearing":"caller"}"#.utf8))
        precondition(kept.askModel == "sonnet" && kept.askHearing == .caller)
        let round = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(kept))
        precondition(round == kept, "the Ask fields are saved")
    }

    check("keyDown alone does nothing in any state") {
        let flows = [AskFlow(), listening(), thinking(since: 0), showing(.answerStarted), showing(.failed("x"))]
        for var f in flows {
            let before = f.state
            precondition(f.handle(.keyDown(9), playbackWasRunning: true) == [])
            precondition(f.state == before)
        }
    }

    check("a press starts listening and pauses playback; a second press sends") {
        var f = AskFlow()
        precondition(f.handle(.keyDown(0), playbackWasRunning: false) == [])
        precondition(f.handle(.keyUp(0.1), playbackWasRunning: false) == [.pausePlayback, .startListening])
        precondition(f.state == .listening(since: 0))
        precondition(f.handle(.sendable(true), playbackWasRunning: true) == [])
        precondition(f.handle(.keyDown(5), playbackWasRunning: true) == [])
        precondition(f.handle(.keyUp(5.1), playbackWasRunning: true) == [.stopListening, .send])
        precondition(f.state == .thinking(since: 5.1))
    }

    check("holding the key 0.8 s cancels") {
        var f = listening()
        _ = f.handle(.keyDown(3), playbackWasRunning: true)
        precondition(f.handle(.keyUp(3.8), playbackWasRunning: true) == [.stopListening, .resumePlayback])
        precondition(f.state == .idle)
        var g = listening()
        _ = g.handle(.sendable(true), playbackWasRunning: true)
        _ = g.handle(.keyDown(3), playbackWasRunning: true)
        precondition(g.handle(.keyUp(3.79), playbackWasRunning: true) == [.stopListening, .send], "a shorter hold sends")
        var h = listening()
        _ = h.handle(.keyDown(3), playbackWasRunning: false)
        precondition(h.handle(.keyUp(5), playbackWasRunning: false) == [.stopListening], "no resume if it was paused")
    }

    check("nothing heard sends nothing") {
        var f = listening()
        _ = f.handle(.sendable(false), playbackWasRunning: true)
        precondition(f.handle(.pillClick(4), playbackWasRunning: true)
            == [.stopListening, .note("Nothing heard"), .resumePlayback])
        precondition(f.state == .idle)
        var g = listening()
        precondition(g.handle(.pillClick(4), playbackWasRunning: false) == [.stopListening, .note("Nothing heard")])
        var h = listening()
        _ = h.handle(.sendable(false), playbackWasRunning: true)
        precondition(h.handle(.tick(60), playbackWasRunning: true)
            == [.stopListening, .note("Nothing heard"), .resumePlayback], "the 60 s limit with nothing heard")
    }

    check("60 s limit sends, 10 s note") {
        var f = listening()
        precondition(f.handle(.tick(9.9), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(10), playbackWasRunning: true) == [.note("Nothing from the call yet")])
        precondition(f.handle(.tick(11), playbackWasRunning: true) == [], "the note shows once")
        precondition(f.handle(.sendable(true), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(60), playbackWasRunning: true) == [.stopListening, .send])
        precondition(f.state == .thinking(since: 60))
        var g = listening()
        _ = g.handle(.heardCall, playbackWasRunning: true)
        precondition(g.handle(.tick(12), playbackWasRunning: true) == [], "hearing the call first skips the note")
        var h = listening(100)
        precondition(h.handle(.tick(109), playbackWasRunning: true) == [], "measured from when listening began")
        precondition(h.handle(.tick(110), playbackWasRunning: true) == [.note("Nothing from the call yet")])
        var i = listening()
        _ = i.handle(.heardAnything, playbackWasRunning: true)
        precondition(i.handle(.pillClick(2), playbackWasRunning: true) == [.stopListening, .send], "heardAnything is sendable")
    }

    check("30 s from the send is an error") {
        var f = thinking(since: 5)
        precondition(f.handle(.tick(34.9), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(35), playbackWasRunning: true) == [.cancelAnswer])
        precondition(f.state == .error("No answer in 30 s"))
        var g = thinking(since: 5)
        precondition(g.handle(.answerStarted, playbackWasRunning: true) == [])
        precondition(g.state == .answer)
        precondition(g.handle(.tick(90), playbackWasRunning: true) == [] && g.state == .answer)
        precondition(g.handle(.answerDone, playbackWasRunning: true) == [] && g.state == .answer)
        var h = thinking(since: 5)
        precondition(h.handle(.failed("Claude is not signed in"), playbackWasRunning: true) == [])
        precondition(h.state == .error("Claude is not signed in"))
        var i = thinking(since: 5)
        precondition(i.handle(.answerDone, playbackWasRunning: true) == [] && i.state == .answer, "a one-piece answer")
    }

    check("close resumes only what was running") {
        for end in [AskFlow.Event.answerStarted, .failed("x")] {
            var f = showing(end)
            precondition(f.handle(.close, playbackWasRunning: false) == [] && f.state == .idle)
            var g = showing(end)
            precondition(g.handle(.close, playbackWasRunning: true) == [.resumePlayback] && g.state == .idle)
        }
        var h = listening()
        precondition(h.handle(.close, playbackWasRunning: true) == [] && h.state == .listening(since: 0))
    }

    check("a press while an answer, an error or a question in flight starts the next question") {
        for end in [AskFlow.Event.answerStarted, .failed("x")] {
            var f = showing(end)
            precondition(f.handle(.pillClick(40), playbackWasRunning: true) == [.startListening])
            precondition(f.state == .listening(since: 40))
        }
        var t = thinking(since: 5)
        precondition(t.handle(.pillClick(8), playbackWasRunning: true) == [.cancelAnswer, .startListening])
        precondition(t.state == .listening(since: 8))
        precondition(t.handle(.tick(18), playbackWasRunning: true) == [.note("Nothing from the call yet")], "a fresh session")
    }

    check("cancel throws the question away and resumes only what was running") {
        var f = listening()
        precondition(f.handle(.cancel, playbackWasRunning: true) == [.stopListening, .resumePlayback] && f.state == .idle)
        var g = thinking(since: 0)
        precondition(g.handle(.cancel, playbackWasRunning: true) == [.cancelAnswer, .resumePlayback] && g.state == .idle)
        var h = thinking(since: 0)
        precondition(h.handle(.cancel, playbackWasRunning: false) == [.cancelAnswer] && h.state == .idle)
        var i = showing(.answerStarted)
        precondition(i.handle(.cancel, playbackWasRunning: true) == [.resumePlayback] && i.state == .idle)
        var j = AskFlow()
        precondition(j.handle(.cancel, playbackWasRunning: true) == [] && j.state == .idle)
    }

    check("the page restarting resets everything") {
        var f = listening()
        precondition(f.handle(.pageRestarted, playbackWasRunning: true) == [.stopListening] && f.state == .idle)
        var g = thinking(since: 0)
        precondition(g.handle(.pageRestarted, playbackWasRunning: true) == [.cancelAnswer] && g.state == .idle)
        var h = showing(.answerStarted)
        precondition(h.handle(.pageRestarted, playbackWasRunning: true) == [] && h.state == .idle)
        var i = AskFlow()
        precondition(i.handle(.pageRestarted, playbackWasRunning: true) == [] && i.state == .idle)
    }

    check("a pill click is a press with no hold") {
        var f = AskFlow()
        precondition(f.handle(.pillClick(7), playbackWasRunning: false) == [.pausePlayback, .startListening])
        precondition(f.state == .listening(since: 7))
        _ = f.handle(.sendable(true), playbackWasRunning: true)
        precondition(f.handle(.pillClick(20), playbackWasRunning: true) == [.stopListening, .send], "never a hold-cancel")
    }

    check("events that do not apply change nothing") {
        var f = AskFlow()
        for e: AskFlow.Event in [.keyUp(1), .tick(500), .heardCall, .sendable(true), .answerStarted, .answerDone,
                                 .failed("x"), .close] {
            precondition(f.handle(e, playbackWasRunning: true) == [] && f.state == .idle)
        }
        var g = thinking(since: 0)
        for e: AskFlow.Event in [.sendable(true), .heardCall, .close] {
            precondition(g.handle(e, playbackWasRunning: true) == [] && g.state == .thinking(since: 0))
        }
        var h = listening()
        precondition(h.handle(.keyUp(50), playbackWasRunning: true) == [] && h.state == .listening(since: 0), "a key up with no key down")
    }
}
