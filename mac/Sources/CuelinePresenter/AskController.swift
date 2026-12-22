import Foundation
import PresenterCore

/// The strip's page as Ask uses it (StripController in the app, a stand-in in --ask-flow-check).
@MainActor protocol AskPage: AnyObject {
    func send(_ fn: String, _ args: Any...)
    func setStatus(_ text: String, clearAfter: TimeInterval?)
    /// Lets the strip take the keyboard for a typed follow-up; false when it cannot (the strip is hidden).
    func beginTyping() -> Bool
    /// Gives the keyboard back to the app that had it. Does nothing when typing is not open. `hiding`: the strip is
    /// hidden right after, so it is not shown again on the way.
    func endTyping(hiding: Bool)
}

extension AskPage {
    func endTyping() { endTyping(hiding: false) }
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

    // Keep listening (AskListener+Live.swift, AskController+Live.swift)
    var onLiveFailed: () -> Void { get set }
    /// The listen running now carries on for the call; true when the call is heard.
    func goLive() -> Bool
    /// Starts listening afresh for the call; true when the call is heard.
    func startLive(hearing: Hearing, locale: Locale) async -> Bool
    func stopLive()
    /// An Ask was sent from the window now.
    func markAsked()
    /// That Ask was answered: the next window starts after it (a failed or replaced Ask leaves the window as it was).
    func answered()
    /// The caller icon: the microphone's words kept for this call are forgotten, running or not.
    func dropCallMe()
    /// What one press sends (`AskWindow`).
    func recent() -> String
    /// The call's words for the recap, newest kept.
    func callText(budget: Int) -> String
    var callHasWords: Bool { get }
    func clearCall()
}

extension StripController: AskPage {}
extension VoiceMode: AskVoice {}
extension AskListener: AskEars {}

/// Ask during a call: carries out what `AskFlow` decides. It listens with one `AskListener`, sends the words heard
/// and the script lines around the presenter's place to the user's own Claude Code, Codex or Antigravity, and streams
/// the answer onto the strip. Voice mode and steady pace pause while Ask listens and while a card shows, and resume only if they ran.
@MainActor final class AskController {
    // These are internal, not private, so the extensions in the AskController+*.swift files can use them; nothing
    // outside Ask touches them.
    let page: AskPage
    let voice: AskVoice
    let settings: () -> PresenterSettings
    let setSettings: (PresenterSettings) -> Void
    let ears: AskEars
    let runner: AssistantRunner
    let recapRunner: AssistantRunner   // the recap's own: a recap must never cancel an Ask, nor an Ask the recap
    let live = LiveListener()          // Keep listening's background state (AskController+Live.swift)

    var flow = AskFlow()
    var playback = AskPlayback()
    var answer = AskAnswer()
    var memory = AskMemory()          // this call's earlier exchanges, in memory only
    var history = AskHistory()        // this call's answers the presenter can page back to, in memory only (AskController+History.swift)
    var recorded = false              // the answer on the card is whole and in `history`
    var callLog = CallLog()           // this call's answered Asks with all the words heard, for the recap (AskController+Recap.swift)
    var call = 0                      // which call this is: goes up when another script is loaded
    var askedCall = 0                 // the call the Ask being answered was sent in; its answer counts only for that call
    var callTitle = ""                // the script's title as the page last said it
    var callEnded = false             // the recap ended the call: history stays to read until the next call's first Ask
    var recapJob: RecapJob?           // the recap being written
    var recapAnswer = AskAnswer()
    lazy var chats = AskChats(settings: settings)   // which chat this call is in, once its first Ask has answered
    var keys = AskKeyGate()
    var ticker: Task<Void, Never>?
    var listenSession = 0
    var heardCallSent = false
    var heard = AskTranscript()      // what was heard, kept only in memory until the next Ask
    var note = ""                    // the listening card's note
    var question = ""
    var request: AskRequest?         // a chip's request, for the Ask it started (see AskController+Request.swift)
    var reusesHeard = false          // that Ask sends the last heard words again, so memory does not keep them twice
    var askedHeard = ""              // the words heard for the Ask being answered, kept in memory with its answer
    var lastHeard = ""               // the last non-empty words heard in this call, for a chip when this listen heard nothing
    var sentHeard = ""               // what the prompt of the Ask being sent carries as the call text, fixed at send()
    var sentRequest: AskRequest?     // and its request, so a script loaded meanwhile cannot change what is sent
    var waitingForContext: Int?      // the question waiting for the page's script lines
    var contextTimeout: Task<Void, Never>?
    var lastShown = ""
    var shown: String?               // a card from Claude Code (the plugin), in place of an answer
    var askedQuestion = ""           // the question memory keeps for the Ask being answered (a typed one whole)
    var typing = false               // the follow-up field is open and the strip has the keyboard (AskController+Type.swift)
    var questionCard = false         // the card up holds only the field: it was opened with no answer card up
    var typedFromIdle = false        // the typed question came from the field-only card: it goes with no heard words
    var screenTask: ScreenJob?       // the picture being taken for the listen now going (AskController+Screen.swift)
    var screenSeq = 0                // which picture is current, so a late failure of an old one is ignored
    var screenArmed = false          // the screen key began this press: the listen it starts takes a picture
    var sentScreen: ScreenJob?       // the picture the Ask being sent carries, fixed at send() like sentHeard
    var askedWithScreen = false      // the Ask being answered carried a picture: it is never the call's chat
    var chatHome = NSHomeDirectory() // where a picked Claude chat's file is read from: replaced only by --ask-flow-check
    var unseen = UnseenExchanges()   // screen Asks the call's chat never saw: the next Ask sends them as text
    var pressedAt = 0.0              // when the Ask or screen key last went down, for the hold that cancels
    var typedAt = 0.0                // the last key in the field (the page reports at most one a second), for the idle limit
    var liveHeard: String?           // Keep listening: the window this press or chip sends, read once by send()
    var sentFromWindow = false       // Keep listening: the Ask waiting for its answer was sent from the window
    /// Keep listening went on or off: the menu bar's dot (AppDelegate).
    var onLiveChange: (_ on: Bool, _ hearing: Bool) -> Void = { _, _ in }

