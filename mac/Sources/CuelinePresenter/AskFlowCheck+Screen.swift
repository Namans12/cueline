import Foundation
import PresenterCore

/// --ask-flow-check, step 16: Ask about my screen (plan ruling R5). The stand-in grabber hands back a fixed made-up
/// picture (a few bytes, never the real screen); the Claude Code stand-in then reads it through stdin. Whether it went
/// along is read from `runner.lastArguments` and `lastInputSize`, and from the prompt and the rules.
extension AskFlowCheck {
    static func screenSteps(_ ask: AskController, _ page: StandInPage, _ ears: StandInEars, prompts: () -> [String],
                            advance: (Double) -> Void, configure: ((inout PresenterSettings) -> Void) -> Void) async {
        let fixed = ScreenShot(data: Data([0xFF, 0xD8, 0xFF]) + Data(repeating: 0x55, count: 3000), mediaType: "image/jpeg", width: 1600, height: 1000)
        var grabs = 0
        var grabResult: Result<ScreenShot, ScreenFailure> = .success(fixed)
        var grabDelay = 0.0
        ask.screenGrabber = {
            grabs += 1
            if grabDelay > 0 { try? await Task.sleep(for: .seconds(grabDelay)) }
            return grabResult
        }
        ask.screenGranted = { true }
        func answered() async { await waitForAnswer(ask, page) }
        func screenPress(hold: Double = 0.1) { ask.keyDown(); advance(hold); ask.screenKeyUp() }
        func askPress() { ask.keyDown(); advance(0.1); ask.keyUp() }
        func withPicture() -> Bool { ask.runner.lastArguments.contains("--input-format") && ask.runner.lastInputSize > 4000 }
        func plain() -> Bool { !ask.runner.lastArguments.contains("--input-format") && ask.runner.lastInputSize < 4000 }

        print("== 16. Ask about my screen: the switch off does nothing; on, the first press listens and takes one picture")
        ask.scriptLoaded()
        page.set(mode: "steady", playing: true)
        configure { $0.askIncludeScreen = false; $0.askAssistant = .claude; $0.askSaveChats = false }
        screenPress()
        await settle()
        expect(ask.state == .idle && grabs == 0 && !ears.listening && page.status.contains("off"), "with the switch off the key does nothing and says so")
        configure { $0.askIncludeScreen = true }
        var sent = prompts().count
        screenPress()
        await settle()
        expect(ears.listening && grabs == 1 && page.lastScreen && page.lastAsk.hasPrefix("listening"),
               "the first press listens, takes one picture, and the card has the Screen tag")
        ears.hear(.them, "What does this chart show?")
        askPress()   // the Ask key sends it too
        await answered()
        expect(prompts().count == sent + 1 && withPicture() && ask.runner.lastArguments.starts(with: ["-p", "--input-format", "stream-json"]),
               "the Ask went to Claude with --input-format stream-json and the picture inside stdin (\(ask.runner.lastInputSize) bytes)")
        expect(prompts().last?.contains("\n" + AskPrompt.screenLine + "\n") == true && ask.runner.lastRules?.contains(AskPrompt.screenRule) == true,
               "the prompt has the screen line and the rules have the screen sentence")
        expect(ask.runner.lastArguments.contains("--no-session-persistence") && !ask.runner.lastArguments.contains("--resume")
               && ask.runner.lastArguments.contains("--tools"), "nothing is saved, and the lockdown stays")
        expect(page.lastAsk.contains("question=\"Screen: What does this chart show?\"") && !page.lastScreen, "the card's question line starts with Screen: ")
        expect(ask.history.entries.last?.question == "Screen: What does this chart show?", "history has the Screen: label")
        expect(ask.memory.exchanges.last?.question == "What does this chart show?" && ask.callLog.entries.last?.question == "What does this chart show?"
               && ask.callLog.entries.last?.heard == "Them: What does this chart show?", "memory and the recap's log keep the plain question, as text only")
        expect(ask.screenTask == nil && ask.sentScreen == nil, "the picture is not kept after the send")
        page.click("askClose")
        await settle()

        print("== 16b. A plain Ask after it goes without a picture")
        sent = prompts().count
        let was = grabs
        askPress()
        await settle()
        expect(!page.lastScreen && grabs == was, "the plain key never takes a picture")
        ears.hear(.them, "And the second quarter?")
        askPress()
        await answered()
        expect(prompts().count == sent + 1 && plain() && prompts().last?.contains(AskPrompt.screenLine) == false
               && ask.runner.lastRules == AskPrompt.rules && page.lastAsk.contains("question=\"And the second quarter?\""),
               "no picture, no screen line, the plain rules and the plain question line")

        print("== 16c. The screen key as press 2, and the plain key as press 1 then the screen key as press 2")
        page.click("askClose")
        await settle()
        let g1 = grabs
        screenPress()
        await settle()
        ears.hear(.them, "Which bar is highest?")
        screenPress()
        await answered()
        expect(grabs == g1 + 1 && withPicture(), "screen key twice: one picture, sent")
        page.click("askClose")
        await settle()
        let g2 = grabs
        askPress()
        await settle()
        expect(grabs == g2 && !page.lastScreen, "a plain first press takes none")
        ears.hear(.them, "What is in this slide?")
        screenPress()
        await answered()
        expect(grabs == g2 + 1 && withPicture(), "the screen key that ends a plain listen takes the picture then and sends it")
        page.click("askClose")
        await settle()

        print("== 16d. A chip on the screen listening card carries the picture; a chip or a typed follow-up on the answer card does not")
        sent = prompts().count
        screenPress()
        await settle()
        ears.hear(.them, "The revenue is four million dollars.")
        page.click("askPreset", preset: "check")
        await answered()
        expect(prompts().count == sent + 1 && withPicture() && prompts().last?.contains("Asked for: \(AskPreset.check.instruction)") == true
               && page.lastAsk.contains("question=\"Screen: Fact check\""), "the Fact check chip sent the picture with it")
        let g3 = grabs
        page.click("askPreset", preset: "sumup")
        await answered()
        expect(grabs == g3 && plain() && prompts().last?.contains(AskPrompt.screenLine) == false && page.lastAsk.contains("question=\"Sum up\""),
               "a chip on the answer card is a new Ask without the picture")
        ask.openTyping()
        await settle()
        page.type("And in Europe?")
        await answered()
        expect(grabs == g3 && plain() && prompts().last?.contains(AskPrompt.screenLine) == false, "a typed follow-up never includes a picture")
        page.click("askClose")
        await settle()

        print("== 16e. The hold that cancels, and a page restart, drop the picture")
        screenPress()
        await settle()
        ears.hear(.them, "Never mind this one")
        ask.keyDown(); advance(0.9); ask.screenKeyUp()
        await settle()
        expect(ask.state == .idle && ask.screenTask == nil && !ears.listening, "the hold cancelled the listen and dropped the picture")
        askPress()
        await settle()
        ears.hear(.them, "Say again")
        askPress()
        await answered()
        expect(plain(), "the next Ask has no picture")
        page.click("askClose")
        await settle()
        screenPress()
        await settle()
        expect(ask.screenTask != nil, "a picture is waiting")
        ask.pageRestarted()
        await settle()
        expect(ask.state == .idle && ask.screenTask == nil, "a page restart dropped it")

        print("== 16f. No Screen Recording permission: the error card at once, and nothing is sent")
        page.set(mode: "steady", playing: true)
        sent = prompts().count
        let starts = ears.starts, g4 = grabs
        ask.screenGranted = { false }
        screenPress()
        await settle()
        expect(ask.state == .error(ScreenAsk.failureText) && page.lastAsk == "error note=\"\(ScreenAsk.failureText)\"" && !ears.listening
               && ears.starts == starts && grabs == g4 && prompts().count == sent, "the error card says Cueline can't see the screen; it never listened")
        page.click("askClose")
        await settle()
        expect(ask.state == .idle && page.playing, "closing it gives the strip back (it was paused by the card)")
        ask.screenGranted = { true }

        print("== 16g. The picture fails while listening: the error card; it fails after the send: the error card, nothing sent")
        grabResult = .failure(.denied)
        screenPress()
        await settle(0.4)
        expect(ask.state == .error(ScreenAsk.failureText) && !ears.listening && prompts().count == sent, "a failed picture ends the listen with the error card")
        page.click("askClose")
        await settle()
        grabDelay = 0.5
        screenPress()
        await settle()
        ears.hear(.them, "Quick question")
        askPress()   // sent before the picture has come back
        await settle(1.0)
        expect(ask.state == .error(ScreenAsk.failureText) && prompts().count == sent && !ears.listening,
               "a picture that fails after the send is the error card and the Ask is not sent")
        page.click("askClose")
        await settle()
        grabDelay = 0
        grabResult = .success(fixed)

        print("== 16h. The switch turned off, or the assistant changed, after the picture: the Ask goes out plain and the pill says why")
        screenPress()
        await settle()
        ears.hear(.them, "How big is the market?")
        configure { $0.askIncludeScreen = false }
        sent = prompts().count
        askPress()
        await answered()
        expect(prompts().count == sent + 1 && plain() && page.status.contains("off") && page.lastAsk.contains("question=\"How big is the market?\"")
               && ask.screenTask == nil, "the picture was dropped at the send, with a note")
        page.click("askClose")
        await settle()
        configure { $0.askIncludeScreen = true; $0.askAssistant = .antigravity }
        let g5 = grabs
        screenPress()
        await settle()
        expect(ask.state == .idle && !ears.listening && grabs == g5 && page.status == ScreenAsk.antigravityNote,
               "with Antigravity the key does nothing and the note is Antigravity can't take pictures.")
        configure { $0.askAssistant = .claude }

        print("== 16i. With chats saved, a screen Ask is not saved: no resume, no name, nothing kept")
        configure { $0.askSaveChats = true }
        ask.scriptLoaded()
        askPress()
        await settle()
        ears.hear(.them, "First a plain one")
        askPress()
        await answered()
        expect(ask.runner.lastArguments.contains("-n") && !ask.runner.lastArguments.contains("--no-session-persistence"), "a plain Ask is saved and named")
        page.click("askClose")
        await settle()
        screenPress()
        await settle()
        ears.hear(.them, "Now with the screen")
        screenPress()
        await answered()
        expect(withPicture() && ask.runner.lastArguments.contains("--no-session-persistence") && !ask.runner.lastArguments.contains("-n")
               && !ask.runner.lastArguments.contains("--resume"), "the screen Ask is not saved, named or resumed")
        page.click("askClose")
        await settle()
        configure { $0.askSaveChats = false }

        print("== 16k. A screen Ask is not in the call's chat, so the next Ask sends it as text (and only once)")
        configure { $0.askSaveChats = true; $0.askAssistant = .claude }
        ask.scriptLoaded()
        askPress()
        await settle()
        ears.hear(.them, "Opening remarks")
        askPress()
        await answered()
        // The recorded stream has no chat id, so say what a real one reports: the call's chat is now "call-chat-1".
        ask.chats.reported("call-chat-1")
        ask.chats.finished(.done("answer"))
        page.click("askClose")
        await settle()
        screenPress()
        await settle()
        ears.hear(.them, "Chart on screen here")
        screenPress()
        await answered()
        expect(withPicture() && ask.runner.lastArguments.contains("--no-session-persistence"), "the screen Ask went out with its picture, not saved")
        sent = prompts().count
        page.click("askPreset", preset: "sumup")
        await answered()
        var follow = prompts().last ?? ""
        expect(prompts().count == sent + 1 && plain() && ask.runner.lastArguments.contains("--resume"), "the next Ask continues the call's chat")
        expect(follow.contains("Earlier in this call:\nQ: ") && follow.contains("Chart on screen here") && !follow.contains("Opening remarks"),
               "its prompt holds the screen Ask's question and answer as earlier text, and not the Ask the chat already has")
        sent = prompts().count
        page.click("askPreset", preset: "sumup")
        await answered()
        follow = prompts().last ?? ""
        expect(prompts().count == sent + 1 && !follow.contains("Earlier in this call:"), "once carried, the chat holds it: not sent again")
        page.click("askClose")
        await settle()
        configure { $0.askSaveChats = false }

        print("== 16l. A screen Ask from a picked chat is an unsaved copy that carries that chat's history, and the call's chat is untouched")
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("cueline-chathome-\(UUID().uuidString)")
        let projects = home.appendingPathComponent(".claude/projects/-tmp-x")
        try? FileManager.default.createDirectory(at: projects, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: home) }
        let chatLine = #"{"type":"user","message":{"role":"user","content":"Remember the codeword saffron"}}"# + "\n"
            + #"{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"Noted: saffron."}]}}"# + "\n"
        try? Data(chatLine.utf8).write(to: projects.appendingPathComponent("pick-1.jsonl"))
        ask.chatHome = home.path
        defer { ask.chatHome = NSHomeDirectory() }
        for inPlace in [true, false] {
            configure { $0.askSaveChats = true; $0.askChatInPlace = inPlace; $0.askChats["claude"] = ChatRef(id: "pick-1", title: "Picked", updated: Date(), folder: nil) }
            ask.scriptLoaded()
            for second in [false, true] {
                if second {   // after the call's first Ask: a plain one first
                    askPress()
                    await settle()
                    ears.hear(.them, "Plain one first")
                    askPress()
                    await answered()
                    ask.chats.reported("call-chat-2")   // what a real stream reports (the recorded one has no id)
                    ask.chats.finished(.done("answer"))
                    page.click("askClose")
                    await settle()
                }
                screenPress()
                await settle()
                ears.hear(.them, "Look at this slide")
                screenPress()
                await answered()
                let args = ask.runner.lastArguments, p = prompts().last ?? ""
                let label = "in place \(inPlace), \(second ? "after the first Ask" : "first Ask")"
                expect(withPicture() && args.contains("--no-session-persistence") && !args.contains("--resume") && !args.contains("-n"),
                       "\(label): not saved, not resumed, not named")
                expect(p.contains("The chat the presenter picked to continue (its most recent part):\nUser: Remember the codeword saffron\nAssistant: Noted: saffron."),
                       "\(label): the picked chat's history went as text")
                page.click("askClose")
                await settle()
            }
        }
        configure { $0.askSaveChats = false; $0.askChatInPlace = false; $0.askChats = [:] }

