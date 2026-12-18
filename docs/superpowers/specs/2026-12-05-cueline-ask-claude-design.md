# Cueline Presenter: Ask Claude during a call (design)

Date: 5 Dec 2026. Status: has the user's decisions of 5 Dec 2026 (one Ask button, caller and mic icons, nearby lines sent); waiting for the user's approval of the whole document. Builds on `2026-11-30-cueline-presenter-mac-design.md`
(the strip, its looks, Follow my voice, the keys, hidden from capture).

## Why

The user presents on calls with the Cueline strip. When someone on the call asks a question, or the user wants a
quick fact mid-talk, they want an answer from their own Claude to appear on the strip, where only they can see it,
in a few seconds, without leaving the slideshow. Generating a script before the call is not the goal: the user
already does that with Claude and drops the Markdown file on the strip.

## What the user decided (5 Dec 2026)

- **During the call, not before it.**
- **One Ask button** starts and stops listening. While it listens, Cueline hears the call audio (the other person,
  through what the computer plays, so it works with headphones) and, if the user wants, the user's own microphone.
- **A caller icon and a mic icon, not an on/off switch,** decide who Ask hears. Caller icon: Ask only ever hears
  the call, so the user can talk freely without it being sent. Mic icon: Ask hears the caller and the user, each
  labelled. Icons, so it is clear at a glance mid-call.
- **Nearby script lines go to Claude with the question** (agreed 5 Dec 2026), so answers fit the talk. This replaces,
  for Ask only, the first design's "no script text leaves the Mac": a window of the script around the current line
  is sent, and only when the user presses Ask.
- **No API key.** Answers come from the user's own Claude, through Claude Code, which is installed on the user's Mac
  and signed in with their Claude account.
- **A Claude Code plugin**, as easy as possible for a new user to set up.

## Checked on the user's Mac (5 Dec 2026)

- Claude Code 2.1.292 at `~/.local/bin/claude`, no `ANTHROPIC_API_KEY` set.
- `claude -p "<question>" --output-format json --no-session-persistence --model haiku` answered through the user's
  login: 2.7 s of model time, 6.8 s wall time including Claude Code's own start-up.
- `claude plugin marketplace add <source>` and `claude plugin install <plugin>@<marketplace>` exist as plain commands,
  so Cueline can run them for the user.

## How it works

```
 call audio (what the Mac plays) ──► on-device speech ──► "Them: ..." ┐
 microphone (only with the mic icon) ────► on-device speech ──► "Me: ..." ┤──► question text
                                                                           │
 nearby script lines (title, section, current line +/- 10 lines) ─────────┤
                                                                           ▼
                                        claude -p (the user's login), answer streamed word by word
                                                                           ▼
                                                   Answer card on the strip (hidden from capture)
```

1. The user presses **Ask** (the Ask pill on the strip, or Control-Option-A, changeable in Settings like the
   other keys). While it listens, the Ask pill shows the icon in use and `Listening`.
2. Speech is recognised on the Mac, as Follow my voice does. Audio never leaves the Mac and is never saved.
3. The user presses Ask again to send. (Also sent after 60 s, so it never listens for ever.) There is also a way to
   throw it away without sending (for example Ask held for a second); the builder picks the gesture, but there must
   be one, and it must work from another app, as the keys do.
4. Cueline sends Claude the labelled words and the script context, and asks for an answer the presenter can say:
   short, plain, at most about 3 sentences, using the script where it applies and saying so when it does not know.
5. The answer streams onto the strip as an **Answer card** over the lines: the question on top (dimmed), the answer
   below in the strip's line style. The script's position is kept. The card closes on Ask (start the next question),
   on a click on the card, or on any script key (next line, back a line); then the script shows where it was.
6. Follow my voice pauses while Ask listens and while the card shows (so the user's answer to the caller does not
   move the script), and picks up again when the card closes.

### Hearing the call

- macOS: a Core Audio process tap of the system output (macOS 14.2 and later), excluding Cueline itself. macOS asks
  once for "System Audio Recording". Any call app works (Teams, Zoom, Meet in a browser), with speakers or headphones.
- If nothing is heard from the call for 10 s while listening, the pill says so ("Nothing from the call yet"), so a
  missing permission or a muted call is obvious.
- With speakers and the mic icon chosen, the microphone also picks up the caller. Lines from the microphone that
  repeat what the call audio said in the same moment are dropped, so the caller is not sent twice.
- Windows (later phase): WASAPI loopback of the default output, Vosk on both streams.

