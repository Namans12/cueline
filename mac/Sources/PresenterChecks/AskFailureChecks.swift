import Foundation
import PresenterCore

private let noDashes = ["\u{2014}", "\u{2013}"]

/// Checks for the failure wording per assistant and the timeout text.
func askFailureChecks() {
    check("failure messages per assistant, exactly as designed") {
        let notInstalled = ["Claude Code is not installed", "Codex is not installed", "Antigravity is not installed"]
        let notSignedIn = ["Claude Code is not signed in. Open Terminal, run claude and type /login.",
                           "Codex is not signed in. Open Terminal and run codex login.",
                           "Antigravity is not signed in. Open Terminal, run agy and sign in."]
        let limit = ["Your Claude plan's limit is reached", "Your ChatGPT plan's limit is reached",
                     "Your Antigravity limit is reached"]
        for (i, a) in Assistant.allCases.enumerated() {
            precondition(AskFailure.notInstalled.message(for: a) == notInstalled[i])
            precondition(AskFailure.notSignedIn.message(for: a) == notSignedIn[i])
            precondition(AskFailure.limitReached.message(for: a) == limit[i])
            precondition(AskFailure.timedOut(seconds: a.timeoutSeconds).message(for: a) == "No answer in \(a.timeoutSeconds) s")
            precondition(AskFailure.other("oops").message(for: a) == "oops")
            for f in [AskFailure.notInstalled, .notSignedIn, .limitReached] {
                for d in noDashes { precondition(!f.message(for: a).contains(d)) }
            }
        }
        precondition(AskFailure.notInstalled.message == notInstalled[0], "message is the Claude wording")
        precondition(AskFailure.notSignedIn.message == notSignedIn[0])
        precondition(AskFailure.limitReached.message == limit[0])
        precondition(AskFailure.timedOut(seconds: 30).message == "No answer in 30 s")
        precondition(AskFailure.timedOut(seconds: 45).message == "No answer in 45 s")
    }

    check("sign-in words map to not signed in, including the expired Claude login") {
        for text in ["Failed to authenticate: OAuth session expired and could not be refreshed",
                     "Not logged in", "please LOG IN", "You are logged in elsewhere", "Could not authenticate this request",
                     "oauth token invalid", "Error: not signed in", "Unauthorized", "HTTP 401 from server",
                     "Invalid credentials. Please login again", "Authentication required",
                     "AUTHENTICATION failed"] {
            precondition(AskFailure(failureText: text) == .notSignedIn, "\(text)")
        }
        for text in ["Status: 401", "error 401.", "(401)", "HTTP/1.1 401 Unauthorized", "code=401"] {
            precondition(AskFailure(failureText: text) == .notSignedIn, "\(text)")
        }
        for text in ["Could not find chat 2c401f3a-9b1e-4d6a-8e77-0a1b2c3d4e5f", "Chat 7e8a4012-1111-4222-8333-444455556666 is empty",
                     "order 14015 failed", "the 4010 id", "id 0401"] {
            precondition(AskFailure(failureText: text) == .other(text), "401 inside a longer id is not a sign-in: \(text)")
        }
        precondition(AskFailure(failureText: "Claude AI usage limit reached") == .limitReached)
        precondition(AskFailure(failureText: "boom") == .other("boom"))
        precondition(AskFailure.afterExit(stderr: "Failed to authenticate: OAuth session expired and could not be refreshed\n") == .notSignedIn)
    }

    check("the short names used in sentences, and the empty-answer text per assistant") {
        precondition(Assistant.allCases.map(\.shortName) == ["Claude Code", "Codex", "Antigravity"])
        for a in Assistant.allCases {
            var answer = AskAnswer()
            let q = answer.begin()
            precondition(answer.take(.done, for: q, assistant: a) == .failed("\(a.shortName) gave no answer"))
        }
    }

    check("a failure message of any assistant maps back to its failure") {
        var all: [AskFailure] = [.notInstalled, .notSignedIn, .limitReached, .timedOut(seconds: 30),
                                 .timedOut(seconds: 45), .timedOut(seconds: 60), .other("oops")]
        all.append(.other("Antigravity stopped without an answer"))
        for a in Assistant.allCases {
            for f in all {
                precondition(AskFailure(message: f.message(for: a)) == f, "\(f) for \(a) did not round-trip")
            }
        }
        precondition(AskFailure(message: "No answer in 45 s") == .timedOut(seconds: 45))
        precondition(AskFailure(message: "No answer in soon") == .other("No answer in soon"))
    }

    check("an assistant that exits with nothing says so in its own name") {
        precondition(AskFailure.afterExit(stderr: "", assistant: .codex) == .other("Codex stopped without an answer"))
        precondition(AskFailure.afterExit(stderr: "", assistant: .antigravity) == .other("Antigravity stopped without an answer"))
        precondition(AskFailure.afterExit(stderr: "") == .other("Claude Code stopped without an answer"))
        precondition(AskFailure.afterExit(stderr: "ERROR: Not logged in", assistant: .codex) == .notSignedIn)
        precondition(AskFailure.afterExit(stderr: "a\nlast one", assistant: .codex) == .other("last one"))
    }
}
