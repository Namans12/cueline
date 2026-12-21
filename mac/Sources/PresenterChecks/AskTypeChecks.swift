import Foundation
import PresenterCore

private let script = ScriptContext(title: "T", section: "", lines: ["a", "b"], current: 0)

private func answerCard() -> AskFlow {
    var f = AskFlow()
    _ = f.handle(.pillClick(0), playbackWasRunning: true)
    _ = f.handle(.sendable(true), playbackWasRunning: true)
    _ = f.handle(.pillClick(3), playbackWasRunning: true)
    _ = f.handle(.answerDone, playbackWasRunning: true)
    return f
}

/// Checks for the typed follow-up (plan ruling R3): cleaning what was typed, the prompt and memory it makes, the new
/// Type a follow-up key, and the flow's typeCard and typed events in every state.
func askTypeChecks() {
    check("typed: trimmed, one line, cut at 500 characters, and nothing when empty") {
        precondition(AskRequest.typedQuestion("  What about pricing?  \n") == .typed("What about pricing?"))
        precondition(AskRequest.typedQuestion("first line\nsecond\r\nthird") == .typed("first line second  third"), "line breaks become spaces")
        precondition(AskRequest.typedQuestion("") == nil && AskRequest.typedQuestion("   \n\t ") == nil, "empty does nothing")
        let long = String(repeating: "a", count: 499) + " " + String(repeating: "b", count: 100)
        guard case .typed(let cut)? = AskRequest.typedQuestion(long) else { preconditionFailure("a long question is kept") }
        precondition(cut.count == 499 && AskRequest.typedLimit == 500, "cut at 500, and the trailing space trimmed: \(cut.count)")
        guard case .typed(let exact)? = AskRequest.typedQuestion(String(repeating: "x", count: 500)) else { preconditionFailure() }
        precondition(exact.count == 500)
        guard case .typed(let emoji)? = AskRequest.typedQuestion(String(repeating: "\u{1F600}", count: 600)) else { preconditionFailure() }
        precondition(emoji.count == 500, "counted in characters, not bytes")
        precondition(AskRequest.typedQuestion("</script><b>\"x\" & 'y'</b>") == .typed("</script><b>\"x\" & 'y'</b>"), "kept as text; the page escapes it")
    }

    check("typed: the card shows the text, cut to about 80 characters with an ellipsis; memory and the prompt get all of it") {
        let short = AskRequest.typed("What about pricing?")
        precondition(short.label == "What about pricing?" && short.remembered == short.label && short.instruction == short.label)
        let text = String(repeating: "word ", count: 40).trimmingCharacters(in: .whitespaces)   // 199 characters
        let long = AskRequest.typed(text)
        precondition(long.label.count <= AskRequest.typedShown && long.label.hasSuffix("\u{2026}") && text.hasPrefix(String(long.label.dropLast())))
        precondition(!long.label.dropLast().hasSuffix(" "), "no space before the ellipsis")
        precondition(long.remembered == text && long.instruction == text)
        precondition(AskRequest.typed(String(repeating: "y", count: 80)).label.count == 80, "80 fits whole")
        for d in dashes { precondition(!long.label.contains(d)) }
        precondition(AskRequest.preset(.say).remembered == AskPreset.say.label, "a chip is remembered by its label, as before")
    }

    check("typed: the prompt carries the text as the Asked for line, after the last words heard and the earlier exchange") {
        let earlier = [AskExchange(question: "When does it launch?", answer: "In June.", heard: "Them: When does it launch?")]
        let p = AskPrompt.user(heard: "Them: And the price?", script: script, earlier: earlier, request: .typed("Compare it with last year"))
        precondition(p.hasSuffix("\nHeard on the call:\nThem: And the price?\n\nAsked for: Compare it with last year\n"), p)
        precondition(p.contains("Earlier in this call:\nQ: When does it launch?\nA: In June.\n"))
        precondition(p.contains("Heard earlier in this call, oldest first:\nThem: When does it launch?\n"))
        let none = AskPrompt.user(heard: "", script: script, request: .typed("What is our refund policy?"))
        precondition(none.hasSuffix("\nHeard on the call:\n\(AskPrompt.nothingNew)\n\nAsked for: What is our refund policy?\n"), "from idle with nothing heard")
    }

    check("flow: the Type a follow-up key from idle opens a card that pauses what runs; on a card it changes nothing") {
        var idle = AskFlow()
        precondition(idle.handle(.typeCard, playbackWasRunning: false) == [.pausePlayback] && idle.state == .answer)
        precondition(idle.handle(.close, playbackWasRunning: true) == [.resumePlayback] && idle.state == .idle, "Escape or the x on it gives playback back")
        var card = answerCard()
        precondition(card.handle(.typeCard, playbackWasRunning: true) == [] && card.state == .answer)
        var error = AskFlow()
        _ = error.handle(.pillClick(0), playbackWasRunning: true)
        _ = error.handle(.sendable(true), playbackWasRunning: true)
        _ = error.handle(.pillClick(1), playbackWasRunning: true)
        _ = error.handle(.failed("No answer in 30 s"), playbackWasRunning: true)
        precondition(error.handle(.typeCard, playbackWasRunning: true) == [] && error.state == .answer, "it replaces an error card")
        var listening = AskFlow()
        _ = listening.handle(.pillClick(0), playbackWasRunning: true)
        precondition(listening.handle(.typeCard, playbackWasRunning: true) == [] && listening.state == .listening(since: 0), "never while listening")
    }

    check("flow: a typed follow-up sends a new Ask from the card, without listening, and stops a streaming answer first") {
        var f = answerCard()
        precondition(f.handle(.typed(20), playbackWasRunning: true) == [.cancelAnswer, .send] && f.state == .thinking(since: 20))
        precondition(f.handle(.answerStarted, playbackWasRunning: true) == [] && f.state == .answer, "its answer replaces the card")
        precondition(f.handle(.close, playbackWasRunning: true) == [.resumePlayback])
        var blank = AskFlow()
        _ = blank.handle(.typeCard, playbackWasRunning: true)
        precondition(blank.handle(.typed(5), playbackWasRunning: true) == [.cancelAnswer, .send] && blank.state == .thinking(since: 5), "from the card that holds only the field")
        precondition(blank.handle(.tick(36), playbackWasRunning: true) == [.cancelAnswer] && blank.state == .error("No answer in 30 s"), "the 30 s answer limit applies")
        var stillIdle = AskFlow()
        precondition(stillIdle.handle(.typed(1), playbackWasRunning: true) == [] && stillIdle.state == .idle, "never from idle: the field is always on a card")
        var busy = answerCard()
        _ = busy.handle(.typed(20), playbackWasRunning: true)
        precondition(busy.handle(.typed(21), playbackWasRunning: true) == [] && busy.state == .thinking(since: 20), "nothing while thinking")
        var listening = AskFlow()
        _ = listening.handle(.pillClick(0), playbackWasRunning: true)
        precondition(listening.handle(.typed(2), playbackWasRunning: true) == [] && listening.state == .listening(since: 0))
    }

    check("keys: Type a follow-up is appended at the end, Control-Option-T, and only offered with Ask") {
        precondition(Action.allCases.map(\.rawValue) == ["toggle", "back", "forward", "slower", "faster", "showHide", "ask", "history", "type", "askScreen"],
                     "global key ids are indices of allCases")
        let s = PresenterSettings()
        precondition(s.keys[.type] == "ctrl+opt+t" && s.combo(for: .type) == KeyCombo("ctrl+opt+t")! && KeyCombo("ctrl+opt+t")?.keyCode == 17)
        var seen = Set<String>()
        for a in Action.allCases { precondition(seen.insert(s.keys[a] ?? "").inserted, "\(a): two actions share a default key") }
        precondition(Action.type.needsAsk && !Action.offered(askAvailable: false).contains(.type) && Action.offered(askAvailable: true).dropLast().last == .type)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"keys":{"toggle":"ctrl+opt+p","history":"ctrl+opt+y"}}"#.utf8))
        precondition(old.keys[.type] == "ctrl+opt+t" && old.keys[.history] == "ctrl+opt+y", "an old settings file gets the new key")
    }
}