### Who Ask hears: the caller icon and the mic icon

- A small pill on the strip, just left of the Ask pill, shows a **caller icon** (a phone handset: the caller only) or
  a **mic icon** (the caller and me). A click switches it, as the look pill switches Paper and Glass: it never takes
  focus and is hidden from capture like the rest of the strip. Its tooltip says "Hearing: the caller only" or
  "Hearing: the caller and you".
- Settings (a new Ask section) has the same choice as two icon buttons side by side, labelled "Caller only" and
  "Caller and me"; the menu bar menu has the same two items. All three stay in step.
- Default: the **mic icon** (so a first try works even without a call, for example while practising).
- With the caller icon the microphone is not opened at all for Ask (Follow my voice still uses it as today).

### Talking to Claude

- Cueline runs `claude -p` with: `--output-format stream-json` (words arrive as they are written),
  `--no-session-persistence` (nothing kept in Claude Code's history), no tools (`--tools` with none), its own short
  system prompt (`--append-system-prompt`), and the question plus script context on stdin. It runs in an empty
  folder Cueline owns, so no project files or CLAUDE.md are read. The user's own settings (model, plugins, hooks) are
  skipped where Claude Code allows (`--setting-sources`, `--strict-mcp-config`) to keep it fast and predictable.
- Model: a "Faster / Smarter" choice in Settings, default Faster (Haiku). Builder confirms the model names Claude Code
  accepts.
- Start-up cost (about 3 s of the 6.8 s measured) is worth removing: the builder should measure keeping one Claude Code
  process warm (`--input-format stream-json`) against starting one per question, and keep the warm one only if it is
  clearly faster and stays private (no history kept between questions unless the user asks a follow-up).
- Errors in plain words on the card: "Claude Code is not installed", "Claude Code is not signed in, open Claude Code
  once and sign in", "No answer in 30 s", "Your Claude plan's limit is reached".

### Settings: Ask section

- **Connect to Claude**: finds Claude Code (the usual install paths and the login shell's PATH), runs a one-word test
  question, and shows `Connected (Claude Code 2.1.292)` or the plain-words reason it is not.
- **Caller only / Caller and me** (the two icons), **Faster / Smarter**, the Ask key.
- **Install the Claude plugin** (see below), with its state.
- One line on privacy: "When you press Ask, the words heard and the nearby lines of your script are sent to Claude,
  through your own Claude Code. Audio never leaves this Mac."

### The Claude Code plugin

- Lives in the cueline repo: a marketplace file at `.claude-plugin/marketplace.json` (marketplace name `cueline`) and
  the plugin in `claude-plugin/` (plugin name `cueline`). Installed by Cueline's button, which runs
  `claude plugin marketplace add Namans12/cueline` then `claude plugin install cueline@cueline`, or by hand with the
  same two commands.
- It gives Claude Code an MCP server with three tools: `show_on_strip(text)` (an Answer card with that text),
  `load_script(name, markdown)` (a new script on the strip, as a drop does), `strip_status()` (script name, line,
  mode). So the user can say in Claude Code: "put these three talking points on my strip".
- The MCP server is a small command-line tool inside `Cueline.app` that talks to the running app over a Unix socket in
  Cueline's Application Support folder, readable by the user only. If Cueline is not running, the tools say so.
- The plugin is for the user driving Claude. The live answers during a call do not need it.

## Goals

- Press, speak (or let the caller speak), press, read the answer: first words on the strip within about 5 s of the
  second press on the user's Mac.
- Nothing about Ask is ever visible to the call: the strip, the card, the pill, Settings and their menus stay hidden
  from capture, as everything in Cueline is.
- Works with headphones.
- Setup for a new user with Claude Code installed: one button.

## Non-goals

- Any API key, or any Anthropic account other than the user's own Claude Code login.
- Listening all the time, or answering without the user pressing Ask.
- Saving audio, transcripts or answers (the answers of the current call stay in memory only, see Remember this call; nothing is written to disk).
- Generating whole scripts (the user does that in Claude already).
- Windows in the first phase.

## Anti-goals (a failure even if it works)

- Anything Ask shows reaching the screen share or a recording.
- Words or script lines sent to Claude when the user did not press Ask, or the user's voice sent while the caller
  icon is chosen.
- Ask breaking or slowing Follow my voice, steady pace, the keys, drops or the looks.
- An answer that invents facts with confidence: the prompt must tell Claude to say it does not know.

## Constraints

- On-device speech only. The only things that leave the Mac are the words heard and the nearby script lines, sent
  through the user's Claude Code, and only after the user presses Ask.
- The strip still never takes focus, except while you type a follow-up (added 18 Dec 2026, ruling R3); the Ask pill works like the mode and look pills.
- User-facing text in plain English with no em or en dashes, as the rest of Cueline.
- Pure logic (labelling, de-duplicating the two streams, the prompt built from the script, parsing Claude's stream,
  the 60 s and 10 s timers) lives in PresenterCore or the page's JS with checks, as before.

## Phases

1. **Ask on Mac**: call audio tap, the caller and mic icons, `claude -p` answers, the Answer card, the Ask section in Settings.
2. **The plugin**: marketplace, MCP tool, socket, the Install button.
3. **Windows**: the same with WASAPI loopback and Vosk, `claude.exe -p`.

## Risks to settle first (a short spike before phase 1)

- Two on-device speech sessions at once (call and microphone) on macOS 26+: does it work, and at what CPU?
- The process tap's permission prompt and behaviour on the user's macOS 27, with Teams in a real call.
- `--tools` with none, `--setting-sources` and a warm process: confirm the flags behave as above on Claude Code
  2.1.292, and that answers stay under about 5 s to first word.

## Approaches considered

- **How it hears the caller:** tap the call audio (chosen: works with headphones) or the microphone only (simpler, but
  the user would have to repeat every question).
- **Buttons:** one Ask button that hears both, with a caller icon / mic icon choice for the user's own voice (chosen: one thing to press
  under pressure, and the caller icon guarantees the user is never heard when they do not want to be); or two buttons,
  one per speaker (more exact, one more thing to remember mid-call).
- **Reaching Claude:** the user's Claude Code login with `claude -p` (chosen: no key, uses their plan); an API key
  (rejected by the user); Claude desktop through the plugin alone (it cannot start an answer by itself when a question
  comes in, so it cannot do live answers).

## Calls made for the user (from the builder check, 5 Dec 2026; the user may overrule any)

- **macOS 26 and later only for Ask.** It uses the same on-device speech as Follow my voice there; on older macOS the
  Ask pill and Settings say "Ask needs macOS 26 or later" and nothing else changes.
- **Steady pace pauses too** while Ask listens and while the Answer card shows, and resumes when the card closes if it
  was playing before. So the position really is kept in both modes.
- **Nothing heard means nothing sent.** Pressing Ask to send, or the 60 s limit, with no words heard just stops with
  "Nothing heard" in the pill. The 30 s answer limit counts from the send.
- **If the call-audio tap fails** (permission refused, or it stops working), Ask falls back to the microphone only and
  says so in the pill ("Can't hear the call, using your microphone"), so it is still useful with speakers. Info.plist
  gets an `NSAudioCaptureUsageDescription`. The spike checks whether macOS asks again after each rebuild of the
  ad-hoc signed app; if it does, that goes in the README as a known limit.
- **Where the plugin finds Cueline:** at each launch the app copies its helper to a fixed place,
  `~/Library/Application Support/Cueline/cueline-mcp`, and the plugin's `.mcp.json` points there, so it works wherever
  the app is (/Applications, ~/Applications, the build folder). `build.sh` builds and bundles the helper.
- **Which branch the plugin installs from:** `feat/presenter` while the presenter lives on that branch (syntax
  `Namans12/cueline#feat/presenter`, confirmed in "Spike results" below), the default branch once it is merged.

## Left to the builder

The exact cancel gesture, the Answer card's styling within the two looks, the socket protocol, the prompt wording
(within the rules above), and where Claude Code is searched for.

## Spike results (5 Dec 2026, macOS 27.0.1, Apple silicon, Claude Code 2.1.292)

Measured with throw-away code in `mac/spike/` (git-ignored). Sample: a made-up 5-line script about the "Nimbus
Kettle" launch and the question "What is the launch timeline?". Every `claude -p` run used Haiku and an empty
scratch folder.

### Claude Code flags

- Confirmed argument list for Task 5 (one change from the plan: `--settings` turns thinking off):
  `claude -p --output-format stream-json --include-partial-messages --verbose --no-session-persistence --tools ""
  --setting-sources "" --strict-mcp-config --settings '{"alwaysThinkingEnabled":false}' --model haiku
  --append-system-prompt <rules>`, prompt on stdin, working folder empty.
- `--tools ""`: the init event lists `"tools": []` and no run used a tool. `--setting-sources ""` is accepted (exit 0).
  `--strict-mcp-config`: `"mcp_servers": []`. `--settings` still applies with `--setting-sources ""`.
- `--no-session-persistence`: no transcript is written, but Claude Code still creates an empty
  `~/.claude/projects/<folder>/memory/` folder for the working folder.
- `--bare` is not usable: it only accepts `ANTHROPIC_API_KEY` or an apiKeyHelper, never the user's login.
- Haiku thinks by default, and that is most of the wait. First word (wall clock from launch), 5 cold runs with
  thinking: 3.62, 4.15, 3.97, 5.62, 3.60 s (median 3.97); whole run 6.07 to 8.24 s. With thinking off: 1.32 s
  (run 6, wall clock) and Claude Code's own `ttft_ms` 1418 and 1138 ms (runs 6 and 7); whole run 4.3 s.
  Claude Code itself is ready in 0.26 to 0.68 s.
- After the answer, Claude Code writes a `post_turn_summary` and the `result`: 0.86 to 1.38 s after `message_stop`.
  So the app treats `message_stop` as the end of the answer and does not wait for the process to exit.
- `"sonnet"` as the Smarter model was not run (to keep the spike to about 10 runs); Task 5 checks it once.

### Warm process or one per question

- One process with `--input-format stream-json` (user messages as `{"type":"user","message":{"role":"user","content":"..."}}`
  lines), 3 questions. Thinking on: first word 2.11, 1.63, 1.31 s. Thinking off: 0.53, 0.55, 0.57 s.
- Earlier questions do leak: asked "what was the question before this one", the warm process answered "You asked
  what the launch timeline is." Sending `/clear` as a user message resets it (a `conversation_reset` event, a new
  `session_id`, no model call); the next answer was "None.".
