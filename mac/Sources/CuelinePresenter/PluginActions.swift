import Foundation
import PresenterCore

/// What the Claude Code plugin's three tools do in the app: show a card on the strip, load a script as a drop does,
/// and say what the strip is doing. Requests arrive through `PluginSocket`; the page's messages are passed in by
/// the app delegate so a load can answer once the page has loaded the script, or refused it.
@MainActor final class PluginActions {
    private weak var app: AppDelegate?
    private var socket: PluginSocket?
    /// The page's script as its latest messages said: the line it is on (from 0) and how many lines it has.
    private var line = 0
    private var lines = 0
    private var load: (name: String, reply: CheckedContinuation<Result<String, String>, Never>, timeout: Task<Void, Never>)?

    static let loadLimit: Duration = .seconds(5)

    init(app: AppDelegate) {
        self.app = app
    }

    /// Starts the socket and puts the helper where the plugin runs it from.
    func start() {
        let s = PluginSocket { [weak self] tool, args in
            guard let self else { return .failure(PluginTool.notRunning) }
            return await self.run(tool, args)
        }
        s.start()
        socket = s
        PluginSocket.installHelper()
    }

    /// The app is quitting: the socket closes and its file is removed.
    func stop() { socket?.stop() }

    func run(_ tool: String, _ args: [String: Any]) async -> Result<String, String> {
        let known = ["show_on_strip", "load_script", "strip_status"].contains(tool)
        pluginLog.notice("plugin tool call: \(known ? tool : "unknown", privacy: .public)")
        guard let app, let ask = app.ask else { return .failure(PluginTool.notRunning) }
        switch tool {
        case "show_on_strip":
            let text: String
            switch PluginTool.text(args["text"]) {
            case .failure(let why): return .failure(why)
            case .success(let t): text = t
            }
            guard app.controller.usable else { return .failure("The strip cannot be shown right now. Quit Cueline and open it again.") }
            if let why = ask.show(text: text) { return .failure(why) }
            return .success(app.panel.isVisible ? "Shown on the strip."
                            : "Shown on the strip, but the strip is hidden. The presenter can show it from the menu bar.")
        case "load_script":
            if let why = PluginTool.loadRefusal(ask.state) { return .failure(why) }
            guard app.pageLive, load == nil else { return .failure("Cueline is still loading a script. Try again in a moment.") }
            let name: String
            switch PluginTool.scriptName(args["name"]) {
            case .failure(let why):
                app.controller.setStatus(why)   // as a refused drop shows it
                return .failure(why)
            case .success(let n): name = n
            }
            let text = PluginTool.markdown(args["markdown"])
            ask.closeCard()   // a card on the strip (a plugin card, an answer, an error) goes as a click on it would
            return await withCheckedContinuation { reply in
                let timeout = Task { [weak self] in
                    try? await Task.sleep(for: Self.loadLimit)
                    guard !Task.isCancelled else { return }
                    self?.finishLoad(.failure("The strip did not load the script in time. Try again."))
                }
                load = (name, reply, timeout)
                app.controller.load(name: name, text: text)
            }
        case "strip_status":
            let s = app.panelState()
            return .success(PluginTool.status(name: s.scriptTitle, line: line, lines: lines, voice: s.voice, playing: s.playing))
        default:
            return .failure("Cueline has no tool called that.")
        }
    }

    private func finishLoad(_ result: Result<String, String>) {
        guard let l = load else { return }
        load = nil
        l.timeout.cancel()
        l.reply.resume(returning: result)
    }

    // MARK: the page's messages

    /// Every "loaded" message: the page now shows a script with this many lines.
    func pageLoaded(_ m: [String: Any]) {
        if let n = m["lines"] as? Int { lines = n }
        line = 0
    }

    /// The app recorded a script it asked the page to load (Open, a drop, a recent, or this plugin).
    func scriptRecorded(name: String) {
        guard let l = load, l.name == name else { return }
        finishLoad(.success("Loaded \(name) on the strip, \(lines) lines."))
    }

    /// The page refused a script: the same message the strip shows.
    func scriptFailed(_ message: String) { finishLoad(.failure(message)) }

    func position(_ m: [String: Any]) {
        if let l = m["line"] as? Int { line = l }
    }

    func pageRestarted() {
        finishLoad(.failure("The strip started again before the script loaded. Try again."))
    }
}
