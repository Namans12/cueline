import Foundation
import PresenterCore

private let script = ScriptContext(title: "T", section: "", lines: ["a", "b"], current: 0)

private func listening(words: Bool) -> AskFlow {
    var f = AskFlow()
    _ = f.handle(.pillClick(0), playbackWasRunning: true)
    if words { _ = f.handle(.sendable(true), playbackWasRunning: true) }
    return f
}

private func answer(_ end: AskFlow.Event = .answerDone) -> AskFlow {
    var f = listening(words: true)
    _ = f.handle(.pillClick(3), playbackWasRunning: true)
    _ = f.handle(end, playbackWasRunning: true)
    return f
}

/// Checks for the one-tap prompts: the four presets, the prompt with a request, the heard text kept in memory, and the
/// flow's requested event in every state.
func askPresetChecks() {
    check("presets: four, in order, with the exact chip labels and plain instructions") {
        precondition(AskPreset.allCases == [.say, .followups, .check, .sumup])
        precondition(AskPreset.allCases.map(\.rawValue) == ["say", "followups", "check", "sumup"], "the page posts these ids")
        precondition(AskPreset.allCases.map(\.label) == ["What should I say?", "Follow-ups", "Fact check", "Sum up"])
        for p in AskPreset.allCases {
            precondition(!p.instruction.isEmpty && p.instruction.hasSuffix("."), "\(p): a sentence")
            for d in dashes { precondition(!p.instruction.contains(d) && !p.label.contains(d), "\(p) has an em or en dash") }
            precondition(AskRequest.preset(p).label == p.label && AskRequest.preset(p).instruction == p.instruction)
            precondition(AskPreset(rawValue: p.rawValue) == p)
        }
        precondition(AskPreset(rawValue: "recap") == nil && AskPreset(rawValue: "") == nil && AskPreset(rawValue: "Say") == nil)
        precondition(AskPreset.followups.instruction.contains("3 short questions"))
        precondition(AskPreset.check.instruction.contains("last claim") && AskPreset.check.instruction.contains("cannot look anything up"))
        precondition(AskPreset.sumup.instruction.contains("at most 4 short numbered lines"))
        precondition(AskPreset.say.instruction.contains("at most 3 short sentences") && AskPreset.say.instruction.contains("script lines"))
    }

    check("the prompt with no request is exactly what it was, with or without heard text in memory") {
        let plain = AskPrompt.user(heard: "Them: hi", script: script, earlier: [AskExchange(question: "q", answer: "a")])
        let withHeard = AskPrompt.user(heard: "Them: hi", script: script, earlier: [AskExchange(question: "q", answer: "a", heard: "Them: before")])
        precondition(plain == withHeard, "heard text in memory changes nothing without a request")
        precondition(!plain.contains("Asked for") && !plain.contains("Heard earlier") && plain.hasSuffix("Heard on the call:\nThem: hi\n"))
    }

    check("the prompt with a request ends with its Asked for line, after the call text") {
        let p = AskPrompt.user(heard: "Them: the price is $5", script: script, request: .preset(.check))
        precondition(p.hasSuffix("\nHeard on the call:\nThem: the price is $5\n\nAsked for: \(AskPreset.check.instruction)\n"), p)
        for preset in AskPreset.allCases {
            let q = AskPrompt.user(heard: "Them: x", script: script, request: .preset(preset))
            precondition(q.hasSuffix("Asked for: \(preset.instruction)\n"), "\(preset)")
            precondition(q.components(separatedBy: "Asked for:").count == 2, "one Asked for line")
        }
        precondition(!p.contains("Earlier in this call") && !p.contains("Heard earlier"), "no earlier exchanges, no earlier blocks")
    }

    check("the prompt with a request adds the words heard in earlier Asks, oldest first, skipping empty and current ones") {
        let earlier = [AskExchange(question: "when?", answer: "June.", heard: "Them: when does it launch?"),
                       AskExchange(question: "Sum up", answer: "Launch in June.", heard: ""),
                       AskExchange(question: "price?", answer: "$5.", heard: "Them: how much?"),
                       AskExchange(question: "again", answer: "$5.", heard: "Them: the price is $5")]
        let p = AskPrompt.user(heard: "Them: the price is $5", script: script, earlier: earlier, request: .preset(.sumup))
        precondition(p.contains("\nEarlier in this call:\nQ: when?\nA: June.\nQ: Sum up\nA: Launch in June.\nQ: price?\nA: $5.\nQ: again\nA: $5.\n"), p)
        precondition(p.contains("\nHeard earlier in this call, oldest first:\nThem: when does it launch?\n\nThem: how much?\n\nHeard on the call:"), p)
        precondition(p.components(separatedBy: "the price is $5").count == 2, "the current words are in once, below")
        let order = ["Earlier in this call:", "Heard earlier in this call", "Heard on the call:", "Asked for:"].map { p.range(of: $0)!.lowerBound }
        precondition(order == order.sorted(), "the blocks come in that order")
        let skipped = AskPrompt.user(heard: "Them: x", script: script, earlier: [AskExchange(question: "q", answer: "a")], request: .preset(.say))
        precondition(!skipped.contains("Heard earlier"), "no block when no earlier Ask has words")
    }

    check("a request with no new words says so, and still carries the earlier words (a sum-up from memory alone)") {
        let p = AskPrompt.user(heard: "", script: script, earlier: [AskExchange(question: "q", answer: "a", heard: "Them: hello")], request: .preset(.sumup))
        precondition(p.contains("Heard earlier in this call, oldest first:\nThem: hello\n"), p)
        precondition(p.contains("\nHeard on the call:\n\(AskPrompt.nothingNew)\n\nAsked for: \(AskPreset.sumup.instruction)\n"), p)
        for d in dashes { precondition(!AskPrompt.nothingNew.contains(d)) }
    }

    check("rules: one added sentence about the Asked for line, no dash, every old rule still there") {
        let r = AskPrompt.rules
        precondition(r.contains("When the prompt has an \"Asked for\" line, do that instead of answering the most recent question"))
        precondition(r.contains("the format rules above still apply"))
        precondition(r.contains("Answer the most recent question in the call text"), "the old rule stays")
        for d in dashes { precondition(!r.contains(d)) }
    }

    check("memory: heard words are kept with each exchange, and a Ask that reused words keeps none") {
        var m = AskMemory()
        m.record(question: "q1", heard: "Them: a", .done("a1"))
        m.record(question: "Sum up", .done("a2"))
        precondition(m.exchanges == [AskExchange(question: "q1", answer: "a1", heard: "Them: a"), AskExchange(question: "Sum up", answer: "a2")])
        m.record(question: "x", heard: "Them: lost", .failed("no")); m.record(question: "x", heard: "Them: lost", .ignore)
        precondition(m.exchanges.count == 2, "a failed Ask keeps nothing, heard words included")
        m.clear()
        precondition(m.exchanges.isEmpty)
    }

    check("memory: the heard words are capped at 8,000 characters, the oldest cut by characters, and questions and answers stay") {
        precondition(AskMemory.heardLimit == 8_000)
        var m = AskMemory()
        let block = String(repeating: "w", count: 3_000)
        m.record(question: "q1", heard: block + "1", .done("a1"))
        m.record(question: "q2", heard: block + "2", .done("a2"))
        precondition(m.exchanges.map(\.heard.count) == [3_001, 3_001], "6,002 is under the cap")
        m.record(question: "q3", heard: block + "3", .done("a3"))
        precondition(m.exchanges.map(\.heard.count) == [1_998, 3_001, 3_001], "9,003 is 1,003 over: the oldest is cut by that many characters, not emptied")
        precondition(m.exchanges[0].heard.hasPrefix("w") && m.exchanges[0].heard.hasSuffix("1"), "its newest words stay")
        precondition(m.exchanges.map(\.question) == ["q1", "q2", "q3"] && m.exchanges.map(\.answer) == ["a1", "a2", "a3"])
        m.record(question: "q4", heard: String(repeating: "z", count: 8_000), .done("a4"))
        precondition(m.exchanges.map(\.heard.count) == [0, 0, 0, 8_000], "a full-size newest takes all the room: the older ones go, oldest first")
        m.record(question: "q5", heard: "Them: short", .done("a5"))
        precondition(m.exchanges.map(\.heard.count) == [0, 0, 0, 7_989, 11], "11 new characters cost the oldest words 11 characters, not a whole exchange")
        precondition(m.exchanges.reduce(0) { $0 + $1.heard.count } == 8_000, "exactly at the cap")
        precondition(m.exchanges.last?.heard == "Them: short", "the newest words are always kept")
        var big = AskMemory()
        big.record(question: "q", heard: String(repeating: "a", count: 5_000) + String(repeating: "b", count: 9_000), .done("a"))
        precondition(big.exchanges[0].heard.count == 8_000 && big.exchanges[0].heard.hasSuffix("bbb") && !big.exchanges[0].heard.hasPrefix("a"),
                     "one Ask over the cap keeps its newest 8,000 characters")
        var five = AskMemory()
        for i in 1...7 { five.record(question: "q\(i)", heard: "Them: \(i)", .done("a\(i)")) }
        precondition(five.exchanges.count == 5 && five.exchanges.map(\.heard) == (3...7).map { "Them: \($0)" }, "the five-exchange limit still applies")
    }

    check("the prompt skips earlier words that are the current words, or the tail of them (memory cut the start)") {
        let full = "Them: one two three four"
        let cut = AskExchange(question: "q", answer: "a", heard: "three four")   // memory kept only the end
        let other = AskExchange(question: "q2", answer: "a2", heard: "Them: something else")
        let p = AskPrompt.user(heard: full, script: script, earlier: [cut, other], request: .preset(.say))
        precondition(p.contains("Heard earlier in this call, oldest first:\nThem: something else\n\nHeard on the call:\n\(full)\n"), p)
        precondition(p.components(separatedBy: "three four").count == 2, "the words are in once")
    }

    check("flow: a chip while listening stops and sends now, when words were heard") {
        var f = listening(words: true)
        precondition(f.handle(.requested(5, earlier: false), playbackWasRunning: true) == [.stopListening, .send])
        precondition(f.state == .thinking(since: 5))
        var g = listening(words: true)
        precondition(g.handle(.requested(5, earlier: true), playbackWasRunning: false) == [.stopListening, .send], "with memory too")
    }

    check("flow: a chip while listening with no new words sends from memory, or ends in the nothing heard error") {
        var memory = listening(words: false)
        precondition(memory.handle(.requested(5, earlier: true), playbackWasRunning: true) == [.stopListening, .send], "memory is enough")
        precondition(memory.state == .thinking(since: 5))
        var empty = listening(words: false)
        precondition(empty.handle(.requested(5, earlier: false), playbackWasRunning: true) == [.stopListening])
        precondition(empty.state == .error("Nothing heard yet. Press Ask and let the caller speak first."))
        precondition(AskFlow.nothingHeardYet == "Nothing heard yet. Press Ask and let the caller speak first.")
        precondition(empty.handle(.close, playbackWasRunning: true) == [.resumePlayback] && empty.state == .idle, "closing the error gives playback back")
    }

    check("flow: a chip on an answer or error card sends a new Ask without listening") {
        for end in [AskFlow.Event.answerDone, .answerStarted] {
            var f = answer(end)
            precondition(f.state == .answer)
            precondition(f.handle(.requested(9, earlier: true), playbackWasRunning: true) == [.cancelAnswer, .send],
                         "the running answer is stopped first; no startListening, no stopListening")
            precondition(f.state == .thinking(since: 9))
            precondition(f.handle(.answerDone, playbackWasRunning: true) == [] && f.state == .answer, "the new answer arrives as any other")
            precondition(f.handle(.close, playbackWasRunning: true) == [.resumePlayback], "and its close gives playback back")
        }
        var e = answer(.failed("No answer in 30 s"))
        precondition(e.state == .error("No answer in 30 s"))
        precondition(e.handle(.requested(9, earlier: true), playbackWasRunning: true) == [.cancelAnswer, .send] && e.state == .thinking(since: 9))
        var thinking = e
        precondition(thinking.handle(.cancel, playbackWasRunning: true) == [.cancelAnswer, .resumePlayback] && thinking.state == .idle, "a chip Ask cancels as any Ask")
    }

    check("flow: a chip on an answer or error card with nothing to work from is the nothing heard error, and sends nothing") {
        var a = answer()
        precondition(a.handle(.requested(9, earlier: false), playbackWasRunning: true) == [])
        precondition(a.state == .error(AskFlow.nothingHeardYet))
        var e = answer(.failed("x"))
        precondition(e.handle(.requested(9, earlier: false), playbackWasRunning: true) == [] && e.state == .error(AskFlow.nothingHeardYet))
    }

    check("flow: a chip while thinking or idle does nothing") {
        var idle = AskFlow()
        for earlier in [true, false] {
            precondition(idle.handle(.requested(1, earlier: earlier), playbackWasRunning: true) == [] && idle.state == .idle)
        }
        var busy = listening(words: true)
        _ = busy.handle(.pillClick(3), playbackWasRunning: true)
        precondition(busy.state == .thinking(since: 3))
        for earlier in [true, false] {
            precondition(busy.handle(.requested(4, earlier: earlier), playbackWasRunning: true) == [] && busy.state == .thinking(since: 3))
        }
    }
}
