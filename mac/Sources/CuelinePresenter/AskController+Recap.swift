import Foundation
import PresenterCore

/// The recap being written: the call as it was when End Call was chosen, kept whole so a failed recap can be tried again.
struct RecapJob {
    var id: Int
    var assistant: Assistant
    var log: CallLog
    var title: String
    var started: Date
    var folder: String?
    var transcript: String?   // Keep listening's words for the call, the last 40,000 characters (nil without it)
}

/// End Call and Write Recap (plan ruling R4). One request on its own runner reads the call's log and writes a summary and
/// the action items. The recap is shown as a card, kept in history, and written to a Markdown file only when the
/// presenter picked a folder in Settings. Then a new call starts. If it fails, the call is kept so it can be tried again.
extension AskController {
    static let writingText = "Writing recap\u{2026}"
    static let recapBusy = "Cueline is writing a recap. Try again in a moment."

    var recapping: Bool { recapJob != nil }

    /// The status menu's item is enabled: Ask works here, the call has an answered Ask or Keep listening heard words, no
    /// recap is running, and no answer is still arriving (End Call would stop it and lose it: it is in no log yet. A
    /// listening or thinking Ask has nothing to lose, so it is cancelled).
    var canEndCall: Bool { available && !recapping && hasCall && !streaming }

    /// There is a call to recap: an answered Ask, or words Keep listening heard.
    var hasCall: Bool { !callLog.isEmpty || ears.callHasWords }

    /// Ask's keys are refused while the recap is written (a new Ask would start the next call under it). Says why in the
    /// pill. True when it refused.
    func recapRefuses() -> Bool {
        guard recapping else { return false }
        page.setStatus("Writing the recap. Ask is back in a moment.", clearAfter: 3)
        return true
    }

    /// The menu item. A listening or thinking Ask is cancelled first, and an open follow-up field closes. The recap runs on
    /// its own runner with the user's model and the call's chat plan (see `RecapPrompt.plan`), taken before anything resets.
    func endCall() {
        guard canEndCall else { return }
        switch flow.state {
        case .listening, .thinking: event(.cancel)   // nothing answered yet: it is dropped, and playback is given back
        case .idle, .answer, .error: break
        }
        put(text: Self.writingText)   // closes the field with the card it was on, and stops an answer still arriving
        endKeepListening(clear: false)   // the call is over: nothing more is heard, and its words stay until the recap is in
        let s = settings()
        let plan = RecapPrompt.plan(for: chats.begin())
        let words = ears.callText(budget: RecapPrompt.transcriptLimit)
        let job = RecapJob(id: recapAnswer.begin(), assistant: chats.assistant, log: callLog, title: callTitle, started: Date(),
                           folder: s.askRecapFolder, transcript: words.isEmpty ? nil : words)
        recapJob = job
        let prompt = RecapPrompt.user(log: job.log, title: job.title, transcript: job.transcript)
        onSend(prompt)
        let stream = recapRunner.ask(user: prompt, assistant: job.assistant, askModel: s.askModel, plan: plan,
                                     rules: RecapPrompt.rules(mode: s.askMode, custom: s.askInstructions),
                                     timeout: RecapPrompt.timeoutSeconds)
        Task { [weak self] in
            for await e in stream { self?.recapEvent(e, job) }
            self?.recapEnded(job)
        }
    }

    private func recapEvent(_ e: ClaudeEvent, _ job: RecapJob) {
        guard recapJob?.id == job.id else { return }
        // Not `chats.reported`: the recap's chat id must never become the call's chat.
        let outcome = recapAnswer.take(e, for: job.id, assistant: job.assistant)
        if outcome != .ignore, recapAnswer.stoppedToolCall { recapRunner.cancel() }
        switch outcome {
        case .ignore, .text: return
        case .done(let text):
            // A tool call written out as text cut the recap short, and a text without both sections is not the recap that was
            // asked for: neither may end the call, since the call is all there is to try again from.
            if recapAnswer.stoppedToolCall { recapFailed("The assistant tried to use a tool, so the recap is not complete.", job) }
            else if RecapFile.split(text) == nil { recapFailed("The recap did not come back with a Summary and Action items.", job) }
            else { recapFinished(text, job) }
        case .cutOff: recapFailed("The recap was cut off before it finished.", job)
        case .failed(let message): recapFailed(message, job)
        }
    }

    /// The stream ended with no answer and no failure: only a cancel does that (the app is quitting).
    private func recapEnded(_ job: RecapJob) {
        if recapJob?.id == job.id { recapFailed("The recap was stopped.", job) }
    }

    /// The recap is in: the card, history, the file if a folder is set, and then a new call. History keeps the call's
    /// answers, with the recap newest, until the next call's first Ask clears it.
    private func recapFinished(_ text: String, _ job: RecapJob) {
        recapJob = nil
        memory.clear()
        unseen.clear()
        callLog.clear()
        ears.clearCall()   // Keep listening's words for the call are gone with it
        callTitle = ""
        heard = AskTranscript()
        lastHeard = ""
        request = nil
        callEnded = true   // the call's chat is let go at the next Ask (see `send()`), so Settings still offers to open it
        history.add(question: RecapPrompt.label, answer: text, recap: true)
        switch flow.state {
        case .idle, .answer, .error:
            closeTyping(closeBlank: false)
            questionCard = false
            shown = nil
            recorded = true
            _ = history.openNewest()
            event(.show)
        case .listening, .thinking:
            break   // Ask is refused while the recap runs, so this does not happen; the key for the last answer opens it
        }
        guard let folder = job.folder else { return }
        let markdown = RecapFile.markdown(title: job.title, date: job.started, recap: text, log: job.log)
        let title = job.title, date = job.started
        Task { [weak self] in
            let saved = await Task.detached { Result { try RecapFile.write(markdown, title: title, date: date, folder: folder) } }.value
            switch saved {
            case .success: self?.page.setStatus("Recap saved.", clearAfter: 6)
            case .failure(let error):
                self?.page.setStatus((error as? RecapFile.WriteError)?.message ?? "Could not save the recap.", clearAfter: 10)
            }
        }
    }

    /// The recap did not work: a card says why, and the call stays as it was.
    private func recapFailed(_ message: String, _ job: RecapJob) {
        recapJob = nil
        recapRunner.cancel()
        var why = message.trimmingCharacters(in: .whitespacesAndNewlines)
        if let last = why.last, !".!?".contains(last) { why += "." }
        // A script loaded meanwhile started a new call: the one that was to be recapped is gone, so there is nothing to retry.
        let kept = hasCall ? " The call is kept: choose End Call and Write Recap to try again." : ""
        switch flow.state {
        case .idle, .answer, .error:
            put(text: "The recap did not work. \(why)" + kept)
        case .listening, .thinking:
            page.setStatus("The recap did not work. \(why)", clearAfter: 10)
        }
    }
}
