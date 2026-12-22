import Foundation
import PresenterCore

/// A flow already listening since `t`, with playback paused by Ask.
private func listening(_ t: Double = 0) -> AskFlow {
    var f = AskFlow()
    _ = f.handle(.keyDown(t), playbackWasRunning: true)
    _ = f.handle(.keyUp(t + 0.1), playbackWasRunning: true)
    return f
}

private func thinking(since t: Double) -> AskFlow {
    var f = listening(t)
    _ = f.handle(.sendable(true), playbackWasRunning: true)
    _ = f.handle(.pillClick(t), playbackWasRunning: true)
    return f
}

private func showing(_ end: AskFlow.Event) -> AskFlow {
    var f = thinking(since: 0)
    _ = f.handle(end, playbackWasRunning: true)
    return f
}

/// Checks for the Ask settings, the Ask key and the Ask state machine.
func askChecks() {
    check("keys: the Ask key is left out where Ask is not available") {
        let all = Action.allCases
        precondition(Action.offered(askAvailable: true) == all)
        let without = Action.offered(askAvailable: false)
        precondition(!without.contains(.ask) && !without.contains(.history) && !without.contains(.type) && !without.contains(.askScreen) && without == all.filter { !$0.needsAsk } && without.count == all.count - 4)
    }

    check("settings: Ask fields default and decode from old JSON") {
        let s = PresenterSettings()
        precondition(s.askHearing == .callerAndMe && s.askModel == "haiku")
        precondition(s.keys[.ask] == "ctrl+opt+a" && s.combo(for: .ask) == KeyCombo("ctrl+opt+a")!)
        let old = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"theme":"glass"}"#.utf8))
        precondition(old.askHearing == .callerAndMe && old.askModel == "haiku" && old.keys[.ask] == "ctrl+opt+a")
        let odd = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askModel":"opus","askHearing":"x"}"#.utf8))
        precondition(odd.askModel == "haiku" && odd.askHearing == .callerAndMe)
        let kept = try JSONDecoder().decode(PresenterSettings.self, from: Data(#"{"askModel":"sonnet","askHearing":"caller"}"#.utf8))
        precondition(kept.askModel == "sonnet" && kept.askHearing == .caller)
        let round = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(kept))
        precondition(round == kept, "the Ask fields are saved")
    }

    check("keyDown alone does nothing in any state") {
        let flows = [AskFlow(), listening(), thinking(since: 0), showing(.answerStarted), showing(.failed("x"))]
        for var f in flows {
            let before = f.state
            precondition(f.handle(.keyDown(9), playbackWasRunning: true) == [])
            precondition(f.state == before)
        }
    }

    check("a press starts listening and pauses playback; a second press sends") {
        var f = AskFlow()
        precondition(f.handle(.keyDown(0), playbackWasRunning: false) == [])
        precondition(f.handle(.keyUp(0.1), playbackWasRunning: false) == [.pausePlayback, .startListening])
        precondition(f.state == .listening(since: 0))
        precondition(f.handle(.sendable(true), playbackWasRunning: true) == [])
        precondition(f.handle(.keyDown(5), playbackWasRunning: true) == [])
        precondition(f.handle(.keyUp(5.1), playbackWasRunning: true) == [.stopListening, .send])
        precondition(f.state == .thinking(since: 5.1))
    }

    check("holding the key 0.8 s cancels") {
        var f = listening()
        _ = f.handle(.keyDown(3), playbackWasRunning: true)
        precondition(f.handle(.keyUp(3.8), playbackWasRunning: true) == [.stopListening, .resumePlayback])
        precondition(f.state == .idle)
        var g = listening()
        _ = g.handle(.sendable(true), playbackWasRunning: true)
        _ = g.handle(.keyDown(3), playbackWasRunning: true)
        precondition(g.handle(.keyUp(3.79), playbackWasRunning: true) == [.stopListening, .send], "a shorter hold sends")
        var h = listening()
        _ = h.handle(.keyDown(3), playbackWasRunning: false)
        precondition(h.handle(.keyUp(5), playbackWasRunning: false) == [.stopListening], "no resume if it was paused")
    }

    check("nothing heard sends nothing") {
        var f = listening()
        _ = f.handle(.sendable(false), playbackWasRunning: true)
        precondition(f.handle(.pillClick(4), playbackWasRunning: true)
            == [.stopListening, .note("Nothing heard"), .resumePlayback])
        precondition(f.state == .idle)
        var g = listening()
        precondition(g.handle(.pillClick(4), playbackWasRunning: false) == [.stopListening, .note("Nothing heard")])
        var h = listening()
        _ = h.handle(.sendable(false), playbackWasRunning: true)
        precondition(h.handle(.tick(60), playbackWasRunning: true)
            == [.stopListening, .note("Nothing heard"), .resumePlayback], "the 60 s limit with nothing heard")
    }

    check("60 s limit sends, 10 s note") {
        var f = listening()
        precondition(f.handle(.tick(9.9), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(10), playbackWasRunning: true) == [.note("Nothing from the call yet")])
        precondition(f.handle(.tick(11), playbackWasRunning: true) == [], "the note shows once")
        precondition(f.handle(.sendable(true), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(60), playbackWasRunning: true) == [.stopListening, .send])
        precondition(f.state == .thinking(since: 60))
        var g = listening()
        _ = g.handle(.heardCall, playbackWasRunning: true)
        precondition(g.handle(.tick(12), playbackWasRunning: true) == [], "hearing the call first skips the note")
        var h = listening(100)
        precondition(h.handle(.tick(109), playbackWasRunning: true) == [], "measured from when listening began")
        precondition(h.handle(.tick(110), playbackWasRunning: true) == [.note("Nothing from the call yet")])
        var i = listening()
        _ = i.handle(.heardAnything, playbackWasRunning: true)
        precondition(i.handle(.pillClick(2), playbackWasRunning: true) == [.stopListening, .send], "heardAnything is sendable")
    }

    check("each assistant gets its own time limit") {
        for a in Assistant.allCases {
            var f = thinking(since: 5)
            f.answerLimit = Double(a.timeoutSeconds)
            precondition(f.handle(.tick(4.9 + f.answerLimit), playbackWasRunning: true) == [] && f.state == .thinking(since: 5))
            precondition(f.handle(.tick(5 + f.answerLimit), playbackWasRunning: true) == [.cancelAnswer])
            precondition(f.state == .error("No answer in \(a.timeoutSeconds) s"))
        }
    }

    check("30 s from the send is an error") {
        var f = thinking(since: 5)
        precondition(f.handle(.tick(34.9), playbackWasRunning: true) == [])
        precondition(f.handle(.tick(35), playbackWasRunning: true) == [.cancelAnswer])
        precondition(f.state == .error("No answer in 30 s"))
        var g = thinking(since: 5)
        precondition(g.handle(.answerStarted, playbackWasRunning: true) == [])
        precondition(g.state == .answer)
        precondition(g.handle(.tick(90), playbackWasRunning: true) == [] && g.state == .answer)
        precondition(g.handle(.answerDone, playbackWasRunning: true) == [] && g.state == .answer)
        var h = thinking(since: 5)
        precondition(h.handle(.failed("Claude is not signed in"), playbackWasRunning: true) == [])
        precondition(h.state == .error("Claude is not signed in"))
        var i = thinking(since: 5)
        precondition(i.handle(.answerDone, playbackWasRunning: true) == [] && i.state == .answer, "a one-piece answer")
    }

    check("close resumes only what was running") {
        for end in [AskFlow.Event.answerStarted, .failed("x")] {
            var f = showing(end)
            precondition(f.handle(.close, playbackWasRunning: false) == [] && f.state == .idle)
            var g = showing(end)
            precondition(g.handle(.close, playbackWasRunning: true) == [.resumePlayback] && g.state == .idle)
        }
        var h = listening()
        precondition(h.handle(.close, playbackWasRunning: true) == [] && h.state == .listening(since: 0))
    }

    check("a press while an answer, an error or a question in flight starts the next question") {
        for end in [AskFlow.Event.answerStarted, .failed("x")] {
            var f = showing(end)
            precondition(f.handle(.pillClick(40), playbackWasRunning: true) == [.startListening])
            precondition(f.state == .listening(since: 40))
        }
        var t = thinking(since: 5)
        precondition(t.handle(.pillClick(8), playbackWasRunning: true) == [.cancelAnswer, .startListening])
        precondition(t.state == .listening(since: 8))
        precondition(t.handle(.tick(18), playbackWasRunning: true) == [.note("Nothing from the call yet")], "a fresh session")
    }

    check("cancel throws the question away and resumes only what was running") {
        var f = listening()
        precondition(f.handle(.cancel, playbackWasRunning: true) == [.stopListening, .resumePlayback] && f.state == .idle)
        var g = thinking(since: 0)
        precondition(g.handle(.cancel, playbackWasRunning: true) == [.cancelAnswer, .resumePlayback] && g.state == .idle)
        var h = thinking(since: 0)
        precondition(h.handle(.cancel, playbackWasRunning: false) == [.cancelAnswer] && h.state == .idle)
        var i = showing(.answerStarted)
        precondition(i.handle(.cancel, playbackWasRunning: true) == [.resumePlayback] && i.state == .idle)
        var j = AskFlow()
        precondition(j.handle(.cancel, playbackWasRunning: true) == [] && j.state == .idle)
    }

    check("the page restarting resets everything") {
        var f = listening()
        precondition(f.handle(.pageRestarted, playbackWasRunning: true) == [.stopListening] && f.state == .idle)
        var g = thinking(since: 0)
        precondition(g.handle(.pageRestarted, playbackWasRunning: true) == [.cancelAnswer] && g.state == .idle)
        var h = showing(.answerStarted)
        precondition(h.handle(.pageRestarted, playbackWasRunning: true) == [] && h.state == .idle)
        var i = AskFlow()
        precondition(i.handle(.pageRestarted, playbackWasRunning: true) == [] && i.state == .idle)
    }

    check("a pill click is a press with no hold") {
        var f = AskFlow()
        precondition(f.handle(.pillClick(7), playbackWasRunning: false) == [.pausePlayback, .startListening])
        precondition(f.state == .listening(since: 7))
        _ = f.handle(.sendable(true), playbackWasRunning: true)
        precondition(f.handle(.pillClick(20), playbackWasRunning: true) == [.stopListening, .send], "never a hold-cancel")
    }

    check("events that do not apply change nothing") {
        var f = AskFlow()
        for e: AskFlow.Event in [.keyUp(1), .tick(500), .heardCall, .sendable(true), .answerStarted, .answerDone,
                                 .failed("x"), .close] {
            precondition(f.handle(e, playbackWasRunning: true) == [] && f.state == .idle)
        }
        var g = thinking(since: 0)
        for e: AskFlow.Event in [.sendable(true), .heardCall, .close] {
            precondition(g.handle(e, playbackWasRunning: true) == [] && g.state == .thinking(since: 0))
        }
        var h = listening()
        precondition(h.handle(.keyUp(50), playbackWasRunning: true) == [] && h.state == .listening(since: 0), "a key up with no key down")
    }
    check("a card from Claude Code pauses like Ask, replaces a card, and waits while Ask is busy") {
        var f = AskFlow()
        precondition(f.handle(.show, playbackWasRunning: false) == [.pausePlayback] && f.state == .answer)
        precondition(f.handle(.show, playbackWasRunning: true) == [] && f.state == .answer, "replaces its own card")
        precondition(f.handle(.close, playbackWasRunning: true) == [.resumePlayback] && f.state == .idle)
        for end in [AskFlow.Event.answerStarted, .failed("x")] {
            var g = showing(end)
            precondition(g.handle(.show, playbackWasRunning: true) == [] && g.state == .answer, "replaces an Ask card")
        }
        var l = listening()
        precondition(l.handle(.show, playbackWasRunning: true) == [] && l.state == .listening(since: 0))
        var t = thinking(since: 0)
        precondition(t.handle(.show, playbackWasRunning: true) == [] && t.state == .thinking(since: 0))
    }

    mcpCheck()
}