- Rule result: with the confirmed flags (thinking off) warm saves about 0.8 s (0.53 against 1.32 s), below the 1.5 s
  bar. **Ask starts one `claude -p` per question.**

### Stream shapes the parser reads (one JSON object per line)

- Text: `{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":" Nimbus"}},...}`.
  Append `event.delta.text` when `event.delta.type` is `text_delta`; ignore `thinking_delta` and `signature_delta`.
- End of answer: `{"type":"stream_event","event":{"type":"message_stop"},...}`.
- Final: `{"type":"result","subtype":"success","is_error":false,"result":"<whole answer>",...}`; on failure
  `is_error` should be true (not yet observed: every spike run succeeded).
- Start: `{"type":"system","subtype":"init","tools":[],"mcp_servers":[],"model":"claude-haiku-4-5-20251001","apiKeySource":"none",...}`.
- Other lines to ignore: `system/status`, `system/thinking_tokens`, `system/post_turn_summary`, `assistant` (the
  whole message again), `rate_limit_event`, and `stream_event` of `message_start`, `content_block_start`,
  `content_block_stop`, `message_delta`.
- Fixture: `tests/fixtures/claude-stream.jsonl` (run 7, thinking off, 28 lines; home folder and scratch paths
  replaced with `/Users/user/...`).

