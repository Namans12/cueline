# Prompt for the Windows agent: catch up with the Mac, then build Ask and the plugin

Paste everything below the line into Claude Code on the Windows PC, opened in your clone of `https://github.com/Namans12/cueline`.

---

You are the agent who builds and maintains the Windows version of Cueline Presenter, in `windows/`. Version 0.1.0 shipped on 1 Dec 2026: it was built from `windows_handoff.md`, verified in `windows/VERIFY.md` and published on the GitHub release `presenter-v0.1.0`. On 21 Dec 2026 all of `feat/presenter` was merged into `main` and released as `presenter-v0.2.0`. The Windows 0.2.0 download there is the same Windows app with the strip page's newer files (built by the `Windows downloads` workflow); it has no Ask yet. Work from `main` now. Since 0.1.0 the Mac app has gained a lot: three small changes, Ask Claude, the plugin, and (on 12 Dec 2026) steps and pointers, Codex and Antigravity as assistants, continuing and saving chats, and the plugin in Codex and Antigravity. This job brings Windows level with the Mac. Parts 1 to 3 are the older work. Part 4 is the 12 Dec work. Parts 5 to 10 are the six Ask features the Mac gained from 18 to 20 Dec 2026 (prompt chips, modes and history, typed follow-up, recap, ask about my screen, keep listening). Build Parts 2 and 3 with Parts 4 to 10 in mind, so Claude Code is just one of three assistants from the start and the Ask card is built once with room for chips, history, the typed field and the live dots.

## Get set up

1. Run `git fetch origin && git checkout main && git pull`, then `git checkout -b feat/windows-ask`.
2. Read these, in this order:
   - `windows_handoff.md`: the original brief. Sections 1 to 6 still hold: the rules, the stack, the strip, capture hiding, and the verify standard. Section 7 is the outline of this job.
   - `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md`: the Ask Claude design. Its "Spike results", "Remember this call" and "As built" sections at the end say what the Mac actually does. Where they differ from the earlier text, they win.
   - `docs/superpowers/plans/2026-12-05-cueline-ask-claude.md`: how the Mac built it, task by task. Use it as the order of work.
   - `fixes.md`: the Mac's known issues, open findings and the decisions made for the six Ask features. Do not copy a known Mac bug into Windows; where a decision is listed, match it.
   - `mac/README.md`: the "Ask" and "Plugin for Claude Code, Codex and Antigravity" sections, as the user sees them. Also `docs/TESTING.md` (the Mac hand tests, to mirror in `windows/VERIFY.md`), `ask_handoff.md`, and the "As built, 12 Dec 2026" section at the end of the design spec.
3. Check what is on this PC before you install anything: the .NET SDK, Vosk models, Claude Code (`claude --version`), and Node. Ask the user before any download.

## Part 1: Mac changes since 0.1.0 (small, do these first)

Run `git log --oneline e1339ea..d46316b -- mac/`. Port the native side of:

- `984aa01`: Settings dropdowns hidden from screen share. On Windows, every popup or dropdown list window Settings opens must also get `WDA_EXCLUDEFROMCAPTURE`. The see-through looks are clearer too.
- `182971d`: the strip's look pill switches Paper and Glass. The page sends a new message, so handle it natively and keep Settings in step. Settings says "Paper", and its dropdowns open downward.
- `b8d7466`: Glass fades evenly with its opacity. This is mostly page CSS; check that it looks right in WebView2.

`mac/web/` is shared, so the page side arrives on its own. Read each commit's Swift diff for the native side. Then run all Node tests and `windows/build.ps1`. Add a line for each change to `windows/VERIFY.md`.

## Part 2: Ask Claude during a call (Phase 1)

What the user gets:
- They press Ask (Ctrl+Alt+A, or the Ask pill on the strip).
- The app listens to the call, and also to the microphone if the mic icon is chosen.
- They press Ask again, and the heard words plus the script lines 10 above and 10 below the current line go to the user's own Claude Code.
- The answer streams onto the strip.

Copy the Mac's behaviour exactly. Port each file in the table, with its checks, into `Cueline.Core` and `Cueline.Checks`, TDD first:

