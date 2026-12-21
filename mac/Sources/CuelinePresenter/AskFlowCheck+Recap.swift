import Foundation
import PresenterCore

/// The Claude Code stand-in for the recap's own runner (--ask-flow-check). It saves what it was started with and what it
/// was sent, waits a second so the "Writing recap" card can be looked at, and then prints a recap in Claude's stream
/// format. A prompt that holds RECAPFAIL makes it fail once (stderr and a non-zero exit), so a retry can be checked.
@MainActor final class RecapStandIn {
    static let text = "Summary\nThe launch is in June.\nBeta units ship in March.\nAction items\n- Sam sends the retail partners the stock plan."
    let dir: URL
    let script: URL

    init() {
        dir = FileManager.default.temporaryDirectory.appendingPathComponent("cueline-recap-check-\(UUID().uuidString)")
        script = dir.appendingPathComponent("claude")
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let json: (Any) -> String = { String(decoding: (try? JSONSerialization.data(withJSONObject: $0)) ?? Data(), as: UTF8.self) }
        let prose = [
            ["type": "system", "subtype": "init", "session_id": "recap-session"],
            ["type": "stream_event", "event": ["type": "content_block_delta", "index": 0, "delta": ["type": "text_delta", "text": "Summary\nOnly the start."]]],
            ["type": "stream_event", "event": ["type": "message_stop"]],
        ].map(json).joined(separator: "\n") + "\n"
        try? prose.write(to: dir.appendingPathComponent("prose.jsonl"), atomically: true, encoding: .utf8)
        let stream = [
            ["type": "system", "subtype": "init", "session_id": "recap-session"],
            ["type": "stream_event", "event": ["type": "content_block_delta", "index": 0, "delta": ["type": "text_delta", "text": Self.text]]],
            ["type": "stream_event", "event": ["type": "message_stop"]],
            ["type": "result", "subtype": "success", "is_error": false, "result": Self.text],
        ].map(json).joined(separator: "\n") + "\n"
        try? stream.write(to: dir.appendingPathComponent("stream.jsonl"), atomically: true, encoding: .utf8)
        let sh = """
        #!/bin/sh
        D='\(dir.path)'
        printf '%s\\n' "$@" > "$D/args.txt"
        cat > "$D/stdin.txt"
        echo run >> "$D/runs.txt"
        sleep 1
        if grep -q RECAPFAIL "$D/stdin.txt" && [ ! -f "$D/failed" ]; then
          touch "$D/failed"
          echo "boom: something broke" >&2
          exit 1
        fi
        if grep -q RECAPPROSE "$D/stdin.txt" && [ ! -f "$D/prosed" ]; then
          touch "$D/prosed"
          cat "$D/prose.jsonl"
          exit 0
        fi
        cat "$D/stream.jsonl"
        """
        try? sh.write(to: script, atomically: true, encoding: .utf8)
        try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
    }

    /// Lets the one-time failure and the one-time unreadable recap happen again.
    func rearm() { for f in ["failed", "prosed"] { try? FileManager.default.removeItem(at: dir.appendingPathComponent(f)) } }
    var args: String { (try? String(contentsOf: dir.appendingPathComponent("args.txt"), encoding: .utf8)) ?? "" }
    var runs: Int { ((try? String(contentsOf: dir.appendingPathComponent("runs.txt"), encoding: .utf8)) ?? "").split(separator: "\n").count }
    func remove() { try? FileManager.default.removeItem(at: dir) }
}

