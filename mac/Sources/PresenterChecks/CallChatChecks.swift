import Foundation
import PresenterCore

private func ref(_ id: String, folder: String? = nil) -> ChatRef {
    ChatRef(id: id, title: "T", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: folder)
}

private let now = Date(timeIntervalSince1970: 1_800_000_000)

private func plan(_ calls: inout CallChats, _ a: Assistant, picked: ChatRef? = nil, save: Bool = false) -> ChatPlan {
    calls.plan(assistant: a, picked: picked, save: save, folderExists: { _ in true }, now: now)
}

/// Checks for the chat of the current call: when it is known, kept, shown and forgotten.
func callChatChecks() {
    check("call chat: with nothing changed there is no chat, and every Ask is the plain Ask of today") {
        var calls = CallChats()
        for a in [Assistant.claude, .codex] {
            let p = plan(&calls, a)
            precondition(p == .plain, "\(a) \(p)")
            calls.finished(.done("ok"), session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: false) == nil, "\(a): not saved, nothing to open later")
            precondition(plan(&calls, a) == .plain, "\(a): the next Ask is plain again")
        }
    }

    check("call chat: a fork that reports the chat it was forked from is not recorded (the next Ask would append to the user's own chat)") {
        var calls = CallChats()
        let p = plan(&calls, .claude, picked: ref("orig"), save: true)
        precondition(p.fork && p.continueId == "orig")
        calls.finished(.done("ok"), session: "orig", plan: p)
        precondition(calls.current(assistant: .claude, pickedId: "orig", save: true) == nil, "same id: nothing recorded")
        let p2 = plan(&calls, .claude, picked: ref("orig"), save: true)
        precondition(p2.fork && p2.continueId == "orig", "so the next Ask forks again")
        calls.finished(.done("ok"), session: "new1", plan: p2)
        precondition(calls.current(assistant: .claude, pickedId: "orig", save: true)?.id == "new1", "a new id is kept")
    }

    check("call chat: saving keeps the first Ask's chat, and later Asks continue it with nothing sent again") {
        var calls = CallChats()
        let first = plan(&calls, .codex, save: true)
        precondition(first.continueId == nil && first.save && first.includeEarlier)
        calls.finished(.done("ok"), session: "t1", plan: first)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true) == CallChat(assistant: .codex, id: "t1", folder: nil))
        let second = plan(&calls, .codex, save: true)
        precondition(second.continueId == "t1" && !second.fork && !second.includeEarlier, "\(second)")
        calls.finished(.done("ok"), session: "t1", plan: second)
        precondition(plan(&calls, .codex, save: true).continueId == "t1")
        calls.finished(.done("ok"), session: "t2", plan: second)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true)?.id == "t2", "the latest id the assistant reports")
    }

    check("call chat: an Ask that gave no id or did not answer leaves no chat") {
        var calls = CallChats()
        let p = plan(&calls, .claude, save: true)
        calls.finished(.done("ok"), session: nil, plan: p)
        precondition(calls.current(assistant: .claude, pickedId: nil, save: true) == nil)
        precondition(plan(&calls, .claude, save: true).continueId == nil)
    }

    check("call chat: a cut-off Ask (timed out after some text) never records the chat, and nor does one that failed") {
        for a in Assistant.allCases {
            var calls = CallChats()
            let p = plan(&calls, a, save: true)
            calls.finished(.cutOff("half (cut off)"), session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: true) == nil, "\(a) cut off")
            calls.finished(.failed("No answer in 30 s"), session: "s1", plan: p)
            calls.finished(.text("half"), session: "s1", plan: p)
            calls.finished(.ignore, session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: true) == nil, "\(a) failed or unfinished")
            precondition(plan(&calls, a, save: true).continueId == nil, "\(a): the next Ask starts a new chat")
        }
        var calls = CallChats()
        let first = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: first)
        let second = plan(&calls, .codex, save: true)
        calls.finished(.cutOff("x (cut off)"), session: "t2", plan: second)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true)?.id == "t1", "a cut-off later Ask keeps the chat as it was")
    }

    check("call chat: a changed assistant, picked chat or save switch starts the call over") {
        var calls = CallChats()
        let p = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: p)
        precondition(calls.current(assistant: .claude, pickedId: nil, save: true) == nil, "another assistant")
        precondition(calls.current(assistant: .codex, pickedId: "x", save: true) == nil, "another picked chat")
        precondition(calls.current(assistant: .codex, pickedId: nil, save: false) == nil, "the switch turned off")
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true)?.id == "t1", "the same settings still show it")
        let off = plan(&calls, .codex, save: false)
        precondition(off == .plain, "\(off)")
        let back = plan(&calls, .codex, save: true)
        precondition(back.continueId == nil && back.includeEarlier, "turning it back on is a new chat: the old one is forgotten")
    }

    check("call chat: a new script (reset) forgets the chat, even for an Ask still answering") {
        var calls = CallChats()
        let p = plan(&calls, .codex, save: true)
        calls.reset()
        calls.finished(.done("ok"), session: "late", plan: p)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true) == nil, "an answer from the old call is not this call's chat")
        let q = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: q)
        calls.reset()
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true) == nil)
    }

    check("call chat: Claude saving after a picked chat forks once, then runs the fork in the picked chat's folder") {
        var calls = CallChats()
        let pick = ref("p1", folder: "/Users/x/proj")
        let first = plan(&calls, .claude, picked: pick, save: true)
        precondition(first.continueId == "p1" && first.fork && first.folder == "/Users/x/proj")
        calls.finished(.done("ok"), session: "fork1", plan: first)
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: true)
                     == CallChat(assistant: .claude, id: "fork1", folder: "/Users/x/proj"))
        let second = plan(&calls, .claude, picked: pick, save: true)
        precondition(second.continueId == "fork1" && !second.fork && second.folder == "/Users/x/proj" && !second.includeEarlier)
    }

    check("call chat: Antigravity stays in one conversation whatever the save switch") {
        var calls = CallChats()
        let first = plan(&calls, .antigravity)
        precondition(first.continueId == nil && first.includeEarlier)
        calls.finished(.done("ok"), session: "g1", plan: first)
        precondition(calls.current(assistant: .antigravity, pickedId: nil, save: false) == CallChat(assistant: .antigravity, id: "g1", folder: nil))
        let second = plan(&calls, .antigravity)
        precondition(second.continueId == "g1" && !second.fork && !second.includeEarlier, "\(second)")
    }

    check("call chat: Antigravity with a picked chat adds to it, and sends earlier Asks only for the first") {
        var calls = CallChats()
        let pick = ref("g9")
        let first = plan(&calls, .antigravity, picked: pick)
        precondition(first.continueId == "g9" && !first.fork && first.includeEarlier)
        calls.finished(.done("ok"), session: "g9", plan: first)
        let second = plan(&calls, .antigravity, picked: pick)
        precondition(second.continueId == "g9" && !second.includeEarlier, "\(second)")
        calls.reset()
        precondition(plan(&calls, .antigravity, picked: pick).includeEarlier, "a new call sends nothing it does not have, but would send earlier ones")
    }

    check("call chat: the open-later command for the chat shown") {
        let ask = "/Users/x/Library/Application Support/Cueline/ask"
        precondition(CallChat(assistant: .claude, id: "s1", folder: nil).openLater(askFolder: ask) == "cd '\(ask)' && claude --resume s1")
        precondition(CallChat(assistant: .codex, id: "t1", folder: nil).openLater(askFolder: ask) == "codex resume t1")
        precondition(CallChat(assistant: .antigravity, id: "g1", folder: nil).openLater(askFolder: ask) == "agy --conversation g1")
    }
}
