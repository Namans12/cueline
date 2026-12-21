import Foundation
import PresenterCore

/// Checks for modes and "My instructions" (the rules built per Ask, the settings that hold them), the call's answer
/// history, and the new Show last answer key.
func askModeChecks() {
    check("rules: General with no instructions is exactly the plain rules, whatever the blanks") {
        precondition(AskPrompt.rules(mode: .general, custom: "") == AskPrompt.rules)
        precondition(AskPrompt.rules(mode: .general, custom: "  \n\t ") == AskPrompt.rules, "only blanks is no instruction")
        let plain: String = AskPrompt.rules
        precondition(AskPrompt.rules(mode: .general, custom: "").utf8.elementsEqual(plain.utf8), "byte for byte")
    }

    check("rules: each mode adds its own Mode line and nothing else; the rules above are untouched") {
        precondition(AskMode.allCases == [.general, .sales, .demo, .interview, .support])
        precondition(AskMode.allCases.map(\.rawValue) == ["general", "sales", "demo", "interview", "support"], "Settings stores these")
        precondition(AskMode.allCases.map(\.displayName) == ["General", "Sales", "Demo", "Interview", "Support"])
        precondition(AskMode.general.instructions.isEmpty)
        let expected: [AskMode: String] = [
            .sales: "Focus on value and the customer's needs, and handle objections calmly.",
            .demo: "Explain features simply and suggest what to show next.",
            .interview: "Answer as a candidate would, with clear examples.",
            .support: "Be patient, give clear fix steps, and confirm understanding.",
        ]
        for (mode, text) in expected {
            precondition(mode.instructions == text, "\(mode)")
            let r = AskPrompt.rules(mode: mode, custom: "")
            precondition(r == AskPrompt.rules + "\n\nMode: \(mode.displayName). \(text)\n\n" + AskPrompt.rulesStillApply, "\(mode): \(r)")
            precondition(r.hasPrefix(AskPrompt.rules) && !r.contains("The presenter's own instructions"), "\(mode)")
            precondition(r.components(separatedBy: "Mode: ").count == 2, "one Mode line")
            for d in dashes { precondition(!mode.instructions.contains(d) && !r.contains(d), "\(mode) has an em or en dash") }
        }
    }

    check("rules: the presenter's own text is trimmed, added under its label, and the closing sentence stays last") {
        let r = AskPrompt.rules(mode: .general, custom: "  Always mention our free trial.\n ")
        precondition(r == AskPrompt.rules + "\n\nThe presenter's own instructions: Always mention our free trial.\n\n" + AskPrompt.rulesStillApply)
        precondition(!r.contains("Mode:"), "General has no Mode line")
        let both = AskPrompt.rules(mode: .sales, custom: "Keep it short.")
        precondition(both.hasSuffix("Mode: Sales. \(AskMode.sales.instructions)\n\nThe presenter's own instructions: Keep it short.\n\n" + AskPrompt.rulesStillApply))
        precondition(AskPrompt.rulesStillApply.contains("tools") && AskPrompt.rulesStillApply.contains("inventing facts") && AskPrompt.rulesStillApply.contains("plain format"))
        for d in dashes { precondition(!AskPrompt.rulesStillApply.contains(d)) }
    }

    check("rules: the presenter's own text stops at 1,000 characters") {
        precondition(AskPrompt.customLimit == 1_000)
        let long = String(repeating: "x", count: 1_500)
        let r = AskPrompt.rules(mode: .general, custom: long)
        precondition(r.contains(String(repeating: "x", count: 1_000)) && !r.contains(String(repeating: "x", count: 1_001)))
        let exact = AskPrompt.rules(mode: .general, custom: String(repeating: "y", count: 1_000))
        precondition(exact.contains(String(repeating: "y", count: 1_000)))
        // Blanks before the text do not use up the limit, and a cut that ends in a blank is trimmed.
        let padded = AskPrompt.rules(mode: .general, custom: String(repeating: " ", count: 50) + String(repeating: "z", count: 999) + " tail")
        precondition(padded.contains(String(repeating: "z", count: 999)) && !padded.contains("tail"))
        precondition(padded.contains("z\n\n" + AskPrompt.rulesStillApply), "no blank left before the closing sentence")
        precondition(AskPrompt.rules(mode: .general, custom: String(repeating: "é", count: 1_200)).contains(String(repeating: "é", count: 1_000)))
    }

    check("rules: they reach the assistants' system text and stdin, not just the plain rules") {
        let custom = AskPrompt.rules(mode: .interview, custom: "Say I have 5 years of experience.")
        precondition(custom != AskPrompt.rules)
        let claude = Assistant.claude.arguments(plan: .plain, askModel: "haiku", rules: custom, prompt: "q")
        precondition(claude.last == custom && claude[claude.count - 2] == "--append-system-prompt", "Claude: the system prompt argument")
        precondition(Assistant.claude.stdinText(rules: custom, user: "q") == "q")
        precondition(Assistant.codex.stdinText(rules: custom, user: "q")?.hasPrefix("Instructions:\n" + custom) == true, "Codex: leads the stdin text")
        precondition(!Assistant.codex.arguments(plan: .plain, askModel: "haiku", rules: custom, prompt: "q").contains(custom))
        let agy = Assistant.antigravity.arguments(plan: .plain, askModel: "haiku", rules: custom, prompt: "q")
        precondition(agy.contains("Instructions:\n" + custom + "\n\nq"), "Antigravity: in its prompt argument")
    }

    check("settings: askMode and askInstructions default, decode from old JSON, survive bad values and round trip") {
        let s = PresenterSettings()
        precondition(s.askMode == .general && s.askInstructions == "")
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"theme":"glass","askModel":"sonnet"}"#.utf8))
        precondition(old.askMode == .general && old.askInstructions == "" && old.askModel == "sonnet" && old.theme == "glass")
        let bad = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askMode":"pirate","askInstructions":7}"#.utf8))
        precondition(bad.askMode == .general && bad.askInstructions == "", "an unknown mode or a wrong type falls back")
        let kept = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askMode":"support","askInstructions":"Be kind."}"#.utf8))
        precondition(kept.askMode == .support && kept.askInstructions == "Be kind.")
        let round = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(kept))
        precondition(round == kept && round.askMode == .support && round.askInstructions == "Be kind.", "both are saved")
        let long = String(repeating: "a", count: 1_300)
        let cut = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askInstructions":"\#(long)"}"#.utf8))
        precondition(cut.askInstructions.count == 1_000, "stored text over the limit is cut on load")
        let json = String(data: try JSONEncoder().encode(PresenterSettings()), encoding: .utf8) ?? ""
        precondition(json.contains("askMode") && json.contains("askInstructions"))
    }

    check("history: keeps the last 20 answers, oldest first, with their question, answer and time") {
        var h = AskHistory()
        precondition(h.isEmpty && h.count == 0 && AskHistory.limit == 20 && h.shown == nil)
        let t0 = Date(timeIntervalSince1970: 1_000)
        for i in 1...25 { h.add(question: "Q\(i)", answer: "A\(i)", at: t0.addingTimeInterval(Double(i))) }
        precondition(h.count == 20 && h.entries.first?.question == "Q6" && h.entries.last?.question == "Q25")
        precondition(h.entries.last == AskHistoryEntry(question: "Q25", answer: "A25", at: t0.addingTimeInterval(25)))
    }

    check("history: only a whole or cut-off answer is recorded") {
        var h = AskHistory()
        h.record(question: "a", .done("Yes."))
        h.record(question: "b", .cutOff("Part (cut off)"))
        for o: AskAnswer.Outcome in [.ignore, .text("so far"), .failed("No answer in 30 s")] { h.record(question: "x", o) }
        precondition(h.entries.map(\.question) == ["a", "b"] && h.entries.map(\.answer) == ["Yes.", "Part (cut off)"])
    }

    check("history: paging steps older and newer, stops at both ends, and the live card counts as the newest") {
        var h = AskHistory()
        precondition(!h.page(-1) && !h.page(1) && !h.openNewest() && h.viewing == nil, "empty: nothing moves")
        for i in 1...3 { h.add(question: "Q\(i)", answer: "A\(i)") }
        precondition(!h.page(1) && h.viewing == nil, "the live card is the newest: nothing newer")
        precondition(h.page(-1) && h.viewing == 1 && h.shown?.question == "Q2", "first step older from the live card")
        precondition(h.page(-1) && h.viewing == 0 && h.shown?.question == "Q1")
        precondition(!h.page(-1) && h.viewing == 0, "stops at the oldest")
        precondition(h.page(1) && h.viewing == 1 && h.page(1) && h.viewing == 2)
        precondition(!h.page(1) && h.viewing == 2, "stops at the newest")
        precondition(!h.page(0), "no direction, no move")
        h.stopViewing()
        precondition(h.viewing == nil && h.shown == nil && h.count == 3, "stopping keeps the entries")
        precondition(h.openNewest() && h.viewing == 2 && h.shown?.answer == "A3")
        h.add(question: "Q4", answer: "A4")
        precondition(h.viewing == nil && h.count == 4, "a new answer ends any paging")
    }

    check("history: a full history still pages through all 20, and clear forgets everything") {
        var h = AskHistory()
        for i in 1...30 { h.add(question: "Q\(i)", answer: "A\(i)") }
        precondition(h.openNewest() && h.viewing == 19)
        var steps = 0
        while h.page(-1) { steps += 1 }
        precondition(steps == 19 && h.viewing == 0 && h.shown?.question == "Q11")
        h.clear()
        precondition(h.isEmpty && h.viewing == nil && h.shown == nil && !h.openNewest())
    }

    check("keys: the ids of the existing actions are unchanged and Show last answer is appended at the end") {
        precondition(Array(Action.allCases.map(\.rawValue).prefix(8)) == ["toggle", "back", "forward", "slower", "faster", "showHide", "ask", "history"],
                     "global key ids are indices of allCases")
        precondition(Action.allCases.firstIndex(of: .ask) == 6 && Action.allCases.firstIndex(of: .history) == 7, "later keys go after it (Type a follow-up)")
        let s = PresenterSettings()
        precondition(s.keys[.history] == "ctrl+opt+r" && s.combo(for: .history) == KeyCombo("ctrl+opt+r")!)
        precondition(KeyCombo("ctrl+opt+r")?.keyCode == 15)
        var seen = Set<String>()
        for a in Action.allCases { precondition(seen.insert(s.keys[a] ?? "").inserted, "\(a): two actions share a default key") }
        precondition(Action.history.needsAsk && Action.ask.needsAsk && !Action.faster.needsAsk)
        let without = Action.offered(askAvailable: false)
        precondition(!without.contains(.history) && !without.contains(.ask) && without == Action.allCases.filter { !$0.needsAsk })
        precondition(Action.offered(askAvailable: true) == Action.allCases)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"keys":{"toggle":"ctrl+opt+p"}}"#.utf8))
        precondition(old.keys[.history] == "ctrl+opt+r" && old.combo(for: .toggle) == KeyCombo("ctrl+opt+p")!, "an old settings file gets the new key")
    }
    check("keys: two actions on one combo are found, the later one loses, and nothing is found by default") {
        let all = Action.offered(askAvailable: true)
        precondition(PresenterSettings().keyConflicts(in: all).isEmpty, "the defaults share no key")
        var s = PresenterSettings()
        s.keys[.faster] = "ctrl+opt+r"   // a user who had already given the new default key to another action
        let found = s.keyConflicts(in: all)
        precondition(found == [.history: .faster], "Show last answer is the later action, so it is the one that gives way: \(found)")
        s.keys[.toggle] = "ctrl+opt+r"
        precondition(s.keyConflicts(in: all) == [.faster: .toggle, .history: .toggle], "all name the first holder")
        precondition(s.keyConflicts(in: all.filter { $0 != .history }) == [.faster: .toggle], "only the offered actions count")
        var cased = PresenterSettings()
        cased.keys[.back] = "CTRL+OPT+UP"
        precondition(cased.keyConflicts(in: all).isEmpty, "back on its own default is no conflict with itself")
        cased.keys[.forward] = "ctrl+opt+up"
        precondition(cased.keyConflicts(in: all) == [.forward: .back], "case does not matter")
    }

    check("rules: control characters other than a new line and a tab are dropped from the presenter's text") {
        let r = AskPrompt.rules(mode: .general, custom: "Be\u{0}kind\u{7}.\nSecond\tline\u{1B}[0m\r\u{85}")
        precondition(r.contains("The presenter's own instructions: Bekind.\nSecond\tline[0m"), r)
        precondition(!r.unicodeScalars.contains { $0.properties.generalCategory == .control && $0 != "\n" && $0 != "\t" } || r.contains("\n"), "no stray control scalar")
        for u in r.unicodeScalars where u.properties.generalCategory == .control { precondition(u == "\n" || u == "\t", "control \(u.value)") }
        precondition(r.hasSuffix("\n\n" + AskPrompt.rulesStillApply), "the closing sentence survives a NUL")
        precondition(AskPrompt.rules(mode: .general, custom: "\u{0}\u{1}") == AskPrompt.rules, "only control characters is no instruction")
        precondition(AskPrompt.rules(mode: .general, custom: "Café 日本語 \u{1F600}").contains("Café 日本語 \u{1F600}"), "ordinary text is kept")
    }
}