/// --ask-flow-check, step 15: End Call and Write Recap (plan ruling R4), with a recap folder in the temporary folder.
extension AskFlowCheck {
    static func recapSteps(_ ask: AskController, _ page: StandInPage, _ ears: StandInEars, standIn: RecapStandIn,
                           prompts: () -> [String], configure: ((inout PresenterSettings) -> Void) -> Void) async {
        func ask1(_ words: String) async {
            ask.handle(["type": "askPress"])
            await settle()
            ears.hear(.them, words)
            ask.handle(["type": "askPress"])
            await waitForAnswer(ask, page)
        }
        func finishRecap() async {
            let start = Date()
            while ask.recapping, Date().timeIntervalSince(start) < 10 { await settle(0.1) }
            await settle(0.2)
        }
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("cueline-recap-folder-\(UUID().uuidString)")
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        func files() -> [String] { ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).sorted() }

        print("== 15. End Call and Write Recap: nothing to recap, then two Asks and End Call")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        configure { $0.askModel = "sonnet"; $0.askRecapFolder = folder.path }
        var sent = prompts().count
        expect(!ask.canEndCall, "with no answered Ask the menu item is disabled")
        ask.endCall()
        await settle()
        expect(ask.state == .idle && !ask.recapping && prompts().count == sent && standIn.runs == 0, "the action does nothing and sends nothing")

        await ask1("What does the kettle cost?")
        page.click("askClose")
        await settle()
        await ask1("When does it ship?")
        expect(ask.canEndCall && ask.callLog.entries.count == 2 && page.lastHistory?.count == 2, "two answered Asks: the item is enabled")
        sent = prompts().count
        ask.endCall()
        await settle(0.3)
        expect(ask.recapping && ask.state == .answer && page.lastAsk == "answer answer=\"Writing recap\u{2026}\"", "the card says Writing recap")
        expect(!ask.canEndCall, "the menu item is off while the recap runs")
        ask.handle(["type": "askPress"])
        ask.keyDown(); ask.keyUp()
        await settle()
        expect(!ears.listening && ask.state == .answer && page.status.hasPrefix("Writing the recap"), "an Ask press during the recap does nothing and the pill says why")
        expect(ask.show(text: "From the plugin") == AskController.recapBusy, "the plugin's card is refused meanwhile")
        await finishRecap()
        let recapPrompt = prompts().count > sent ? prompts()[sent] : ""
        expect(prompts().count == sent + 1 && recapPrompt.hasPrefix("Talk: Nimbus Kettle launch\n")
               && recapPrompt.contains("Question: What does the kettle cost?\nHeard on the call:\nThem: What does the kettle cost?\n")
               && recapPrompt.contains("Question: When does it ship?\n") && recapPrompt.contains("Only the parts of the call where the presenter pressed Ask are included."),
               "one recap prompt with the title and both Asks, with their heard words")
        let args = standIn.args
        expect(standIn.runs == 1 && args.contains("--model\nsonnet\n") && args.contains(RecapPrompt.rules) && args.contains("--no-session-persistence")
               && !args.contains("Answer the most recent question"), "the recap ran on its own runner with the user's model, the recap rules and a plain chat")
        expect(page.lastAsk.hasPrefix("answer question=\"Recap\"") && page.lastAsk.contains("Action items") && page.lastRecap,
               "the recap card shows with the question line Recap and is marked as the recap (no chips)")
        expect(ask.history.count == 3 && page.lastHistory?.index == 2 && page.lastHistory?.count == 3 && ask.history.entries.last?.recap == true,
               "history has the recap as its newest entry")
        expect(ask.memory.exchanges.isEmpty && ask.callLog.isEmpty && ask.currentCallChat == nil && !ask.canEndCall,
               "memory, the call log and the chat are reset, and the recap's own session never became the call's chat")
        ask.openTyping()
        page.click("askType")
        await settle()
        expect(!page.keyboard && page.typingBegun == page.typingEnded, "a typed follow-up is not allowed on the recap card")
        await settle(0.3)
        var written = files()
        expect(written.count == 1 && written[0].hasPrefix("Cueline recap ") && written[0].hasSuffix(" Nimbus Kettle launch.md"), "one file in the folder: \(written)")
        let path = folder.appendingPathComponent(written.first ?? "none").path
        let body = (try? String(contentsOfFile: path, encoding: .utf8)) ?? ""
        let mode = (try? FileManager.default.attributesOfItem(atPath: path)[.posixPermissions] as? NSNumber)?.intValue
        expect(body.contains("# Call recap: Nimbus Kettle launch") && body.contains("## Summary\n\n- The launch is in June.") && body.contains("## Action items\n\n- Sam sends")
               && body.contains("### 1. What does the kettle cost?") && !body.contains("Them:") && mode == 0o600, "the file has the title, the sections and the questions, no heard text, and mode 0600")
        expect(page.status == "Recap saved.", "the pill says it was saved")