| Mac file (`mac/Sources/PresenterCore/`) | What it holds |
|---|---|
| `AskFlow.swift` | The state machine: press on key up; a hold of 0.8 s or more while listening cancels; 60 s listen limit; a 10 s "Nothing from the call yet" note; 30 s answer limit |
| `AskSession.swift` | `AskPlayback` (pause and resume are never a toggle; a paused strip stays paused), `AskAnswer` (question ids drop stale events), `AskKeyGate` (no key auto-repeat), memory of the last 5 exchanges, kept in memory only |
| `AskTranscript.swift` | The Them and Me turns: a new turn needs non-echo words from the other speaker and 0.8 s since this speaker's last new words; splits snap to word boundaries; echo test is 2 s either side with a 60% word match |
| `AskPrompt.swift` | The exact rules text and prompt layout, including "Earlier in this call:" |
| `ClaudeStream.swift` | stream-json parsing; `message_stop` means done |
| `ClaudeLaunch.swift` | The exact flags, the child environment (drop `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, `CLAUDE_CODE_USE_BEDROCK`, `CLAUDE_CODE_USE_VERTEX`), and the exit-code messages |
| `Settings.swift`, `KeyCombo.swift` | `askHearing` (default caller and me), `askModel` (default "haiku": Faster is haiku, Smarter is sonnet), `Action.ask`, `Action.offered` |

The native side:

- **Call audio:** use WASAPI process loopback that excludes Cueline's own process tree (`ActivateAudioInterfaceAsync` with `PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE`, Windows 10 2004 or later). This carries the other people on the call through headphones or speakers. Fall back to plain loopback of the default output device only if process loopback is unavailable, and say so in your report.
- **Speech:** run Vosk, which the app already uses for Follow my voice, on two streams: the loopback is "Them" and the microphone is "Me". Never open the microphone when the caller icon is chosen. Switching to the caller icon while listening closes the microphone at once and drops what it heard. Pause Follow my voice while Ask listens, and resume it afterwards. Restart cleanly when the audio device changes; on the Mac that was a crash with Bluetooth earbuds.
- **Claude Code:**
  - Find `claude.exe` (or `claude.cmd`) the way `A/AssistantRunner.swift` finds `claude` (and `A/AssistantProcess.swift` runs it).
  - Run it with the same flags as `ClaudeLaunch.swift`. Send the prompt on stdin.
  - Use the working folder `%LOCALAPPDATA%\Cueline\ask`, empty and readable only by the user.
  - On cancel, timeout or quit, kill the whole process tree (use a Job Object). A process that exits early fails at once, with the mapped message.
- **The page:** it already has the pills and cards (`mac/web/ask.js`). They show only when `configure` sends `ask: { available: true, hearing }`. The messages from the page are `askPress`, `hearSwitch`, `askCancel`, `askClose` and `askContext`. To the page, call `ask` (`state`, `note`, `question`, `answer`) and `askContext`. Mirror `AskController.swift` for the order of events.
- **Settings:** add an Ask section like `SettingsAsk.swift`, with:
  - Check connection (shows "Connected (Claude Code x.y.z)" or a plain reason; Part 4 adds the Assistant pop-up and renames the section Ask);
  - Hears (Caller only, or Caller and me);
  - Answers (Faster or Smarter);
  - the privacy line;
  - and the Ask key row, which is changeable like the others.
- **Hidden from capture:** the cards are part of the strip, so they keep its display affinity. Check this in a recording.

## Part 3: The Claude Code plugin (Phase 2)

- **Helper:** port `mac/Sources/CueMCP/main.swift` and `PresenterCore/MCPServer.swift` to a small `cueline-mcp.exe`. It is a stdio JSON-RPC MCP server with three tools: `show_on_strip`, `load_script` and `strip_status`.
- **Install the helper:** the app copies the helper to `%LOCALAPPDATA%\Cueline\cueline-mcp.exe` at launch. Write it to a temp file first, then move it into place.
- **App side:** port `PluginSocket.swift` and `SocketIO.swift`. Use a named pipe, or an AF_UNIX socket under `%LOCALAPPDATA%\Cueline`, readable only by the current user. Check the peer is the same user, cap requests at 1 MB, and use one line in and one line out.
- **The plugin file is shared with the Mac.** `claude-plugin/.mcp.json` points at `${HOME}/Library/Application Support/Cueline/cueline-mcp`. Find a form that works on both, for example a launcher both platforms can run, or a path Claude Code expands on each. Prove it with `claude plugin validate` and `claude -p --plugin-dir claude-plugin`. Ask the user before you change the Mac's plugin files, and keep the Mac working.
- **Settings:** add the "Claude plugin" row with an Install button, porting `PluginInstall.swift` and `PluginInstaller.swift`. The marketplace source is one constant. Use the same source as the Mac's constant in `PluginInstall.swift`.
- **Do not install the plugin into the user's real Claude Code without asking.** Test the install in a scratch `CLAUDE_CONFIG_DIR`. Part 4 adds the Codex and Antigravity rows.

## Part 4: Steps and pointers, assistants, chats and the plugin rows (12 Dec 2026)

The Mac now has these. Bring each to Windows, TDD first, in `Cueline.Core` and `Cueline.Checks`. Read the Mac file and its checks in `mac/Sources/PresenterChecks/` before writing the Windows one, and keep the same behaviour and the same user-facing words. The user's own Mac hand tests are in `docs/TESTING.md`; write the Windows ones into `windows/VERIFY.md`. Do not paste the content of the user's real chats into any report or commit. Do not delete or edit the user's real chats. Run real assistants from an empty scratch folder with a clean environment.

**Shared page, already done: do not rebuild.** `mac/web/ask.js` (the `formatAnswer` list drawing and the scroll helpers), `mac/web/strip.js` (the back and forward keys step through an answer; the pause key closes the card) and `mac/web/strip.css` are shared. The page draws steps and bullets, lights the step the keys are on, scrolls a long answer to keep it in view, and closes the card only from its × or the pause key, with nothing more for the native side to send. Check it looks right in WebView2, and that the back-a-line and forward-a-line keys reach the page while an answer card is up.

**Port these Mac files** (`P` = `mac/Sources/PresenterCore/`, `A` = `mac/Sources/CuelinePresenter/`):

| Mac file | What it holds | Windows notes |
|---|---|---|
| `P/AskPrompt.swift` | The new rules text: 3 short spoken sentences by default, at most 8 numbered one-line steps when asked for steps, pointers or how to do something, no headings, bold, tables or code blocks | Copy the text exactly. The Mac check pins phrases of it. |
| `P/Assistant.swift` | `Assistant` (Claude Code, Codex (ChatGPT), Antigravity (Gemini)): display and short names, binary names, time limits 30, 45 and 60 s, the Faster and Smarter model mapping, argument builders, the child environment (also drop `OPENAI_API_KEY`, `OPENAI_BASE_URL`, `GEMINI_API_KEY`, `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`), the stdin text | Binary names on Windows: `claude.exe` or `claude.cmd`, `codex.cmd` or `codex.exe` (a global npm install gives `%APPDATA%\npm\codex.cmd`), `agy.exe` or `agy.cmd`. Look in the usual folders, then on PATH (`where`), and put the found binary's own folder first on PATH (Codex from npm or nvm needs `node` beside it). Pass every flag as its own argument. Do not go through `cmd /c` with string-joined text. Codex and Antigravity run answer-only, with their tools off and without the user's MCP servers: copy `Assistant.codexLockdown` and `Assistant.antigravitySettings` exactly (the settings JSON is one argument, so mind Windows quoting) and check on Windows that a question about files or the strip tools is refused. |
| `P/ChatPlan.swift`, `P/CallChats.swift` | `ChatRef`, `ChatPlan.make` (continue, fork, save, name, folder, include earlier Asks, `excerptOf`), `ClaudeChatExcerpt` (the picked Claude chat's recent conversation as text) and `ToolCallText` (a tool call written out as text never reaches the card), `openLaterCommand`, and which chat the call keeps and when | Pure logic: port as is. The open-later commands: `cd '<folder>' && claude --resume <id>` (single quotes, a `'` in the folder written `'\''`) becomes the PowerShell form `cd '<folder>'; claude --resume <id>` (a `'` written `''`), and `codex resume <id>` and `agy --conversation <id>` stay. Say in the report which shell form you used. |
| `P/AnswerStreams.swift`, `P/ClaudeStream.swift` | Codex `exec --json` lines, Antigravity stream-json lines and Claude's stream, all giving the same events, plus the new session id event (`.session`) | Pure: port as is, with the same recorded-line fixtures. |
| `P/ChatFolder.swift`, `A/ClaudeChatFolder.swift` | A Claude chat's own folder (its first `cwd`), looked up by chat id | Claude chats are under `%USERPROFILE%\.claude\projects\<folder-key>\<session-id>.jsonl`. Claude only resumes a chat from the folder it started in, so a Claude chat continued in place ("The chat itself") runs there when the folder still exists. A copy is a new chat and runs in the ask folder. |
| `P/ChatLists.swift`, `P/ChatPicker.swift`, `A/ChatFinder.swift` | The pure parsers for the three chat lists (newest first, at most 25, titles cut to 60 characters) and the Settings pop-up fill; the app side reads the files | Claude: `%USERPROFILE%\.claude\projects\*\*.jsonl` (read at most the first and last 64 KB of each file). Codex: `%USERPROFILE%\.codex\session_index.jsonl` (the last line for an id wins). Antigravity: the SQLite file `%USERPROFILE%\.gemini\antigravity-cli\conversation_summaries.db`, opened read only (use `immutable=1` if the write-ahead log cannot be read). Check these paths on the PC first and say in the report if one differs. A Windows pop-up must not drop items that share a title. |
| `P/CommandCapture.swift` | Run a short command, read its output and kill the whole process tree on a time limit | Use a Job Object. This is how binary lookup and version checks stay from leaking a process. |
| `A/AssistantRunner.swift`, `A/AssistantProcess.swift`, `A/AskChats.swift`, `A/AskCheck.swift` | Finding and running each assistant, reading its stream, the call's chat bookkeeping, and the `--ask-check` mode | Working folder `%LOCALAPPDATA%\Cueline\ask` for all three, except a Claude chat continued in place (its own folder); a Claude copy runs in the ask folder, so its open-later command names that folder. Keep the Mac's decisions: Codex always runs with `-m gpt-6-luna`; Antigravity's prompt is a `-p` argument; a call's chat is kept only after a whole answer; Antigravity always continues the call's own conversation. Extend `--ask-check` with `--assistant`, `--save`, `--twice` and `--chat <id>`, and run it for all three, as the Mac report did. |
| `P/Settings.swift` | `askAssistant`, `askSaveChats`, `askChatInPlace` (false: continue a picked chat in a copy; true: in the chat itself, for Claude and Codex), `askChats` (the picked chat per assistant), read leniently | Old settings files must still load. |
| `A/SettingsAsk.swift`, `A/SettingsChats.swift` | The Ask section: the Assistant pop-up, Check connection, the Chat pop-up, the "Continue in" pop-up (A copy of the chat / The chat itself), "Save calls as chats", the "This call is saved." line with a Copy button, and the two notes | Rename the section "Ask" and the Keys row "Ask". Keep the words. |
| `A/SettingsStripPlugins.swift`, `P/PluginInstall.swift`, `A/PluginInstaller.swift` | "Codex plugin" and "Antigravity plugin" rows with an Add button and a status line; `codex mcp add cueline -- <helper>` and `agy mcp add cueline <helper>`; added or not is read from `codex mcp list --json` and `agy mcp list` | Use "the Windows helper path": the absolute path of the `cueline-mcp` helper the Windows app installs (Part 3). Do not invent a path. The Add button does not edit Codex's config. Removing is `codex mcp remove cueline` and `agy mcp remove cueline`. Test the Add in a scratch `CODEX_HOME` and a scratch Antigravity home if you can, and ask the user before adding to their real ones. |

**Behaviour to match exactly:**

- A call starts at launch and when another script is loaded. It restarts when the assistant, the picked chat, the save switch or the Continue in choice changes. "The chat itself" (Claude and Codex): no fork, no `--no-session-persistence` or `--ephemeral`, no `-n`; the picked chat is kept and becomes the call chat after a whole answer whatever the save switch. The pop-up is disabled for Antigravity (shown as the chat itself) and when no chat is picked. `--ask-check` gains `--in-place`. The default behaviour with nothing changed is Claude Code, nothing saved, no picked chat, and the last 5 exchanges in memory.
- By default ("A copy of the chat") Codex forks a picked chat, and Claude Code starts a new chat given the picked chat's recent conversation (about the last 12,000 characters) as text, with tool lists and tool steps left out, so the original is unchanged either way. The Windows app reads `%USERPROFILE%\.claude\projects\*\<id>.jsonl` (the last 4 MB) for the excerpt. `AskAnswer` stops the assistant and shows what came before, or a short message, when it writes a tool call out as text. With "The chat itself" Claude Code and Codex add to the chat, as Antigravity always does.
- The call's chat is recorded only after a finished answer, never a cut-off or failed one.
- Sign-in failures name the assistant and say how to sign in (the Mac wording and the sign-in words are in `P/ClaudeLaunch.swift`, which holds `AskFailure`; "401" counts only as a word of its own, so a chat id that contains it is not a sign-in failure). Claude's not-signed-in text is "Claude Code is not signed in. Open Terminal, run claude and type /login." On Windows say "Open a terminal" if you change it, and tell the user.
- Cueline itself writes no transcript or answer to disk. A chat is kept only by the assistant.
- The Windows app shows nothing new in the strip unless the native side asks for it.

## Part 5: One-tap prompt chips (18 Dec 2026)

The shared page (`mac/web/ask.js`, `strip-ask.js`, `strip.js`, `strip.css`) now draws four chips on the listening and answer cards, and posts `{type: 'askPreset', preset}` when one is tapped (`preset` is `say`, `followups`, `check` or `sumup`). Nothing changes on Windows until the host opts in, so do this when you port the rest of Ask:

- **Whitelist `askPreset`** in the host's page-message handler, next to `askPress`, `askCancel` and `askClose`. The page's own list (`P.ASK_ACTS` in `strip-ask.js`) already has it. A message that is in only one of the two lists is dropped without a sound.
- **Send `presets: true`** in the `ask` part of the `configure` message. Without it the page shows no chips. Never send it before the native side handles the message.
- **Port the pure part from `P/AskPresets.swift`** (`AskPreset` with its four labels and instruction sentences, `AskRequest`), the `Asked for:` line and the "Heard earlier in this call" block in `P/AskPrompt.swift`, the one added rule sentence about the `Asked for` line, the heard text and the 8,000-character cap in `AskMemory`, and `AskFlow`'s `requested` event. Copy the chip labels and instruction sentences exactly. The Mac checks in `AskPresetChecks.swift` pin all of it.
- **Behaviour:** a chip while listening stops and sends at once with that preset; on an answer card it sends a new Ask on the last heard words plus memory, with no new listening; with nothing heard and nothing remembered it shows the error card "Nothing heard yet. Press Ask and let the caller speak first."; Sum up works with no new words when memory holds an exchange; the answer card's question line is the chip's label; a card from the plugin (an answer with no question) gets no chips.

## Part 6: Modes, "My instructions" and call history (18 Dec 2026)

The shared page (`mac/web/ask.js`, `strip-ask.js`, `strip.js`, `strip.css`) now draws a pager `‹ 2/5 ›` on the answer card and, when the host opts in, pages through the call's answers with the pace keys. Nothing changes on Windows until the host opts in. When you port the rest of Ask:

- **Whitelist `askOlder` and `askNewer`** in the host's page-message handler, next to `askPress`, `askCancel` and `askClose`. The page's own list (`P.ASK_ACTS` in `strip-ask.js`) already has them. A message that is in only one of the two lists is dropped without a sound.
- **Send `history: true`** in the `ask` part of `configure` so Left and Right (the page's `slower` and `faster`) post `askOlder` and `askNewer` instead of changing pace while a finished answer card with `count` 2 or more is up (any other card, or a card with no `history`, leaves the pace keys alone). Without it the pace keys behave as before. Send `history: {index, count}` (whole numbers, `0 <= index < count`) in the answer's state, for a finished answer and for an older one; the page draws the pager only with 2 or more entries. Never send either before the native side handles the messages.
- **Port the pure parts:** `P/AskMode.swift` (the five modes and their sentences, copied exactly), `AskPrompt.rules(mode:custom:)` (General with no text must equal the plain rules byte for byte; custom text trimmed and capped at 1,000 characters; the closing "rules still apply" sentence last), `AskHistory.swift` (the last 20 answered Asks, paging that stops at both ends, cleared when a script loads) and the `history` hotkey action (default `ctrl+opt+r`, "Show last answer", appended last, Ask-only). Pass the rules to the assistant per Ask, in the system text for Claude and at the head of the prompt for Codex and Antigravity. The Mac checks in `AskModeChecks.swift` pin all of it.
- **Settings:** a Mode pop-up and a My instructions box with a live count to 1,000, saved as `askMode` and `askInstructions` (`decodeIfPresent` with defaults, so an old file still loads).
- **Behaviour:** an older answer shown by paging is not a new Ask (nothing is sent, nothing is added to memory or to the saved chat); the hotkey opens the newest answer when no card is up and steps one older when an answer card is up; paging is ignored while Ask listens or thinks or an answer is still arriving; chips are hidden on an older answer.

## Part 7: Typed follow-up (18 Dec 2026)

The shared page (`mac/web/ask.js`, `strip-ask.js`, `strip.js`, `strip.html`, `strip.css`) can now draw a one-line field on the answer card and a "Type" chip, and an "Ask a question" card that holds only the field. Nothing changes on Windows until the host opts in, and opting in needs real native work, so do it last:

- **The window must take the keyboard only while the field is open.** The strip is `WS_EX_NOACTIVATE` and must stay so at every other time. While typing, make it the keyboard focus without activating Cueline's process in a way that takes the slideshow out of full screen (for example `SetForegroundWindow` on the strip with `WS_EX_NOACTIVATE` lifted for that time only, or `SetFocus` after `AttachThreadInput`; find what keeps PowerPoint's slideshow and Teams full screen). Give the keyboard back to the window that had it when typing ends. Close typing when the strip loses focus to another app (`WM_ACTIVATE` with `WA_INACTIVE`, or `WM_KILLFOCUS`). The Mac does this with a panel that is key only while a flag is set (`StripPanel.allowsTyping`, `StripController+Typing.swift`).
- **Clicks:** the Windows host routes clicks to the page as `clickAt` like the Mac. While typing, a press inside the field's frame (the page posts `{type: 'askTypeBox', x, y, w, h}` in page pixels whenever it changes) must reach WebView2 as a real mouse event, so the caret goes where the user clicked.
- **Whitelist** `askType` (the chip, opens the field), `askTyped` (`text`: Return), `askTypeClose` (Escape), `askTypeActivity` (a key, at most once a second) and `askTypeBox` in the host's page-message handler. The page's own list (`P.ASK_ACTS`) already has them.
- **Send `typing: true`** in the `ask` part of `configure`, and `input: true` in an answer's state while the field is open (`{state: 'answer', typeCard: true, input: true}` for the card that holds only the field). Never send them before the native side handles all of the above.
- **Port the pure parts:** `AskRequest.typed` and `typedQuestion` in `P/AskPresets.swift` (one line, trimmed, at most 500 characters, nothing when empty; the card's question line cut to 80 characters with an ellipsis; memory keeps all of it; the prompt's "Asked for:" line is the typed text), `AskFlow`'s `typeCard` and `typed` events, and a `type` hotkey action (default Ctrl+Alt+T, "Type a follow-up", Ask-only). The Mac checks in `AskTypeChecks.swift` pin them.
- **Behaviour:** Return sends a new Ask with the last heard words and memory, without listening, and its answer replaces the card; Escape, the ×, a new Ask, 30 s with no key, a click into another app, hiding the strip or a new script close the field and give the keyboard back; the key from idle opens the "Ask a question" card and pauses the strip like any card.

## Part 8: Recap at call end (20 Dec 2026)

The shared page (`mac/web/ask.js`) leaves the chips and the Type chip off an answer card that carries `recap: true`, and does nothing else new. The page sends no new message (End Call is a menu item), so `P.ASK_ACTS` and the host's page-message handler are unchanged. Nothing changes on Windows until the host adds all of this:

- **A tray menu item "End Call and Write Recap"**, shown with Ask, disabled while the call has no answered Ask and while a recap is being written (then it reads "Writing Recap…").
- **Port the pure parts:** `CallLog`, `RecapPrompt` (`rules`, `rules(mode:custom:)`, `user(log:title:transcript:)`, `plan(for:)`), `RecapFile` (`name`, `split`, `markdown`, `write`) and the `recap` flag on a history entry. The Mac checks in `RecapChecks.swift` pin them. The file name is `Cueline recap 2026-12-18 14.05 <title>.md`; the file is created with exclusive create (never overwrites) and readable only by the user (a private ACL on Windows).
- **The file:** write it to a temporary file in the same folder, then give it its name with an exclusive rename (fail if the name is taken, try the next one), so a half-written recap never has the real name. The question headings are the callers' own last lines as heard; the file has no other heard text. `CallLog` counts the Asks it dropped for length (`dropped`) and the prompt and the file say so.
- **A second assistant runner** for the recap, with the user's model and a 120 s limit (Antigravity's `--print-timeout` too, and its own timeout failure names that limit). A recap must never cancel an Ask, nor an Ask the recap.
- **Behaviour:** End Call cancels a listening or thinking Ask and closes an open follow-up field, shows a plain card "Writing recap…", then the recap card (question line "Recap", state `{state: 'answer', question: 'Recap', answer, history: {index, count}, recap: true}`), adds it to history and starts a new call (memory, call log and last heard words reset at once; history and the call's chat are let go at the next call's first Ask). The menu item is off while an answer is still arriving. A recap that is cut off, that stopped at a tool call or that has no Summary and Action items is a failure. On failure a plain card says why and the call is kept. While it runs the Ask key, the type key, the history key and the plugin's show_on_strip do nothing.
- **Settings:** "Save recaps to" (a folder, Clear, None by default) and the note "Recaps are shown on the strip; a file is written only if you pick a folder." Change the Ask privacy text to say End Call sends the call's questions, answers and heard words once.