/// Encodes a JSON-RPC line, decodes the server's reply line.
private func rpc(_ server: MCPServer, _ request: [String: Any]) -> [String: Any] {
    let line = String(data: try! JSONSerialization.data(withJSONObject: request), encoding: .utf8)!
    let reply = server.handle(line: line)!
    precondition(!reply.contains("\n"), "one line")
    return try! JSONSerialization.jsonObject(with: Data(reply.utf8)) as! [String: Any]
}

private func mcpCheck() {
    check("MCP: initialize, list, call, notification") {
        var calls: [(String, [String: Any])] = []
        let server = MCPServer { name, args in
            calls.append((name, args))
            return args["text"] as? String == "fail" ? .failure("Cueline is not running.") : .success("shown: \(args["text"] ?? "")")
        }
        let ini = rpc(server, ["jsonrpc": "2.0", "id": 1, "method": "initialize",
                               "params": ["protocolVersion": "2025-06-18", "capabilities": [:], "clientInfo": ["name": "t", "version": "1"]]])
        let r = ini["result"] as! [String: Any]
        precondition(ini["id"] as? Int == 1 && ini["jsonrpc"] as? String == "2.0")
        precondition(r["protocolVersion"] as? String == "2025-06-18")
        precondition((r["serverInfo"] as! [String: Any])["name"] as? String == "cueline")
        precondition(r["capabilities"] as? [String: Any] != nil)

        let list = rpc(server, ["jsonrpc": "2.0", "id": "a", "method": "tools/list"])
        precondition(list["id"] as? String == "a")
        let tools = (list["result"] as! [String: Any])["tools"] as! [[String: Any]]
        let byName = Dictionary(uniqueKeysWithValues: tools.map { ($0["name"] as! String, $0) })
        precondition(Set(byName.keys) == ["show_on_strip", "load_script", "strip_status"])
        func schema(_ n: String) -> (props: [String: Any], required: [String]) {
            let s = byName[n]!["inputSchema"] as! [String: Any]
            precondition(s["type"] as? String == "object" && !(byName[n]!["description"] as! String).isEmpty)
            return (s["properties"] as! [String: Any], s["required"] as? [String] ?? [])
        }
        precondition(Set(schema("show_on_strip").props.keys) == ["text"] && schema("show_on_strip").required == ["text"])
        precondition(Set(schema("load_script").props.keys) == ["name", "markdown"])
        precondition(Set(schema("load_script").required) == ["name", "markdown"])
        precondition(schema("strip_status").props.isEmpty && schema("strip_status").required.isEmpty)
        for t in tools { precondition(!"\(t)".contains("\u{2014}") && !"\(t)".contains("\u{2013}"), "no dashes") }

        let call = rpc(server, ["jsonrpc": "2.0", "id": 2, "method": "tools/call",
                                "params": ["name": "show_on_strip", "arguments": ["text": "Hi"]]])
        precondition(calls.count == 1 && calls[0].0 == "show_on_strip" && calls[0].1["text"] as? String == "Hi")
        let cr = call["result"] as! [String: Any]
        let content = cr["content"] as! [[String: Any]]
        precondition(content[0]["type"] as? String == "text" && content[0]["text"] as? String == "shown: Hi")
        precondition(cr["isError"] as? Bool != true)

        let bad = rpc(server, ["jsonrpc": "2.0", "id": 3, "method": "tools/call",
                               "params": ["name": "show_on_strip", "arguments": ["text": "fail"]]])
        let br = bad["result"] as! [String: Any]
        precondition(br["isError"] as? Bool == true)
        precondition((br["content"] as! [[String: Any]])[0]["text"] as? String == "Cueline is not running.")

        let status = rpc(server, ["jsonrpc": "2.0", "id": 4, "method": "tools/call", "params": ["name": "strip_status"]])
        precondition(calls.count == 3 && calls[2].0 == "strip_status" && calls[2].1.isEmpty, "no arguments is {}")
        precondition(status["result"] != nil)

        let unknown = rpc(server, ["jsonrpc": "2.0", "id": 5, "method": "tools/call", "params": ["name": "rm_rf"]])
        precondition((unknown["error"] as! [String: Any])["code"] as? Int == -32602 && calls.count == 3, "unknown tools never reach the app")
        let nomethod = rpc(server, ["jsonrpc": "2.0", "id": 6, "method": "resources/list"])
        precondition((nomethod["error"] as! [String: Any])["code"] as? Int == -32601)
        let ping = rpc(server, ["jsonrpc": "2.0", "id": 7, "method": "ping"])
        precondition(ping["result"] as? [String: Any] != nil)

        precondition(server.handle(line: #"{"jsonrpc":"2.0","method":"notifications/initialized"}"#) == nil)
        precondition(server.handle(line: #"{"jsonrpc":"2.0","method":"tools/call","params":{"name":"show_on_strip","arguments":{"text":"x"}}}"#) == nil)
        precondition(calls.count == 3, "a notification calls nothing")
        precondition(server.handle(line: "   ") == nil, "a blank line is ignored")

        for garbage in ["{not json", "[1,2", "\u{0}\u{1}", "{\"id\":1,"] {
            let e = try JSONSerialization.jsonObject(with: Data(server.handle(line: garbage)!.utf8)) as! [String: Any]
            precondition((e["error"] as! [String: Any])["code"] as? Int == -32700 && e["id"] is NSNull, "parse error for \(garbage)")
        }
        for odd in ["[]", "42", "\"x\"", #"{"id":1}"#, #"{"id":1,"method":7}"#] {
            let e = try JSONSerialization.jsonObject(with: Data(server.handle(line: odd)!.utf8)) as! [String: Any]
            precondition((e["error"] as! [String: Any])["code"] as? Int == -32600, "invalid request for \(odd)")
        }
        let weird = rpc(server, ["jsonrpc": "2.0", "id": 8, "method": "tools/call", "params": ["name": "load_script", "arguments": "x"]])
        precondition((weird["error"] as! [String: Any])["code"] as? Int == -32602, "arguments must be an object")
    }
}