        print("== 16j. The temp file for Codex: 0600, unique, and swept")
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("cueline-screen-check-\(UUID().uuidString)")
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let one = ScreenTempFile.write(fixed, folder: folder.path), two = ScreenTempFile.write(fixed, folder: folder.path)
        let mode = one.flatMap { try? FileManager.default.attributesOfItem(atPath: $0)[.posixPermissions] as? Int }
        expect(one != nil && two != nil && one != two && mode == 0o600 && one?.hasSuffix(".jpg") == true
               && one.flatMap({ FileManager.default.contents(atPath: $0) }) == fixed.data, "written once each, mode 0600, the picture's bytes")
        let other = folder.appendingPathComponent("screen-notes.txt")
        try? Data("keep".utf8).write(to: other)
        try? Data("old".utf8).write(to: folder.appendingPathComponent("screen-old.png"))
        if let path = one { ScreenTempFile.delete(path) }
        expect(!FileManager.default.fileExists(atPath: one ?? "/") && FileManager.default.fileExists(atPath: two ?? "/"), "delete removes just that file")
        expect(ScreenTempFile.sweep(folder: folder.path) == 2 && FileManager.default.fileExists(atPath: other.path)
               && ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []) == ["screen-notes.txt"], "the sweep removes screen-*.jpg and .png and nothing else")
        ask.dropScreen()
    }
}
