# Ask Claude During a Call Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let a presenter press Ask during a call and see, on the hidden strip, an answer from their own Claude to what the caller (and optionally they) just said, plus a Claude Code plugin that can put text on the strip.

**Architecture:** Pure logic (the Ask state machine, labelling two speech streams, the prompt, parsing Claude Code's stream, the MCP handler) lives in `PresenterCore` with `PresenterChecks`, and the page's part in `mac/web/ask.js` with Node tests. The app runs one on-device speech session on a Core Audio tap of the system output (the call) and, with the mic icon, one on the microphone, then runs `claude -p` (the user's own login) and streams the answer to the page. Phase 2 adds a `cueline-mcp` helper that the plugin starts and that talks to the app over a Unix socket.

**Tech Stack:** Swift 6 (AppKit, Speech `SpeechAnalyzer` + `DictationTranscriber`, Core Audio process taps), the strip page (plain JS in WKWebView), Claude Code 2.1.292 CLI, MCP over stdio.

**Spec:** `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md` (read it first; it builds on `2026-11-30-cueline-presenter-mac-design.md`).

## Global Constraints

- Ask needs macOS 26 or later. On older macOS the Ask and hearing pills are not shown and Settings says "Ask needs macOS 26 or later"; nothing else changes. The app still runs on macOS 14.
- No API key and no Anthropic account other than the user's Claude Code login. Answers come only from `claude -p`.
- Only after the user presses Ask, and only these leave the Mac: the words heard and the script lines from current line minus 10 to current line plus 10, through Claude Code. Audio never leaves the Mac and nothing (audio, transcript, answer) is written to disk.
- With the caller icon chosen, the microphone is never opened for Ask.
- Everything Ask shows (pills, cards, Settings controls, menus) stays hidden from capture; the strip never takes focus.
- Limits: listening stops and sends after 60 s; "Nothing from the call yet" after 10 s with no call words; no answer 30 s after the send is an error; holding the Ask key 0.8 s or more cancels without sending; an Ask with no words heard sends nothing and shows "Nothing heard".
- `claude -p` flags: `--output-format stream-json --include-partial-messages --verbose --no-session-persistence --tools "" --setting-sources "" --strict-mcp-config --settings '{"alwaysThinkingEnabled":false}' --model <haiku|sonnet> --append-system-prompt <rules>`, prompt on stdin, working folder `~/Library/Application Support/Cueline/ask` (empty). Confirmed by Task 1 (see the spec's Spike results): thinking is turned off with the --settings flag, `message_stop` ends the answer, and one fresh process runs per question.
- Default hearing: `callerAndMe` (mic icon). Default model: Faster (`haiku`); Smarter is `sonnet`. Default Ask key: `ctrl+opt+a`.
- Follow my voice and steady pace both pause while Ask listens and while a card shows; each resumes on close only if it was running before.
- User-facing text in plain English with no em or en dashes. Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. TDD for pure logic. Files under about 300 lines.
- Verify every task with: `for f in tests/*.test.js; do node $f || exit 1; done`, `cd mac && swift run PresenterChecks`, `./mac/build.sh`, `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --self-check` (still `level=499`, `sharingType=none`, both dropdown lines `none`). Relaunch the app at the end of each task (`pkill -f CuelinePresenter; open mac/build/Cueline.app`).
- Windows uses the same page: Ask pills must stay hidden unless the native side configures `ask.available: true`, so the Windows app is unchanged until its own phase.

## Review Focus

1. Switching to the caller icon while Ask is listening: the mic closes at once and every "Me" segment heard so far is dropped before sending. (Test in Task 3 and Task 7.)
2. A card or listening state when the page's web process dies and the page restarts: Ask goes back to idle, the tap and mic are stopped, and voice or steady comes back as it was. (Test in Task 7.)
3. Claude Code that hangs or prints nothing: the process is killed at 30 s and the card says "No answer in 30 s"; a second Ask works. (Test in Task 5.)
4. Pressing Ask while paused in steady pace: after the card closes the strip is still paused, not playing. (Test in Task 2.)
5. A script line or heard text containing quotes, backslashes or `</script>`-like text: the prompt and the page render it as text, never as code or HTML. (Tests in Task 3 and Task 4.)

---

## Phase 1: Ask on Mac

### Task 1: Spike the three risks and record the facts

**Files:**
- Create: `mac/spike/` (git-ignored scratch; add `mac/spike/` to `.gitignore`)
- Create: `tests/fixtures/claude-stream.jsonl` (a real `claude -p` stream, trimmed to under 40 lines, no personal text)
- Modify: `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md` (append a "Spike results" section)

**Interfaces:**
- Produces: the confirmed `claude -p` argument list, the stream-json event shapes the parser must read, the measured first-word latency cold and warm, whether two `DictationTranscriber` sessions run at once and their CPU, the tap's permission prompt text and whether it repeats after an ad-hoc re-sign, and the `claude plugin marketplace add` syntax for a branch.

- [ ] **Step 1:** Run `claude -p` with the Global Constraints flags on a sample question and the sample script context; save the raw stdout as the fixture. Confirm `--tools ""` gives no tool use, `--setting-sources ""` is accepted, and partial messages stream. Time first text delta and total, 5 runs cold.
- [ ] **Step 2:** Try a warm process (`--input-format stream-json`, one process, 3 questions). Record first-word time per question and whether earlier questions leak into later answers. Rule: use the warm process in Task 5 only if its first word is at least 1.5 s faster than cold and a fresh process per question can be restored by a setting; otherwise cold per question.
- [ ] **Step 3:** A small Swift program in `mac/spike/` runs two `SpeechAnalyzer` + `DictationTranscriber` sessions at once: one fed by the microphone, one by a Core Audio process tap of the system output excluding its own process (`CATapDescription(stereoGlobalTapButExcludeProcesses:)`, private aggregate device). Play `say "what is the launch timeline"` and read it back from the tap session while speaking into the mic. Record both transcripts, CPU from `top -l 2 -pid`, and the permission prompt's text. Sign ad hoc, rebuild, run again: record whether macOS asks again.
- [ ] **Step 4:** Find the branch syntax: `claude plugin marketplace add --json Namans12/cueline#feat/presenter --scope local` in a scratch folder (local scope only, removed afterwards with `claude plugin marketplace remove`). Record what works.
- [ ] **Step 5:** Write "Spike results" in the design doc: each fact above, and any change to the flags. If two sessions at once fail, record that and stop: the controller decides (fallback: call stream only, with the mic icon greyed out).
- [ ] **Step 6:** Commit the fixture, `.gitignore` and the design doc: `git commit -m "Ask spike: Claude Code flags and stream, two speech sessions, call audio tap"`.

### Task 2: Ask settings, the Ask key and the Ask state machine

**Files:**
- Create: `mac/Sources/PresenterCore/AskFlow.swift`
- Modify: `mac/Sources/PresenterCore/Settings.swift` (fields, decoding), `mac/Sources/PresenterCore/KeyCombo.swift` (`Action.ask`)
- Create: `mac/Sources/PresenterChecks/AskChecks.swift`; Modify: `mac/Sources/PresenterChecks/main.swift` (call `askChecks()`)
- Modify: every `switch` over `Action` so it compiles (`AppDelegate.perform`, Settings Keys labels: "Ask Claude"; the status menu does not list Ask)

**Interfaces:**
- Produces:
  - `public enum Hearing: String, Codable, Sendable { case caller, callerAndMe }`
  - `PresenterSettings.askHearing: Hearing = .callerAndMe`, `askModel: String = "haiku"` (`"haiku"` or `"sonnet"`; anything else decodes as `"haiku"`), both decoded with defaults from older JSON; `Action.ask` with default key `"ctrl+opt+a"`.
  - `public struct AskFlow` with `public enum State: Equatable { case idle, listening(since: Double), thinking(since: Double), answer, error(String) }`, `public enum Event { case keyDown(Double), keyUp(Double), pillClick(Double), tick(Double), heardCall, heardAnything, sendable(Bool), answerStarted, answerDone, failed(String), close, cancel, pageRestarted }` and `public enum Effect: Equatable { case startListening, stopListening, send, cancelAnswer, pausePlayback, resumePlayback, note(String) }`.
  - `public mutating func handle(_ e: Event, playbackWasRunning: Bool) -> [Effect]`; `public private(set) var state: State`.

- [ ] **Step 1: Write the failing checks** in `AskChecks.swift`, one `check` each:
  - "settings: Ask fields default and decode from old JSON": `PresenterSettings().askHearing == .callerAndMe`, `askModel == "haiku"`, `keys[.ask] == "ctrl+opt+a"`; old JSON `{"theme":"glass"}` decodes the same; `{"askModel":"opus"}` decodes as `"haiku"`.
  - A press is decided when the key comes up (so a hold can cancel): `keyDown` alone returns `[]` in every state.
  - "a press starts listening and pauses playback; a second press sends": idle + `keyDown(0)`/`keyUp(0.1)` gives `[.pausePlayback, .startListening]`, state `.listening(since: 0)`; `sendable(true)` then `keyDown(5)`/`keyUp(5.1)` gives `[.stopListening, .send]`, state `.thinking(since: 5.1)`.
  - "holding the key 0.8 s cancels": listening, `keyDown(3)`, `keyUp(3.8)` gives `[.stopListening, .resumePlayback]` (when playback was running), state `.idle`; `keyUp(3.79)` sends instead.
  - "nothing heard sends nothing": listening with `sendable(false)`, a press gives `[.stopListening, .note("Nothing heard"), .resumePlayback]`, state `.idle`.
  - "60 s limit sends, 10 s note": `tick(10)` with no `heardCall` gives `[.note("Nothing from the call yet")]` once; `tick(60)` with `sendable(true)` gives `[.stopListening, .send]`.
  - "30 s from the send is an error": `.thinking(since: 5)`, `tick(35)` gives `[.cancelAnswer]` and state `.error("No answer in 30 s")`; `answerStarted` before that moves to `.answer` and later ticks do nothing.
  - "close resumes only what was running": `.answer` + `close` with `playbackWasRunning: false` gives `[]` (state `.idle`); with `true` gives `[.resumePlayback]`.
  - "a press while an answer shows starts the next question without resuming": `.answer` + press gives `[.startListening]`, state `.listening`.
  - "the page restarting resets everything": from `.listening` gives `[.stopListening]` and `.idle`; from `.thinking` gives `[.cancelAnswer]` and `.idle`.
  - "a pill click is a press with no hold": `pillClick(t)` acts as `keyDown(t)` + `keyUp(t)`.
- [ ] **Step 2:** `cd mac && swift run PresenterChecks` fails to compile (no `AskFlow`).
- [ ] **Step 3:** Implement the settings fields, `Action.ask`, and `AskFlow` in `AskFlow.swift`. `playbackWasRunning` is what the caller remembered when listening began; `AskFlow` only decides whether to emit `.resumePlayback`.
- [ ] **Step 4:** `swift run PresenterChecks` passes (55 earlier checks plus these). `./mac/build.sh` builds.
- [ ] **Step 5:** Commit: `"Ask: settings, the Ask key and the Ask state machine"`.

### Task 3: Labelled transcript, the prompt and Claude's stream

**Files:**
- Create: `mac/Sources/PresenterCore/AskTranscript.swift`, `mac/Sources/PresenterCore/AskPrompt.swift`, `mac/Sources/PresenterCore/ClaudeStream.swift`
- Modify: `mac/Sources/PresenterChecks/AskChecks.swift`
- Test fixture: `tests/fixtures/claude-stream.jsonl` (from Task 1)

**Interfaces:**
- Produces:
  - `public enum Speaker { case them, me }`
  - `public struct AskTranscript { public mutating func update(_ who: Speaker, running: String, at: Double); public mutating func dropMe(); public var text: String; public var hasWords: Bool; public var heardCall: Bool }`. `running` is that stream's whole running transcript so far (finalized plus volatile). `text` is the labelled lines, `Them: ...` / `Me: ...`, in time order.
  - `public struct ScriptContext: Equatable { public var title: String; public var section: String; public var lines: [String]; public var current: Int }` (lines already cut to the ±10 window by the page; `current` is the index within `lines`).
  - `public enum AskPrompt { public static let rules: String; public static func user(heard: String, script: ScriptContext) -> String }`
  - `public enum ClaudeEvent: Equatable { case text(String), done, failed(String) }` and `public struct ClaudeStream { public mutating func read(line: String) -> [ClaudeEvent] }`.

- [ ] **Step 1: Write the failing checks:**
  - "turns: each speaker's new words start a new line when the other spoke in between": `update(.them, "what is", 0)`, `update(.them, "what is the timeline", 1)`, `update(.me, "let me check", 2)`, `update(.them, "what is the timeline for launch", 3)` gives `text == "Them: what is the timeline\nMe: let me check\nThem: for launch"`.
  - "a revised volatile tail replaces only that speaker's last line": `update(.them, "the time line", 0)` then `update(.them, "the timeline", 0.5)` gives `"Them: the timeline"`.
  - "an echo of the caller on the mic is dropped": `update(.them, "what is the launch timeline", 1)`, `update(.me, "what is the launch time", 1.5)` gives only the Them line (a Me line is dropped when at least 60% of its words, lower-cased letters and digits only, appear in Them lines that started within 2 s of it).
  - "switching to the caller icon drops what the mic heard": after a Me line, `dropMe()` leaves only Them lines and later `.me` updates are ignored.
  - "nothing heard": a new transcript has `hasWords == false`, `heardCall == false`; whitespace-only updates keep them false.
  - "the prompt carries the window, marks the current line and keeps text as text": `AskPrompt.user(heard: "Them: \"quoted\" \\ </script>", script: ScriptContext(title: "Q3", section: "Revenue", lines: ["a","b","c"], current: 1))` contains `Talk: Q3`, `Section: Revenue`, `> b` for the current line (others indented by two spaces) and the heard text byte for byte.
  - "rules": `AskPrompt.rules` says to answer in at most 3 short sentences a presenter can say aloud, to use the script where it applies, to say plainly when the answer is not in the script or it does not know, and to answer the most recent question.
  - "Claude's stream": reading every line of the fixture gives text events whose concatenation equals the fixture's final `result` text, then `.done`; a `result` line with `"is_error": true` gives `.failed(<its text>)`; a non-JSON line gives `[]`.
- [ ] **Step 2:** Checks fail to compile.
- [ ] **Step 3:** Implement. `AskTranscript.update` algorithm: per speaker keep `(offset, start)` entries into that speaker's running text; a new entry starts at the current running length when the other speaker updated since this speaker's last update; the last entry's text is always `running` from its offset (clamped if `running` got shorter); `text` sorts all entries by `start`, skips empty ones, applies the echo rule, and labels them. `ClaudeStream` reads the shapes Task 1 recorded (partial text deltas preferred; if a full `assistant` message arrives after deltas, it adds nothing).
- [ ] **Step 4:** All checks pass.
- [ ] **Step 5:** Commit: `"Ask: labelled transcript, prompt and Claude Code stream parser"`.

### Task 4: The page: Ask pills, listening and answer cards, script context

**Files:**
- Create: `mac/web/ask.js`; Modify: `mac/web/strip.js` (render the pills, acts, `ask()` and `askContext()` on the controller, keys close the card), `mac/web/strip.html` (load `ask.js` before `strip.js`), `mac/web/strip.css` (pills and cards in both looks)
- Create: `tests/presenter-ask.test.js`

**Interfaces:**
- Consumes: the Swift side calls `window.presenter.configure({ ask: { available: Bool, hearing: 'caller' | 'callerAndMe' } })`, `window.presenter.ask({ state: 'idle'|'listening'|'thinking'|'answer'|'error', note?: String, question?: String, answer?: String })` and `window.presenter.askContext()`.
- Produces: page messages `{type:'askPress'}`, `{type:'hearSwitch'}`, `{type:'askCancel'}`, `{type:'askClose'}`, and `{type:'askContext', title, section, lines, current}` (lines from current minus 10 to current plus 10, clipped; shown text, not `{say:}` text; `current` index within `lines`).
- `window.PresenterAsk = { renderAskPills(view), renderAskCard(view), contextWindow(script, cur, radius) }` exported for Node like the other page files.

- [ ] **Step 1: Write the failing tests** (`tests/presenter-ask.test.js`, same style as `presenter-strip.test.js`):
  - "no Ask pills unless configured available": `renderStrip` without `ask` contains neither `data-act="ask"` nor `data-act="hear"`; with `ask: { available: true, hearing: 'callerAndMe' }` the bar has, in order, mode pill, look pill, hear pill, ask pill, count pill.
  - "the hear pill shows the caller icon or the mic icon": hearing `caller` renders `<i class="hear caller">` with title `Hearing: the caller only`; `callerAndMe` renders `<i class="hear mic">` with title `Hearing: the caller and you`.
  - "clicks": `clickAct` returns `ask` and `hear`; `clickAt` on them posts `{type:'askPress'}` and `{type:'hearSwitch'}` and never pauses or plays.
  - "the Ask pill shows its state": idle it reads `Ask`; listening it gets class `on`, shows the hear icon in use and reads `Listening`; thinking it reads `Thinking`.
  - "listening card": `ask({state:'listening', note:'Nothing from the call yet'})` renders a card with `Listening`, the note and a `data-act="askCancel"` Cancel; a click on Cancel posts `{type:'askCancel'}`.
  - "answer card": `ask({state:'answer', question:'Them: when?', answer:'In March.'})` renders the question dimmed and the answer, escaped (`<b>` shows as text); a click anywhere on the card posts `{type:'askClose'}` and hides it; `forward()` while the card shows posts `{type:'askClose'}`, hides the card and does not move the line; the next `forward()` moves.
  - "error card": `ask({state:'error', note:'No answer in 30 s'})` shows the note; a click closes it.
  - "script context": on a 30-line script at line 15, `askContext()` posts `lines.length == 21`, `current == 10`, `title` and the current `section`; at line 2 it posts lines 0 to 12 and `current == 2`.
- [ ] **Step 2:** Tests fail.
- [ ] **Step 3:** Implement. Card styling: same font and colours as `.l.cur` for the answer, `.note` for the question, over the lines area (`.lines` hidden while a card shows), in both looks and under the halo rules. Icons are CSS shapes or inline SVG in `currentColor`, no image files. Keep `strip.js` under about 300 lines by putting rendering in `ask.js`.
- [ ] **Step 4:** All Node tests pass. Open the page in a browser preview with `#theme=paper` and `#theme=glass` and check the pills and both cards by calling `presenter.configure(...)` and `presenter.ask(...)` from the console; screenshot both looks.
- [ ] **Step 5:** Commit: `"Ask: strip pills, listening and answer cards, script context"`.

### Task 5: Talking to Claude Code

**Files:**
- Create: `mac/Sources/CuelinePresenter/ClaudeCode.swift`
- Modify: `mac/Sources/CuelinePresenter/main.swift` (`--ask-check "<question>"`: prints the found path, version, streamed answer, first-word and total seconds, then exits)

**Interfaces:**
- Consumes: `AskPrompt`, `ClaudeStream`, `ClaudeEvent` (Task 3); the flags Task 1 recorded.
- Produces: `@MainActor final class ClaudeCode { static func find() async -> URL?; func version() async -> String?; func test() async -> Result<String, AskFailure>; func ask(user: String, model: String) -> AsyncStream<ClaudeEvent>; func cancel() }` and `enum AskFailure: Error { case notInstalled, notSignedIn, limitReached, timedOut, other(String) }` with `var message: String`: "Claude Code is not installed", "Claude Code is not signed in. Open Claude Code once and sign in.", "Your Claude plan's limit is reached", "No answer in 30 s", or the text.

- [ ] **Step 1:** `find()` order: `~/.local/bin/claude`, `/opt/homebrew/bin/claude`, `/usr/local/bin/claude`, then `/bin/zsh -lc 'command -v claude'` (2 s timeout). Cache the result.
- [ ] **Step 2:** `ask` runs the binary with the Global Constraints flags, `--append-system-prompt AskPrompt.rules`, the user text on stdin, in `~/Library/Application Support/Cueline/ask` (created empty, mode 700), reads stdout line by line through `ClaudeStream`, maps a failed result or stderr containing "login"/"/login" to `.notSignedIn` and "limit" to `.limitReached`. `cancel()` terminates the process; a second `ask` cancels the first.
- [ ] **Step 3:** Run `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --ask-check "Someone asked when we launch. The script says March."`. Expected: a version line, an answer that mentions March, first word under 5 s (record the number in the task report).
- [ ] **Step 4:** Timeout check: `CUELINE_CLAUDE=/bin/cat` (an env override for the binary, used only by `--ask-check`) makes it hang; expected output `No answer in 30 s` after 30 s and the process gone (`pgrep -f "bin/cat"` empty).
- [ ] **Step 5:** Commit: `"Ask: answers from Claude Code with the user's login"`.

### Task 6: Hearing the call and the microphone

**Files:**
- Create: `mac/Sources/CuelinePresenter/CallAudioTap.swift`, `mac/Sources/CuelinePresenter/AskListener.swift`
- Modify: `mac/Info.plist` (`NSAudioCaptureUsageDescription`: "Cueline listens to the call only while you press Ask, to hear the question. Audio never leaves this Mac."), `mac/Sources/CuelinePresenter/main.swift` (`--hear-check`)

**Interfaces:**
- Consumes: `AudioSink`, `AnalyzerSession` (existing, in `Speech.swift` / `SpeechSessions.swift`), `AskTranscript`, `Speaker`, `Hearing`.
- Produces: `final class CallAudioTap { init(sink: AudioSink); func start() throws; func stop() }` and `@MainActor final class AskListener { var onUpdate: (AskTranscript) -> Void; var onNote: (String) -> Void; func start(hearing: Hearing, locale: Locale) async; func setHearing(_ h: Hearing); func stop() -> AskTranscript }`.

- [ ] **Step 1:** `CallAudioTap`: a Core Audio process tap of the system output excluding Cueline's own process, through a private aggregate device, delivering `AVAudioPCMBuffer`s to the sink in a format `AnalyzerSession` accepts (convert as `Speech` does for the mic).
- [ ] **Step 2:** `AskListener.start` opens one `AnalyzerSession` for the call (via `CallAudioTap`) and, only for `.callerAndMe`, one for the microphone (its own `AVAudioEngine`), and feeds each session's full running text (not `Speech`'s 200-character tail) to `AskTranscript.update`. If the tap fails to start, it uses the microphone only and calls `onNote("Can't hear the call, using your microphone")`. `setHearing(.caller)` while running stops the mic session and calls `dropMe()`; `setHearing(.callerAndMe)` starts it.
- [ ] **Step 3:** `--hear-check`: starts `AskListener` with `.callerAndMe`, runs `/usr/bin/say "what is the launch timeline"`, waits 6 s, prints the transcript and whether the mic was opened. Then the same with `.caller`. Expected: the first prints `Them: what is the launch timeline` (allow recognition differences; print it); the second prints the same and `mic opened: no`.
- [ ] **Step 4:** By hand (the controller does this, or asks the user if it cannot): with Teams or a YouTube video playing through headphones, `--hear-check` hears the video's words as Them.
- [ ] **Step 5:** Commit: `"Ask: hear the call through a system audio tap, and the mic with the mic icon"`.

### Task 7: Ask in the app

**Files:**
- Create: `mac/Sources/CuelinePresenter/AskController.swift`
- Modify: `mac/Sources/CuelinePresenter/HotKeys.swift` (report key up as well as key down; existing actions keep acting on key down), `mac/Sources/CuelinePresenter/AppDelegate.swift` (create `AskController`, route `askPress`, `hearSwitch`, `askCancel`, `askClose`, `askContext` messages and `.ask` key events, `configure` gains `ask`), `mac/Sources/CuelinePresenter/VoiceMode.swift` (pause and resume for Ask without changing the chosen mode), `mac/Sources/CuelinePresenter/StatusMenu.swift` ("Caller only" and "Caller and me" items, checked like the mode items)

**Interfaces:**
- Consumes: `AskFlow`, `AskListener`, `ClaudeCode`, `AskPrompt`, `ScriptContext`, the page API from Task 4.
- Produces: `@MainActor final class AskController { init(controller: StripController, voice: VoiceMode, settings: () -> PresenterSettings, setSettings: (PresenterSettings) -> Void); var available: Bool; func keyDown(); func keyUp(); func handle(_ message: [String: Any]); func pageRestarted() }`.

- [ ] **Step 1:** `AskController` keeps one `AskFlow`, a 1 s timer that sends `tick` while not idle, and performs its effects: `pausePlayback` remembers whether voice was listening or steady was playing and pauses it; `resumePlayback` resumes exactly that; `startListening` starts `AskListener` with `settings().askHearing` and posts `ask({state:'listening'})`; `send` asks the page for `askContext()`, builds `AskPrompt.user`, calls `ClaudeCode.ask` with `settings().askModel` and streams `ask({state:'answer', question, answer})` as text arrives; `cancelAnswer` calls `ClaudeCode.cancel()`; `note` updates the listening card or shows it in the pill when idle. `available` is true on macOS 26 and later.
- [ ] **Step 2:** `hearSwitch` flips `askHearing`, saves it, reconfigures the page, refreshes Settings and calls `AskListener.setHearing` when listening. The status menu items do the same.
- [ ] **Step 3:** Page restart (`pageDied` / `.restart`) calls `pageRestarted()`.
- [ ] **Step 4:** Add `--ask-flow-check` to `main.swift`: drives `AskController` with a stand-in page and `CUELINE_CLAUDE` pointing to a script that prints the Task 1 fixture, and prints each page call. Expected: `listening`, then `answer` updates ending with the fixture's text, then after `askClose` the voice mode is listening again when it was before, and still paused when it was paused (Review Focus 4); a `pageRestarted` mid-listen prints the listener stopped (Review Focus 2); switching to the caller icon mid-listen prints `mic opened: no` and no `Me:` line in the sent prompt (Review Focus 1).
- [ ] **Step 5:** Relaunch the app. By hand: Ask from the key and from the pill, with a YouTube video speaking a question, both icons, cancel by holding, closing the card with a click and with the next-line key. Record results in the task report.
- [ ] **Step 6:** Commit: `"Ask: press Ask, hear the call, answer on the strip"`.

### Task 8: Settings Ask section and README

**Files:**
- Create: `mac/Sources/CuelinePresenter/SettingsAsk.swift` (an extension of `SettingsWindow`, like `SettingsSections.swift`)
- Modify: `mac/Sources/CuelinePresenter/SettingsWindow.swift` (build the section after Speech; `refresh()` keeps the icons in step), `mac/README.md` (an "Ask Claude" section: what it does, what is sent, Claude Code needed, the permission prompts)

**Interfaces:**
- Consumes: `ClaudeCode.find/version/test`, `Hearing`, `askModel`.

- [ ] **Step 1:** Rows: "Claude" with a **Connect to Claude** button and a status label (`Connected (Claude Code 2.1.292)` or the `AskFailure.message`); "Hears" with a two-segment control using SF Symbols `phone.fill` labelled "Caller only" and `mic.fill` labelled "Caller and me"; "Answers" with "Faster" / "Smarter"; the privacy line from the spec, word for word: "When you press Ask, the words heard and the nearby lines of your script are sent to Claude, through your own Claude Code. Audio never leaves this Mac." On macOS before 26 the section shows only "Ask needs macOS 26 or later".
- [ ] **Step 2:** `--settings-snapshot` shows the section; check the image. `--self-check` still prints `sharingType=none` for Settings and both dropdown lines `none`.
- [ ] **Step 3:** Commit: `"Ask: Settings section and README"`.

## Phase 2: The Claude Code plugin

### Task 9: The strip's MCP helper and the app's socket

**Files:**
- Create: `mac/Sources/PresenterCore/MCPServer.swift`, `mac/Sources/CueMCP/main.swift` (new executable target `cueline-mcp` in `Package.swift`), `mac/Sources/CuelinePresenter/PluginSocket.swift`
- Modify: `mac/Package.swift`, `mac/build.sh` (copy `cueline-mcp` into `Cueline.app/Contents/MacOS/` before signing), `mac/Sources/CuelinePresenter/AppDelegate.swift` (start the socket; at launch copy the helper to `~/Library/Application Support/Cueline/cueline-mcp`, mode 755), `mac/Sources/PresenterChecks/AskChecks.swift`

**Interfaces:**
- Produces: `public struct MCPServer { public init(call: @escaping (String, [String: Any]) -> Result<String, String>); public func handle(line: String) -> String? }` speaking JSON-RPC 2.0 MCP over stdio: `initialize` (server name `cueline`), `tools/list` (`show_on_strip` {text: string}, `load_script` {name: string, markdown: string}, `strip_status` {}), `tools/call`; notifications get no reply. The socket at `~/Library/Application Support/Cueline/cueline.sock` (mode 600) takes one JSON line `{"tool": ..., "args": {...}}` and answers one line `{"ok": true, "text": ...}` or `{"ok": false, "error": ...}`.
- App side: `show_on_strip` shows an answer card with no question (closes like any card); `load_script` loads as a drop does (same checks and errors); `strip_status` returns `"<script name>, line <n> of <m>, <Steady pace|Follow my voice>, <playing|paused>"`.

- [ ] **Step 1: Failing checks:** "MCP: initialize, list, call, notification": `initialize` returns `protocolVersion` and `serverInfo.name == "cueline"`; `tools/list` lists the three tools with their input schemas; `tools/call show_on_strip` passes `("show_on_strip", ["text": "Hi"])` to `call` and returns its text as `content[0].text`; an error from `call` gives `isError: true`; a line with no `id` returns `nil`; malformed JSON returns a JSON-RPC parse error.
- [ ] **Step 2:** Implement `MCPServer`, `cueline-mcp` (reads stdin lines, forwards tool calls to the socket, replies "Cueline is not running. Open Cueline and try again." when the socket is missing), and `PluginSocket`.
- [ ] **Step 3:** Verify end to end without installing anything: write a scratch `mcp.json` pointing at `~/Library/Application Support/Cueline/cueline-mcp`, then `claude -p "Use strip_status, then show_on_strip with the text Hello from Claude" --mcp-config <scratch> --strict-mcp-config --allowedTools "mcp__cueline__strip_status mcp__cueline__show_on_strip"`. Expected: the status line in the answer, and `--self-check`-style log line or a page call showing the card (the strip itself cannot be screenshotted; log the page call).
- [ ] **Step 4:** Commit: `"Plugin: cueline-mcp helper and the app's socket"`.

### Task 10: Plugin files and the Install button

**Files:**
- Create: `.claude-plugin/marketplace.json` (marketplace `cueline`, owner `Namans12`, one plugin `cueline` with source `./claude-plugin`), `claude-plugin/.claude-plugin/plugin.json` (name `cueline`, description "Put text and scripts on your Cueline strip"), `claude-plugin/.mcp.json` (server `cueline`, command `${HOME}/Library/Application Support/Cueline/cueline-mcp`), `claude-plugin/README.md`
- Modify: `mac/Sources/CuelinePresenter/SettingsAsk.swift` (a "Claude plugin" row: **Install** runs `claude plugin marketplace add <source from Task 1> --sparse .claude-plugin claude-plugin` then `claude plugin install cueline@cueline`, both with `--json`, and shows Installed or the plain reason; detects an existing install with `claude plugin list --json`), `mac/README.md`, root `README.md` (one line pointing to the plugin)

- [ ] **Step 1:** `claude plugin validate .` and `claude plugin validate claude-plugin` pass.
- [ ] **Step 2:** Push the branch, then ask the controller (who asks the user) before running Install on the user's Mac, because it changes the user's Claude Code settings. After approval: press Install, then in Claude Code run `/mcp` and see `cueline` connected; ask Claude Code "what is on my Cueline strip" and see `strip_status` used.
- [ ] **Step 3:** Commit: `"Plugin: marketplace, plugin files and the Install button"`.

### Task 11: Final checks and the hand-test list

**Files:**
- Modify: `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md` ("As built" section: what differs from the design), `windows_handoff.md` (an "Ask Claude (later phase)" note: WASAPI loopback, Vosk on two streams, `claude.exe -p`, the same page messages)

- [ ] **Step 1:** Full verification from Global Constraints; all pass.
- [ ] **Step 2:** Write the user's hand-test list in the final report: a real Teams call with a second person asking a question (both icons, headphones and speakers), nothing of Ask in the shared screen or a recording, cancel by holding, Faster and Smarter, Claude Code signed out (the card says so), Wi-Fi off (a plain error, the strip keeps working), the plugin from Claude Code.
- [ ] **Step 3:** Commit: `"Ask: as built, Windows note"`.
