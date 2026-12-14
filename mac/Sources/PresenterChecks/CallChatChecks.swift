import Foundation
import PresenterCore

private func ref(_ id: String, folder: String? = nil) -> ChatRef {
    ChatRef(id: id, title: "T", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: folder)
}

private let now = Date(timeIntervalSince1970: 1_800_000_000)

private func plan(_ calls: inout CallChats, _ a: Assistant, picked: ChatRef? = nil, save: Bool = false,
                  inPlace: Bool = false) -> ChatPlan {
    calls.plan(assistant: a, picked: picked, save: save, inPlace: inPlace, folderExists: { _ in true }, now: now)
}

/// Checks for the chat of the current call: when it is known, kept, shown and forgotten.
func callChatChecks() {
    check("call chat: with nothing changed there is no chat, and every Ask is the plain Ask of today") {
        var calls = CallChats()
        for a in [Assistant.claude, .codex] {
            let p = plan(&calls, a)
            precondition(p == .plain, "\(a) \(p)")
            calls.finished(.done("ok"), session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: false, inPlace: false) == nil, "\(a): not saved, nothing to open later")
            precondition(plan(&calls, a) == .plain, "\(a): the next Ask is plain again")
        }
    }

    check("call chat: a Codex fork that reports the chat it was forked from is not recorded (the next Ask would append to the user's own chat)") {
        var calls = CallChats()
        let p = plan(&calls, .codex, picked: ref("orig"), save: true)
        precondition(p.fork && p.continueId == "orig")
        calls.finished(.done("ok"), session: "orig", plan: p)
        precondition(calls.current(assistant: .codex, pickedId: "orig", save: true, inPlace: false) == nil, "same id: nothing recorded")
        let p2 = plan(&calls, .codex, picked: ref("orig"), save: true)
        precondition(p2.fork && p2.continueId == "orig", "so the next Ask forks again")
        calls.finished(.done("ok"), session: "new1", plan: p2)
        precondition(calls.current(assistant: .codex, pickedId: "orig", save: true, inPlace: false)?.id == "new1", "a new id is kept")
    }

    check("call chat: saving keeps the first Ask's chat, and later Asks continue it with nothing sent again") {
        var calls = CallChats()
        let first = plan(&calls, .codex, save: true)
        precondition(first.continueId == nil && first.save && first.includeEarlier)
        calls.finished(.done("ok"), session: "t1", plan: first)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false) == CallChat(assistant: .codex, id: "t1", folder: nil))
        let second = plan(&calls, .codex, save: true)
        precondition(second.continueId == "t1" && !second.fork && !second.includeEarlier, "\(second)")
        calls.finished(.done("ok"), session: "t1", plan: second)
        precondition(plan(&calls, .codex, save: true).continueId == "t1")
        calls.finished(.done("ok"), session: "t2", plan: second)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false)?.id == "t2", "the latest id the assistant reports")
    }

    check("call chat: an Ask that gave no id or did not answer leaves no chat") {
        var calls = CallChats()
        let p = plan(&calls, .claude, save: true)
        calls.finished(.done("ok"), session: nil, plan: p)
        precondition(calls.current(assistant: .claude, pickedId: nil, save: true, inPlace: false) == nil)
        precondition(plan(&calls, .claude, save: true).continueId == nil)
    }

    check("call chat: a cut-off Ask (timed out after some text) never records the chat, and nor does one that failed") {
        for a in Assistant.allCases {
            var calls = CallChats()
            let p = plan(&calls, a, save: true)
            calls.finished(.cutOff("half (cut off)"), session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: true, inPlace: false) == nil, "\(a) cut off")
            calls.finished(.failed("No answer in 30 s"), session: "s1", plan: p)
            calls.finished(.text("half"), session: "s1", plan: p)
            calls.finished(.ignore, session: "s1", plan: p)
            precondition(calls.current(assistant: a, pickedId: nil, save: true, inPlace: false) == nil, "\(a) failed or unfinished")
            precondition(plan(&calls, a, save: true).continueId == nil, "\(a): the next Ask starts a new chat")
        }
        var calls = CallChats()
        let first = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: first)
        let second = plan(&calls, .codex, save: true)
        calls.finished(.cutOff("x (cut off)"), session: "t2", plan: second)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false)?.id == "t1", "a cut-off later Ask keeps the chat as it was")
    }

    check("call chat: a changed assistant, picked chat or save switch starts the call over") {
        var calls = CallChats()
        let p = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: p)
        precondition(calls.current(assistant: .claude, pickedId: nil, save: true, inPlace: false) == nil, "another assistant")
        precondition(calls.current(assistant: .codex, pickedId: "x", save: true, inPlace: false) == nil, "another picked chat")
        precondition(calls.current(assistant: .codex, pickedId: nil, save: false, inPlace: false) == nil, "the switch turned off")
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false)?.id == "t1", "the same settings still show it")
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
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false) == nil, "an answer from the old call is not this call's chat")
        let q = plan(&calls, .codex, save: true)
        calls.finished(.done("ok"), session: "t1", plan: q)
        calls.reset()
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: false) == nil)
    }

    check("call chat: Claude saving after a picked chat makes one new chat from its text, then continues it from the ask folder") {
        var calls = CallChats()
        let pick = ref("p1", folder: "/Users/x/proj")
        let first = plan(&calls, .claude, picked: pick, save: true)
        precondition(first.excerptOf == "p1" && first.continueId == nil && !first.fork && first.folder == nil && first.name != nil, "\(first)")
        calls.finished(.done("ok"), session: "new1", plan: first)
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: true, inPlace: false)
                     == CallChat(assistant: .claude, id: "new1", folder: nil), "the open-later command uses the ask folder")
        let second = plan(&calls, .claude, picked: pick, save: true)
        precondition(second.continueId == "new1" && !second.fork && second.folder == nil && second.excerptOf == nil && !second.includeEarlier, "\(second)")
        let ask = "/Users/x/ask"
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: true, inPlace: false)?.openLater(askFolder: ask)
                     == "cd '/Users/x/ask' && claude --resume new1")
    }

    check("call chat: Antigravity stays in one conversation whatever the save switch") {
        var calls = CallChats()
        let first = plan(&calls, .antigravity)
        precondition(first.continueId == nil && first.includeEarlier)
        calls.finished(.done("ok"), session: "g1", plan: first)
        precondition(calls.current(assistant: .antigravity, pickedId: nil, save: false, inPlace: false) == CallChat(assistant: .antigravity, id: "g1", folder: nil))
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

    check("call chat: a picked chat continued in place is the call's chat after a whole answer, whatever the save switch") {
        for a in [Assistant.claude, .codex] {
            var calls = CallChats()
            let pick = ref("p1", folder: "/Users/x/proj")
            let first = plan(&calls, a, picked: pick, save: false, inPlace: true)
            precondition(first.continueId == "p1" && !first.fork && first.save && first.name == nil && first.includeEarlier, "\(a) \(first)")
            calls.finished(.cutOff("half (cut off)"), session: "p1", plan: first)
            calls.finished(.failed("No answer"), session: "p1", plan: first)
            precondition(calls.current(assistant: a, pickedId: "p1", save: false, inPlace: true) == nil, "\(a): cut off or failed records nothing")
            precondition(plan(&calls, a, picked: pick, inPlace: true).includeEarlier, "\(a): the next Ask still sends everything")
            calls.finished(.done("ok"), session: "p1", plan: first)
            precondition(calls.current(assistant: a, pickedId: "p1", save: false, inPlace: true)?.id == "p1", "\(a): recorded")
            let second = plan(&calls, a, picked: pick, save: false, inPlace: true)
            precondition(second.continueId == "p1" && !second.fork && second.save && !second.includeEarlier, "\(a) \(second)")
        }
    }

    check("call chat: toggling the copy-or-itself choice starts the call over") {
        var calls = CallChats()
        let pick = ref("p1")
        let p = plan(&calls, .claude, picked: pick, inPlace: true)
        calls.finished(.done("ok"), session: "p1", plan: p)
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: false, inPlace: true) != nil)
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: false, inPlace: false) == nil, "the choice changed")
        let copy = plan(&calls, .claude, picked: pick, inPlace: false)
        precondition(copy.excerptOf == "p1" && copy.continueId == nil && !copy.fork && copy.includeEarlier, "\(copy)")
        precondition(calls.current(assistant: .claude, pickedId: "p1", save: false, inPlace: true) == nil, "the old chat is forgotten")
    }

    check("call chat: in place with no picked chat changes nothing (not saved records nothing, saved records as before)") {
        var calls = CallChats()
        let p = plan(&calls, .codex, inPlace: true)
        precondition(p == .plain, "\(p)")
        calls.finished(.done("ok"), session: "t1", plan: p)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: false, inPlace: true) == nil)
        let s = plan(&calls, .codex, save: true, inPlace: true)
        calls.finished(.done("ok"), session: "t2", plan: s)
        precondition(calls.current(assistant: .codex, pickedId: nil, save: true, inPlace: true)?.id == "t2")
    }

    check("call chat: the open-later command for the chat shown") {
        let ask = "/Users/x/Library/Application Support/Cueline/ask"
        precondition(CallChat(assistant: .claude, id: "s1", folder: nil).openLater(askFolder: ask) == "cd '\(ask)' && claude --resume s1")
        precondition(CallChat(assistant: .codex, id: "t1", folder: nil).openLater(askFolder: ask) == "codex resume t1")
        precondition(CallChat(assistant: .antigravity, id: "g1", folder: nil).openLater(askFolder: ask) == "agy --conversation g1")
    }
}