        print("== 15b. History keeps the call until the next call's first Ask; the next Ask carries no earlier exchange")
        page.paceKey(older: true)
        await settle()
        expect(page.lastHistory?.index == 1 && !page.lastRecap && page.lastAsk.contains("question=\"When does it ship?\""), "the call's answers can still be paged to after the recap")
        page.click("askClose")
        await settle()
        expect(ask.state == .idle && page.playing, "closing gives the strip back")
        await ask1("Is there a warranty?")
        let next = prompts().last ?? ""
        expect(!next.contains("Earlier in this call:") && ask.history.count == 1 && ask.memory.exchanges.count == 1 && ask.callLog.entries.count == 1,
               "the next call's first Ask has no earlier exchange, and history started again with it")
        expect(standIn.runs == 1, "no second recap ran")

        print("== 15c. End Call while typing, and while listening: the field closes, the Ask is cancelled, a second recap gets its own file")
        page.click("askType")
        await settle()
        expect(page.keyboard, "the field is open")
        ask.endCall()
        await settle(0.2)
        expect(!page.keyboard && page.typingBegun == page.typingEnded && ask.recapping, "End Call closed the field and started the recap")
        await finishRecap()
        page.click("askClose")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "RECAPFAIL this one fails first")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        page.click("askClose")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        expect(ears.listening, "listening")
        ask.endCall()
        await settle(0.2)
        expect(!ears.listening && ask.recapping, "End Call cancelled the listening Ask and started the recap")
        written = files()
        expect(written.count == 2 && Set(written).count == 2, "the first recap's file is still there and was not written over: \(written)")

        print("== 15d. A failed recap shows why, keeps the call, and End Call tries again (the card was closed meanwhile)")
        page.click("askClose")   // the Writing recap card
        await settle()
        expect(ask.state == .idle && ask.recapping, "the card was closed and the recap still runs")
        await finishRecap()
        expect(ask.state == .answer && page.lastAsk.contains("The recap did not work. boom: something broke.") && page.lastAsk.contains("The call is kept"),
               "the failure card shows why, though the Writing card was closed")
        expect(ask.callLog.entries.count == 1 && ask.memory.exchanges.count == 1 && ask.canEndCall && ask.history.count == 1 && ask.history.entries.allSatisfy { !$0.recap },
               "the call is kept: log, memory and history are as they were, and no recap was recorded")
        expect(files().count == 2, "no file was written")
        ask.closeCard()
        await settle()
        ask.endCall()
        await finishRecap()
        expect(standIn.runs == 4 && page.lastAsk.hasPrefix("answer question=\"Recap\"") && ask.callLog.isEmpty && ask.history.entries.last?.recap == true,
               "End Call again runs the recap and it works: \(standIn.runs) runs")
        await settle(0.3)
        written = files()
        expect(written.count == 3 && Set(written).count == 3, "a third file, none written over: \(written)")
        page.click("askClose")
        await settle()
        expect(ask.state == .idle && page.playing && page.typingBegun == page.typingEnded, "closing the recap gives the strip back")

        print("== 15e. With no folder set no file is written; a folder that is gone says so in the pill")
        configure { $0.askRecapFolder = nil }
        ask.scriptLoaded()
        await ask1("What about the colours?")
        ask.endCall()
        await finishRecap()
        await settle(0.3)
        expect(files().count == 3 && page.lastAsk.hasPrefix("answer question=\"Recap\""), "the recap shows on the strip and no file is written")
        page.click("askClose")
        await settle()
        configure { $0.askRecapFolder = folder.path + "-gone" }
        await ask1("And the price?")
        ask.endCall()
        await finishRecap()
        await settle(0.3)
        expect(page.lastAsk.hasPrefix("answer question=\"Recap\"") && page.status == RecapFile.WriteError.noFolder.message, "a missing folder is told in the pill, and the recap still shows")
        page.click("askClose")
        await settle()
        print("== 15f. End Call is off while an answer is still arriving, and cancels an Ask that is still thinking")
        configure { $0.askRecapFolder = nil }
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        await ask1("What is the first thing?")
        page.click("askClose")
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "STREAMING QUESTION")
        ask.handle(["type": "askPress"])
        await waitForAnswer(ask, page)
        // The stand-in answers in a blink, so the state of an answer that has started but not finished is set by hand: the
        // card is up, and the answer is not in history, memory or the log yet.
        ask.recorded = false
        expect(ask.state == .answer && ask.streaming && ask.callLog.entries.count == 2 && !ask.canEndCall,
               "an answer is arriving: the menu item is off (End Call would lose it)")
        let runs = standIn.runs
        ask.endCall()
        await settle(0.2)
        expect(!ask.recapping && standIn.runs == runs && ask.state == .answer, "and End Call does nothing, and the answer stays")
        ask.recorded = true
        expect(ask.canEndCall, "the answer finished: the item is on again")
        page.click("askClose")
        await settle()
        ask.openTyping()
        await settle()
        expect(page.keyboard && !ask.streaming && ask.canEndCall, "the card that holds only the follow-up field is not an answer arriving")
        ask.closeTyping()
        await settle()
        ask.handle(["type": "askPress"])
        await settle()
        ears.hear(.them, "CANCELLED QUESTION")
        ask.handle(["type": "askPress"])
        expect(ask.state != .idle && page.lastAsk == "thinking", "thinking")
        ask.endCall()
        await settle(0.2)
        expect(ask.recapping && !ears.listening, "End Call while thinking cancelled that Ask and started the recap")
        await finishRecap()
        let thinkingRecap = prompts().last ?? ""
        expect(!thinkingRecap.contains("CANCELLED QUESTION") && thinkingRecap.contains("STREAMING QUESTION") && ask.callLog.isEmpty && !ask.recapping,
               "the cancelled Ask is not in the recap, and the recap worked")
        page.click("askClose")
        await settle()

        print("== 15g. An unreadable recap is a failure that keeps the call; a script loaded during a failed recap says the call is gone")
        ask.scriptLoaded()
        standIn.rearm()
        await ask1("RECAPPROSE what is the plan?")
        page.click("askClose")
        await settle()
        ask.endCall()
        await finishRecap()
        expect(ask.state == .answer && page.lastAsk.contains("The recap did not work. The recap did not come back with a Summary and Action items.")
               && page.lastAsk.contains("The call is kept") && !ask.callLog.isEmpty && !ask.callEnded && !page.lastRecap,
               "text with no Summary and Action items counts as a failure and keeps the call")
        ask.closeCard()
        await settle()
        standIn.rearm()
        ask.scriptLoaded()
        await ask1("RECAPFAIL and then a new script")
        page.click("askClose")
        await settle()
        ask.endCall()
        await settle(0.2)
        ask.scriptLoaded()   // a new call starts while the recap is written
        await finishRecap()
        expect(page.lastAsk.contains("The recap did not work. boom: something broke.") && !page.lastAsk.contains("The call is kept"),
               "the failure card does not say the call is kept, since it is gone")
        ask.closeCard()
        await settle()

        configure { $0.askRecapFolder = nil; $0.askModel = "haiku" }
    }
}
