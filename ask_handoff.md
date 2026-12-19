# Ask: handoff and open questions (12 Dec 2026)

This file is for the next agent working on Cueline Presenter's "Ask during a call" feature, on the Mac or on Windows. Read it first. It has three parts, then an appendix:

1. Where things stand.
2. The user's 6 Dec question and the answer to it, kept exactly as written (history; the "not built yet" parts are built now).
3. The questions, with what is answered and what is still open.

The appendix lists the 15 older hand tests. The new hand tests are in `docs/TESTING.md`.

## 1. Where things stand (12 Dec 2026)

- **Repository:** `https://github.com/Namans12/cueline`, branch `feat/presenter`. On the Mac, the clone lives at `/Users/naman/cueline`. The 12 Dec work is committed locally and not pushed.
- **What the user asked for on 12 Dec, and what is built** (plan: `docs/superpowers/plans/2026-12-12-cueline-chats-and-assistants.md`; per-task reports and rulings: `.superpowers/sdd/2026-12-12-cueline-chats-and-assistants/`):
  - **Pointers and longer answers** (commit `c0a95f8`). Claude's rules now give short spoken answers by default and up to 8 numbered one-line steps when asked for steps or pointers. The card draws real numbered and bulleted lists. A long answer shrinks, then scrolls; it is never cut with "...". Control-Option-Up and Down now step through it a step or sentence at a time and never close it; the card's × or the Pause key closes it (14 Dec). The "I don't have your script" opener is gone from the rules.
  - **Three assistants** (`30de649`, `c1170a0`, `3ed6122`). Ask runs through Claude Code, Codex (the user's ChatGPT login) or Antigravity (the user's Google login). Settings, Ask has an Assistant pop-up and a Check connection button. Faster and Smarter map to a model for each assistant. No API keys.
  - **Chats** (`de9bcdc`, `a4faf55`). The Chat pop-up in Settings lists the 25 most recent chats of the chosen assistant, or "New chat each call". A picked chat is continued; Settings, Continue in, chooses "A copy of the chat" (default: Codex branches it; Claude Code starts a new chat given the picked chat's recent conversation, about the last 12,000 characters, as text, with tool lists and tool steps left out, because a Claude fork replayed them and the model then wrote tool calls out as text; the original is unchanged) or "The chat itself" (`askChatInPlace`: the Asks are added to that chat and kept in it whatever the Save switch; no `--fork-session`, `--no-session-persistence`, `-n` or `--ephemeral`); Antigravity always adds the Asks to the chat itself. "Save calls as chats" keeps each call as one chat. Once a call has a chat, Settings shows "This call is saved." with a Copy button for the command that opens it later. The picked chat stays picked across restarts.
  - **The strip plugin in Codex and Antigravity** (`578a106`). Settings has "Codex plugin" and "Antigravity plugin" rows with an Add button, next to the Claude one. They were added on this Mac, as the user asked. `claude-plugin/README.md` has the by-hand and remove commands.
- **Build and run the Mac app:**
  - Build: `./mac/build.sh`. It writes `mac/build/Cueline.app`.
  - Run: `open mac/build/Cueline.app`.
  - Self-check: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --self-check` (`level=499`, `sharingType=none`, `canBecomeKey=false` at rest, and a `typing:` line showing it is true only while a follow-up is typed).
- **Checks:**
  - `cd mac && swift run PresenterChecks`, which gives 256 ok (205 on 12 Dec; Tasks 0 to 4 and the Task 2 fix round of the 18 Dec round brought it to 256).
  - `for f in tests/*.test.js; do node "$f" || break; done`.
  - Real runs through `CuelinePresenter --ask-check "<question>" [--assistant codex|antigravity] [--save] [--twice] [--chat <id>] [--in-place]`.
- **Windows:** `windows_prompt.md` is the prompt for the Windows agent. It now has a Part 4 that brings the 12 Dec work to Windows.
- **Claude Code's login is expired on this Mac.** Any `claude -p` fails with an "OAuth session expired" message, and Ask through Claude shows "Claude Code is not signed in. Open Terminal, run claude and type /login." The user must run `claude`, then `/login`, once. Until then:
  - Claude's continue-a-chat (`--resume`, in place only; a copy is a new chat from text, see `ClaudeChatExcerpt`), save-a-call (`-n`, the session id from the stream) and chat-folder paths are built and checked through the argument builders and recorded streams, but have never run against a real Claude. The first checks in `docs/TESTING.md` (1, 5, 6) cover them. A Claude copy was run for real on 14 Dec (`--ask-check` with a picked chat): clean answers, no tool-call text. Ask also stops and says so when any assistant writes a tool call out as text (`ToolCallText`, `AskAnswer.stoppedToolCall`).
  - Codex and Antigravity were run for real (new chat, continue, fork, save, open-later commands, recall of a codeword).
- **Codex and Antigravity facts that are easy to forget:**
  - Both run answer-only, as Claude does with `--tools ""`. Codex: `--ignore-user-config --ignore-rules`, `--disable` for shell_tool, unified_exec, code_mode_host, multi_agent(_v2), sleep_tool, apps, browser_use, computer_use, image_generation, view_image, skill_search, tool_suggest, plugins, hooks and goals, and `-c web_search="disabled"` (`Assistant.codexLockdown`). Antigravity: `--settings` with `toolPermission: strict`, the terminal sandbox, and deny rules for command, read_file, write_file, read_url, execute_url, download_url and mcp (`Assistant.antigravitySettings`). Left over: Antigravity's server-side web search and its `schedule` timer cannot be switched off, and its MCP servers may start (every call is denied).
  - Codex always runs with `-m gpt-6-luna`. The user's config default model is refused on a ChatGPT login. It is found through the login shell (`zsh -lic`, because nvm is set up in `~/.zshrc`) or the nvm folders. Answers arrive whole, not word by word. Fork and resume work from another folder.
  - Antigravity has no fork. Continuing a chat adds the Asks to it. It always keeps its chats, so each call uses one conversation whether or not "Save calls as chats" is on, and Check connection makes a short chat. It is slower (about 7 to 16 seconds). Its prompt is a command-line argument, because `agy -p -` does not read stdin.
  - A call's chat is recorded only after a finished answer, never a cut-off or failed one. A call restarts at launch, on a new script, and when the assistant, the picked chat, the save switch or the Continue in choice changes.
  - Open-later commands: Claude `cd '<folder>' && claude --resume <id>` (single quotes, `'` written `'\''`); Codex `codex resume <id>`; Antigravity `agy --conversation <id>`.
  - Codex asks before each strip-plugin tool call in an interactive session. In `codex exec` (no one to ask) it refuses unless `[mcp_servers.cueline]` has `default_tools_approval_mode = "approve"`. The Add button does not edit `~/.codex/config.toml`.
- **Test chats left behind:** the agents made a few short test chats (codewords such as MANGO7, PLUM42, FIG88, LIME55, KIWI31, and "OK" chats) in the user's Codex and Antigravity lists while testing. No real chat was read into a report, changed or deleted.
- **Not verified yet:**
  - Everything in `docs/TESTING.md` by hand, including the real Control-Option scrolling keys (the page was checked in a browser, not with the real keys in the app) and clicking the new pop-ups and Copy button in a live Settings window.
  - A strip call from Codex or Antigravity with Cueline running (only the not-running answer was seen from Codex).
  - The 15 older hand tests and the Bluetooth check (appendix).
- **Known small things:** after Ask stops an assistant that wrote a tool call out as text, a saved or in-place Claude chat may hold no answer for that turn, or may hold the tool-call markup, and the next Ask resumes it (not yet seen with a real in-place run); a cut-off first Ask in "The chat itself" mode is retried with the earlier Asks sent again, so the picked chat can get them twice; the down-arrow "more" mark can overlap the last words of a scrolling answer; a picked chat that was deleted shows the assistant's own error; the Chat list is read when Settings opens; Antigravity's own check chat cannot be hidden from its list. File map since the 18 Dec split: `AskController.swift` (the class, stored state, init) plus `AskController+Flow`, `+Listen`, `+Run`, `+Card`, `+Page`, `+Request`, `+History`, `+Type` and `+Recap` extensions; the page's Ask wiring is in `mac/web/strip-ask.js` (`P.createAskWiring`, and `P.ASK_ACTS`, the Ask click whitelist), loaded after `ask.js` and before `strip.js`; the Ask page tests are `tests/presenter-ask*.test.js`.

### 18 Dec 2026: the Ask features round (plan and reports in `.superpowers/sdd/2026-12-18-ask-features/`)

- **Task 0** split `AskController.swift` into `AskController+*.swift`, moved the page's Ask wiring into `mac/web/strip-ask.js` and split the Ask page tests into `tests/presenter-ask*.test.js`. No behaviour change.
- **Task 1: one-tap prompt chips** (ruling R1). Four chips ("What should I say?", "Follow-ups", "Fact check", "Sum up") sit in one scrolling line at the bottom of the listening card and the answer card.
  - A chip while listening stops and sends now; on an answer card it sends a new Ask on the last heard words plus memory, with no new listening. With nothing heard and nothing remembered it ends in the error card "Nothing heard yet. Press Ask and let the caller speak first."
  - New: `PresenterCore/AskPresets.swift` (`AskPreset`, and `AskRequest`, which later tasks extend with a typed case), `AskPrompt.user(... request:)` (an "Asked for:" line after the call text, plus a "Heard earlier in this call" block), one added rule sentence, `AskExchange.heard` and the 8,000-character heard cap in `AskMemory`, `AskFlow`'s `requested` event, `AskController+Request.swift`, and the page's `renderChips`, `presetOf` and `fitCard` chip-row allowance.
  - The page shows chips only when the app's Ask `configure` has `presets: true`; the new message `{type: 'askPreset', preset}` is in both whitelists (`AppDelegate.handle` and `P.ASK_ACTS`). A card with no question (the plugin's) never gets chips.
  - Memory now also keeps the heard words (in memory only, capped), and `scriptLoaded` clears the last heard text. The README says so.
  - Checks: PresenterChecks 223 ok (13 new, in `AskPresetChecks.swift`); `node --test tests/*.test.js` 17 files pass (`presenter-ask-chips.test.js` is new); the flow check has steps 12, 12b and 12c and says "all ok". Hand test: `docs/TESTING.md` section 9. Windows: `windows_prompt.md` Part 5.
  - Not done by hand yet: the chip row and its sideways scrolling in the real strip at the smallest size, and a real chip Ask with each assistant.
- **Task 2: modes, "My instructions" and call history** (ruling R2).
  - Modes: `PresenterCore/AskMode.swift` (General, Sales, Demo, Interview, Support, each with one plain sentence) and `AskPrompt.rules(mode:custom:)`: exactly `AskPrompt.rules` for General with no text, else the rules plus "Mode: ..." and "The presenter's own instructions: ..." (trimmed, at most 1,000 characters) and a closing sentence that says the tool, no-invented-facts and plain-format rules still apply. `AssistantRunner.ask(... rules:)` uses it in both `stdinText` and `arguments`; `AskController.start` passes it per Ask. Settings has `askMode` and `askInstructions` (all three Codable places, old-JSON check; text over 1,000 characters is cut on load). Settings, Ask has the Mode pop-up and the My instructions box with a live count (`SettingsMode.swift`).
  - History: `PresenterCore/AskHistory.swift` keeps the last 20 answered Asks (question line, answer, time) with a paging index. It is separate from `AskMemory` (which feeds the prompt, 5 exchanges). It is cleared in `scriptLoaded`. `AskController+History.swift` has `answerCard()`, `pageHistory(_:)` and `historyKey()`. Showing an old entry only changes the card: nothing is sent or recorded.
  - Page: the app sends `history: {index, count}` with an answer (a whole answer, or an old one by paging). The pager `‹ 2/5 ›` draws only with 2 or more entries and a valid `history`. Left and Right (the page's `slower` and `faster`) post `askOlder` or `askNewer` instead of changing pace while an answer card is up, but only when the app's `configure` says `history: true`; with no card they change pace as before. The pager's arrows are the acts `askOlder` and `askNewer`, and the same two are the messages the page posts (in `P.ASK_ACTS` and in `AppDelegate.handle`). Chips are hidden on an older entry, because they would use the latest heard words.
  - Hotkey: `Action.history` is appended at the end (ids unchanged), default `ctrl+opt+r`, label "Show last answer", Ask-only (`Action.needsAsk`, used by `offered(askAvailable:)`). It opens the newest answer when no card is up (also over an error or plugin card), pages one older when an answer card is up, and does nothing with no history or while Ask listens, thinks or an answer is still arriving.
  - Checks: PresenterChecks 234 ok (11 new, in `AskModeChecks.swift`; one old check in `AskChecks.swift` now expects two Ask-only keys); `node --test tests/*.test.js` 18 files pass (`presenter-ask-history.test.js` is new); the flow check has steps 13, 13b, 13c and 13d and says "all ok". Hand test: `docs/TESTING.md` section 10. Windows: `windows_prompt.md` Part 6.
  - Not done by hand yet: the pager's look next to the × in the real strip (and at the smallest height), the real Control-Option-Left and Right keys in the app, and a real Ask with a mode set for each assistant.
  - Fix round 1 (Task 2): a paged-to answer opens at its top (`data-h` on the card, reset in `fitCard`); a new script turns a paged card into a plain card at once; the pace keys page only under a finished answer with 2 or more answers in the call; a key combo another action already has makes the later action give way, and Settings, Keys says "Same key as ..."; control characters (not new line or tab) are dropped from My instructions; the flow check asserts the runner got the mode's rules (`AssistantRunner.lastRules`); the My instructions box cuts a paste at 1,000 through `insertText` (undo works, input methods are left alone) and saves after a short pause. PresenterChecks 243 ok, node 19 files, flow check all ok.

- **Task 3: typed follow-up** (ruling R3). The strip now takes the keyboard, but only while a follow-up is typed.
  - AppKit: `StripPanel.allowsTyping` (false by default) is what `canBecomeKey` returns; `cancelOperation` and `performClose` do nothing. `StripController+Typing.swift`: `beginTyping()` sets the flag, `makeKey()`, `makeFirstResponder(webView)` (false when the strip is hidden); `endTyping()` clears the flag and, if the panel is still key, orders it out and straight back in, which gives key back to the window of the app that stayed active (Cueline is never activated, and `resignKey()` is not called because it does not move key status). `StripWebView.typingBox` (the field's frame, from the page's `askTypeBox`) lets a press inside the field reach WebKit; every other press goes through `clickAt` as before. `AppDelegate.windowDidResignKey` closes typing when the user clicks into another app; Show or hide closes it before hiding.
  - Core: `AskRequest.typed(String)` with `typedQuestion(_:)` (one line, trimmed, at most 500 characters, nil when empty), `label` (cut to 80 characters with an ellipsis for the card), `remembered` (memory keeps all of it) and `instruction` (the prompt's "Asked for:" line is the typed text). `AskFlow` events `typeCard` (a card that holds only the field, pausing like any card) and `typed` (a new Ask from a card, `[.cancelAnswer, .send]`).
  - App: `AskController+Type.swift` (`openTyping`, `sendTyped`, `closeTyping`, `typingActivity`, `typingTick` with the 30 s idle limit on Ask's one-second clock). Typing closes whenever the flow leaves the answer card (send, Ask press, close, page restart), on a plugin card, on a new script and on Show last answer over the field's own card. `pageConfig` adds `typing: true`; the answer state adds `input: true` while the field is open, and the field's own card is `{state: 'answer', typeCard: true, input}`. Hotkey `Action.type`, default `ctrl+opt+t`, "Type a follow-up", appended last, Ask-only.
  - Page: `ask.js` `renderTypeBox` (keyed `askin`, maxlength 500, placeholder "Type a follow-up", or "Type a question" on the "Ask a question" card) in place of the chip row, and a "Type" chip first in the row (`askType`). `strip-ask.js` `typeKey` (Return posts `askTyped` with the trimmed text, Escape `askTypeClose`, other keys `askTypeActivity` at most once a second, Tab stopped) and `box` (posts `askTypeBox` when the field's frame changes). `strip.html` focuses the field when it is drawn and sends its keydown events (not while an input method composes). All five new types are in `P.ASK_ACTS` and `AppDelegate.handle`.
  - Docs: the "never takes focus" promise now says "except while you type a follow-up" in both READMEs and the two specs; `--self-check` prints the typing line.
  - Checks: PresenterChecks 241 ok (6 new, in `AskTypeChecks.swift`; the two older key checks now allow keys after `.history`); `node --test tests/*.test.js` 19 files pass (`presenter-ask-type.test.js` is new); the flow check has steps 14 to 14e and says "all ok". Hand test: `docs/TESTING.md` section 11, which holds the focus checks no agent can run. Windows: `windows_prompt.md` Part 7.
  - Not done by hand yet: all of the focus behaviour (the caret in the real non-activating panel, Command-V, key going back after Escape and Return, Keynote and Zoom full screen, the field absent from a share).
  - Fix round 1 (Task 3): an input method's Return or Escape (`isComposing`, or `keyCode` 229, which WebKit sends for the Return that picks a conversion) never sends or closes; a question typed on the field-only card from idle sends no heard words (the prompt says `AskPrompt.nothingNew`), while one typed on an answer card still sends the last words heard; the page draws the field whenever the app says `input`, with or without a question line; hiding the strip with the field open only orders it out (`endTyping(hiding:)`), so it does not blink back first; a new script closing the field-only card leaves playback paused (`event(_:resume:)`); `input` and `compositionupdate` count as activity, on the same throttle; the field's frame is clamped inside the strip's resize edges and the edges and grip are tested first. PresenterChecks 256 ok, node 20 files, flow check all ok. TESTING section 11 gained steps 16 (blink), 17 (Japanese input) and 18 (Settings left open).

- **Task 4: recap at call end** (ruling R4, with the user's rulings on its open points).
  - Menu: the status menu has "End Call and Write Recap" under Ask Hears (`StatusMenu.Hooks.canEndCall`, `recapWriting`, `endCall`). It is disabled (no action) when the call's log is empty, and reads "Writing Recap…" and is disabled while a recap runs. Task 6 should also enable it for transcript: change `AskController.canEndCall` (in `AskController+Recap.swift`).
  - Core: `CallLog.swift` (every answered Ask with its full heard text, the question memory keeps, the answer and the time; 60,000 characters, oldest out, one oversized Ask loses the start of its heard words). `RecapPrompt.swift`: `rules` (plain "Summary" and "Action items" lines, no dashes, complete for General), `rules(mode:custom:)` (the same Mode and My instructions paragraphs Ask adds, through `AskPrompt.additions`, but never Ask's own length rules), `user(log:title:transcript:)` (`transcript` is for Task 6), `plan(for:)` (continue the call's own saved chat, else a plain unsaved chat; never a fork, never a picked chat's text, never a name). `RecapFile.swift`: `name(date:title:timeZone:exists:)` (`Cueline recap 2026-12-18 14.05 <title>.md`, a safe short title, " 2", " 3" when taken), `split` (the two sections), `markdown` (title, date and time, Summary, Action items, questions and answers; never the heard text) and `write` (the folder must exist; O_EXCL, mode 0600, never overwrites). `AskHistoryEntry.recap` marks the recap's entry. `PresenterSettings.askRecapFolder` (nil by default; all three Codable places).
  - Runner: `AssistantRunner.ask(... timeout:)` and `Assistant.arguments(... timeout:)` (Antigravity's `--print-timeout`); `AskRun.timeoutSeconds` is used for the stop and for the failure's "No answer in N s"; `AntigravityStream(timeout:)` names the limit it ran with. The recap runs on `AskController.recapRunner`, a second `AssistantRunner`, with the user's model and 120 s.
  - App: `AskController+Recap.swift` (`endCall`, `recapping`, `canEndCall`). `endCall` cancels a listening or thinking Ask, replaces any card (and closes an open follow-up field) with the card "Writing recap…", takes `chats.begin()` before anything resets, and runs the recap. On success: the call resets (memory, call log, last heard words, chats), the recap goes into history labelled "Recap" and shows as an answer card with `recap: true`, and the file is written if a folder is set (off the main actor; the pill says "Recap saved." or why not). History is kept to page through until the next call's first Ask clears it (`callEnded`, in `send()`). On failure: a plain card says why and the call is kept, so End Call can be chosen again; a cut-off recap counts as a failure. While a recap runs, the Ask key and pill, the typed-follow-up key, the history key and the plugin's `show_on_strip` are refused. Chips and the Type chip are hidden on the recap card (`recap: true` in the card state, `ask.js renderChips`), and the typed-follow-up key does nothing on it.
  - Settings: "Save recaps to" (a folder chooser, Clear, None by default) in `SettingsRecap.swift`, and `sentNote` now says that End Call sends the call's questions, answers and heard words once. The README's privacy paragraph says the same.
  - No new page message: End Call is a menu item, so `AppDelegate.handle` and `P.ASK_ACTS` are unchanged.
  - Checks: PresenterChecks 256 ok (13 new, in `RecapChecks.swift`); `node --test tests/*.test.js` 20 files pass (`presenter-ask-recap.test.js` is new); the flow check has steps 15 to 15e (it makes its own recap stand-in in the temporary folder, `RecapStandIn`, and says "all ok"). Hand test: `docs/TESTING.md` section 12. Windows: `windows_prompt.md` Part 8.
  - Not done by hand yet: a real recap with each assistant, the menu item in the real menu bar, the folder chooser in the real Settings window, a recap into a saved chat that is then opened with `claude --resume`, and the time a long call's recap takes.

## 2. The user's 6 Dec question and the answer, exactly as written (history)

### The user asked

> Yes, rebuild. Also, some of the things that I wanted is, can you share me the details of which Claude code it's connected to, and whether me asking any questions or anything, it's storing them in a chat so I can continue with them in Claude code or not. And if it can pick up from an existing chart, so if I have done a chart somewhere in Claude code and I want that chart's information or history, so that whenever I ask questions, it refers to that and it has all the history so it can answer questions accordingly. So, are all these things done and everything? Don't start anything, just give me answers to that so then I can eventually have it picked up accordingly whenever I want. And also, if you can do check whether everything has been pushed properly to branch and everything is done after you're done with your rebuilding and everything. So I have the rebuilding application and all those things, and a prompt for Windows with all the things from previous and now. So the Windows app can also pick it up and start with this accordingly. And also, one of the things I noticed is that when I asked it to give information, it's just giving a limited lines for any question, and when I asked it to give me that steps in pointers, it was not able to do that. So can you look into that also, and check for the formatting? If, let's say, ask something and if I want those things in pointers, let's say steps to open some particular thing in cloud, or just having fast information at my fingertips. Let's say I want to check the management access for Azure resource groups. So, I just speak and it listens and gives me answers and pointers and all. So, accordingly, if those things can be done, just check into it if it's doing it. And if not, what's the proposed solution for that? Don't start with any development. I just need you to do the rebuilding and that. And then eventually just get it handled accordingly.

### The answer (6 Dec)

Since then, pointers, chats, Codex and Antigravity are built (section 1). What this answer says is "not built yet" is built now; the rest is kept as it was.

(The repo then lived at `/Users/naman/Documents/ChatGPT/cueline`. It has since moved to `/Users/naman/cueline`.)

The app is rebuilt and running, and everything is pushed. Answer formatting and chat history are not built yet; what each would take is below. I haven't started on either.

**Rebuild and checks**
- **Rebuilt and relaunched:** the self-check confirms the strip and Settings are hidden from screen share, and the app and its plugin helper are signed correctly.
- **Real Ask:** an Ask through your Claude Code started answering in about 1 second and finished in about 2 seconds.
- **Plugin round trip:** Claude Code read the strip's status from the running app and put a test card on your strip. The card says "Plugin check: hello from Claude Code"; just close it.
- **Pushed:** `feat/presenter` on GitHub matches your Mac exactly, ending at `441228d`.

**Which Claude Code it uses:** your own install at `~/.local/bin/claude`, version 2.1.292, signed in as you. Faster uses the Haiku model and Smarter uses Sonnet. Settings → Connect to Claude shows the version.

**Are your Asks saved as chats?** No. Cueline runs Claude Code with a flag that tells it not to save the session, so nothing shows up in Claude Code's history and you can't continue it there. Within one session of the app, follow-up questions see the last 5 questions and answers. That memory is cleared when you quit or load a new script.

**Can it start from an existing Claude Code chat?** No, that isn't built. Claude Code does support it:
- **Continue an existing chat:** in Settings, you'd pick one of your Claude Code chats. Each Ask would then run as a copy of that chat (for Claude Code, a new chat given the picked chat's recent conversation as text), so it sees the recent history and your original chat stays unchanged.
- **Save Asks as a chat:** a "Save this call as a chat" switch would name each call's chat (for example "Cueline call, 6 Dec"), so you can open it later with `claude --resume`.
- **Things to check first:** a long chat makes the first word slower and uses more of your Claude usage. Chats are also tied to the folder they started in, so continuing one from another project needs a quick test.

**Pointers and short answers:** I reproduced what you saw. Asked for Azure resource-group access "as pointers", it gave one paragraph and spent its first sentence saying it had no script. There are three causes:
1. **The instructions to Claude** say "at most 3 short sentences… no lists, no headings and no formatting". I wrote it that way so answers were easy to read aloud, but it rules out steps.
2. **The answer card** shows plain text only. A list would show as one run-on block.
3. **The strip has a fixed height.** A long answer shrinks, then gets cut off with "…".

Here's what I'd do:
- **Change the instructions to Claude:** short spoken answers by default. When you ask for steps or pointers, or ask how to do something, it would give up to about 8 numbered steps, one line each. It would also drop the "I don't have your script" opener.
- **Show real lists on the card:** numbered steps and bullets would be drawn as a proper list.
- **No more "…":** while an answer is up, your existing back-a-line and forward-a-line keys (Control-Option-Up and Down) would scroll it.
- **Optionally, an answer style setting:** Spoken, Pointers or Auto.

**Windows prompt:** it's in [windows_prompt.md](windows_prompt.md), committed and pushed. Paste everything below its line into Claude Code on the Windows PC. It tells the Windows agent to:
1. bring over the three Mac changes made after Windows 0.1.0 (Settings dropdowns hidden from share, the Paper and Glass pill, the Glass fade);
2. build Ask Claude to match the Mac, file by file;
3. build the Claude Code plugin.

It also says to include formatting and chat history if those land on the Mac first.

**Still waiting on you:**
- the 15 hand tests on this new build;
- the extra Bluetooth check: with Follow my voice on, the mic icon and your Buds, do two Asks in a row and check that voice following picks up again;
- your yes for the plugin Install.

The plugin is already proven working with the app; Install just makes it permanent in your Claude Code.

## 3. Questions: what is answered and what is open

Questions 1 to 6 and 10 were answered by the user's 12 Dec request (they asked for pointers, chat continuing, saved calls, Codex and Antigravity, and the plugin in all three) or by the rulings in the 12 Dec ledger. They are listed so nobody asks them again. Questions 7, 8 and 9 are still open. Ask the open ones one at a time. Recommendations are marked; the user decides.

### Answered

1. **Pointers and longer answers: build this first?** Yes. Built (section 1).
2. **Answer style.** Default taken: Auto. Claude picks spoken or pointers from the question. There is no Spoken, Pointers or Auto setting.
3. **How many lines may an answer use?** Default taken: about 8 steps, and a longer answer scrolls. Smarter and Faster use the same limits.
4. **Chat history: which one?** Both, as the user asked on 12 Dec: pick an existing chat (a copy of it for Claude Code (as text) and Codex (a fork) by default, or the chat itself if the user picks "The chat itself" in Continue in; always the chat itself for Antigravity) and save each call as a chat. Both are off by default, which keeps today's behaviour (the last 5 exchanges in memory, nothing saved). Settings tells the user that a long chat makes the first word slower and uses more of their plan, and that Antigravity always keeps its chats.
5. **Where does the picker live?** Default taken: a list of the 25 most recent chats in Settings, Ask, and the chosen chat stays chosen across restarts.
6. **Plugin install.** Claude Code: already installed on this Mac (`cueline@cueline` 0.1.0, user scope). Codex and Antigravity: added on this Mac because the user asked for the connection. To undo: `codex mcp remove cueline`, `agy mcp remove cueline`, and for Claude `claude plugin uninstall cueline@cueline` then `claude plugin marketplace remove cueline`.
10. **Windows.** The Mac has pointers, chats and assistants first, so `windows_prompt.md` Part 4 brings them over in one go. Has the Windows agent been given the prompt? That is the only open part.

### Still open

7. **Old test file in git history:** the first commit (`d6b4c48`) on the public branch contains a test file with the user's Claude Code skill and plugin names, session ids and org overage setting. It holds no passwords, tokens, email or real paths. The current version is trimmed.
   - (Recommended) Leave the history alone.
   - Rewrite the history and force-push to scrub it.

8. **Hand tests:** has the user run the new checks in `docs/TESTING.md`, the 15 older hand tests and the Bluetooth check on the latest build? If not, offer to walk through them one at a time. Start with check 1 of `docs/TESTING.md` (sign Claude Code back in). The 15 older tests are in the appendix.

   Bluetooth check: Follow my voice on, the mic icon and the Buds, two Asks in a row, then check that voice following picks up again.

9. **Merge:** when the hand tests pass, should `feat/presenter` be merged into `main`? At merge time, change the marketplace source from `Namans12/cueline#feat/presenter` to `Namans12/cueline` in five lines across four files:
   - `mac/Sources/PresenterCore/PluginInstall.swift`;
   - two lines in `mac/Sources/PresenterChecks/PluginInstallChecks.swift`;
   - `mac/README.md`;
   - `claude-plugin/README.md`, also removing its merge note.

   Then rerun PresenterChecks. Also grep the repo for `feat/presenter`.

## Appendix: the 15 older hand tests, in full

The newer checks (pointers, chats, Codex, Antigravity and the plugin in all three) are in `docs/TESTING.md`.

Do these with the latest build (`./mac/build.sh`, then open it). Keep the strip on a script.

1. Real Teams call, speakers: join a call with a second person on your Mac, speakers on, mic icon chosen (the default, "caller and me"). Press Ask (the pill, or Control-Option-A) once: a listening card appears. Have them ask a question about your script, then press Ask again to send (or wait: it sends by itself after 60 s). The card should then show the question line and a streamed answer within a few seconds.
2. Same call with headphones (wired or Bluetooth): ask again (press Ask, have them speak, press Ask again to send). The answer should still come, and the call should sound the same to you and to them. Plugging in or connecting the headphones mid-call should not crash the app.
3. Switch to the caller icon (the other hearing pill): press Ask, have them speak, press Ask again to send. Only the caller's words appear in the question. The microphone indicator should not light for Ask. Switching to the caller icon while it is listening should close the mic at once.
4. Check the first-run permissions: macOS may ask for the microphone and System Audio Recording once each. Allow them. After a rebuild macOS asks again (a known ad hoc signing limit).
5. Hidden from capture: start a screen share (Teams, or QuickTime screen recording) and press Ask. The pills, listening card, answer card and the Settings Ask section must not appear in the shared screen or the recording, and the strip must never take focus from the app you are in, except while you type a follow-up (see `docs/TESTING.md` section 11).
6. Cancel by holding: press Ask to start listening, then hold the Ask key for about 1 s while it is listening. The card should vanish and nothing is sent. (From idle, a long hold just starts listening, and holding while the answer is being fetched does not cancel.) The Cancel link on the card also cancels. A quick press should still start or send as usual.
7. No words: press Ask in a silent room and wait about 10 s: the listening card should say "Nothing from the call yet". Then press Ask a second time with still nothing heard: nothing is sent, and the word "Nothing heard" shows briefly in the Ask pill on the strip (not on a card).
8. Follow-ups: ask a question (press Ask, speak or have them speak, press Ask again to send), then a short follow-up that only makes sense with the first ("and when is that?"). The answer should use the first exchange. Quit and reopen: that memory is gone.
9. General question: press Ask, say or have them say something your script does not cover ("what is the full form of NASA"), and press Ask again to send. You should get an answer, possibly starting "Not in your script:", and never invented facts about your own company.
10. Faster and Smarter: in Settings, Ask section, switch the model, then ask the same question under each (press, speak, press again). Faster should answer quicker; Smarter should still work.
11. Claude Code signed out: sign out in Claude Code (or run `claude /logout`), press Ask. The card should say Claude Code is not signed in, and to open Terminal, run claude and type /login. Sign in again and ask once more to confirm recovery.
12. Wi-Fi off: turn Wi-Fi off, press Ask. You should see a plain error card (no crash), and the strip must keep scrolling and following your voice as before. Turn Wi-Fi on and Ask works again.
13. Pace and voice: with steady pace paused, press Ask and close the card. The strip should still be paused. With Follow my voice on, it should resume after the card closes.
14. The plugin from Claude Code: in Settings, press Install for the Claude Code plugin (or run the command in `claude-plugin/README.md` yourself; it uses the `feat/presenter` branch until merged). In Claude Code, ask it to use the cueline tools while the app is running: show a short text on the strip, load a small markdown script, and report the strip status. The text should appear as a card on the strip, the script should replace the current one, and the status should name the script and line. With the app quit, it should say Cueline is not running. (There is no tool to read the script back.) The same check for Codex and Antigravity is in `docs/TESTING.md`.
15. Older macOS (if you have access): on macOS 14 or 15 the Ask and hearing pills and the Ask Settings section should be absent, with Settings saying "Ask needs macOS 26 or later", and the strip should work as before.

