import Foundation
import PresenterCore

/// Sending a question to the user's assistant and turning what streams back into the card.
extension AskController {
    /// Asks the page for the script lines around the current one; with no reply in 0.5 s it sends without them.
    func send() {
        let id = answer.begin()
        askedCall = call
        flow.answerLimit = Double(settings().askAssistant.timeoutSeconds)
        if callEnded { history.clear(); chats.reset(); callEnded = false }   // the recap's call is over: this Ask is the new call's first
        history.stopViewing()
        recorded = false
        // A screen Ask's card and history line start with "Screen: "; memory and the recap keep the plain question.
        sentScreen = takeScreen()
        askedWithScreen = sentScreen != nil
        // Keep listening: the window this press, chip or typed question sends, in place of a listen's words.
        let words = liveHeard ?? heard.text
        liveHeard = nil
        // The next window starts after this Ask once it is answered (a question typed from idle sent no words).
        sentFromWindow = liveOn && !typedFromIdle
        if sentFromWindow {
            ears.markAsked()
            if !words.isEmpty { lastHeard = words }
        }
        let plain = request?.label ?? AskQuestion.pick(from: words)
        question = askedWithScreen ? ScreenAsk.label(plain) : plain
        askedQuestion = request?.remembered ?? plain
        askedHeard = reusesHeard ? "" : words
        // Fixed now: the prompt is built after the page's script lines arrive, and a script loaded meanwhile clears
        // `heard` and `request`. A chip with no words in this listen works on the last words heard in this call.
        sentRequest = request
        // A question typed from idle goes with no heard words at all: it is not about what was said last.
        sentHeard = typedFromIdle ? "" : request != nil && words.isEmpty ? lastHeard : words
        typedFromIdle = false
        // Used up: a later send that does not set them (a keep listening press on this answer card) is a plain Ask.
        request = nil
        reusesHeard = false
        waitingForContext = id
        contextTimeout = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(500))
            guard !Task.isCancelled, let self, self.waitingForContext == id else { return }
            self.ask(id, ScriptContext(title: "", section: "", lines: [], current: 0))
        }
        page.send("askContext")
    }

    func contextArrived(_ m: [String: Any]) {
        guard let id = waitingForContext else { return }
        if let t = m["title"] as? String, !t.isEmpty { callTitle = t }   // for the recap's heading and file name
        let lines = (m["lines"] as? [Any] ?? []).map { "\($0)" }
        let current = (m["current"] as? Int).map { min(max(0, $0), max(0, lines.count - 1)) } ?? 0
        ask(id, ScriptContext(title: m["title"] as? String ?? "", section: m["section"] as? String ?? "",
                              lines: lines, current: current))
    }

    /// Only the words heard and the script lines leave the Mac, through the user's own assistant. The call's earlier
    /// exchanges go along only when the chat it continues does not already hold them. A Claude copy of a picked chat
    /// also sends that chat's recent conversation as text; the file is read off the main actor (up to 4 MB), so the
    /// strip never stalls, and an Ask closed meanwhile never starts.
    private func ask(_ id: Int, _ script: ScriptContext) {
        waitingForContext = nil
        contextTimeout?.cancel(); contextTimeout = nil
        let screen = sentScreen
        sentScreen = nil
        guard answer.isCurrent(id) else { screen?.cancel(); return }
        // A picture is never written into a kept chat, and this Ask is never the call's chat (see ChatPlan.forScreen).
        let plan = screen == nil ? chats.begin() : chats.beginForScreen()
        guard let picked = plan.excerptOf else { start(id, script, plan, excerpt: nil, screen: screen); return }
        let home = chatHome
        Task { [weak self] in
            let excerpt = await Task.detached { ClaudeChatFolder.excerpt(id: picked, home: home).text }.value
            guard let self, self.answer.isCurrent(id) else { return }
            self.start(id, script, plan, excerpt: excerpt, screen: screen)
        }
    }

    /// With a picture, waits for it (it was started at the first press, so it is nearly always there already). If none
    /// could be taken the Ask is not sent: the error card says so.
    private func start(_ id: Int, _ script: ScriptContext, _ plan: ChatPlan, excerpt: String?, screen: ScreenJob?) {
        guard let screen else { launch(id, script, plan, excerpt: excerpt, shot: nil); return }
        Task { [weak self] in
            let result = await screen.value
            guard let self, self.answer.isCurrent(id) else { return }
            switch result {
            case .success(let shot): self.launch(id, script, plan, excerpt: excerpt, shot: shot)
            case .failure: self.event(.failed(ScreenAsk.failureText))
            }
        }
    }

    private func launch(_ id: Int, _ script: ScriptContext, _ plan: ChatPlan, excerpt: String?, shot: ScreenShot?) {
        let prompt = AskPrompt.user(heard: sentHeard, script: script, earlier: unseen.earlier(memory.exchanges, includeEarlier: plan.includeEarlier),
                                    pickedChat: excerpt, request: sentRequest, screenAttached: shot != nil)
        onSend(prompt)
        let s = settings()
        let stream = runner.ask(user: prompt, assistant: chats.assistant, askModel: s.askModel, plan: plan,
                                rules: AskPrompt.rules(mode: s.askMode, custom: s.askInstructions, screen: shot != nil), screen: shot)
        Task { [weak self] in
            // A cancelled ask's stream just finishes, with no ending event: no card change.
            for await e in stream { self?.claudeEvent(e, id) }
        }
    }

    private func claudeEvent(_ e: ClaudeEvent, _ id: Int) {
        // Another script was loaded since it was sent: the card still shows the answer, but nothing of the old call goes
        // into the new call's memory, recap, history or chat.
        let thisCall = askedCall == call
        if case .session(let chat) = e, answer.isCurrent(id), !askedWithScreen, thisCall { chats.reported(chat) }
        let outcome = answer.take(e, for: id, assistant: chats.assistant)
        if thisCall {
            memory.record(question: askedQuestion, heard: askedHeard, outcome)
            callLog.record(question: askedQuestion, heard: askedHeard, outcome)
            history.record(question: question, outcome)
        }
        // The assistant wrote a tool call out as text: the card has the clean part (or the failure), and the process
        // stops now, so it does not loop on tokens.
        if outcome != .ignore, answer.stoppedToolCall { runner.cancel() }
        switch outcome {
        case .ignore: return
        case .text: event(.answerStarted)
        case .done, .cutOff:   // a cut-off answer keeps its text, marked, on the answer card
            if thisCall {
                if askedWithScreen { unseen.add() } else { chats.finished(outcome); unseen.clear() }   // a screen Ask is never the call's chat
                if sentFromWindow { ears.answered() }   // keep listening's next window starts after it
            }
            sentFromWindow = false
            recorded = true
            event(.answerDone)
        case .failed(let message): event(.failed(message + (answer.stoppedToolCall && resumedPickedChat ? AskAnswer.toolCallAdvice : "")))
        }
    }

    /// This Ask resumed the user's own picked chat (Claude or Codex, in place), which replays its stored tool lists:
    /// the only case where "set Continue in to A copy of the chat" is advice that can help.
    private var resumedPickedChat: Bool {
        let plan = chats.plan, assistant = chats.assistant
        return !askedWithScreen && assistant != .antigravity && !plan.fork && plan.continueId != nil
            && plan.continueId == settings().askChat(for: assistant)?.id
    }
}
