import Foundation
import PresenterCore

/// Sending a question to the user's assistant and turning what streams back into the card.
extension AskController {
    /// Asks the page for the script lines around the current one; with no reply in 0.5 s it sends without them.
    func send() {
        let id = answer.begin()
        if callEnded { history.clear(); callEnded = false }   // the recap's call is over: this Ask is the new call's first
        history.stopViewing()
        recorded = false
        question = request?.label ?? AskQuestion.pick(from: heard.text)
        askedQuestion = request?.remembered ?? question
        askedHeard = reusesHeard ? "" : heard.text
        // Fixed now: the prompt is built after the page's script lines arrive, and a script loaded meanwhile clears
        // `heard` and `request`. A chip with no words in this listen works on the last words heard in this call.
        sentRequest = request
        // A question typed from idle goes with no heard words at all: it is not about what was said last.
        sentHeard = typedFromIdle ? "" : request != nil && heard.text.isEmpty ? lastHeard : heard.text
        typedFromIdle = false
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
        guard answer.isCurrent(id) else { return }
        let plan = chats.begin()
        guard let picked = plan.excerptOf else { start(id, script, plan, excerpt: nil); return }
        Task { [weak self] in
            let excerpt = await Task.detached { ClaudeChatFolder.excerpt(id: picked).text }.value
            guard let self, self.answer.isCurrent(id) else { return }
            self.start(id, script, plan, excerpt: excerpt)
        }
    }

    private func start(_ id: Int, _ script: ScriptContext, _ plan: ChatPlan, excerpt: String?) {
        let prompt = AskPrompt.user(heard: sentHeard, script: script, earlier: plan.includeEarlier ? memory.exchanges : [],
                                    pickedChat: excerpt, request: sentRequest)
        onSend(prompt)
        let s = settings()
        let stream = runner.ask(user: prompt, assistant: chats.assistant, askModel: s.askModel, plan: plan,
                                rules: AskPrompt.rules(mode: s.askMode, custom: s.askInstructions))
        Task { [weak self] in
            // A cancelled ask's stream just finishes, with no ending event: no card change.
            for await e in stream { self?.claudeEvent(e, id) }
        }
    }

    private func claudeEvent(_ e: ClaudeEvent, _ id: Int) {
        if case .session(let chat) = e, answer.isCurrent(id) { chats.reported(chat) }
        let outcome = answer.take(e, for: id, assistant: chats.assistant)
        memory.record(question: askedQuestion, heard: askedHeard, outcome)
        callLog.record(question: askedQuestion, heard: askedHeard, outcome)
        history.record(question: question, outcome)
        // The assistant wrote a tool call out as text: the card has the clean part (or the failure), and the process
        // stops now, so it does not loop on tokens.
        if outcome != .ignore, answer.stoppedToolCall { runner.cancel() }
        switch outcome {
        case .ignore: return
        case .text: event(.answerStarted)
        case .done, .cutOff:   // a cut-off answer keeps its text, marked, on the answer card
            chats.finished(outcome)
            recorded = true
            event(.answerDone)
        case .failed(let message): event(.failed(message + (answer.stoppedToolCall && resumedPickedChat ? AskAnswer.toolCallAdvice : "")))
        }
    }

    /// This Ask resumed the user's own picked chat (Claude or Codex, in place), which replays its stored tool lists:
    /// the only case where "set Continue in to A copy of the chat" is advice that can help.
    private var resumedPickedChat: Bool {
        let plan = chats.plan, assistant = chats.assistant
        return assistant != .antigravity && !plan.fork && plan.continueId != nil
            && plan.continueId == settings().askChat(for: assistant)?.id
    }
}
