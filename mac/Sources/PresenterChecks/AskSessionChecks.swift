import Foundation
import PresenterCore

/// Checks for the pure parts of one Ask in the app: what playback Ask paused, the question-id gate on Claude's
/// stream, the Ask key's auto-repeat gate and the question shown on the answer card.
func askSessionChecks() {
    check("Ask playback: pauses only what runs and remembers it at the first pause") {
        var p = AskPlayback()
        p.observe(voice: true, playing: true)
        precondition(p.pause() == .voice && p.wasRunning, "voice listening is paused and remembered")
        p.observe(voice: true, playing: false)   // the page reports the pause Ask asked for
        precondition(p.pause() == nil && p.wasRunning, "a second pause changes nothing and keeps the memory")
        precondition(p.resume() == .voice, "resume gives back exactly voice")
        precondition(!p.wasRunning && p.resume() == nil, "the session ended: nothing more to resume")

        var s = AskPlayback()
        s.observe(voice: false, playing: true)
        precondition(s.pause() == .steady && s.resume() == .steady, "steady playing comes back as steady")
    }

    check("Ask playback: a paused strip stays paused") {
        var p = AskPlayback()
        p.observe(voice: false, playing: false)
        precondition(p.pause() == nil && !p.wasRunning, "nothing runs: nothing is paused")
        p.observe(voice: false, playing: true)   // even if it starts during the Ask, Ask did not pause it
        precondition(p.pause() == nil && p.resume() == nil)
        var v = AskPlayback()
        v.observe(voice: true, playing: false)
        precondition(v.pause() == nil && v.resume() == nil, "paused voice stays paused")
    }

    check("Ask playback: resume only in the mode that was paused; end and restart forget") {
        var p = AskPlayback()
        p.observe(voice: true, playing: true)
        _ = p.pause()
        p.observe(voice: false, playing: false)   // the user chose Steady pace while the card showed
        precondition(p.resume() == nil, "voice is not played back into steady pace")
        var e = AskPlayback()
        e.observe(voice: false, playing: true)
        _ = e.pause()
        e.end()
        precondition(!e.wasRunning && e.resume() == nil)
        e.observe(voice: false, playing: true)
        precondition(e.pause() == .steady, "after end, the next Ask remembers afresh")
        var r = AskPlayback()
        r.observe(voice: true, playing: true)
        _ = r.pause()
        precondition(r.restart() == .voice && r.restart() == nil && !r.wasRunning, "a page restart takes it once")
    }

    check("Ask answer: text builds up, done ends it, later text is ignored") {
        var a = AskAnswer()
        let q = a.begin()
        precondition(a.take(.text("The"), for: q) == .text("The"))
        precondition(a.take(.text(" end."), for: q) == .text("The end."))
        precondition(a.take(.done, for: q) == .done("The end."))
        precondition(a.take(.text(" more"), for: q) == .ignore, "text after done is ignored")
        precondition(a.take(.failed("x"), for: q) == .ignore)
    }

    check("Ask answer: events of a dropped or older question are ignored") {
        var a = AskAnswer()
        let first = a.begin()
        let second = a.begin()
        precondition(a.take(.text("old"), for: first) == .ignore, "a superseded question")
        precondition(a.take(.text("new"), for: second) == .text("new"))
        a.drop()
        precondition(a.take(.text("late"), for: second) == .ignore && a.take(.done, for: second) == .ignore, "closed")
        let third = a.begin()
        precondition(a.take(.failed("Not signed in"), for: third) == .failed("Not signed in"))
        precondition(a.take(.done, for: third) == .ignore, "one ending only")
        let fourth = a.begin()
        precondition(a.isCurrent(fourth) && !a.isCurrent(third), "open until it ends")
        precondition(a.take(.done, for: fourth) == .failed("Claude Code gave no answer"), "done with no text is a failure")
        precondition(!a.isCurrent(fourth), "ended")
    }

    check("Ask answer: the finished answer loses its trailing blank space, before it is shown and recorded") {
        var a = AskAnswer()
        let q = a.begin()
        _ = a.take(.text("Say it twice"), for: q)
        _ = a.take(.text(".\n"), for: q)
        precondition(a.take(.done, for: q) == .done("Say it twice."))
        precondition(a.text == "Say it twice.", "the card shows it trimmed")
        let lead = a.begin()
        _ = a.take(.text("  indented \n\n  "), for: lead)
        precondition(a.take(.done, for: lead) == .done("  indented"), "only the end is trimmed")
        let blank = a.begin()
        _ = a.take(.text(" \n"), for: blank)
        precondition(a.take(.done, for: blank, assistant: .antigravity) == .failed("Antigravity gave no answer"), "only blank space is no answer")
        let cut = a.begin()
        _ = a.take(.text("half\n"), for: cut)
        precondition(a.take(.failed("No answer in 60 s"), for: cut) == .cutOff("half (cut off)"), "no blank line before the marker")
    }

    check("Ask answer: a failure after text keeps the text, marked as cut off") {
        var a = AskAnswer()
        let q = a.begin()
        _ = a.take(.text("The kettle launches"), for: q)
        precondition(a.take(.failed("No answer in 30 s"), for: q) == .cutOff("The kettle launches (cut off)"))
        precondition(a.text == "The kettle launches (cut off)", "the card shows the marker")
        precondition(a.take(.text(" in June"), for: q) == .ignore && !a.isCurrent(q))
        let r = a.begin()
        precondition(a.take(.failed("No answer in 30 s"), for: r) == .failed("No answer in 30 s"), "no text: an error")
    }

    check("Ask memory: keeps the last 5 answered exchanges, ignores the rest, clears on a new script") {
        var m = AskMemory()
        m.record(question: "q0", .failed("Not signed in"))
        m.record(question: "q0", .ignore)
        m.record(question: "q0", .text("partial"))
        precondition(m.exchanges.isEmpty, "failed, cancelled and unfinished Asks add nothing")
        m.record(question: "q1", .cutOff("half (cut off)"))
        precondition(m.exchanges == [AskExchange(question: "q1", answer: "half (cut off)")], "a cut-off answer with its marker")
        for i in 2...6 { m.record(question: "q\(i)", .done("a\(i)")) }
        precondition(m.exchanges.count == 5 && m.exchanges.first?.question == "q2" && m.exchanges.last == AskExchange(question: "q6", answer: "a6"),
                     "the oldest is dropped: \(m.exchanges)")
        m.clear()
        precondition(m.exchanges.isEmpty)
    }

    check("Ask key: one key down per physical press; auto-repeat never resets the hold") {
        var k = AskKeyGate()
        precondition(k.down(at: 10))
        precondition(!k.down(at: 10.3) && !k.down(at: 10.35) && !k.down(at: 10.4), "auto-repeat")
        precondition(k.up(), "the real key up")
        precondition(!k.up(), "a second key up is not another press")
        precondition(k.down(at: 11) && k.up())
        precondition(!k.up(), "a key up with no key down")
        precondition(k.down(at: 20), "a key up that never came")
        precondition(k.down(at: 30), "a press long after a lost key up is a new press")
    }

    check("Ask question: the last caller line, else the last line, without its label") {
        precondition(AskQuestion.pick(from: "Them: hello there\nMe: hi\nThem: when is the launch?\nMe: good question")
            == "when is the launch?")
        precondition(AskQuestion.pick(from: "Me: what about pricing") == "what about pricing")
        precondition(AskQuestion.pick(from: "") == "")
    }
}
