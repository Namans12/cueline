# Cueline Ask: open fixes, hand tests and decisions (version 0.2.0)

## What this file is

This is the hand-over list for the Ask features built on branch `feat/presenter` (merging into main as version 0.2.0). The build used six feature tasks, a fix round after each, and a final fix wave. This file lists only what is still open, decided or unverified after all of that. Anything that was fixed is left out.

How to use it:
- Every item is self-contained. You do not need the build notes that this list came from. They lived in a git-ignored folder that will be deleted.
- Files are named with a symbol (a function, type or CSS class), because line numbers drift. Search for the symbol.
- Section 2 is for the user to run by hand. Nothing in it can be checked by a machine.
- Section 3 is code you can fix. Each has a severity: Important or Minor.
- Section 4 says what was decided and how to undo it. Read it before "fixing" something that looks wrong.
- Section 5 is what was skipped on purpose. Do not reopen it without a reason.
- Hand steps are named like this: "TESTING 13 step 5" means `docs/TESTING.md`, section 13, step 5.

Automated checks, as they stood at the last commit (`9a3070e`). Run them before and after any change:
- `cd mac && swift run PresenterChecks`: 285 ok.
- `node --test tests/*.test.js`: 23 files pass.
- `./mac/build.sh`: builds and signs.
- The flow check: `CUELINE_CLAUDE=<stand-in script> mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --ask-flow-check` must print "ask-flow-check: all ok". The stand-in script is a few lines of shell. Save it as an executable file anywhere:

```sh
#!/bin/sh
in=$(cat)
case "$in" in *CUTOFF*) head -10 tests/fixtures/claude-stream.jsonl ;; *) cat tests/fixtures/claude-stream.jsonl ;; esac
```

Use the absolute path of `tests/fixtures/claude-stream.jsonl` in the script. It prints the whole recorded Claude stream, or only its first 10 lines when the prompt contains CUTOFF.

Every automated check used stand-ins for the screen grabber, the microphone and call audio, and the assistants. No check took a real screenshot or heard real audio.

## 2. Needs a hand test

These are the things no automated check covers. The user has not run them yet.

### 2.1 Typing focus over full-screen apps
- **Why a machine cannot check it:** typing a follow-up makes the strip panel the key window for a short time (`StripPanel` `canBecomeKey`, set by `StripController+Typing.swift`). The app must never activate. Only a person can see which window holds the keyboard.
- **Run:** TESTING 11 steps 4 and 5 (the field takes keys and shows a caret, TextEdit stays the front app), step 9 (Command-V, Command-A, arrows through the hidden menu while the app is inactive), steps 10 to 13 (click away, 30 s idle, hide, mouse selection), step 14 (Keynote full screen stays full screen, no Space change), and step 15 (Zoom or Teams share: the field, caret and typed text must not be in the share).
- **If it fails:** the field shows but takes no keys, or no caret. Note the step and which app was in front. The planned fallback is a native `NSTextField` in the panel instead of the web field. The plumbing (`beginTyping`, `endTyping`, the `allowsTyping` flag, close on resign key) stays the same.

### 2.2 Typing: blink on close, input method, Settings open behind
- **Run:** TESTING 11 step 16 (watch the strip over a dark Keynote slide when the field closes by Escape, by Return and by hiding), step 17 (Japanese Romaji: Return that picks a kanji must not send; Escape that cancels a conversion must not close the field), step 18 (Settings left open behind another app must not take the keys).
- **Why:** the close orders the panel out and back in (`StripController.endTyping(hiding:)`), which could flash one frame. The input method fix (`keyCode === 229` in `strip.html`) was only tested with a fake. The Settings case is read from code, not seen.