    /// The clock (seconds), the speech language and a look at each prompt sent: replaced only by --ask-flow-check.
    var now: () -> Double = { ProcessInfo.processInfo.systemUptime }
    var locale: (PresenterSettings) async -> Locale = { await VoiceMode.languages(stored: $0.speechLocale).current }
    var onSend: (String) -> Void = { _ in }
    /// Taking the picture and asking whether Screen Recording is allowed: replaced only by --ask-flow-check, which must
    /// never capture the real screen.
    var screenGrabber: @MainActor () async -> Result<ScreenShot, ScreenFailure> = { await ScreenCapture.capture() }
    var screenGranted: () -> Bool = { ScreenPermission.granted }

    /// `ears`, `runner` and `recapRunner` are replaced only by --ask-flow-check; normal running holds one of each for its lifetime.
    init(controller: AskPage, voice: AskVoice, settings: @escaping () -> PresenterSettings,
         setSettings: @escaping (PresenterSettings) -> Void, ears: AskEars = AskListener(),
         runner: AssistantRunner = AssistantRunner(), recapRunner: AssistantRunner = AssistantRunner()) {
        page = controller
        self.voice = voice
        self.settings = settings
        self.setSettings = setSettings
        self.ears = ears
        self.runner = runner
        self.recapRunner = recapRunner
        ears.onUpdate = { [weak self] in self?.heardUpdate($0) }
        ears.onNote = { [weak self] in self?.show(note: $0) }
        wireLive()
    }

    /// Ask needs macOS 26 or later (on-device speech for the call and the system audio tap).
    nonisolated static var supported: Bool {
        if #available(macOS 26, *) { return true } else { return false }
    }
    var available: Bool { Self.supported }

    var state: AskFlow.State { flow.state }

    /// What the page needs to show the Ask pills, the one-tap chips (`presets`), the history keys (`history`) and the
    /// typed follow-up (`typing`).
    var pageConfig: [String: Any] {
        ["available": available, "hearing": settings().askHearing.rawValue, "presets": true, "history": true, "typing": true]
    }

    /// The hear pill and the status menu: saved, shown on the page and in Settings, and applied at once while listening
    /// (the caller icon closes the microphone and drops what it heard).
    func setHearing(_ h: Hearing) {
        var s = settings()
        guard s.askHearing != h else { return }
        s.askHearing = h
        setSettings(s)
        if case .listening = flow.state { ears.setHearing(h) } else if live.engaged { ears.setHearing(h) }
        // The caller icon forgets the microphone's words kept for this call whatever keep listening is doing (running,
        // paused, between retries, given up or switched off), so the recap never sends them.
        if h == .caller { ears.dropCallMe() }
    }

    /// Another script was loaded: a new call, so the earlier exchanges and the call's chat are forgotten (a page
    /// restart keeps them).
    func scriptLoaded() {
        endKeepListening()   // Keep listening is for one call: it stops, and the call's words are forgotten
        // A new call: a field opened for the old one is closed, and a card that held only it, without starting the new
        // script playing (the presenter loaded it; it should not scroll away by itself).
        closeTyping(resume: false)
        // A card the presenter paged to keeps the answer it shows, as a plain card with no pager or chips (it belongs to
        // the old call), instead of turning into the live card once the history is gone.
        if case .answer = flow.state, shown == nil, let e = history.shown { shown = e.answer }
        call += 1   // an Ask still running keeps its card, but its answer is not part of the new call
        memory.clear()
        unseen.clear()
        callLog.clear()
        callTitle = ""
        callEnded = false
        history.clear()
        recorded = false
        heard = AskTranscript()   // nothing of the old call is left to work from
        lastHeard = ""
        request = nil
        chats.reset()
        render()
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
        live.send(.stop)
        ears.stop()
        ears.clearCall()
        endAnswer()
        recapRunner.cancel()
        dropScreen()
        AskChild.killAll()   // also a Settings connection check, which has its own runner
        ticker?.cancel(); ticker = nil
        ScreenTempFile.sweep()   // a picture's temp file a killed Codex left behind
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
}
