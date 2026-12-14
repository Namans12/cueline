import Foundation
import PresenterCore

/// The strip's page as Ask uses it (StripController in the app, a stand-in in --ask-flow-check).
@MainActor protocol AskPage: AnyObject {
    func send(_ fn: String, _ args: Any...)
    func setStatus(_ text: String, clearAfter: TimeInterval?)
}

/// Pausing and resuming the strip for Ask (VoiceMode in the app).
@MainActor protocol AskVoice: AnyObject {
    func pauseForAsk()
    func resumeForAsk()
    func askEndedByRestart(_ was: AskPlayback.Running)
}

/// What hears the call (AskListener in the app).
@MainActor protocol AskEars: AnyObject {
    var onUpdate: (AskTranscript) -> Void { get set }
    var onNote: (String) -> Void { get set }
    func start(hearing: Hearing, locale: Locale) async
    func setHearing(_ h: Hearing)
    @discardableResult func stop() -> AskTranscript
}

extension StripController: AskPage {}
extension VoiceMode: AskVoice {}
extension AskListener: AskEars {}

/// Ask during a call: carries out what `AskFlow` decides. It listens with one `AskListener`, sends the words heard
/// and the script lines around the presenter's place to the user's own Claude Code, Codex or Antigravity, and streams
/// the answer onto the strip. Voice mode and steady pace pause while Ask listens and while a card shows, and resume only if they ran.
@MainActor final class AskController {
    private let page: AskPage
    private let voice: AskVoice
    private let settings: () -> PresenterSettings
    private let setSettings: (PresenterSettings) -> Void
    private let ears: AskEars
    private let runner: AssistantRunner

    private var flow = AskFlow()
    private var playback = AskPlayback()
    private var answer = AskAnswer()
    private var memory = AskMemory()          // this call's earlier exchanges, in memory only
    private lazy var chats = AskChats(settings: settings)   // which chat this call is in, once its first Ask has answered
    private var keys = AskKeyGate()
    private var ticker: Task<Void, Never>?
    private var listenSession = 0
    private var heardCallSent = false
    private var heard = AskTranscript()      // what was heard, kept only in memory until the next Ask
    private var note = ""                    // the listening card's note
    private var question = ""
    private var waitingForContext: Int?      // the question waiting for the page's script lines
    private var contextTimeout: Task<Void, Never>?
    private var lastShown = ""
    private var shown: String?               // a card from Claude Code (the plugin), in place of an answer

    /// The clock (seconds), the speech language and a look at each prompt sent: replaced only by --ask-flow-check.
    var now: () -> Double = { ProcessInfo.processInfo.systemUptime }
    var locale: (PresenterSettings) async -> Locale = { await VoiceMode.languages(stored: $0.speechLocale).current }
    var onSend: (String) -> Void = { _ in }

    /// `ears` and `runner` are replaced only by --ask-flow-check; normal running holds one of each for its lifetime.
    init(controller: AskPage, voice: AskVoice, settings: @escaping () -> PresenterSettings,
         setSettings: @escaping (PresenterSettings) -> Void, ears: AskEars = AskListener(),
         runner: AssistantRunner = AssistantRunner()) {
        page = controller
        self.voice = voice
        self.settings = settings
        self.setSettings = setSettings
        self.ears = ears
        self.runner = runner
        ears.onUpdate = { [weak self] in self?.heardUpdate($0) }
        ears.onNote = { [weak self] in self?.show(note: $0) }
    }

    /// Ask needs macOS 26 or later (on-device speech for the call and the system audio tap).
    nonisolated static var supported: Bool {
        if #available(macOS 26, *) { return true } else { return false }
    }
    var available: Bool { Self.supported }

    var state: AskFlow.State { flow.state }

    /// What the page needs to show the Ask pills.
    var pageConfig: [String: Any] { ["available": available, "hearing": settings().askHearing.rawValue] }

    // MARK: input

    func keyDown() {
        guard available, keys.down(at: now()) else { return }
        event(.keyDown(now()))
    }

