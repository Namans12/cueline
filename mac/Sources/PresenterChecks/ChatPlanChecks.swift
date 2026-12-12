import Foundation
import PresenterCore

private func ref(_ id: String, folder: String? = "/Users/x/proj") -> ChatRef {
    ChatRef(id: id, title: "T", updated: Date(timeIntervalSince1970: 1_800_000_000), folder: folder)
}

/// 12 Dec 2026, 14:05 in the local time zone.
private let noon: Date = {
    var c = DateComponents()
    c.year = 2026; c.month = 12; c.day = 12; c.hour = 14; c.minute = 5
    return Calendar.current.date(from: c)!
}()

private func make(_ a: Assistant, call: String? = nil, picked: ChatRef? = nil, save: Bool = false,
                  inPlace: Bool = false, exists: Bool = true) -> ChatPlan {
    ChatPlan.make(assistant: a, callChat: call, picked: picked, save: save, inPlace: inPlace, folderExists: { _ in exists }, now: noon)
}

private let name = "Cueline call, 12 Dec 14:05"

/// Checks for what one Ask does about chats: continue, fork, save, name, folder, and what to send again.
func chatPlanChecks() {
    check("a new chat each call: not saved is a plain run, saved gets Claude's name only") {
        for a in Assistant.allCases {
            let p = make(a)
            precondition(p == ChatPlan(continueId: nil, fork: false, save: false, name: nil, folder: nil, includeEarlier: true), "\(a) \(p)")
            let s = make(a, save: true)
            precondition(s.continueId == nil && !s.fork && s.save && s.includeEarlier && s.folder == nil)
            precondition(s.name == (a == .claude ? name : nil), "\(a) name \(String(describing: s.name))")
        }
    }

    check("a saved call that already has its chat continues it, with no fork and nothing sent again") {
        for a in Assistant.allCases {
            let p = make(a, call: "c1", save: true)
            precondition(p == ChatPlan(continueId: "c1", fork: false, save: true, name: nil, folder: nil, includeEarlier: false), "\(a) \(p)")
        }
        let withPick = make(.claude, call: "c1", picked: ref("p1"), save: true)
        precondition(withPick.continueId == "c1" && !withPick.fork && !withPick.includeEarlier)
        precondition(withPick.folder == "/Users/x/proj", "the saved fork lives in the picked chat's folder, so it runs there")
        let codexPick = make(.codex, call: "c1", picked: ref("p1"), save: true)
        precondition(codexPick.continueId == "c1" && codexPick.folder == nil, "only Claude cares about folders")
    }

    check("a picked chat is continued as a fork (Claude, Codex), saved or not, and everything is sent again") {
        for a in [Assistant.claude, .codex] {
            let p = make(a, picked: ref("p1"))
            precondition(p.continueId == "p1" && p.fork && !p.save && p.includeEarlier && p.name == nil, "\(a) \(p)")
            let s = make(a, picked: ref("p1"), save: true)
            precondition(s.continueId == "p1" && s.fork && s.save && s.includeEarlier, "\(a) \(s)")
            precondition(s.name == (a == .claude ? name : nil), "only a saved Claude fork is named")
        }
        let notSavedCall = make(.codex, call: "c1", picked: ref("p1"), save: false)
        precondition(notSavedCall.continueId == "p1" && notSavedCall.fork, "not saving: every Ask forks the picked chat again")
    }

    check("Antigravity adds to the picked chat, so earlier Asks are sent only until the call has added some") {
        let first = make(.antigravity, picked: ref("g1"))
        precondition(first == ChatPlan(continueId: "g1", fork: false, save: false, name: nil, folder: nil, includeEarlier: true), "\(first)")
        let later = make(.antigravity, call: "g1", picked: ref("g1"))
        precondition(later.continueId == "g1" && !later.fork && !later.includeEarlier, "\(later)")
        let savedFirst = make(.antigravity, picked: ref("g1"), save: true)
        precondition(savedFirst.continueId == "g1" && !savedFirst.fork && savedFirst.save && savedFirst.name == nil && savedFirst.includeEarlier)
    }

    check("Antigravity continues this call's chat once it is known, whatever the save switch (it keeps every chat anyway)") {
        let p = make(.antigravity, call: "g1", save: false)
        precondition(p == ChatPlan(continueId: "g1", fork: false, save: false, name: nil, folder: nil, includeEarlier: false), "\(p)")
        let picked = make(.antigravity, call: "g1", picked: ref("g1"), save: false)
        precondition(picked.continueId == "g1" && !picked.fork && !picked.includeEarlier, "\(picked)")
        let other = make(.antigravity, call: "g2", picked: ref("g1"), save: false)
        precondition(other.continueId == "g2", "the call's own chat wins over the picked one")
        for a in [Assistant.claude, .codex] {
            let n = make(a, call: "c1", save: false)
            precondition(n.continueId == nil && n.includeEarlier, "\(a) not saving has no chat to continue")
        }
    }

    check("in place (Claude, Codex): a picked chat is continued itself, kept whatever the save switch, never renamed") {
        for a in [Assistant.claude, .codex] {
            for save in [false, true] {
                let p = make(a, picked: ref("p1"), save: save, inPlace: true)
                precondition(p.continueId == "p1" && !p.fork && p.save && p.name == nil && p.includeEarlier, "\(a) save \(save) \(p)")
                precondition(p.folder == (a == .claude ? "/Users/x/proj" : nil), "\(a) folder \(String(describing: p.folder))")
                let later = make(a, call: "c1", picked: ref("p1"), save: save, inPlace: true)
                precondition(later.continueId == "c1" && !later.fork && later.save && later.name == nil && !later.includeEarlier,
                             "\(a) save \(save) \(later)")
                precondition(later.folder == p.folder, "the chat keeps running in its own folder")
            }
        }
    }

    check("in place with no picked chat is the plain or saved plan of today; a copy (false) is unchanged") {
        for a in Assistant.allCases {
            for save in [false, true] {
                precondition(make(a, save: save, inPlace: true) == make(a, save: save), "\(a) \(save)")
                precondition(make(a, call: "c1", save: save, inPlace: true) == make(a, call: "c1", save: save), "\(a) call \(save)")
            }
        }
    }

    check("Antigravity plans are the same whether in place is on or off") {
        for save in [false, true] {
            for call in [nil, "g1"] as [String?] {
                for picked in [nil, ref("g1")] as [ChatRef?] {
                    precondition(make(.antigravity, call: call, picked: picked, save: save, inPlace: true)
                                 == make(.antigravity, call: call, picked: picked, save: save, inPlace: false), "\(save) \(String(describing: call))")
                }
            }
        }
    }

    check("Claude runs a picked chat in its own folder when that folder exists, else in the ask folder") {
        var asked: [String] = []
        let p = ChatPlan.make(assistant: .claude, callChat: nil, picked: ref("p1", folder: "/Users/x/proj"), save: false, inPlace: false,
                              folderExists: { asked.append($0); return $0 == "/Users/x/proj" }, now: noon)
        precondition(p.folder == "/Users/x/proj" && asked == ["/Users/x/proj"])
        precondition(make(.claude, picked: ref("p1"), exists: false).folder == nil, "folder gone: ask folder")
        precondition(make(.claude, picked: ref("p1", folder: nil)).folder == nil, "no folder known")
        precondition(make(.claude, picked: ref("p1", folder: "")).folder == nil, "an empty folder is no folder")
        precondition(make(.claude).folder == nil)
        precondition(make(.codex, picked: ref("p1")).folder == nil && make(.antigravity, picked: ref("p1")).folder == nil)
    }

    check("the chat name reads like Cueline call, 12 Dec 14:05, in local time") {
        precondition(make(.claude, save: true).name == name)
        var c = DateComponents()
        c.year = 2027; c.month = 1; c.day = 3; c.hour = 9; c.minute = 7
        let early = Calendar.current.date(from: c)!
        let p = ChatPlan.make(assistant: .claude, callChat: nil, picked: nil, save: true, inPlace: false, folderExists: { _ in true }, now: early)
        precondition(p.name == "Cueline call, 3 Jan 09:07", "\(String(describing: p.name))")
        for d in ["\u{2014}", "\u{2013}"] { precondition(!(p.name ?? "").contains(d)) }
    }

    check("the open-later command per assistant") {
        let ask = "/Users/x/Library/Application Support/Cueline/ask"
        precondition(ChatPlan.openLaterCommand(assistant: .claude, id: "s1", folder: nil, askFolder: ask)
                     == "cd '\(ask)' && claude --resume s1")
        precondition(ChatPlan.openLaterCommand(assistant: .claude, id: "s1", folder: "/Users/x/proj", askFolder: ask)
                     == "cd '/Users/x/proj' && claude --resume s1")
        let odd = #"/Users/x/it's "a" $HOME `b`"#
        precondition(ChatPlan.openLaterCommand(assistant: .claude, id: "s1", folder: odd, askFolder: ask)
                     == #"cd '/Users/x/it'\''s "a" $HOME `b`' && claude --resume s1"#,
                     "single quotes keep a quote, a dollar sign and a backtick plain, and ' is closed, escaped and reopened")
        precondition(ChatPlan.openLaterCommand(assistant: .codex, id: "t1", folder: "/Users/x/proj", askFolder: ask) == "codex resume t1")
        precondition(ChatPlan.openLaterCommand(assistant: .antigravity, id: "g1", folder: nil, askFolder: ask) == "agy --conversation g1")
    }
}
