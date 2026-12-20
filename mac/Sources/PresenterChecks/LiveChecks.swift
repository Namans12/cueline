import Foundation
import PresenterCore

private typealias Line = AskTranscript.TimedLine

private func line(_ label: String, _ words: String, _ start: Double, _ end: Double) -> Line {
    Line(label: label, words: words, start: start, end: end)
}

private func run(_ m: inout LiveListening, _ events: [LiveListening.Event]) -> [LiveListening.Effect] {
    events.flatMap { m.handle($0) }
}

/// The word splitter `AskTranscript` had before Keep listening: every update re-split both whole texts. The new one
/// must give exactly the same words.
private func referenceNewWords(_ old: String, _ now: String) -> [String] {
    guard now.count > old.count else { return [] }
    let tok: (String) -> [String] = { $0.lowercased().split { !($0.isLetter || $0.isNumber) }.map(String.init) }
    let a = tok(old), b = tok(now)
    var same = 0
    while same < a.count, same < b.count, a[same] == b[same] { same += 1 }
    return Array(b.dropFirst(same))
}

/// Checks for Keep listening (plan ruling R6): the call transcript and its caps, the window one press sends, when a chunk
/// is cut, the background state with its retries, sleep and lock, the flow's live presses, the setting, and the recap's cap.
func liveChecks() {
    check("live: the call transcript keeps chunks in order, joins a speaker's lines across chunks, and clears") {
        var c = CallTranscript()
        precondition(!c.hasWords(current: []) && c.fullText(current: [], budget: 100) == "")
        c.archive([line("Them", "When do we ship", 0, 2), line("Me", "In June", 3, 4)])
        c.archive([line("Me", "probably the first week", 10, 12), line("Them", "", 13, 13), line("Them", "Great", 14, 15)])
        precondition(c.lines.count == 4, "an empty line is not kept")
        precondition(c.chars == "When do we ship".count + "In June".count + "probably the first week".count + "Great".count)
        precondition(c.fullText(current: [], budget: 10_000) == "Them: When do we ship\nMe: In June probably the first week\nThem: Great",
                     "the same speaker on both sides of a cut reads as one line")
        precondition(c.hasWords(current: []) && CallTranscript().hasWords(current: [line("Them", "hi", 0, 1)]))
        c.dropMe()
        precondition(c.fullText(current: [], budget: 10_000) == "Them: When do we ship Great"
                     && c.chars == "When do we ship".count + "Great".count, "the caller icon forgets the microphone's lines")
        c.clear()
        precondition(c.lines.isEmpty && c.chars == 0 && !c.trimmed && !c.hasWords(current: []))
    }

    check("live: the call transcript is trimmed by age (3 h) and by size (200,000 characters), whole oldest lines first") {
        precondition(CallTranscript.maxAge == 10_800 && CallTranscript.maxChars == 200_000)
        var c = CallTranscript()
        c.archive([line("Them", "old", 0, 10), line("Me", "newer", 20, 30), line("Them", "newest", 40, 50)])
        c.trim(now: 10_800 + 10)
        precondition(c.lines.count == 3 && !c.trimmed, "exactly 3 h old stays")
        c.trim(now: 10_800 + 25)
        precondition(c.lines.map(\.words) == ["newer", "newest"] && c.trimmed && c.chars == 11, "a line older than 3 h by its end goes")
        precondition(c.fullText(current: [], budget: 1_000).hasPrefix(CallTranscript.cutNote + "\n"), "the recap is told the start is gone")
        var big = CallTranscript()
        let words = String(repeating: "a", count: 999)
        big.archive((0..<250).map { line($0 % 2 == 0 ? "Them" : "Me", words, Double($0), Double($0)) })
        precondition(big.chars == 249_750)
        big.trim(now: 300)
        precondition(big.chars <= 200_000 && big.chars > 200_000 - 999 && big.lines.count == 200 && big.trimmed,
                     "by size: whole lines, the oldest first, just under the cap")
        precondition(big.lines.first?.start == 50 && big.lines.last?.start == 249)
        big.trim(now: 300)
        precondition(big.lines.count == 200, "a second trim drops nothing more")
    }

    check("live: the window is the last 90 s, whole lines, with the chunk being heard and its unfinished words") {
        precondition(AskWindow.seconds == 90 && AskWindow.floor == 15 && AskWindow.beforePrevious == 3 && AskWindow.cap == 4_000)
        var c = CallTranscript()
        c.archive([line("Them", "long ago", 0, 5), line("Me", "about two minutes ago", 100, 105), line("Them", "this started before but ran on", 140, 215)])
        let current = [line("Me", "and now I am still talking about", 300, 301)]
        precondition(c.window(current: current, now: 302, lastAskSentAt: nil) == "Them: this started before but ran on\nMe: and now I am still talking about",
                     "a line that overlaps the window comes whole; older lines do not")
        precondition(c.window(current: [], now: 194, lastAskSentAt: nil) == "Me: about two minutes ago\nThem: this started before but ran on")
        precondition(c.window(current: [], now: 10_000, lastAskSentAt: nil) == "", "nothing in the last 90 s")
        let r = AskWindow.range(now: 1_000, lastAskSentAt: nil)
        precondition(r.from == 910 && r.since == nil)
    }

    check("live: the window starts no earlier than 3 s before the previous Ask, with a 15 s floor") {
        var c = CallTranscript()
        c.archive([line("Them", "What is the price", 100, 103), line("Me", "Let me check", 104, 105),
                   line("Them", "Also when does it ship", 140, 143)])
        // The previous Ask went at 106: the question that began at 100 is answered and in memory, so it is not sent again;
        // the presenter's words from 104 (within 3 s before it) and everything after it are.
        precondition(AskWindow.range(now: 150, lastAskSentAt: 106) == (from: 60, since: 103))
        precondition(c.window(current: [], now: 150, lastAskSentAt: 106) == "Me: Let me check\nThem: Also when does it ship")
        // An Ask from more than 90 s ago does not shorten the window.
        precondition(AskWindow.range(now: 300, lastAskSentAt: 106) == (from: 210, since: nil))
        // The previous Ask only 5 s ago: less than 15 s would be left, so the last 15 s, whole lines.
        precondition(AskWindow.range(now: 148, lastAskSentAt: 143) == (from: 133, since: nil))
        precondition(c.window(current: [], now: 148, lastAskSentAt: 143) == "Them: Also when does it ship")
        precondition(AskWindow.range(now: 160, lastAskSentAt: 150) == (from: 145, since: nil), "13 s left: the floor")
        precondition(AskWindow.range(now: 160, lastAskSentAt: 148) == (from: 70, since: 145), "exactly 15 s left: the previous Ask's bound")
    }

    check("live: the window is capped at 4,000 characters at a line start, newest kept; one huge line keeps its end") {
        var c = CallTranscript()
        let chunk = String(repeating: "word ", count: 199) + "end"   // 998 characters
        c.archive((0..<6).map { line($0 % 2 == 0 ? "Them" : "Me", "\($0) " + chunk, Double($0), Double($0) + 1) })
        let w = c.window(current: [], now: 10, lastAskSentAt: nil)
        precondition(w.count <= 4_000 && w.hasPrefix("Me: 3 word") && w.hasSuffix("Me: 5 " + chunk),
                     "whole lines from the newest back: \(w.prefix(20))")
        precondition(w.split(separator: "\n").count == 3)
        let huge = String(repeating: "talk ", count: 2_000) + "last"
        let one = CallTranscript().window(current: [line("Them", huge, 0, 9)], now: 10, lastAskSentAt: nil)
        precondition(one.count <= 4_000 && one.hasPrefix("Them: talk") && one.hasSuffix("talk last"), "the newest words of an over-long line")
    }

    check("live: a chunk is cut in a pause once it is 3 min old or 2,500 characters, and at 8,000 characters regardless") {
        precondition(ListenRotation.age == 180 && ListenRotation.chars == 2_500 && ListenRotation.silence == 1.5 && ListenRotation.forced == 8_000)
        precondition(!ListenRotation.shouldRotate(chunkAge: 500, chunkChars: 0, silentFor: 100), "nothing heard: nothing to cut")
        precondition(!ListenRotation.shouldRotate(chunkAge: 179, chunkChars: 2_499, silentFor: 60), "young and short")
        precondition(!ListenRotation.shouldRotate(chunkAge: 200, chunkChars: 100, silentFor: 1.4), "old but someone is speaking")
        precondition(ListenRotation.shouldRotate(chunkAge: 180, chunkChars: 100, silentFor: 1.5), "old, in a pause")
        precondition(ListenRotation.shouldRotate(chunkAge: 10, chunkChars: 2_500, silentFor: 2), "long, in a pause")
        precondition(!ListenRotation.shouldRotate(chunkAge: 10, chunkChars: 7_999, silentFor: 0))
        precondition(ListenRotation.shouldRotate(chunkAge: 10, chunkChars: 8_000, silentFor: 0), "forced mid-sentence")
    }

    check("live: the transcript's timed lines are its text, an Ask starts new lines, and the word splitter is unchanged") {
        var t = AskTranscript()
        t.update(.them, running: "What does it cost", at: 1)
        t.update(.me, running: "Let me look", at: 3)
        t.update(.me, running: "Let me look what does it cost", at: 3.2)   // partly an echo of the caller, still the presenter's turn
        t.update(.them, running: "What does it cost in Europe", at: 5)
        precondition(AskTranscript.joined(t.timedLines) == t.text && t.timedLines.count == 3)
        precondition(t.timedLines.map(\.label) == ["Them", "Me", "Them"] && t.timedLines[0].start == 1 && t.timedLines[2].start == 5)
        var b = AskTranscript()
        b.update(.them, running: "What is the price", at: 1)
        b.breakTurns()
        b.update(.them, running: "What is the price and the date", at: 2)
        precondition(b.timedLines.map(\.words) == ["What is the price", "and the date"] && b.timedLines[1].start == 2,
                     "words after an Ask are a line of their own")
        precondition(b.text == "Them: What is the price and the date", "the text still reads as one turn")
        b.update(.them, running: "What is the price and the date then", at: 2.1)
        precondition(b.timedLines.count == 2, "only the next words start a line")
        let cases: [(String, String)] = [
            ("", "hello there"), ("hello", "hello there"), ("hello there", "hello there friend"), ("Hello, there.", "hello there, friend!"),
            ("one two three", "one two four five"), ("one two", "one twofold more"), ("caf\u{e9} au", "cafe\u{301} au lait"),
            ("na\u{ef}ve r\u{e9}sum\u{e9}", "na\u{ef}ve r\u{e9}sum\u{e9}s are fine"), ("\u{1F44D}\u{1F3FD} ok", "\u{1F44D}\u{1F3FD} ok sure"),
            ("price is 4", "price is 45 dollars"), ("it's", "it's not it is"), ("   ", "   a"), ("abc", "xyz abc def"),
            ("long text here", "long"), ("same", "same"), ("\u{65e5}\u{672c}\u{8a9e}", "\u{65e5}\u{672c}\u{8a9e}\u{3067}\u{3059} \u{306d}"),
        ]
        for (a, b) in cases {
            precondition(AskTranscript.newWords(from: a, to: b) == referenceNewWords(a, b), "\(a) -> \(b)")
        }
        // A long call's running text growing word by word: the same words as the old splitter at every step.
        var running = ""
        for i in 0..<400 {
            let next = running + (running.isEmpty ? "" : " ") + "word\(i % 37)" + (i % 9 == 0 ? "," : "")
            precondition(AskTranscript.newWords(from: running, to: next) == referenceNewWords(running, next))
            running = next
        }
    }

    check("live: start, a failed start backs off 1, 2, 4, 8, 15 s, and the sixth quick failure stops it with a note") {
        precondition(LiveListening.backoff == [1, 2, 4, 8, 15, 30] && LiveListening.maxQuickFailures == 6)
        var m = LiveListening()
        precondition(m.phase == .off && !m.engaged)
        precondition(m.handle(.start(0)) == [.startListener] && m.phase == .starting && m.engaged)
        precondition(m.handle(.start(0)) == [], "a second start while running does nothing")
        var t = 1.0
        for (n, wait) in [1.0, 2, 4, 8, 15].enumerated() {
            precondition(m.handle(.started(ok: false, t)) == [.stopListener, .scheduleRetry(wait)], "failure \(n + 1)")
            precondition(m.phase == .retrying(failures: n + 1) && m.engaged, "words heard so far can still be sent while it retries")
            precondition(m.handle(.retryTimer(t)) == [.startListener] && m.phase == .starting)
            t += 1
        }
        precondition(m.handle(.started(ok: false, t)) == [.stopListener, .note(LiveListening.stoppedNote)])
        precondition(m.phase == .failed && !m.engaged, "stopped: the live state is off")
        precondition(LiveListening.stoppedNote.hasPrefix("Keep listening stopped") && !LiveListening.stoppedNote.contains("\u{2014}"))
        precondition(m.handle(.retryTimer(t)) == [] && m.handle(.wake) == [] && m.handle(.sessionFailed(t)) == [], "nothing restarts it by itself")
        precondition(m.handle(.stop) == [] && m.phase == .off, "stop after it gave up has nothing to stop")
        precondition(m.handle(.adopted(ok: true, t)) == [] && m.phase == .on, "the next Ask starts it again")
    }

    check("live: a run that lasted starts the count again; a session failing after a short run counts as quick") {
        var m = LiveListening()
        _ = run(&m, [.adopted(ok: true, 0)])
        precondition(m.phase == .on)
        precondition(m.handle(.sessionFailed(5)) == [.stopListener, .scheduleRetry(1)] && m.phase == .retrying(failures: 1), "5 s: quick")
        _ = run(&m, [.retryTimer(6), .started(ok: true, 7)])
        precondition(m.handle(.sessionFailed(8)) == [.stopListener, .scheduleRetry(2)], "quick again: the next wait")
        _ = run(&m, [.retryTimer(10), .started(ok: true, 10)])
        precondition(m.handle(.sessionFailed(10 + LiveListening.quickRun)) == [.stopListener, .scheduleRetry(1)]
                     && m.phase == .retrying(failures: 0), "a run of 30 s or more: back to the first wait")
        // A listener that keeps dying after longer runs still stops within the failure window.
        var k = LiveListening()
        _ = run(&k, [.adopted(ok: true, 0)])
        var t = 0.0
        var stopped = false
        for _ in 0..<LiveListening.maxFailures {
            t += 40
            let e = k.handle(.sessionFailed(t))
            if e.contains(.note(LiveListening.stoppedNote)) { stopped = true; break }
            _ = run(&k, [.retryTimer(t + 1), .started(ok: true, t + 1)])
        }
        precondition(stopped && k.phase == .failed && t <= LiveListening.failureWindow, "never retries all call: \(t)")
        precondition(m.handle(.adopted(ok: false, 0)) == [], "adopting while it runs does nothing")
        var a = LiveListening()
        precondition(a.handle(.adopted(ok: false, 0)) == [.stopListener, .scheduleRetry(1)] && a.phase == .retrying(failures: 1),
                     "the first listen could not hear the call: it is retried")
    }

    check("live: sleep and a locked screen stop it; waking and unlocking start it again after 2 s, and both must be over") {
        var m = LiveListening()
        _ = run(&m, [.adopted(ok: true, 0)])
        precondition(m.handle(.sleep) == [.stopListener] && m.phase == .paused && m.engaged)
        precondition(m.handle(.sessionFailed(1)) == [], "a failure while paused does nothing")
        precondition(m.handle(.lock) == [], "locked as well")
        precondition(m.handle(.wake) == [] && m.phase == .paused, "awake but still locked: still paused")
        precondition(m.handle(.unlock) == [.scheduleRetry(LiveListening.resumeDelay)] && m.phase == .retrying(failures: 0))
        precondition(LiveListening.resumeDelay == 2)
        precondition(m.handle(.retryTimer(10)) == [.startListener] && m.handle(.started(ok: true, 11)) == [] && m.phase == .on)
        precondition(m.handle(.lock) == [.stopListener] && m.phase == .paused)
        precondition(m.handle(.unlock) == [.scheduleRetry(2)])
        precondition(m.handle(.lock) == [.stopListener] && m.phase == .paused, "locked again before the timer")
        precondition(m.handle(.retryTimer(20)) == [] && m.phase == .paused, "a timer from before the lock does nothing")
        _ = m.handle(.unlock)
        precondition(m.handle(.sleep) == [.stopListener] && m.phase == .paused, "asleep while waiting to retry")
        precondition(m.handle(.wake) == [.scheduleRetry(2)])
        // Starting: a sleep in the middle stops it, and the start's late result is ignored.
        _ = run(&m, [.retryTimer(30)])
        precondition(m.phase == .starting && m.handle(.sleep) == [.stopListener] && m.handle(.started(ok: true, 31)) == [] && m.phase == .paused)
        // The user stops it while asleep: waking does not bring it back.
        precondition(m.handle(.stop) == [.stopListener] && m.phase == .off)
        precondition(m.handle(.wake) == [] && m.phase == .off && !m.engaged, "a stopped keep listening ignores the wake")
        // Started while the screen is locked: paused until unlock.
        var p = LiveListening()
        _ = p.handle(.lock)
        precondition(p.handle(.start(0)) == [] && p.phase == .paused && p.handle(.unlock) == [.scheduleRetry(2)])
        // Stop from each running phase stops the listener once.
        for events in [[LiveListening.Event.start(0)], [.adopted(ok: true, 0)], [.adopted(ok: false, 0)], [.adopted(ok: true, 0), .sleep]] {
            var s = LiveListening()
            _ = run(&s, events)
            precondition(s.handle(.stop) == [.stopListener] && s.phase == .off && s.handle(.stop) == [])
        }
    }

    check("live: a user switch and a locked screen are held apart; only a running listener is hearing; failures are capped per call") {
        var m = LiveListening()
        _ = run(&m, [.adopted(ok: true, 0)])
        precondition(m.hearing && m.engaged)
        precondition(m.handle(.switchedOut) == [.stopListener] && m.phase == .paused && !m.hearing && m.engaged)
        precondition(m.handle(.lock) == [] && m.handle(.unlock) == [] && m.phase == .paused, "the lock's end does not end the switch")
        precondition(m.handle(.switchedIn) == [.scheduleRetry(LiveListening.resumeDelay)] && !m.hearing)
        precondition(m.handle(.retryTimer(10)) == [.startListener] && m.phase == .starting && !m.hearing && m.engaged, "starting: not hearing yet")
        _ = m.handle(.lock)
        precondition(m.handle(.switchedIn) == [] && m.phase == .paused, "and the switch's end does not end the lock")
        // A listener that dies about once a minute, after runs of more than 30 s, stops after 30 failures in one call.
        var k = LiveListening()
        _ = run(&k, [.adopted(ok: true, 0)])
        var t = 0.0, fails = 0, stopped = false
        while fails < 100 {
            t += 61; fails += 1
            if k.handle(.sessionFailed(t)).contains(.note(LiveListening.stoppedNote)) { stopped = true; break }
            _ = run(&k, [.retryTimer(t + 1), .started(ok: true, t + 1)])
        }
        precondition(stopped && fails == LiveListening.maxFailuresPerCall && k.phase == .failed, "\(fails)")
        // A new start (the next call's first Ask) counts afresh.
        _ = run(&k, [.adopted(ok: true, t + 100)])
        precondition(k.handle(.sessionFailed(t + 200)) == [.stopListener, .scheduleRetry(1)])
    }

    check("live: one press sends the window at once from any card; an empty window sends nothing; the first send keeps listening") {
        var f = AskFlow()
        f.setLive(on: true, hasWords: true)
        _ = f.handle(.keyDown(0), playbackWasRunning: true)
        precondition(f.handle(.keyUp(0.1), playbackWasRunning: true) == [.pausePlayback, .send] && f.state == .thinking(since: 0.1),
                     "idle: straight to thinking, no listening card")
        precondition(f.handle(.pillClick(1), playbackWasRunning: true) == [.cancelAnswer, .send] && f.state == .thinking(since: 1), "thinking: asks again")
        _ = f.handle(.answerStarted, playbackWasRunning: true)
        precondition(f.handle(.pillClick(2), playbackWasRunning: true) == [.cancelAnswer, .send] && f.state == .thinking(since: 2), "answer: a new Ask")
        _ = f.handle(.failed("x"), playbackWasRunning: true)
        precondition(f.handle(.pillClick(3), playbackWasRunning: true) == [.cancelAnswer, .send], "error: a new Ask")
        _ = f.handle(.keyDown(4), playbackWasRunning: true)
        precondition(f.handle(.keyUp(5), playbackWasRunning: true) == [.cancelAnswer, .send], "a long hold is still a press: only a listen can be cancelled by it")
        f.setLive(on: true, hasWords: false)
        _ = f.handle(.cancel, playbackWasRunning: false)
        precondition(f.handle(.pillClick(6), playbackWasRunning: false) == [.note(AskWindow.nothingHeard)] && f.state == .idle)
        precondition(AskWindow.nothingHeard == "Nothing heard in the last 90 s")
        _ = f.handle(.show, playbackWasRunning: false)
        precondition(f.handle(.pillClick(7), playbackWasRunning: false) == [.note(AskWindow.nothingHeard)] && f.state == .answer, "the card stays")
        // Not live yet, switch on: the first press listens as ever; its send keeps the listener going.
        var g = AskFlow()
        g.keepOnSend = true
        precondition(g.handle(.pillClick(0), playbackWasRunning: false) == [.pausePlayback, .startListening])
        _ = g.handle(.heardAnything, playbackWasRunning: false)
        precondition(g.handle(.pillClick(1), playbackWasRunning: false) == [.keepListening, .send])
        var h = AskFlow()
        h.keepOnSend = true
        _ = h.handle(.pillClick(0), playbackWasRunning: false)
        _ = h.handle(.heardAnything, playbackWasRunning: false)
        precondition(h.handle(.requested(1, earlier: false), playbackWasRunning: false) == [.keepListening, .send], "a chip on the listening card too")
        var i = AskFlow()
        i.keepOnSend = true
        _ = i.handle(.pillClick(0), playbackWasRunning: true)
        precondition(i.handle(.pillClick(1), playbackWasRunning: true) == [.stopListening, .note("Nothing heard"), .resumePlayback],
                     "nothing heard: it stops, nothing goes live")
        _ = i.handle(.keyDown(2), playbackWasRunning: true)
        _ = i.handle(.keyUp(2.1), playbackWasRunning: true)
        _ = i.handle(.keyDown(3), playbackWasRunning: true)
        precondition(i.handle(.keyUp(4), playbackWasRunning: true) == [.stopListening, .resumePlayback], "the hold still cancels a listen")
        _ = i.handle(.pillClick(5), playbackWasRunning: false)
        _ = i.handle(.heardAnything, playbackWasRunning: false)
        precondition(i.handle(.tick(5 + AskFlow.listenLimit), playbackWasRunning: false) == [.keepListening, .send], "the 60 s limit sends and keeps listening")
        var j = AskFlow()
        _ = j.handle(.pillClick(0), playbackWasRunning: false)
        _ = j.handle(.heardAnything, playbackWasRunning: false)
        precondition(j.handle(.pillClick(1), playbackWasRunning: false) == [.stopListening, .send], "switch off: as ever")
        precondition(AskFlow().live == AskFlow.Live(on: false, hasWords: false) && !AskFlow().keepOnSend)
    }

    check("live: the setting is off by default, decodes from old JSON and bad values, and round trips") {
        precondition(PresenterSettings().askKeepListening == false)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askHearing":"caller"}"#.utf8))
        precondition(old.askKeepListening == false, "an older file has no key: off")
        let on = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askKeepListening":true}"#.utf8))
        precondition(on.askKeepListening)
        for bad in [#"{"askKeepListening":"yes"}"#, #"{"askKeepListening":1}"#, #"{"askKeepListening":null}"#, #"{"askKeepListening":{}}"#] {
            let decoded = try JSONDecoder().decode(PresenterSettings.self, from: Data(bad.utf8))
            precondition(decoded.askKeepListening == false, bad)
        }
        var s = PresenterSettings()
        s.askKeepListening = true
        let back = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(s))
        precondition(back == s && back.askKeepListening)
    }

    check("live: the recap gets at most the transcript's last 40,000 characters, and says when the start is left out") {
        precondition(RecapPrompt.transcriptLimit == 40_000)
        var c = CallTranscript()
        let words = String(repeating: "x", count: 995)
        c.archive((0..<100).map { line($0 % 2 == 0 ? "Them" : "Me", "\($0) " + words, Double($0), Double($0)) })
        let text = c.fullText(current: [line("Them", "the very last words", 200, 201)], budget: RecapPrompt.transcriptLimit)
        let body = text.dropFirst(CallTranscript.cutNote.count + 1)
        precondition(text.hasPrefix(CallTranscript.cutNote + "\n") && text.count <= 40_000 && body.count > 38_000, "\(text.count)")
        precondition(text.hasSuffix("Them: the very last words") && (body.hasPrefix("Me: ") || body.hasPrefix("Them: ")), "cut at a line start, newest kept")
        let small = CallTranscript().fullText(current: [line("Them", "hello", 0, 1)], budget: RecapPrompt.transcriptLimit)
        precondition(small == "Them: hello", "a short call is sent whole, with no note")
        let prompt = RecapPrompt.user(log: CallLog(), title: "Launch", transcript: small)
        precondition(prompt.contains("Call text, oldest first:\nThem: hello\n") && !prompt.contains("Only the parts of the call"))
    }
}