### Two speech sessions and the call audio tap

- Two `SpeechAnalyzer` + `DictationTranscriber` sessions run at once without trouble: "call" fed by a process tap
  (`CATapDescription(stereoGlobalTapButExcludeProcesses:)` excluding the spike's own process object, private, unmuted)
  through a private aggregate device on the built-in speakers, "mic" fed by `AVAudioEngine`'s input node. Tap format
  48 kHz, 2 channels, Float32 interleaved; converted to the analyzer's 16 kHz mono Int16.
- Own-process exclusion was not exercised: the spike plays no sound itself. It must be checked once the app plays
  sound, so the call session never transcribes Cueline's own audio.
- `say "what is the launch timeline"` (speakers): call final "What is the launch timeline?" and mic final "What is
  the launch timeline?". A longer read of the 5 script lines: call "The Nimba kettle boils a liter in 90 seconds
  beta units shape 250 testers in March public launch is planned for the first week of June. Retail partners get
  stuck two weeks before launch price at launch is $49."; the mic's text differed in small ways ("The Limba kettle",
  "his plan"), so the two are separate. Nobody spoke: the mic heard the speakers, as the design expects with speakers.
- Tap alone (the mic session never started, no `AVAudioEngine`): peak 0.78 to 0.84 while `say` played, transcript
  "What is the launch timeline?". So the call path works by itself.
