import AppKit
import Foundation
import PresenterCore

private let when = Date(timeIntervalSince1970: 1_800_000_000)

private func json(_ o: [String: Any]) -> String {
    String(decoding: try! JSONSerialization.data(withJSONObject: o, options: [.sortedKeys]), as: UTF8.self)
}

private func user(_ text: String, cwd: String? = nil, extra: [String: Any] = [:]) -> String {
    var o: [String: Any] = ["type": "user", "message": ["role": "user", "content": text]]
    if let cwd { o["cwd"] = cwd }
    return json(o.merging(extra) { $1 })
}

private func claude(head: [String], tail: [String] = []) -> ChatRef? {
    ChatLists.claude(id: "abc", updated: when, head: head.joined(separator: "\n"), tail: tail.joined(separator: "\n"))
}

private func rows(_ lines: [[String: Any]]) -> [String] { lines.map(json) }

/// Checks for the chat list: Claude files, the Codex index and Antigravity rows become `[ChatRef]`. Fixtures are made up.
func chatListChecks() {
    check("chat list claude: the first real user message is the title, and the folder is the first cwd") {
        let ref = claude(head: [
            json(["type": "queue-operation", "operation": "enqueue"]),
            user("<local-command-caveat>Caveat: hidden</local-command-caveat>", cwd: "/work/app"),
            user("   Plan the\nlaunch   email  ", cwd: "/work/app"),
            user("a later question"),
        ])
        precondition(ref == ChatRef(id: "abc", title: "Plan the launch email", updated: when, folder: "/work/app"), "\(String(describing: ref))")
    }

    check("chat list claude: a list-shaped message uses its first text block; meta, side-chain and tool results are skipped") {
        let blocks: [String: Any] = ["type": "user", "message": ["role": "user", "content": [
            ["type": "tool_result", "content": "x"], ["type": "text", "text": "Real question here"]]]]
        let ref = claude(head: [
            user("Meta line", extra: ["isMeta": true]),
            user("Side chain", extra: ["isSidechain": true]),
            json(["type": "user", "message": ["role": "user", "content": [["type": "tool_result", "content": "x"]]]]),
            json(blocks),
        ])
        precondition(ref?.title == "Real question here", "\(String(describing: ref))")
    }

    check("chat list claude: the last custom-title or summary line wins over the first message, the tail over the head") {
        let head = [user("Hello there"), json(["type": "custom-title", "customTitle": "Early name"])]
        precondition(claude(head: head)?.title == "Early name")
        let tail = [json(["type": "summary", "summary": "Summed up"]), json(["type": "custom-title", "customTitle": "Final name"])]
        precondition(claude(head: head, tail: tail)?.title == "Final name")
        precondition(claude(head: head, tail: [json(["type": "summary", "summary": "Just a summary"])])?.title == "Just a summary")
        let blank = [user("Hello there"), json(["type": "custom-title", "customTitle": "  "])]
        precondition(claude(head: blank)?.title == "Hello there", "a blank title falls back to the message")
    }

    check("chat list claude: a title is cut to 60 characters; nothing usable gives Untitled chat; no user line at all gives no chat") {
        let long = String(repeating: "word ", count: 30)
        let ref = claude(head: [user(long)])
        precondition(ref?.title == String(long.prefix(60)).trimmingCharacters(in: .whitespaces))
        precondition(claude(head: [user("<command-name>/clear</command-name>")])?.title == "Untitled chat")
        precondition(claude(head: [json(["type": "queue-operation"])]) == nil)
        precondition(claude(head: []) == nil)
    }

    check("chat list claude: broken lines, including a tail that starts in the middle of a line, are skipped") {
        let tail = ["ed\"}}", "{\"type\":\"custom-title\",\"customTitle\":", json(["type": "custom-title", "customTitle": "Kept"])]
        precondition(claude(head: [user("First"), "{not json"], tail: tail)?.title == "Kept")
        precondition(claude(head: ["garbage", user("Second")], tail: ["more garbage"])?.title == "Second")
    }

    check("chat list claude: no cwd means no folder") {
        precondition(claude(head: [user("No folder")])?.folder == nil)
    }

    check("chat list codex: the last line per id wins, newest first, at most 25, broken lines skipped") {
        var lines = rows([
            ["id": "a", "thread_name": "Old name", "updated_at": "2026-12-01T10:00:00.5Z"],
            ["id": "b", "thread_name": "Second", "updated_at": "2026-12-03T10:00:00.123456Z"],
            ["id": "a", "thread_name": "New name", "updated_at": "2026-12-02T10:00:00Z"],
        ])
        lines += ["{broken", "", json(["thread_name": "No id", "updated_at": "2026-12-04T10:00:00Z"])]
        lines.append(json(["id": "c", "updated_at": "2026-12-05T10:00:00Z"]))
        lines.append(json(["id": "d", "thread_name": "Bad date", "updated_at": "yesterday"]))
        let list = ChatLists.codex(lines: lines)
        precondition(list.map(\.id) == ["c", "b", "a"], "\(list.map(\.id))")
        precondition(list.map(\.title) == ["Untitled chat", "Second", "New name"], "\(list.map(\.title))")
        precondition(list.allSatisfy { $0.folder == nil })
        precondition(abs(list[1].updated.timeIntervalSince(ChatLists.date("2026-12-03T10:00:00Z")!) - 0.123456) < 0.0001)

        let many = (0..<40).map { json(["id": "id\($0)", "thread_name": "T\($0)", "updated_at": "2026-11-\(String(format: "%02d", 1 + $0 % 28))T10:00:\(String(format: "%02d", $0))Z"]) }
        let capped = ChatLists.codex(lines: many)
        precondition(capped.count == 25)
        precondition(zip(capped, capped.dropFirst()).allSatisfy { $0.updated >= $1.updated }, "newest first")
    }

    check("chat list codex: a long thread name is cut to 60 characters") {
        let name = String(repeating: "x", count: 100)
        let list = ChatLists.codex(lines: rows([["id": "a", "thread_name": name, "updated_at": "2026-12-01T10:00:00Z"]]))
        precondition(list.first?.title == String(repeating: "x", count: 60))
    }

    check("chat list antigravity: title, else the start of the preview, else Untitled chat; sub-conversations and unset dates skipped") {
        func row(_ id: String, _ title: String, _ preview: String, _ time: String, parent: String = "", depth: Int = 0) -> ChatLists.AntigravityRow {
            .init(id: id, title: title, preview: preview, lastModified: time, parent: parent, depth: depth)
        }
        let long = String(repeating: "p", count: 90)
        let list = ChatLists.antigravity(rows: [
            row("a", "Named", "ignored", "2026-12-12 14:44:35.8526+00:00"),
            row("b", "", long, "2026-12-12 15:00:00+00:00"),
            row("c", "", "", "2026-12-11 09:00:00.5+00:00"),
            row("d", "Child", "x", "2026-12-12 16:00:00+00:00", parent: "a"),
            row("e", "Deep", "x", "2026-12-12 16:00:00+00:00", depth: 1),
            row("f", "Never used", "x", "0001-01-01 00:00:00+00:00"),
            row("g", "Odd date", "x", "not a date"),
        ])
        precondition(list.map(\.id) == ["b", "a", "c"], "\(list.map(\.id))")
        precondition(list.map(\.title) == [String(repeating: "p", count: 60), "Named", "Untitled chat"], "\(list.map(\.title))")
        precondition(list[1].updated == ChatLists.date("2026-12-12 14:44:35.8526+00:00"), "date read")
        precondition(list.allSatisfy { $0.folder == nil })
    }

    check("chat list dates: SQLite and ISO forms, with or without fractions and offsets") {
        let base = ChatLists.date("2026-12-12T14:44:35Z")!
        precondition(ChatLists.date("2026-12-12 14:44:35+00:00") == base)
        precondition(ChatLists.date("2026-12-12 20:14:35+05:30") == base)
        precondition(abs(ChatLists.date("2026-12-12 14:44:35.8526+00:00")!.timeIntervalSince(base) - 0.8526) < 0.0001)
        precondition(abs(ChatLists.date("2026-12-12T14:44:35.884426Z")!.timeIntervalSince(base) - 0.884426) < 0.0001)
        precondition(ChatLists.date("") == nil && ChatLists.date("soon") == nil)
    }

    check("chat list label: the title, a comma and the day and month") {
        let ref = ChatRef(id: "a", title: "Launch plan", updated: ChatLists.date("2026-12-12T14:44:35Z")!, folder: nil)
        let zone = TimeZone(identifier: "UTC")!
        precondition(ChatLists.label(ref, timeZone: zone) == "Launch plan, 12 Dec")
        let early = ChatRef(id: "a", title: "T", updated: ChatLists.date("2026-03-04T01:00:00Z")!, folder: nil)
        precondition(ChatLists.label(early, timeZone: zone) == "T, 4 Mar")
    }

    check("chat list picker: the stored chat stays shown even when it fell off the list, and is not shown twice") {
        func ref(_ id: String) -> ChatRef { ChatRef(id: id, title: id, updated: when, folder: nil) }
        precondition(ChatLists.choices(recent: [ref("a"), ref("b")], stored: nil).map(\.id) == ["a", "b"])
        precondition(ChatLists.choices(recent: [ref("a"), ref("b")], stored: ref("b")).map(\.id) == ["a", "b"])
        precondition(ChatLists.choices(recent: [ref("a")], stored: ref("z")).map(\.id) == ["z", "a"])
    }

    check("chat list: a chat Cueline's own check made in the ask folder is recognised, a saved call is not") {
        let ask = "/Users/x/Library/Application Support/Cueline/ask"
        func ref(_ title: String, _ folder: String?) -> ChatRef { ChatRef(id: "a", title: title, updated: when, folder: folder) }
        precondition(ChatLists.isCuelineCheck(ref("Reply with the single word OK", ask), askFolder: ask))
        precondition(ChatLists.isCuelineCheck(ref("Reply with the single word OK", ask + "/"), askFolder: ask))
        precondition(!ChatLists.isCuelineCheck(ref("Cueline call, 12 Dec 14:05", ask), askFolder: ask))
        precondition(!ChatLists.isCuelineCheck(ref("My own chat", "/Users/x/work"), askFolder: ask))
        precondition(!ChatLists.isCuelineCheck(ref("No folder", nil), askFolder: ask))
    }

    check("assistant version number: the first word that starts with a digit") {
        precondition(Assistant.versionNumber("2.1.292 (Claude Code)") == "2.1.292")
        precondition(Assistant.versionNumber("codex-cli 0.166.0") == "0.166.0")
        precondition(Assistant.versionNumber("1.5.30") == "1.5.30")
        precondition(Assistant.versionNumber("agy version v1.5") == nil)
        precondition(Assistant.versionNumber("") == nil)
    }

    check("chat picker: chats with the same title on the same day all stay, in order, after New chat each call") {
        let day = ChatLists.date("2026-12-12T10:00:00Z")!
        func ref(_ id: String, _ title: String) -> ChatRef { ChatRef(id: id, title: title, updated: day, folder: nil) }
        let choices = [ref("A", "hi"), ref("B", "Other"), ref("C", "hi"), ref("D", "Untitled chat"), ref("E", "Untitled chat"), ref("F", "New chat each call")]
        MainActor.assumeIsolated { pickerBody(choices) }
    }
}