    func keyUp() {
        guard available, keys.up() else { return }
        event(.keyUp(now()))
    }

    /// A message from the page: Ask's own, and every position message (what the strip is doing).
    func handle(_ m: [String: Any]) {
        switch m["type"] as? String {
        case "position":
            if let mode = m["mode"] as? String, let playing = m["playing"] as? Bool {
                playback.observe(voice: mode == "voice", playing: playing)
            }
        case "askPress": if available { event(.pillClick(now())) }
        case "askCancel": event(.cancel)
        case "askClose": event(.close)
        case "hearSwitch": setHearing(settings().askHearing == .caller ? .callerAndMe : .caller)
        case "askContext": contextArrived(m)
        default: break
        }
    }

    /// The hear pill and the status menu: saved, shown on the page and in Settings, and applied at once while listening
    /// (the caller icon closes the microphone and drops what it heard).
    func setHearing(_ h: Hearing) {
        var s = settings()
        guard s.askHearing != h else { return }
        s.askHearing = h
        setSettings(s)
        if case .listening = flow.state { ears.setHearing(h) }
    }

    /// Another script was loaded: a new call, so the earlier exchanges and the call's chat are forgotten (a page
    /// restart keeps them).
    func scriptLoaded() {
        memory.clear()
        chats.reset()
    }

    /// Posted when `currentCallChat` changes through Ask itself (see `AskChats.changed`). Settings listens to show
    /// "open this call later"; a change of assistant, picked chat or save switch is Settings' own, and it asks again.
    static let callChatChanged = AskChats.changed

    /// This call's chat, if Ask kept it and the settings are still the ones the call started with.
    /// `currentCallChat?.openLater(askFolder: ClaudeLaunch.askFolderPath(home: NSHomeDirectory()))` is the command.
    var currentCallChat: CallChat? { chats.current }

    /// The app is quitting: the call tap and microphone stop and any running assistant is killed.
    func quit() {
        listenSession += 1
        ears.stop()
        endAnswer()
        AskChild.killAll()   // also a Settings connection check, which has its own runner
        ticker?.cancel(); ticker = nil
    }

    /// The page's web process died, or the page started again: Ask goes back to idle with the call tap and microphone
    /// stopped and no answer running, and what Ask paused comes back as it was.
    func pageRestarted() {
        let was = playback.restart()   // first: going idle below forgets it
        event(.pageRestarted)
        endAnswer()
        if let was { voice.askEndedByRestart(was) }
        lastShown = ""   // a new page: show the state again
    }

    /// A card from Claude Code (the plugin's show_on_strip): an answer card with no question, closed like any card.
    /// Refused while Ask listens or thinks; it replaces an answer or error card. Nil when shown, else why not.
    func show(text: String) -> String? {
        guard available else { return "Showing text on the strip needs macOS 26 or later." }
        if case .listening = flow.state { return PluginTool.busy }
        if case .thinking = flow.state { return PluginTool.busy }
        endAnswer()   // an answer still streaming in must not write over it
        shown = text
        event(.show)
        return nil
    }

    /// Closes a card that is showing (an answer, an error or a plugin card) exactly as a click on it does: what the
    /// card paused resumes, and the page is told the card is gone. Does nothing in any other state.
    func closeCard() {
        switch flow.state {
        case .answer, .error: event(.close)
        case .idle, .listening, .thinking: break
        }
    }

    // MARK: the flow

    private func event(_ e: AskFlow.Event) {
        perform(flow.handle(e, playbackWasRunning: playback.wasRunning))
        switch flow.state {
        case .idle:
            playback.end()
            endAnswer()
            shown = nil
            ticker?.cancel(); ticker = nil
        case .listening:
            endAnswer()
            shown = nil
            startTicker()
        case .thinking, .answer, .error:
            startTicker()
        }
        render()
    }

    private func perform(_ effects: [AskFlow.Effect]) {
        for effect in effects {
            switch effect {
            case .pausePlayback: if playback.pause() != nil { voice.pauseForAsk() }
            case .resumePlayback: if playback.resume() != nil { voice.resumeForAsk() }
            case .startListening: startListening()
            case .stopListening:
                listenSession += 1
                heard = ears.stop()
            case .send: send()
            case .cancelAnswer: endAnswer()
            case .note(let text): show(note: text)
            }
        }
    }