## Part 9: Ask about my screen (20 Dec 2026)

The shared page (`mac/web/ask.js`) draws a small "Screen" tag on the listening card when the host sends `screen: true` on it, and nothing else new. The page sends no new message (the screen key is a global key), so `P.ASK_ACTS` and the host's page-message handler are unchanged. Nothing changes on Windows until the host adds all of this:

- **A global key "Ask about my screen"** (default Ctrl+Alt+S), registered only while the switch below is on and the assistant can take a picture. It is the Ask key plus a picture: the press that starts listening (and, when none was taken, the press that ends it) takes one picture of the monitor under the pointer (the primary monitor otherwise), without Cueline's own windows; the next press of either key sends it. A hold of about a second cancels and drops it. `ScreenAsk.capturesOnPress` pins the rule.
- **Capture** (Windows Graphics Capture or similar, excluding Cueline's windows), cut to 1600 px on the long side and encoded as a JPEG at quality 0.8 (retry at 1200 px and 0.6 if over 3 MB). Port `ScreenFit.size` (never grows, even numbers when cut) and `ScreenPick`. The picture lives in memory for one Ask.
- **Assistants.** Claude Code: `--input-format stream-json` and one line on stdin, `{"type":"user","message":{"role":"user","content":[{"type":"image","source":{"type":"base64","media_type":"image/jpeg","data":"..."}},{"type":"text","text":"<the prompt>"}]}}` plus a new line (`Assistant.stdinData`); every other flag unchanged. Codex: write the picture to a private file in the ask folder (`screen-<id>.jpg`, readable only by the user), pass `--image=<file>` just before the final `-`, delete it when the run ends, and sweep `screen-*` at launch and at quit. Antigravity cannot take a picture (`Assistant.acceptsImage`).
- **Never saved.** A screen Ask uses `ChatPlan.forScreen()` (not saved, not named, never a continuation of a kept chat, a Codex fork stays ephemeral) and is never reported to the call's chat. The card and history line start with "Screen: "; memory and the call log keep the plain question as text.
- **Prompt.** `AskPrompt.rules(mode:custom:screen:)` adds the screen sentence and `AskPrompt.user(... screenAttached:)` the line above the heard words.
- **Errors.** No permission or a failed capture is the error card "Cueline can't see your screen. Allow Screen Recording in System Settings, then try again." (use the Windows wording for the settings page); nothing is sent (`AskFlow`'s `screenFailed` event). If the switch is off or the assistant is Antigravity at the send, the Ask goes out without it and the pill says why.
- **Settings:** "Ask can include my screen" (off by default; disabled with "Antigravity can't take pictures." for Antigravity) with the note that one picture of the screen under the pointer is sent, only with the screen key, to the user's own assistant. Say in the Ask privacy text that a picture can go.

## Part 10: Keep listening during a call (20 Dec 2026)

The shared page (`mac/web/ask.js`) draws a small still dot on the hear pill, with the tip "Keep listening is on. Cueline is listening to the call.", when the host sends `live: true` with any `ask` state; with `livePaused: true` as well the dot is hollow and the tip says "Keep listening is on, but not hearing the call right now." Without the fields nothing changes. The page sends no new message, so `P.ASK_ACTS` and the host's page-message handler are unchanged. Nothing changes on Windows until the host adds all of this:

- **Port the pure parts:** `CallTranscript` (archive, `window`, `fullText`, `trim` to 3 h or 200,000 characters, `dropMe`, `clear`), `AskWindow` (90 s, no line that began more than 3 s before the previous Ask, a 15 s floor, 4,000 characters, newest kept; "Nothing heard in the last 90 s"), `ListenRotation` (cut a chunk in a 1.5 s pause once it is 3 min old or 2,500 characters, or at 8,000 regardless), `LiveListening` (the background state with backoff 1, 2, 4, 8, 15 s, 6 quick failures, 12 in 10 minutes or 30 in one call stop it with "Keep listening stopped. Your next Ask starts it again.", sleep, lock and a user switch pause it with a flag each, and it resumes 2 s after all are over), `AskTranscript.timedLines` and `breakTurns`, `AskFlow`'s `live`, `keepOnSend` and `.keepListening`. The Mac checks in `LiveChecks.swift` pin them.
- **The listener** keeps running after the first Ask of a call when the switch is on (the `.keepListening` effect), cuts its running transcript into chunks in silence (clear each speech session so no update re-reads more than one chunk), and archives each chunk. One press then sends the window at once (no listening card); a chip or a typed follow-up on an answer card sends it too. Mark each send, and move the next window's start to that send only when its answer is recorded (done or cut off): a failed or cancelled Ask leaves the window where it was. End Call, a new script and quit forget the chunk being heard too (never archive it while clearing). A stop, a pause or the switch turned off while the listener is starting again must win: check after every wait in the start, and tear down a start that still comes up after a stop. A start that takes more than 20 s counts as a failure. Turning the switch off while a first listen is up means the 60 s limit ends that listen as ever. A press with a chip's or typed question's answer card up is a plain Ask (clear the request when it is sent and on every press), so the window's words go under their own question and into memory. The caller icon forgets the call's microphone words in every state, also when listening is paused, stopped after failures or switched off. The screen key keeps one press: it takes the picture and sends it at once with the window, and takes none when nothing was heard (only ever on that explicit press). It stops at End Call (the recap gets the last 40,000 characters as its call text), at a new script and at quit (the words are forgotten), and when the switch is turned off (the words stay until the call ends). A page restart does not stop it. Pause it on sleep, lock and a user switch.
- **Indicators:** send `live: true` in every `ask` state while it runs (and `livePaused: true` while it is not hearing right now), and put a dot on the tray icon with the tip "Cueline is listening to the call" (hollow, with the paused tip, while it is not hearing). Windows shows its own microphone indicator; say so in Settings.
- **Settings:** "Keep listening during a call" (off by default) under Hears, with a note that the call audio and the microphone are heard the whole call from the first Ask, the words are turned into text on the PC and kept only in memory until the call ends, they leave only when you Ask, use a prompt or End Call, and that the system's recording indicators stay on and it uses more battery.

## Rules (on top of `windows_handoff.md` section 4)

- **No API key.** Use only the user's own login for the assistant they chose: Claude Code, Codex (ChatGPT) or Antigravity (Google).
- **What leaves the PC:**
  - Audio never leaves it.
  - Only the heard words, the nearby script lines and this call's earlier exchanges go to the assistant the user chose (Claude Code, Codex or Antigravity), and only after the user presses Ask.
  - Log no transcript or answer outside check modes.
- **Text and code style:**
  - Use plain English with no em or en dashes.
  - Keep files around 300 lines.
  - Commit in small steps on `feat/windows-ask`.
- **Pushing and publishing:** push your branch when done. Ask the user before merging into `main`, and before uploading release files. Make the download files with `windows/package.ps1` on the PC (or the `Windows downloads` workflow) and bump the version in `windows/Cueline/Cueline.csproj` and `windows/installer/Cueline.iss` first.
- **Answer formatting, chats, assistants and the plugin rows have landed on the Mac** (12 Dec 2026). Build them as Part 4 says.

## Verify and report

- **Automated:**
  - all Node tests pass;
  - `windows/build.ps1` runs `Cueline.Checks` with all ok;
  - the self-check flag reports the strip's capture affinity.
- **Add a check mode like `--ask-check "question"`.** It prints the Claude path, the version, the answer, the time to the first word and the total time. Run it with Faster and with Smarter.
- **Add a hear check like `--hear-check`.** It plays a known clip, listens through the loopback, and prints the Them turns, with and without the microphone.
- **Test the plugin end to end.** Use a scratch `mcp.json` with `claude -p --mcp-config <file> --strict-mcp-config --allowedTools "mcp__cueline__strip_status mcp__cueline__show_on_strip"` while the app runs, and confirm the app logged both calls.
- **Hand tests for the user,** written as numbered plain steps in `windows/VERIFY.md`. Mirror the Mac list:
  - a real Teams call with a second person asking, with each icon, on headphones and on speakers;
  - Ask not visible in a share or a recording;
  - cancel by holding while listening;
  - nothing heard;
  - a follow-up question;
  - a general question;
  - Faster and Smarter;
  - Claude Code signed out;
  - Wi-Fi off, where the strip keeps working;
  - a paused strip stays paused;
  - the plugin from Claude Code, Codex and Antigravity;
  - steps as a numbered list, scrolled with the back-a-line and forward-a-line keys;
  - continuing a chat, saving a call and opening it later, with each assistant.
- **When done, tell the user:**
  - what works;
  - what differs from the Mac, and why;
  - what they still need to test by hand.

**18 Dec: page file added.** `mac/web/strip-ask.js` (the strip's Ask wiring and the `ASK_ACTS` click list) loads after `ask.js` and before `strip.js`. If the Windows host lists the web files one by one, add it; if it copies `mac/web` whole, nothing to do.