### 2.3 Screen capture
- **Run:** TESTING 13 steps 3 to 6 and 11 (grant, one picture of the display under the mouse, Cueline's own windows absent, permission error card), then step 12 (the saved chat holds no picture), step 13 (Codex temp file exists while it runs and is gone after), step 17 (developer image check).
- **Most important check:** TESTING 13 step 5. With Settings open on the same screen, the answer must never mention Settings or the strip. This decides item 3.4.
- **Also learn:** whether the Screen Recording grant needs an app restart, whether macOS 26 shows a periodic re-allow prompt for this app, whether small text is readable after the 1600 px downscale, and how the JPEG size behaves. Every rebuild loses the grant because the build is signed ad hoc.

### 2.4 Screen Ask and saved chats
- **Run:** TESTING 13 steps 18 and 19 (a screen Ask from a picked chat carries that chat's history and writes nothing into it; the next Ask after a screen Ask knows the screen exchange), and TESTING 14 step 22 (the one-press screen key under keep listening).
- **Why:** these paths were checked with a Claude stand-in. The Codex fork with a picture was proven once by a real run with a generated picture, not by a repeatable check.

### 2.5 Keep listening on real calls
- **Run:** TESTING 14 steps 2 to 17 and 20 to 23. The ones the stand-ins cannot show: steps 9 and 21 (sleep, lid, lock, hollow dots, resume after waking), step 10 (headset plugged and unplugged three times), step 11 (Wi-Fi off then on: a failed Ask must not move the window on), step 17 (the strip's dot is not in a screen share), step 23 (the caller icon forgets the microphone's words after the switch is off).
- **Also unverified:** window quality with real speech, the echo filter over long runs, whether the process tap survives an output device change, the menu bar dot and strip dot in the real UI, and macOS permission prompts after a rebuild.

### 2.6 Keep listening soak and cost
- **Run:** TESTING 14 step 18 (10 minutes, half talking, half silent; note CPU of CuelinePresenter, localspeechrecognition and coreaudiod, and Energy Impact) and step 19 (`--live-soak 120`).
- **Why:** the only soak so far was 2 minutes and nearly silent. There is no CPU number with talking and no battery number. Two speech analyzers running for hours is unverified. Memory must stay flat in silence.

### 2.7 Settings layout and labels
- **Run:** open the real Settings window and look at: the Keep listening note (six sentences in a 340 pt wrapping label, TESTING 14 step 1), the screen note (TESTING 13 step 1), the "Save recaps to" notes (TESTING 12 step 2), the My instructions box with its count, 400 ms delayed save, paste cut and undo (TESTING 10 steps 1, 2 and 5), and the orange Screen Recording line.
- **No TESTING step exists yet for two labels, so add one:** the grey label on the "Ask about my screen" row in Settings, Keys ("Off: turn on Ask can include my screen", and "Off: this assistant can't take a picture" with Antigravity), and the "Same key as <action>. Pick another." label when two actions share a key.
- **Look for:** clipped text, a window that grows too tall, labels that do not refresh when the switch changes.

### 2.8 Chip row and pager at small sizes
- **Run:** TESTING 9 step 7 (narrowest strip: chips scroll sideways, the answer keeps room, the ▾ mark sits above the chips) and TESTING 10 steps 7 to 9 (the pager's small click targets next to the ×, and paging between two long answers starts at the top).
- **Also check by eye:** the chip font at both ends of the Text size slider (`.chip` uses `clamp(9.5px, calc(var(--font) * .38), 15px)`), and the "Type a follow-up" field and "Ask a question" card at the smallest height. At the smallest strip the chip row takes about 25 px of an 87 px card.

### 2.9 Recap with real assistants
- **Run:** TESTING 12 steps 4 to 6 (writing card, then the recap, History), step 8 (the file: name, content, mode 0600), step 12 (Wi-Fi off keeps the call; retry works), step 13 (the recap as the last turn of a saved chat, and the open-later command still shown), step 15 (the menu item is off while an answer streams; a quit during a recap writes nothing).
- **Also unverified:** recap wording quality, how long a long call takes (limit 120 s), whether Codex and Antigravity follow the plain "Summary" and "Action items" format, and whether a folder under `~/Documents` makes macOS ask for permission at the first write (the app is ad hoc signed). The temp file rename was only run on APFS.

### 2.10 Chips, modes and typed follow-ups with Codex and Antigravity
- **Run:** repeat TESTING 9 steps 1 to 3, TESTING 10 step 3 and TESTING 11 steps 3 to 5 with Codex and with Antigravity as the assistant. Each of these was only run against a Claude stand-in or the Claude path.
- **Why:** with Codex and Antigravity the mode rules travel inside each prompt, so a kept chat holds them. Antigravity takes its prompt as a command-line argument and is slow (about 7 to 16 s).

### 2.11 First speech-model download during a restart
- **Case:** keep listening restarts after a failure or after waking. If the speech model must be downloaded first and takes more than 20 s, `LiveListener.startTimeout` counts it as a failed start and retries with backoff.
- **No TESTING step covers it.** Try it on a Mac with the language model removed, and check that the retries end well and the pill makes sense.

## 3. Known issues and open findings

### 3.1 The ▾ mark of a long answer can sit over the last words (Minor)
- **Where:** `mac/web/strip.css` (`.more-mark`, `.askcard.more .aa`) and `mac/web/ask.js` (`renderAskCard` builds the `<span class="more-mark">`, `showMore`, `fitCard`).
- **What happens:** the mark is absolutely positioned at the card's bottom right, with `bottom: var(--chips-h, 0px)`. The answer only reserves room on its right (`padding-right`). At some Text sizes or card heights the last visible line runs under the mark.
- **Suggested fix:** give the mark its own space instead of floating it. For example, reserve `padding-bottom` on `.aa` equal to the mark's height while `more` is set, and measure it in `fitCard`. Or fade the bottom edge of `.aa` with a mask and draw the mark in that fade. Check by eye at the smallest strip and at both ends of the Text size slider.

### 3.2 The Chat list in Settings only refreshes when Settings opens (Minor)
- **Where:** `SettingsChats.swift`, `loadChats()` and `refreshChats()`. The list is read (`ChatFinder.recent`) when the window opens and when the assistant changes.
- **What happens:** a chat created while Settings stays open, or by the app's own save, is not in the picker until Settings is closed and opened again.
- **Suggested fix:** call `loadChats()` also when the window becomes key, when "Save calls as chats" is toggled, and when the call's chat changes (`callChatChanged`). Keep the `listEpoch` guard so a stale read cannot overwrite a newer one.

### 3.3 Antigravity's own connection test chat shows in its chat list (Minor)
- **Where:** `AssistantRunner.test(_:)` asks "Reply with the single word OK" through `ask(... plan: .plain)`. Antigravity keeps every conversation, so the test makes one. `ChatFinder.antigravity` (reads the conversation summaries database) then lists it in the picker.
- **What happens:** a throwaway chat appears in the "Continue in" list. The README already says Antigravity keeps the test chat.
- **Suggested fix:** make the test prompt a shared constant and have `ChatLists.antigravity(rows:)` drop rows whose first prompt equals it. If `agy` has a delete command, deleting after the test is cleaner, but that was not verified.

### 3.4 Cueline's windows may not be left out of the screen picture (Important, privacy)
- **Where:** `ScreenCapture.swift`, the `SCContentFilter` built in the capture function. It excludes Cueline by application (`excludingApplications`). Only when Cueline is missing from ScreenCaptureKit's application list does it exclude the windows one by one (`excludingWindows`). The window path has never run.
- **What happens:** the strip and Settings are also protected by `sharingType = .none`. If a macOS release stops honouring that for ScreenCaptureKit, and the application list leaves Cueline out, the picture sent to the assistant could show the strip or Settings.
- **Suggested fix:** exclude Cueline's windows by window always, as well as by application. Then rely on TESTING 13 step 5 as the deciding check.

### 3.5 No watchdog for a stalled speech session, and no timeout on the first listen (Minor)
- **Where:** `LiveListening.swift`, `LiveListener.swift`, `AskListener+Live.swift`.
- **What happens:** a restart that never finishes is caught after 20 s (`startTimeout`). A session that stalls without failing is not caught, so the dots stay on while nothing is heard. The first listen of a call uses the classic `AskListener.start`, which has no timeout.
- **Why it is safe:** the dots over-report, not under-report, and a press then says "Nothing heard in the last 90 s".
- **Suggested fix:** a watchdog that treats "no update from either session for N minutes while the other side is active" as a failure and restarts. Add a start timeout to the classic first listen.

### 3.6 The forced cut at 8,000 characters can lose about a second of words (Minor)
- **Where:** `CallTranscript.swift`, `ListenRotation.forced`.
- **What happens:** a chunk that runs 8,000 characters without a pause is cut mid-sentence, and the words at the cut can be lost. This is rare. Real speech has not been tried.
- **Suggested fix:** overlap the new chunk by the last sentence, or cut at the last word boundary of the previous update.

### 3.7 A hard kill while Codex runs leaves the screen picture on disk until the next launch (Minor, documented)
- **Where:** `ScreenTempFile` and `ScreenCapture.sweep`. The Codex picture is a 0600 temp file in the 0700 ask folder, deleted when the process exits, swept at launch and at quit.
- **What happens:** if Cueline is force-killed or crashes while Codex runs, the file stays until the next launch.
- **Suggested fix:** none cheap. Codex needs a file for `--image`. The README states it. Keep the sweep.

### 3.8 A typed follow-up closed by the idle limit loses its text, and a rebound key can clash with editing (Minor)
- **Where:** `AskController+Type.swift` (`typingTick`, 30 s) and `HotKeys.swift` (Carbon hot keys).
- **What happens:** if the field closes by the 30 s limit, half-typed text is gone. Typing, composing and pasting count as activity, but selecting text with the mouse does not, so a long selection pause can close the field. Also, a user who rebinds an Ask key to a combination with Control or Command that the field needs (for example Command-V or Control-A) will have it taken system-wide, so it never reaches the field. The default keys (Control-Option) do not clash.
- **Suggested fix:** keep the unsent text for the next open of the field, or lengthen the limit. For the keys, warn in Settings, Keys when a chosen key is a common editing key.

### 3.9 A recap into a saved Codex or Antigravity chat relies on a prompt rule alone (Minor, unverified)
- **Where:** `RecapPrompt.rules`.
- **What happens:** in a Codex or Antigravity chat the earlier turns carry Ask's rules (mode, instructions, answer format). The recap rules say they replace the earlier rules. That is only a sentence in the prompt. Claude gets a system prompt per run, so it is not affected.
- **Suggested fix:** if a hand test shows the recap coming back in Ask's short numbered form, run the recap in a copy of the chat, or in a plain request, when the assistant is Codex or Antigravity.

### 3.10 Leftovers from the file split (Minor)
- **Where:** `tests/presenter-ask-fit.test.js` declares `script`, `elem`, `ASK`, `mk`, `pills` and `pos` and uses none of them. `tests/presenter-ask-answer.test.js` declares `pills` and `pos` and does not use them. `mac/web/strip.js` is about 307 lines (the plan asked for under 300). No test asserts that `strip.html` loads `strip-ask.js` after `ask.js` and before `strip.js`. The edit to `windows/tools/speech-harness.js` (it now loads `ask.js` and `strip-ask.js`) was never run, because it needs the Windows harness.
- **Suggested fix:** delete the dead helpers. Add a Node test that reads `strip.html` and checks the script order. Run the speech harness when the Windows port is next built. Do not add code to `strip.js`.

## 4. Decisions made (rulings)

Each entry says what was decided, why, what it costs if wrong, and how to reverse it.

### 4.1 Rulings from the build ledger

**4.1.1 Sequential implementation.**
- Decided: one task at a time, in order. The review of task N ran while task N+1 was built. Fix rounds landed after.
- Why: it keeps the commits linear.
- If wrong: a fix touched files that the next task had also changed. The fixer resolved it each time.
- Reverse: nothing to undo. The history is done.

**4.1.2 A question typed from idle sends no heard words.**
- Decided: the "Ask a question" card (Control-Option-T with no card up) sends the typed question with memory but with no "Heard on the call" text. A question typed on an answer card still sends the last words heard.
- Why: the plan (R3) says the key works from idle "as a question with no heard text". Old words from minutes ago would be presented as just heard, and twice.
- If wrong: the user has to press Ask first to include the call's words.
- Reverse: in `AskController+Type.swift` (`sendTyped`) stop setting `typedFromIdle`, and in `AskController+Run.swift` (`send`) drop the `typedFromIdle ? "" :` branch. Flow check 14d pins both prompts and must be updated.

**4.1.3 A screen Ask from a picked chat is an unsaved copy that carries the chat's history as text.**
- Decided: with a chat picked (continued in place or as a copy), a screen Ask does not resume or write that chat. Claude gets an excerpt of the chat as text in a new unsaved chat. Codex gets an ephemeral fork. Antigravity cannot take a picture.
- Why: the plan (R5) says a screen Ask is never saved. The picture must never reach a chat file. The history is still needed or the answer is generic.
- If wrong: one extra text block per screen Ask.
- Reverse: `ChatPlan.forScreen(assistant:picked:)` in `ChatPlan.swift`. Return `.plain` for every case to drop the history.

**4.1.4 The exchange a continued chat never saw goes into the next Ask as earlier text.**
- Decided: after a screen Ask, the next Ask (chip, typed or plain) in a continued chat gets that exchange as text, once.
- Why: the screen Ask is kept out of the call's chat on purpose, so the chat would never know it. "Remember the last 5" must stay true.
- If wrong: a little duplicate context.
- Reverse: remove `UnseenExchanges` (`ScreenAsk.swift`) and its use in `AskController+Run.swift` (`launch`).

**4.1.5 One press of the screen key sends at once under keep listening.**
- Decided: with keep listening running and words in the 90 s window, Control-Option-S takes one picture and sends it with the window. There is no listening card and nothing to cancel. With nothing heard, it takes no picture and says "Nothing heard in the last 90 s".
- Why: it matches keep listening's one press. The picture is still only taken on an explicit key.
- If wrong: the user wants a confirm card before a picture is taken.
- Reverse: in `AskController+Screen.swift` (`screenKeyUp`), do not go straight to `livePress` when `liveOn`. Use the two-press listen. Update the README "Ask about my screen" bullet, the Settings screen note, TESTING 13 step 1, TESTING 14 step 22, and `windows_prompt.md` Part 10.

**4.1.6 A typed follow-up does not start keep listening.**
- Decided: a chip on an answer card starts keep listening when it is the call's first Ask. A typed follow-up does not.
- Why: typing is not call audio.
- If wrong: the user presses Ask once to start listening.
- Reverse: call `startKeepListening()` in `sendTyped` the way `requestPreset` does. Change the README line "from that Ask (or the first chip you tap)".

### 4.2 Rulings in the plan (R1 to R6)

**4.2.1 R1, prompt chips.**
- Decided: four chips ("What should I say?", "Follow-ups", "Fact check", "Sum up") on the listening and answer cards, never on the bar. A chip on the listening card stops and sends. A chip on an answer card sends a new Ask from the last heard text plus memory, without listening again. Each exchange keeps its heard text, capped at 8,000 characters across the memory.
- Why: one tap is quicker than typing during a call.
- If wrong: the chip row crowds small cards.
- Reverse: the `AskPreset` cases are in `PresenterCore/AskPresets.swift`. The page shows chips only when the app sends `presets: true` (`pageConfig`). Remove that field to hide them.

**4.2.2 R2, modes, instructions and history.**
- Decided: modes General (default), Sales, Demo, Interview and Support. "My instructions" is up to 1,000 characters. History holds the last 20 answers of the call, in memory only. Left and Right page through history while a finished answer card is up and there are 2 or more answers. The history key is Control-Option-R.
- Why: look back without asking again.
- If wrong: pace cannot be nudged while such a card is up. The README says so. Under a plugin card, a streaming answer or a first answer, the pace keys still change pace.
- Reverse: `pages()` in `mac/web/ask.js`, and the `.history` action. General with no instructions returns today's rules byte for byte (`AskPrompt.rules(mode:custom:)`).

**4.2.3 R3, typed follow-up.**
- Decided: the strip panel can become key only while typing (`canBecomeKey` follows `allowsTyping`). `NSApp.activate` is never called. The field closes on Esc, the ×, 30 s idle, a click into another app, hide, or a new script. Return sends.
- Why: a field needs the keyboard, and the strip must not steal focus from Keynote or Zoom otherwise.
- If wrong: keys go to the wrong window, or the slideshow loses full screen (see 2.1).
- Reverse: stop sending `typing: true` in `pageConfig` to hide the chip and the field. The README promise "the strip never takes focus" was reworded to "except while you type a follow-up". Restore it if the feature goes.

**4.2.4 R4, recap.**
- Decided: "End Call and Write Recap" in the menu bar. It cancels a listening or thinking Ask, runs the recap on its own runner with a 120 s limit, shows it as a card, adds it to history, and writes a Markdown file (mode 0600, unique name) only if a folder is set. Then a new call starts.
- Why: end the call with a summary and action items without a second tool.
- If wrong: up to 60,000 characters of the call's questions and answers, plus up to 40,000 of keep-listening text, go to the assistant, and into the assistant's chat if a chat is kept. The README says so.
- Reverse: `StatusMenu` (the item) and `AskController+Recap.swift` (`canEndCall`, `endCall`). Making `canEndCall` false hides it.

**4.2.5 R5, ask about my screen.**
- Decided: off by default. Claude and Codex only. The hotkey (Control-Option-S) is registered only while the switch is on. One picture of the display under the mouse, with Cueline's windows excluded, taken only on an explicit key press. Never saved, never recorded in the call's chat. Claude gets it on stdin, Codex through a 0600 temp file that is deleted on exit.
- Why: a picture is the most private thing Ask can send, so it needs a deliberate action each time.
- If wrong: see 3.4 and 3.7.
- Reverse: turn `askIncludeScreen` off by default (it already is), or remove the `askScreen` action.

**4.2.6 R6, keep listening.**
- Decided: off by default. It runs only during a call. One press answers from the last 90 s. The transcript is in memory only, up to 3 h or 200,000 characters. A recap gets at most the last 40,000 characters. A dot shows on the hear pill and the menu bar icon. It stops on sleep and lock and resumes with backoff.
- Why: the user should not have to press Ask before the caller's question.
- If wrong: the Mac listens to call audio and the microphone for a whole call. The words leave the Mac only on an Ask, a chip, the screen key or End Call.
- Reverse: the `askKeepListening` setting. Removing the settings row and the `live` field in `pageConfig` removes the feature.

### 4.3 Decisions recorded in the task reports

**4.3.1 Keep listening starts at the first Ask, not when the switch is turned on.**
- Decided: turning the switch on starts nothing. The first Ask's listen carries on (`.keepListening`), or a chip adopts it.
- Why: the user sees an explicit first press before the Mac starts hearing continuously.
- If wrong: the user must press Ask once per call before it works.
- Reverse: start the listener from `keepListeningSwitched(true)` in `AskController+Live.swift` when a script is loaded. The plan's R6 text and the README would change.

**4.3.2 Turning keep listening off keeps the words until the call ends.**
- Decided: the switch stops listening, but the call's words stay in memory for the recap. End Call, a new script and quit clear them. The README and the Settings note say so.
- Why: research for R6 said the recap should still cover the call.
- If wrong: a user may expect the words to be gone at once.
- Reverse: call `clearCall()` from `keepListeningSwitched(false)`.

**4.3.3 The global keys keep working while the follow-up field is open.**
- Decided: Control-Option-Left and Right still page history, and Up and Down still step the answer's parts, while the field has the keyboard. Plain arrows only move the caret.
- Why: these are Carbon hot keys, so they never reach the field. The user ruled they should keep working.
- If wrong: paging while typing can surprise.
- Reverse: close typing in `pageHistory` (`AskController+History.swift`).

**4.3.4 Only a real screen key press carries a picture.**
- Decided: a typed follow-up or a chip on an answer card never carries a picture. A screen Ask goes into the recap's log and memory as text only, and its question line "Screen: " is dropped in the recap.
- Why: the picture must never be stored. Text from it can reach the recap and a kept chat. The README says so.
- If wrong: a follow-up about the screen cannot see it.
- Reverse: none planned. Ask again with the screen key.

**4.3.5 The recap file holds each Ask's question line, not the heard text.**
- Decided: the Markdown file has the script title, date and time, Summary, Action items and the questions and answers. A spoken Ask's question line is the caller's last line as heard. There is no "Heard" block and no call transcript.
- Why: the privacy text had to be exactly true.
- If wrong: a user may want the transcript in the file.
- Reverse: `RecapFile.markdown`. Update README, Settings and TESTING 12 step 8.

**4.3.6 The call's chat is released at the next Ask, not at the recap.**
- Decided: after End Call, `chats.reset()` runs at the next Ask (with the history clear), not inside `recapFinished`. Settings keeps showing "This call is saved." and the open-later command until then. A new script still resets at once.
- Why: it keeps the command visible when the chat holds its most useful turn.
- If wrong: a stale "saved" line shows between the recap and the next Ask.
- Reverse: call `chats.reset()` in `recapFinished`. Change README and TESTING 12 step 13.

**4.3.7 A chip tap or a typed follow-up on a card sends the keep listening window as a plain Ask.**
- Decided: with keep listening, a press on a chip card or typed answer card is a plain Ask with the 90 s window. It is not a repeat of the earlier chip or typed request.
- Why: this was a Critical bug. `send()` now uses up `request` and `reusesHeard` once it has read them.
- If wrong: a press after "Fact check" may be expected to repeat Fact check.
- Reverse: do not clear them in `send()`. Do not do this. It brings the bug back.

## 5. Deliberately skipped

These minors were left alone on purpose. The reason is given.

1. **Duplicated send setup across the AskController extensions (final review M7).** The "replace the card" sequence (`closeTyping`, `questionCard = false`, `shown`, history stop or open, `recorded`, `event(.show)`) appears in `put(text:)`, `historyKey`, `recapFinished` and `openTyping`. The "keep listening window" pattern (`syncLive()`, set `liveHeard`, `event`, clear `liveHeard`, with its own `reusesHeard` rule) appears in `pressed`, `requestPreset` and `sendTyped`. This duplication caused the Critical bug in 4.3.7. That bug is fixed at the one place every send passes (`send()`). Merging them into one `beginSend(kind:)` is a refactor across five files, so it was skipped at the end of the round. Do it when someone next changes the send path, and add the flow steps first.
2. **A script loaded while a successful recap is running (final review M5).** The old call's recap card shows over the new script and pauses its playback. The new call's history starts with the old recap. This is probably what the user wants to see, so it is a product decision, not a bug. No check covers it. Only the failed-recap case has a step (flow 15g).
3. **A picture is taken for nothing when the screen key ends a listen that heard nothing (screen review M4).** It is dropped and never sent or kept. Avoiding it would delay the capture at the first press for no privacy gain.
4. **A screen key press with no permission while an answer is thinking cancels that answer (screen review M5).** This matches every new press from thinking, so it was accepted.
5. **The orange Screen Recording permission line in Settings updates only on a Settings refresh (screen review M6).** It does not follow the app becoming active. It is cosmetic, and fixing it touches the keep-listening Settings code.
6. **A recap file write error shows only in the pill for 10 s (recap review M8).** A user whose strip is hidden never sees it. Only the file is affected. A hidden strip is the user's choice.
7. **No flow step for quitting during a recap (recap review M8).** The code path is unchanged and correct by reading. It needs the app to terminate. TESTING 12 step 15 covers it by hand.
8. **The type key on an older entry paged to after a recap starts a new call from that old card (recap review M8).** The page hides the chips there, so only Control-Option-T can do it. It was decided in the first recap round. `sendTyped` already refuses on the recap card itself.
9. **A failed or cut-off recap can leave its request in a saved chat (recap review M6).** With `--resume`, Codex `resume` or Antigravity `--conversation`, the 60,000-character recap prompt may stay in the call's chat, and each retry adds another. The README and Settings say "each time you choose it". Undoing what the assistant stored was not attempted.
10. **The open-later command is not written into the recap file (recap review M7).** The file's contents were ruled. The command stays on screen in Settings until the next Ask (see 4.3.6).

## 6. Windows

Windows has none of the Ask additions yet: see `windows_prompt.md` (Parts 5 to 10 cover chips, modes and history, the typed follow-up, recap, screen and keep listening) for the Ask port.