@MainActor private func pickerBody(_ choices: [ChatRef]) {
        func ref(_ id: String, _ title: String) -> ChatRef { ChatRef(id: id, title: title, updated: ChatLists.date("2026-12-12T10:00:00Z")!, folder: nil) }
        let popUp = NSPopUpButton(frame: .zero, pullsDown: false)
        ChatPicker.fill(popUp, choices: choices, loading: false, timeZone: TimeZone(identifier: "UTC")!)
        let items = popUp.itemArray
        precondition(items.count == 1 + 1 + 6, "\(items.count) items")   // New chat, separator, six chats
        precondition(items[0].title == "New chat each call" && items[1].isSeparatorItem)
        precondition(items.dropFirst(2).map { $0.representedObject as? String } == ["A", "B", "C", "D", "E", "F"], "order and ids")
        precondition(items.dropFirst(2).map(\.title) == ["hi, 12 Dec", "Other, 12 Dec", "hi, 12 Dec", "Untitled chat, 12 Dec", "Untitled chat, 12 Dec", "New chat each call, 12 Dec"])
        ChatPicker.fill(popUp, choices: [], loading: true)
        precondition(popUp.itemArray.map(\.title) == ["New chat each call", "Looking for chats..."] && !popUp.itemArray[1].isEnabled)
        ChatPicker.fill(popUp, choices: [], loading: false)
        precondition(popUp.itemArray.last?.title == "No earlier chats found")
        precondition(!popUp.autoenablesItems, "AppKit must not re-enable the note on its own (picking it would clear the chat)")
        popUp.menu?.update()
        precondition(!popUp.itemArray.last!.isEnabled, "still disabled after AppKit validates the menu")
        ChatPicker.fill(popUp, choices: [ref("A", "hi")], loading: true)
        precondition(popUp.itemArray.map(\.title) == ["New chat each call", "", "hi, 12 Dec", "Looking for chats..."])
}