- With the tap alone, call audio buffers only arrived while something was playing (0 buffers until `say` started).
  With the mic's `AVAudioEngine` also running (the real setup), silent buffers arrived all the time. Either way the
  "Nothing from the call yet" timer must count time and audio level, not buffers.
- CPU from `top`, reading the 5 lines continuously, 2 s samples: both sessions: `localspeechrecognition` (one
  process serves both) 16.7 to 32.4 % (mean 21.7 %), 75 to 82 MB; the spike 4.3 to 5.5 %; `coreaudiod` 11.7 to
  17.8 %. Call session alone: `localspeechrecognition` 10.0 to 20.5 % (mean 13.5 %), 40 MB; the spike 3.9 to 4.9 %;
  `coreaudiod` 10.1 to 12.3 %.
- Permissions (spike app `dev.cueline.askspike`, launched with `open` so it is its own responsible app): on the first
  run the microphone status was "not determined" and `requestAccess` returned true after 1.75 s; creating the tap's
  IOProc took 2.0 s on that run and 0.0 s on later runs of the same build. The prompts' wording was not captured.
- Ad hoc re-sign: after a rebuild (new CDHash, same bundle id) the microphone status was "not determined" again and
  `requestAccess` was asked again (true after 1.3 s); the tap's IOProc again took 1.8 s on its first run, then the
  tap delivered audio. So macOS treats each ad hoc rebuild as a new app for the microphone, and very likely for
  System Audio Recording too: a known limit for the README (signing with a stable identity avoids it).

### Plugin marketplace from a branch

- `claude plugin marketplace add Namans12/cueline#feat/presenter --scope local` is the syntax: the `#ref` is passed to
  `git clone --branch` (a missing branch fails with "Remote branch ... not found in upstream origin"). Today it stops
  with `manifest_missing` because the branch has no `.claude-plugin/marketplace.json` yet; nothing is declared or left
  behind when it fails. `--json` prints one result line, for example
  `{"command":"marketplace-add","outcome":"failed","message":"...","failureCode":"manifest_missing"}`.

## Remember this call (decided by the user on 5 Dec 2026)

A follow-up question often only makes sense with the one before it, so Ask remembers the call it is in.

- Each Ask sends the earlier questions and answers of the same call along with the new words heard: the last 5
  exchanges, each as the question line shown on the card and the answer text as it was shown. An answer that was cut
  off keeps its "(cut off)" marker.
- A failed or cancelled Ask, or one where nothing was heard, adds nothing.
- The memory is kept only in memory. It is gone when the app quits and is cleared when another script is loaded. A
  restart of the strip's page keeps it. Nothing is written to disk or logged, and Claude Code still runs with
  `--no-session-persistence`.
- In the prompt the exchanges come in an "Earlier in this call:" section before the new heard text, each as a "Q: ..."
  line and an "A: ..." line, as plain text exactly like the heard words.
- The rules tell Claude that the earlier exchanges are there to help it understand follow-up questions.

The same day the user also changed how Ask treats questions the script does not cover (a general question such as
"what is the full form of NASA" was turned away). Claude now uses the script when it covers the question and otherwise
answers from general knowledge, and it may begin such an answer with "Not in your script:". It says it does not know
only when it truly does not, and it never invents facts about the presenter's company or product that are not in the
script or the call. An answer that stops part way stays on the card with "(cut off)" after it.

## As built (5 Dec 2026)

What differs from, or was added to, the design above. Everything else was built as written.

### Claude Code

- `claude -p` runs with the confirmed flags: `--output-format stream-json --include-partial-messages --verbose
  --no-session-persistence --tools "" --setting-sources "" --strict-mcp-config --settings
  '{"alwaysThinkingEnabled":false}' --model <haiku|sonnet> --append-system-prompt <rules>`, prompt on stdin. One
  fresh process per question; `message_stop` ends the answer.
