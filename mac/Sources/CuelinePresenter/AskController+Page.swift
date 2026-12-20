import Foundation
import PresenterCore

/// The page's side of Ask: the messages it posts to the app, and the card state the app sends back.
extension AskController {
    /// A message from the page: Ask's own, and every position message (what the strip is doing).
    func handle(_ m: [String: Any]) {
        switch m["type"] as? String {
        case "position":
            if let mode = m["mode"] as? String, let playing = m["playing"] as? Bool {
                playback.observe(voice: mode == "voice", playing: playing)
            }
        case "askPress": if available, !recapRefuses() { pressed(.pillClick(now())) }
        case "askCancel": event(.cancel)
        case "askClose": event(.close)
        case "hearSwitch": setHearing(settings().askHearing == .caller ? .callerAndMe : .caller)
        case "askContext": contextArrived(m)
        case "askOlder": pageHistory(-1)
        case "askNewer": pageHistory(1)
        case "askPreset": if let p = AskPreset(rawValue: m["preset"] as? String ?? "") { requestPreset(p) }
        case "askType": openTyping()
        case "askTyped": sendTyped(m["text"] as? String ?? "")
        case "askTypeClose": closeTyping()
        case "askTypeActivity": typingActivity()
        default: break
        }
    }

    // MARK: the page

    func render() {
        var a: [String: Any]
        switch flow.state {
        case .idle: a = ["state": "idle"]
        case .listening:
            a = ["state": "listening", "note": note]
            if screenTask != nil { a["screen"] = true }   // the page shows a small "Screen" tag
        case .thinking: a = ["state": "thinking"]
        case .answer: a = answerCard()
        case .error(let message): a = ["state": "error", "note": message]
        }
        // Keep listening: a small dot on the hear pill (the page hides it when missing), hollow while it is not hearing
        // right now (asleep, locked, or starting again).
        if liveOn { a["live"] = true; if !live.hearing { a["livePaused"] = true } }
        let key = Bridge.call("ask", [a])
        guard key != lastShown else { return }
        lastShown = key
        page.send("ask", a)
    }
}
