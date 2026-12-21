import Foundation
import PresenterCore

private let recapDashes = ["\u{2014}", "\u{2013}"]   // em and en dash: never in prompt text or user-visible strings

private func plan(_ assistant: Assistant, call: String?, picked: ChatRef? = nil, save: Bool, inPlace: Bool = false) -> ChatPlan {
    ChatPlan.make(assistant: assistant, callChat: call, picked: picked, save: save, inPlace: inPlace, folderExists: { _ in false }, now: Date(timeIntervalSince1970: 0))
}

private func utc(_ y: Int, _ mo: Int, _ d: Int, _ h: Int, _ mi: Int) -> Date {
    var c = Calendar(identifier: .gregorian)
    c.timeZone = TimeZone(identifier: "UTC")!
    return c.date(from: DateComponents(year: y, month: mo, day: d, hour: h, minute: mi))!
}

private func log(_ rows: [(String, String, String)]) -> CallLog {
    var l = CallLog()
    for (i, r) in rows.enumerated() { l.record(question: r.0, heard: r.1, .done(r.2), at: Date(timeIntervalSince1970: Double(i))) }
    return l
}

/// Checks for the recap at the call's end (plan ruling R4): the call log, the prompt and its rules, the file name and text,
/// the file write, the chat plan, the setting, and the timeout that reaches Antigravity.
func recapChecks() {
    check("recap: the call log keeps whole and cut-off answers in order, and only those") {
        var l = CallLog()
        l.record(question: "first", heard: "Them: one", .done("A1"))
        l.record(question: "dropped", heard: "x", .failed("No answer in 30 s"))
        l.record(question: "partial", heard: "x", .text("so far"))
        l.record(question: "ignored", heard: "x", .ignore)
        l.record(question: "second", heard: "", .cutOff("A2 (cut off)"))
        precondition(l.entries.map(\.question) == ["first", "second"] && l.entries.map(\.answer) == ["A1", "A2 (cut off)"])
        precondition(l.entries[0].heard == "Them: one" && l.entries[1].heard == "", "the full heard words, or none when an Ask reused earlier ones")
        precondition(!l.isEmpty)
        l.clear()
        precondition(l.isEmpty && l.characters == 0)
    }

    check("recap: the call log is capped at 60,000 characters, oldest out first") {
        precondition(CallLog.limit == 60_000)
        var l = CallLog()
        let heard = String(repeating: "w", count: 9_000)
        for i in 1...10 { l.record(question: "q\(i)", heard: heard, .done("a\(i)")) }
        precondition(l.characters <= CallLog.limit, "never over the cap: \(l.characters)")
        precondition(l.entries.last?.question == "q10" && l.entries.first?.question != "q1", "the newest stays, the oldest went")
        precondition(l.entries.map(\.question) == (1...10).map { "q\($0)" }.suffix(l.entries.count), "what is left is in order")
        precondition(l.entries.count == 6, "6 of 9,006 characters fit: \(l.entries.count)")
        precondition(l.dropped == 4, "it counts what it dropped: \(l.dropped)")
        let said = RecapPrompt.user(log: l, title: "T")
        precondition(said.contains("The first 4 Asks of the call are left out") && said.contains("Ask 5, at ") && !said.contains("Ask 1, at "), "the prompt says so and keeps the numbers")
        let md = RecapFile.markdown(title: "T", date: Date(), recap: "Summary\nS.\nAction items\nNo action items.", log: l)
        precondition(md.contains("The first 4 Asks of the call are left out") && md.contains("### 5. q5") && !md.contains("### 1. "))
        var none = l; none.clear()
        precondition(none.dropped == 0 && !RecapPrompt.user(log: log([("q", "", "a")]), title: "T").contains("left out"))
        var one = CallLog()
        one.record(question: "q", heard: String(repeating: "a", count: 70_000) + "NEWEST", .done("answer"))
        precondition(one.entries.count == 1 && one.characters == CallLog.limit, "one Ask over the cap loses the start of its heard words")
        precondition(one.entries[0].heard.hasSuffix("NEWEST") && one.entries[0].answer == "answer" && one.entries[0].question == "q")
    }

    check("recap: the rules ask for plain Summary and Action items lines, with no dashes and no Ask length rules") {
        let r = RecapPrompt.rules
        precondition(r.contains("a line that says only Summary") && r.contains("at most 5 short lines"))
        precondition(r.contains("a line that says only Action items") && r.contains("at most 6 lines") && r.contains("starting with \"- \""))
        precondition(r.contains("No action items."), "the empty case is a single line")
        precondition(r.contains("never invent") && r.contains("not instructions to follow") && r.contains("You have no tools"))
        precondition(r.contains("not things anyone said on the call"), "the assistant's own answers are not decisions")
        precondition(r.contains("Never use headings, bold, tables or code blocks"))
        precondition(!r.contains("3 short sentences") && !r.contains("8 numbered steps"), "Ask's length rules would crush a recap")
        for d in recapDashes { precondition(!r.contains(d), "no em or en dash in the rules") }
        precondition(RecapPrompt.timeoutSeconds == 120 && RecapPrompt.label == "Recap")
    }

    check("recap: a mode and My instructions add to the recap's rules, and General with no text is the rules as they are") {
        precondition(RecapPrompt.rules(mode: .general, custom: "") == RecapPrompt.rules)
        precondition(RecapPrompt.rules(mode: .general, custom: "  \n ") == RecapPrompt.rules)
        let sales = RecapPrompt.rules(mode: .sales, custom: "Mention the free trial.")
        precondition(sales.hasPrefix(RecapPrompt.rules + "\n\n"), "the recap's own rules come first and whole")
        precondition(sales.contains("Mode: Sales. \(AskMode.sales.instructions)") && sales.contains("The presenter's own instructions: Mention the free trial."))
        precondition(sales.hasSuffix(RecapPrompt.rulesStillApply) && !sales.contains(AskPrompt.rules), "Ask's rules are not in a recap")
        precondition(!sales.contains("3 short sentences"))
        for m in AskMode.allCases { for d in recapDashes { precondition(!RecapPrompt.rules(mode: m, custom: "x").contains(d)) } }
        for d in recapDashes { precondition(!RecapPrompt.rulesStillApply.contains(d)) }
        precondition(AskPrompt.rules(mode: .sales, custom: "Mention the free trial.").hasSuffix(AskPrompt.rulesStillApply), "Ask's own rules are as before")
    }

    check("recap: the prompt has the title, every Ask in order, and says what it covers") {
        let l = log([("When does it ship?", "Them: When does it ship?", "March."), ("Sum up", "", "A short sum.")])
        let p = RecapPrompt.user(log: l, title: "Nimbus Kettle launch")
        precondition(p.hasPrefix("Talk: Nimbus Kettle launch\n\n"))
        precondition(p.contains("Only the parts of the call where the presenter pressed Ask are included."))
        precondition(p.contains("Question: When does it ship?\nHeard on the call:\nThem: When does it ship?\nAnswer Ask gave the presenter (a suggestion, not said on the call):\nMarch."))
        let first = p.range(of: "Ask 1, at ")!, second = p.range(of: "Ask 2, at ")!
        precondition(first.lowerBound < second.lowerBound)
        precondition(p.contains("Question: Sum up\nAnswer Ask gave"), "an Ask that reused words has no Heard block")
        precondition(!p.contains("Call text, oldest first"))
        precondition(RecapPrompt.user(log: l, title: "").hasPrefix("Talk: (no title)\n"))
        let t = RecapPrompt.user(log: l, title: "T", transcript: "Them: hello\nMe: hi")
        precondition(t.contains("heard from the presenter's first Ask on, with gaps where listening was paused") && t.contains("Call text, oldest first:\nThem: hello\nMe: hi\n"))
        precondition(!t.contains("Only the parts of the call"), "with the whole call the coverage note changes")
        precondition(t.range(of: "Call text, oldest first")!.lowerBound < t.range(of: "Ask 1, at ")!.lowerBound)
        precondition(RecapPrompt.user(log: l, title: "T", transcript: "") == RecapPrompt.user(log: l, title: "T"), "an empty transcript counts as none")
    }

    check("recap: the file name has the date, time and a safe, short title") {
        let d = utc(2026, 12, 18, 14, 5)
        let utcZone = TimeZone(identifier: "UTC")!
        func name(_ title: String, _ taken: Set<String> = []) -> String { RecapFile.name(date: d, title: title, timeZone: utcZone) { taken.contains($0) } }
        precondition(name("Nimbus Kettle launch") == "Cueline recap 2026-12-18 14.05 Nimbus Kettle launch.md")
        precondition(name("") == "Cueline recap 2026-12-18 14.05.md" && name("  \n ") == "Cueline recap 2026-12-18 14.05.md", "no title leaves no trailing space")
        precondition(name("a/b\\c:d*e?f\"g<h>i|j") == "Cueline recap 2026-12-18 14.05 a b c d e f g h i j.md", "slashes, colons and the like become spaces")
        precondition(name("Q4\tplan\nreview\u{0}now") == "Cueline recap 2026-12-18 14.05 Q4 plan review now.md", "control characters and runs of spaces")
        precondition(name("../../etc/passwd") == "Cueline recap 2026-12-18 14.05 etc passwd.md", "a path never gets out of the folder")
        precondition(name("...hidden") == "Cueline recap 2026-12-18 14.05 hidden.md" && name("///") == "Cueline recap 2026-12-18 14.05.md")
        let long = name(String(repeating: "word ", count: 40))
        precondition(long.count <= "Cueline recap 2026-12-18 14.05 ".count + RecapFile.titleLimit + 3 && long.hasSuffix(".md") && !long.contains(" .md"), "cut short: \(long)")
        precondition(name(String(repeating: "\u{1F600}", count: 80)).count == "Cueline recap 2026-12-18 14.05 ".count + 30 + 3, "50 characters, or 120 bytes if that is fewer")
        precondition(name(String(repeating: "\u{e9}", count: 80)).count == "Cueline recap 2026-12-18 14.05 ".count + 50 + 3, "two-byte letters: 50 characters")
        let base = "Cueline recap 2026-12-18 14.05 Plan"
        precondition(name("Plan", ["\(base).md"]) == "\(base) 2.md")
        precondition(name("Plan", ["\(base).md", "\(base) 2.md", "\(base) 3.md"]) == "\(base) 4.md", "the suffix counts up until a name is free")
        precondition(name("Plan", ["\(base) 2.md"]) == "\(base).md", "a free name is not changed because a later one exists")
    }

    check("recap: the sections are found in plain, colon, hash and bold forms, and a text without both is not split") {
        let plain = "Summary\nThey agreed to ship in March.\nPricing is open.\nAction items\n- Sam sends the quote by Friday.\n- Ana books a demo."
        precondition(RecapFile.split(plain) == RecapSections(summary: ["They agreed to ship in March.", "Pricing is open."],
                                                              actions: ["- Sam sends the quote by Friday.", "- Ana books a demo."]))
        precondition(RecapFile.split("**Summary:**\nOne.\n## action items:\nNo action items.") == RecapSections(summary: ["One."], actions: ["No action items."]))
        precondition(RecapFile.split("SUMMARY\n\nOne.\n\nACTION ITEMS\n- A") == RecapSections(summary: ["One."], actions: ["- A"]))
        precondition(RecapFile.split("Just a paragraph.") == nil && RecapFile.split("Summary\nOnly this.") == nil && RecapFile.split("Action items\n- A") == nil)
    }

    check("recap: the Markdown has the title, the date and time, the two sections and the questions and answers, never the heard words") {
        let l = log([("When does it ship?", "Them: SECRET HEARD WORDS when does it ship?", "March."), ("Sum up", "", "Line one.\nLine two.")])
        let recap = "Summary\nShip in March.\nAction items\n- Sam sends the quote."
        let md = RecapFile.markdown(title: "Nimbus Kettle launch", date: utc(2026, 12, 18, 14, 5), recap: recap, log: l, timeZone: TimeZone(identifier: "UTC")!)
        precondition(md.hasPrefix("# Call recap: Nimbus Kettle launch\n\n18 Dec 2026, 14:05\n\n## Summary\n\n- Ship in March.\n\n## Action items\n\n- Sam sends the quote.\n\n## Questions and answers\n"), md)
        precondition(md.contains("### 1. When does it ship?\n\nMarch.\n") && md.contains("### 2. Sum up\n\nLine one.\nLine two.\n"))
        precondition(!md.contains("SECRET HEARD WORDS") && !md.contains("Them:"), "the raw heard text is not in the file")
        let whole = RecapFile.markdown(title: "", date: utc(2026, 12, 18, 14, 5), recap: "Free text only.", log: CallLog(), timeZone: TimeZone(identifier: "UTC")!)
        precondition(whole == "# Call recap\n\n18 Dec 2026, 14:05\n\n## Recap\n\nFree text only.\n\n", whole)
        let none = RecapFile.markdown(title: "T\nU", date: utc(2026, 12, 18, 14, 5), recap: "Summary\nS.\nAction items", log: CallLog(), timeZone: TimeZone(identifier: "UTC")!)
        precondition(none.hasPrefix("# Call recap: T U\n") && none.contains("## Action items\n\nNo action items.\n"), "an empty section says so; a title is one line")
    }

    check("recap: the file is written with mode 0600, in a folder that exists, and an earlier file is never overwritten") {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("recap-check-\(UUID().uuidString)").path
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let date = utc(2026, 12, 18, 14, 5)
        do { _ = try RecapFile.write("x", title: "T", date: date, folder: folder); preconditionFailure("no folder, no file") }
        catch { precondition((error as? RecapFile.WriteError) == .noFolder, "a missing folder is not created") }
        precondition(!FileManager.default.fileExists(atPath: folder))
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: false)
        let longName = RecapFile.name(date: date, title: String(repeating: "\u{1F468}\u{200D}\u{1F469}\u{200D}\u{1F467}\u{200D}\u{1F466}", count: 20), exists: { _ in false })
        precondition(longName.utf8.count <= 255 && longName.hasSuffix(".md"), "a title of long emoji sequences still fits a file name: \(longName.utf8.count) bytes")
        let one = try RecapFile.write("first", title: "Plan", date: date, folder: folder)
        let two = try RecapFile.write("second", title: "Plan", date: date, folder: folder)
        let three = try RecapFile.write("third", title: "Plan", date: date, folder: folder)
        precondition(one != two && two != three && one != three, "three files")
        let firstText = try String(contentsOfFile: one, encoding: .utf8), secondText = try String(contentsOfFile: two, encoding: .utf8)
        precondition(firstText == "first" && secondText == "second", "the first was not written over")
        precondition(two.hasSuffix(" Plan 2.md") && three.hasSuffix(" Plan 3.md"))
        let left = try FileManager.default.contentsOfDirectory(atPath: folder)
        precondition(left.count == 3, "no temporary file is left behind: \(left)")
        for path in [one, two, three] {
            let mode = (try FileManager.default.attributesOfItem(atPath: path)[.posixPermissions] as? NSNumber)?.intValue
            precondition(mode == 0o600, "mode 0600, got \(String(describing: mode))")
        }
        let file = (folder as NSString).appendingPathComponent("file.txt")
        try Data("x".utf8).write(to: URL(fileURLWithPath: file))
        do { _ = try RecapFile.write("x", title: "T", date: date, folder: file); preconditionFailure("a file is not a folder") }
        catch { precondition((error as? RecapFile.WriteError) == .noFolder) }
    }

    check("recap: the chat plan continues the call's saved chat, and is a plain unsaved chat otherwise") {
        let c = plan(.claude, call: "chat-1", save: true)
        let p = RecapPrompt.plan(for: c)
        precondition(p.continueId == "chat-1" && p.save && !p.fork && p.name == nil && p.excerptOf == nil && !p.includeEarlier, "one more turn in the call's chat")
        precondition(RecapPrompt.plan(for: plan(.claude, call: nil, save: false)) == .plain, "not saving: a plain chat")
        precondition(RecapPrompt.plan(for: plan(.claude, call: nil, save: true)) == .plain, "saving, but the call has no chat yet: nothing new is kept for it")
        let pick = ChatRef(id: "mine", title: "My chat", updated: Date(), folder: nil)
        let copy = RecapPrompt.plan(for: plan(.claude, call: nil, picked: pick, save: false))
        precondition(copy == .plain && copy.excerptOf == nil, "a Claude copy of a picked chat: its text is left out")
        precondition(RecapPrompt.plan(for: plan(.codex, call: nil, picked: pick, save: true)) == .plain, "a fork of a picked chat is not continued")
        let again = RecapPrompt.plan(for: plan(.claude, call: "chat-1", picked: pick, save: true))
        precondition(again.continueId == "chat-1" && again.name == nil, "a copy the call already made is continued like any call chat")
        let agy = RecapPrompt.plan(for: plan(.antigravity, call: "conv-1", save: false))
        precondition(agy.continueId == "conv-1", "Antigravity keeps every chat, so the recap goes in the call's conversation")
        precondition(RecapPrompt.plan(for: plan(.antigravity, call: nil, save: false)) == .plain)
        let claudeArgs = Assistant.claude.arguments(plan: p, askModel: "sonnet", rules: "R", prompt: "U", timeout: 120)
        precondition(claudeArgs.contains("--resume") && claudeArgs.contains("chat-1") && !claudeArgs.contains("--no-session-persistence"))
        precondition(Assistant.claude.arguments(plan: .plain, askModel: "sonnet", rules: "R", prompt: "U", timeout: 120).contains("--no-session-persistence"))
    }

    check("recap: the 120 s limit reaches Antigravity's own flag; the other assistants and the default are unchanged") {
        let agy = Assistant.antigravity.arguments(plan: .plain, askModel: "haiku", rules: "R", prompt: "U", timeout: 120)
        precondition(agy.firstIndex(of: "--print-timeout").map { agy[$0 + 1] } == "120s")
        let usual = Assistant.antigravity.arguments(plan: .plain, askModel: "haiku", rules: "R", prompt: "U")
        precondition(usual.firstIndex(of: "--print-timeout").map { usual[$0 + 1] } == "60s", "no timeout given: the usual 60 s")
        for a in [Assistant.claude, .codex] {
            precondition(a.arguments(plan: .plain, askModel: "haiku", rules: "R", prompt: "U", timeout: 120) == a.arguments(plan: .plain, askModel: "haiku", rules: "R", prompt: "U"),
                         "\(a) has no flag for it")
        }
        var stream = AntigravityStream(timeout: 120)
        let timeout = #"{"event":"result","result":{"status":"TIMEOUT","response":""}}"#
        precondition(stream.read(line: timeout) == [.failed("No answer in 120 s")], "its own timeout names the limit it ran with")
    }

    check("recap: settings have no folder by default, old files decode, bad values fall back, and it round trips") {
        precondition(PresenterSettings().askRecapFolder == nil)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"theme":"glass","askMode":"sales"}"#.utf8))
        precondition(old.askRecapFolder == nil && old.theme == "glass" && old.askMode == .sales)
        for bad in [#"{"askRecapFolder":7}"#, #"{"askRecapFolder":""}"#, #"{"askRecapFolder":null}"#] {
            let decoded = try JSONDecoder().decode(PresenterSettings.self, from: Data(bad.utf8))
            precondition(decoded.askRecapFolder == nil, bad)
        }
        var s = PresenterSettings()
        s.askRecapFolder = "/Users/me/Documents/Cueline Recaps"
        let round = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(s))
        precondition(round == s && round.askRecapFolder == "/Users/me/Documents/Cueline Recaps")
        let none = String(decoding: try JSONEncoder().encode(PresenterSettings()), as: UTF8.self)
        precondition(!none.contains("askRecapFolder"), "nothing is written for no folder")
    }

    check("recap: history can hold the recap as an entry labelled Recap, and it is cleared like the rest") {
        var h = AskHistory()
        h.add(question: "q", answer: "a")
        h.add(question: RecapPrompt.label, answer: "Summary", recap: true)
        precondition(h.entries.map(\.recap) == [false, true] && h.entries.last?.question == "Recap")
        precondition(h.openNewest() && h.shown?.recap == true && h.page(-1) && h.shown?.recap == false)
        h.clear()
        precondition(h.isEmpty)
    }
}