    /// Stops any assistant still running for an earlier or closed question; its events are dropped.
    private func endAnswer() {
        runner.cancel()
        answer.drop()
        waitingForContext = nil
        contextTimeout?.cancel(); contextTimeout = nil
    }

    private func startTicker() {
        guard ticker == nil else { return }
        ticker = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                guard !Task.isCancelled, let self else { return }
                self.event(.tick(self.now()))
            }
        }
    }

    // MARK: listening

    private func startListening() {
        listenSession += 1
        let session = listenSession
        note = ""
        heardCallSent = false
        heard = AskTranscript()
        let s = settings()
        Task { [weak self] in
            guard let self else { return }
            let locale = await self.locale(s)
            // Stopped (or started again) while the language was looked up: never start a listener nobody will stop.
            guard session == self.listenSession, case .listening = self.flow.state else { return }
            await self.ears.start(hearing: self.settings().askHearing, locale: locale)
        }
    }

    private func heardUpdate(_ t: AskTranscript) {
        guard case .listening = flow.state else { return }
        heard = t
        event(.sendable(t.hasWords))
        if t.heardCall, !heardCallSent {
            heardCallSent = true
            event(.heardCall)
        }
    }

    /// A note goes on the listening card; with no card it shows in the strip's pill for a few seconds.
    private func show(note text: String) {
        if case .listening = flow.state {
            note = text
            render()
        } else if case .idle = flow.state {
            page.setStatus(text, clearAfter: 5)
        }
    }

    // MARK: sending

    /// Asks the page for the script lines around the current one; with no reply in 0.5 s it sends without them.
    private func send() {
        let id = answer.begin()
        question = AskQuestion.pick(from: heard.text)
        waitingForContext = id
        contextTimeout = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(500))
            guard !Task.isCancelled, let self, self.waitingForContext == id else { return }
            self.ask(id, ScriptContext(title: "", section: "", lines: [], current: 0))
        }
        page.send("askContext")
    }

    private func contextArrived(_ m: [String: Any]) {
        guard let id = waitingForContext else { return }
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
        let prompt = AskPrompt.user(heard: heard.text, script: script, earlier: plan.includeEarlier ? memory.exchanges : [],
                                    pickedChat: excerpt)
        onSend(prompt)
        let stream = runner.ask(user: prompt, assistant: chats.assistant, askModel: settings().askModel, plan: plan)
        Task { [weak self] in
            // A cancelled ask's stream just finishes, with no ending event: no card change.
            for await e in stream { self?.claudeEvent(e, id) }
        }
    }

    private func claudeEvent(_ e: ClaudeEvent, _ id: Int) {
        if case .session(let chat) = e, answer.isCurrent(id) { chats.reported(chat) }
        let outcome = answer.take(e, for: id, assistant: chats.assistant)
        memory.record(question: question, outcome)
        // The assistant wrote a tool call out as text: the card has the clean part (or the failure), and the process
        // stops now, so it does not loop on tokens.
        if outcome != .ignore, answer.stoppedToolCall { runner.cancel() }
        switch outcome {
        case .ignore: return
        case .text: event(.answerStarted)
        case .done, .cutOff:   // a cut-off answer keeps its text, marked, on the answer card
            chats.finished(outcome)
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

    // MARK: the page

    private func render() {
        var a: [String: Any]
        switch flow.state {
        case .idle: a = ["state": "idle"]
        case .listening: a = ["state": "listening", "note": note]
        case .thinking: a = ["state": "thinking"]
        case .answer: a = shown.map { ["state": "answer", "answer": $0] } ?? ["state": "answer", "question": question, "answer": answer.text]
        case .error(let message): a = ["state": "error", "note": message]
        }
        let key = Bridge.call("ask", [a])
        guard key != lastShown else { return }
        lastShown = key
        page.send("ask", a)
    }
}
