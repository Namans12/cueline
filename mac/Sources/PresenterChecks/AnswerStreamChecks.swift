import Foundation
import PresenterCore

private func run<S>(_ stream: S, _ lines: [String], _ read: (inout S, String) -> [ClaudeEvent]) -> [ClaudeEvent] {
    var s = stream
    return lines.flatMap { read(&s, $0) }
}

private func codex(_ lines: [String]) -> [ClaudeEvent] { run(CodexStream(), lines) { $0.read(line: $1) } }
private func agy(_ lines: [String]) -> [ClaudeEvent] { run(AntigravityStream(), lines) { $0.read(line: $1) } }
private func claude(_ lines: [String]) -> [ClaudeEvent] { run(ClaudeStream(), lines) { $0.read(line: $1) } }

private let started = #"{"type":"thread.started","thread_id":"019e-thread"}"#
private let turn = #"{"type":"turn.started"}"#
private let message = #"{"type":"item.completed","item":{"id":"item_0","type":"agent_message","text":"OK"}}"#
private let completed = #"{"type":"turn.completed","usage":{"input_tokens":10,"output_tokens":2}}"#
private let warning = #"{"type":"item.completed","item":{"type":"error","message":"Model metadata for gpt-6-luna not found. Defaulting to fallback metadata."}}"#

private let agyInit = #"{"event":"init","conversation_id":"conv-1","init":{"model":"gemini-4-hydrogen-low","cwd":"/x","tools":["a","b"],"permission_mode":"request-review"}}"#
private let agyUser = #"{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":0,"state":"DONE","step_type":"user_input"}}"#
private let agyDelta = #"{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":1,"state":"ACTIVE","step_type":"agent_response","text_delta":"PINE"}}"#
private let agyLast = #"{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":1,"state":"DONE","step_type":"agent_response","text_delta":"APPLE\n","duration_seconds":2.1}}"#
private let agyOK = #"{"event":"result","result":{"conversation_id":"conv-1","status":"SUCCESS","response":"PINEAPPLE\n","duration_seconds":10.0}}"#

/// Checks for reading the lines Codex and Antigravity print, and the session id from Claude's first line.
func answerStreamChecks() {
    check("Codex: session id, then the whole answer, then done") {
        precondition(codex([started, turn, message, completed]) == [.session("019e-thread"), .text("OK"), .done])
    }

    check("Codex: a warning item is ignored, garbage lines too, and done comes once") {
        let events = codex([started, "not json at all", "", "[1,2]", #"{"type":"mystery"}"#, turn, warning, message, completed, completed, message])
        precondition(events == [.session("019e-thread"), .text("OK"), .done], "\(events)")
    }

    check("Codex: the session id is reported once") {
        precondition(codex([started, started, message, completed]) == [.session("019e-thread"), .text("OK"), .done])
        precondition(codex([#"{"type":"thread.started"}"#, message]) == [.text("OK")], "no id, no event")
    }

    check("Codex: several messages in one turn join with a blank line") {
        let second = #"{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"Then this"}}"#
        precondition(codex([message, second, completed]) == [.text("OK"), .text("\n\nThen this"), .done])
        let empty = #"{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":""}}"#
        precondition(codex([empty, message, completed]) == [.text("OK"), .done])
    }

    check("Codex: a failed turn is one failure with its message, and nothing after it counts") {
        let error = #"{"type":"error","message":"The 'gpt-6.2-sol' model is not supported when using Codex with a ChatGPT account."}"#
        let failed = #"{"type":"turn.failed","error":{"message":"The 'gpt-6.2-sol' model is not supported when using Codex with a ChatGPT account."}}"#
        let text = "The 'gpt-6.2-sol' model is not supported when using Codex with a ChatGPT account."
        precondition(codex([started, turn, error, failed]) == [.session("019e-thread"), .failed(text)])
        precondition(codex([failed, completed, message]) == [.failed(text)])
        precondition(codex([error, #"{"type":"turn.failed","error":{}}"#]) == [.failed(text)], "falls back to the error line's message")
        precondition(codex([#"{"type":"turn.failed"}"#]) == [.failed("Codex stopped without an answer")])
        precondition(codex([error]) == [], "a lone error line may be a retry: wait for the turn to end")
    }

    check("Antigravity: session id, text deltas passed through, then done on a successful result") {
        let events = agy([agyInit, agyUser, agyDelta, agyLast, agyOK])
        precondition(events == [.session("conv-1"), .text("PINE"), .text("APPLE\n"), .done], "\(events)")
    }

    check("Antigravity: garbage, other steps and repeats change nothing, done once") {
        let tool = #"{"event":"step_update","step_update":{"step_index":2,"state":"ACTIVE","step_type":"tool_call","text_delta":"nope"}}"#
        let events = agy(["warming up", agyInit, agyInit, tool, "{}", agyDelta, agyOK, agyOK, agyDelta])
        precondition(events == [.session("conv-1"), .text("PINE"), .done], "\(events)")
    }

    check("Antigravity: a result with no deltas before it still gives its response") {
        precondition(agy([agyInit, agyOK]) == [.session("conv-1"), .text("PINEAPPLE\n"), .done])
        let blank = #"{"event":"result","result":{"conversation_id":"conv-1","status":"SUCCESS","response":""}}"#
        precondition(agy([blank]) == [.done])
    }

    check("Antigravity: a result that is not SUCCESS fails with its error text, else a plain sentence") {
        let bad = #"{"event":"result","result":{"conversation_id":"","status":"ERROR","response":"","error":"invalid model selection","finished_reason":"error"}}"#
        precondition(agy([bad]) == [.failed("invalid model selection")])
        let none = #"{"event":"result","result":{"status":"ERROR","response":""}}"#
        precondition(agy([none]) == [.failed("Antigravity stopped without an answer")])
        let timeout = #"{"event":"result","result":{"status":"TIMEOUT","response":""}}"#
        precondition(agy([timeout]) == [.failed("No answer in 60 s")], "a timed-out result is the timed-out failure")
        precondition(agy([agyDelta, timeout]) == [.text("PINE"), .failed("No answer in 60 s")])
        let blankError = #"{"event":"result","result":{"status":"ERROR","error":"  "}}"#
        precondition(agy([blankError]) == [.failed("Antigravity stopped without an answer")])
        precondition(agy([bad, agyOK]) == [.failed("invalid model selection")], "nothing counts after the end")
        precondition(agy([agyDelta, bad]) == [.text("PINE"), .failed("invalid model selection")])
    }

    check("Claude: the session id comes from the system line, once; other lines are as before") {
        let system = #"{"type":"system","subtype":"init","session_id":"s-1","tools":[],"model":"haiku"}"#
        let hook = #"{"type":"system","subtype":"hook_started","session_id":"s-1"}"#
        let delta = #"{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hi"}}}"#
        let stop = #"{"type":"stream_event","event":{"type":"message_stop"}}"#
        precondition(claude([system, hook, system, delta, stop]) == [.session("s-1"), .text("Hi"), .done])
        precondition(claude([#"{"type":"system","subtype":"init"}"#, delta]) == [.text("Hi")], "no session_id, no event")
        precondition(claude([#"{"type":"system","subtype":"init","session_id":""}"#]) == [])
    }
}
