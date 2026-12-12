import Foundation
import PresenterCore

/// Checks for what the Claude Code plugin's tools accept, the status line, and the socket's one-line messages.
func pluginChecks() {
    check("plugin: show_on_strip text is checked") {
        precondition(PluginTool.text("  Hello from Claude \n") == .success("Hello from Claude"))
        precondition(PluginTool.text("") == .failure(PluginTool.noText))
        precondition(PluginTool.text(" \n\t") == .failure(PluginTool.noText))
        precondition(PluginTool.text(nil) == .failure(PluginTool.noText))
        precondition(PluginTool.text(42) == .failure(PluginTool.noText))
        precondition(PluginTool.text(String(repeating: "a", count: 2000)) == .success(String(repeating: "a", count: 2000)))
        precondition(PluginTool.text(String(repeating: "a", count: 2001)) == .failure("That text is too long for the strip."))
        precondition(PluginTool.text(String(repeating: "é", count: 2000)) != .failure(PluginTool.tooLong), "characters, not bytes")
        precondition(PluginTool.busy == "Cueline is busy with an Ask. Try again in a moment.")
        precondition(PluginTool.notRunning == "Cueline is not running. Open Cueline and try again.")
    }

    check("plugin: load_script is refused only while Ask listens or thinks") {
        precondition(PluginTool.loadRefusal(.listening(since: 0)) == PluginTool.busy)
        precondition(PluginTool.loadRefusal(.thinking(since: 0)) == PluginTool.busy)
        precondition(PluginTool.loadRefusal(.idle) == nil)
        precondition(PluginTool.loadRefusal(.answer) == nil, "a card showing (a plugin card or an answer) does not refuse it")
        precondition(PluginTool.loadRefusal(.error("No answer in 30 s")) == nil)
    }

    check("plugin: a script name gets the drop's checks") {
        precondition(PluginTool.scriptName("pitch.md") == .success("pitch.md"))
        precondition(PluginTool.scriptName(" Pitch ") == .success("Pitch.md"), "no extension is markdown")
        precondition(PluginTool.scriptName("talk.cueline.md") == .success("talk.cueline.md"))
        precondition(PluginTool.scriptName("notes.TXT") == .success("notes.TXT"))
        precondition(PluginTool.scriptName("/tmp/a/b.md") == .success("b.md"), "a path keeps only its file name")
        precondition(PluginTool.scriptName("slides.pdf") == .failure(ScriptFile.typesMessage))
        precondition(PluginTool.scriptName("") == .failure(PluginTool.noName))
        precondition(PluginTool.scriptName(nil) == .failure(PluginTool.noName))
        precondition(PluginTool.markdown("# Hi") == "# Hi" && PluginTool.markdown(nil) == "" && PluginTool.markdown(3) == "")
    }

    check("plugin: strip_status line") {
        precondition(PluginTool.status(name: "pitch.md", line: 0, lines: 12, voice: false, playing: true)
            == "pitch.md, line 1 of 12, Steady pace, playing")
        precondition(PluginTool.status(name: "Sample script", line: 11, lines: 12, voice: true, playing: false)
            == "Sample script, line 12 of 12, Follow my voice, paused")
        precondition(PluginTool.status(name: "a.md", line: 40, lines: 3, voice: false, playing: false)
            == "a.md, line 3 of 3, Steady pace, paused", "clamped to the script")
        precondition(PluginTool.status(name: "a.md", line: -2, lines: 0, voice: false, playing: false)
            == "a.md, line 1 of 1, Steady pace, paused")
    }

    check("plugin: the socket's request and reply lines") {
        let req = PluginWire.request(tool: "show_on_strip", args: ["text": "Hi\nthere"])!
        precondition(req.last == 0x0A && !req.dropLast().contains(0x0A), "one line, newline-terminated")
        let parsed = PluginWire.parseRequest(req.dropLast())!
        precondition(parsed.tool == "show_on_strip" && parsed.args["text"] as? String == "Hi\nthere")
        precondition(PluginWire.parseRequest(Data(#"{"tool":"strip_status"}"#.utf8))!.args.isEmpty)
        for bad in ["", "nope", "[]", #"{"args":{}}"#, #"{"tool":3}"#, #"{"tool":"x","args":[1]}"#] {
            precondition(PluginWire.parseRequest(Data(bad.utf8)) == nil, "refused: \(bad)")
        }
        let ok = PluginWire.reply(.success("line 1"))
        precondition(ok.last == 0x0A && PluginWire.parseReply(ok.dropLast()) == .success("line 1"))
        let no = PluginWire.reply(.failure(PluginTool.busy))
        precondition(PluginWire.parseReply(no) == .failure(PluginTool.busy))
        let wire = try JSONSerialization.jsonObject(with: ok) as! [String: Any]
        precondition(wire["ok"] as? Bool == true && wire["text"] as? String == "line 1")
        let wireNo = try JSONSerialization.jsonObject(with: no) as! [String: Any]
        precondition(wireNo["ok"] as? Bool == false && wireNo["error"] as? String == PluginTool.busy)
        precondition(PluginWire.parseReply(Data("garbage".utf8)) == .failure(PluginWire.unreadable))
        precondition(PluginWire.maxRequest == 1_048_576)
        precondition(PluginWire.socketName == "cueline.sock" && PluginWire.helperName == "cueline-mcp")
    }
}