- The working folder is `~/Library/Application Support/Cueline/ask` (empty), made if missing.
- The child environment drops `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, `CLAUDE_CODE_USE_BEDROCK` and
  `CLAUDE_CODE_USE_VERTEX`, so only the user's Claude Code login is used. The usual install folders are added to PATH.
- Prompt rules: use the script when it covers the question, otherwise answer from general knowledge (optionally
  starting "Not in your script:"), and never invent company or product facts.
- "Remember this call": a follow-up Ask sends the last 5 exchanges, in memory only (see the addendum above).

### Hearing the call

- Transcript turn rule: a new turn needs non-echo words from the other speaker and at least 0.8 s since this
  speaker's last new words. Splits snap to word boundaries.
- Echo test: a mic line counts as the caller's echo when 60% or more of its words appear in caller lines inside a
  window of 2 s either side.
- The Core Audio tap is tap-only: the aggregate device has no sub-device, so no headset microphone is started by it.
  There is one `AudioSink` per session.
- Configuration-change observers (the mic engine) hop to the main actor with a `Task`. This fixed a crash when a
  Bluetooth headset connected or changed.

### Plugin

- The `cueline-mcp` helper is copied to `~/Library/Application Support/Cueline/` at launch. The app listens on
  `cueline.sock` in that folder (socket mode 600, folder mode 700).
- `claude-plugin/.mcp.json` starts the helper with `${HOME}/Library/Application Support/Cueline/cueline-mcp`.
- The marketplace source is `Namans12/cueline#feat/presenter` for now and becomes `Namans12/cueline` after the
  branch is merged to main. It appears on 5 lines in 4 files: `PluginInstall.marketplaceSource` (`PluginInstall.swift`), its two check
  lines in `PluginInstallChecks.swift`, and the install line in `mac/README.md` and `claude-plugin/README.md` (the
  latter also has a note about the merge).
- Ask's own `claude -p` runs with `--strict-mcp-config`, so plugin servers (including Cueline's) are never loaded
  by it.

### Checked

- `swift run PresenterChecks` prints 112 ok lines, every `tests/*.test.js` passes, and both
  `claude plugin validate` runs pass.
- Not run here: a real call with a second person, and the signed-in and signed-out Claude Code cases. They are on
  the hand-test list in the task report.

## As built, 12 Dec 2026

On 12 Dec 2026 the user asked for four more things: answers as steps or pointers, continuing an existing chat and
saving each call as a chat, Codex and Antigravity as assistants, and the strip plugin in both. They are built on the
Mac. The design that was followed is the "Design (binding)" section of
`docs/superpowers/plans/2026-12-12-cueline-chats-and-assistants.md`. The rulings and what changed while building are in
`.superpowers/sdd/2026-12-12-cueline-chats-and-assistants/` (`progress.md` and `task-1-report.md` to
`task-6-report.md`). The user's own checks are in `docs/TESTING.md`. What this document says above about "no chats saved"
and "plain text only" is now true only for the defaults.

What differs from the 5 Dec text above:

- **Rules and card.** The rules give 3 short spoken sentences by default and at most 8 numbered one-line steps when
  asked for steps, pointers or how to do something. The card draws numbered and bulleted lists. A long answer scrolls
  (Control-Option-Up and Down, which close the card at the top or bottom); there is no "..." cut.
- **Assistants.** `Assistant` is Claude Code, Codex (ChatGPT login) or Antigravity (Google login). Codex always runs
  with `-m gpt-6-luna` because the user's config default is refused on a ChatGPT login, and is found through the login
  shell (`zsh -lic`) or nvm folders. Codex answers arrive whole. Antigravity's prompt is a `-p` argument (it reads no
  stdin). Time limits: 30, 45 and 60 seconds.
- **Chats.** A picked chat is continued: Codex forks it, Claude Code starts a new chat given the picked chat's recent conversation as text (a Claude fork replayed the chat's tool lists, and the model then wrote tool calls out as text; changed 14 Dec), Antigravity adds to it (no fork, and it always
  keeps its chats, so a call is one conversation whether or not "Save calls as chats" is on). A call's chat is recorded
  only after a whole answer. A call restarts at launch, on a new script, and when the assistant, picked chat or save
  switch changes. Claude resumes a picked chat continued in place from that chat's own folder (a copy is a new chat run in the ask folder). The chat list is the 25 most recent, read
  from each assistant's own store, only when Settings opens or the assistant changes.
- **Plugin.** Settings has Add rows for Codex and Antigravity (`codex mcp add`, `agy mcp add`); the Claude Code row
  still installs the marketplace plugin. The Add button does not change Codex's approval setting.
- **Sign-in wording.** Claude's not-signed-in text is now "Claude Code is not signed in. Open Terminal, run claude and
  type /login.", and an expired login ("OAuth session expired") maps to it. The earlier wording elsewhere in this
  document is out of date.
- **Not yet run for real:** Claude Code's continue, fork and save paths (its login on the Mac was expired on 12 Dec);
  they are checked through argument builders and recorded streams. Codex and Antigravity were run for real.

