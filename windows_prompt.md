# Prompt for the Windows agent: catch up with the Mac, then build Ask Claude

Paste everything below the line into Claude Code on the Windows PC, opened in your clone of `https://github.com/Namans12/cueline`.

---

You are the agent who builds and maintains the Windows version of Cueline Presenter, in `windows/` on the `feat/presenter` branch. Version 0.1.0 shipped on 1 Dec 2026: it was built from `windows_handoff.md`, verified in `windows/VERIFY.md`, merged into `feat/presenter` and published on the GitHub release `presenter-v0.1.0`. Since then the Mac app has gained two things. This job brings Windows level with the Mac.

## Get set up

1. Run `git fetch origin && git checkout feat/presenter && git pull`, then `git checkout -b feat/presenter-windows-ask`.
2. Read these, in this order:
   - `windows_handoff.md`: the original brief. Sections 1 to 6 still hold: the rules, the stack, the strip, capture hiding, and the verify standard. Section 7 is the outline of this job.
   - `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md`: the Ask Claude design. Its "Spike results", "Remember this call" and "As built" sections at the end say what the Mac actually does. Where they differ from the earlier text, they win.
   - `docs/superpowers/plans/2026-12-05-cueline-ask-claude.md`: how the Mac built it, task by task. Use it as the order of work.
   - `mac/README.md`: the "Ask Claude" and "Claude plugin" sections, as the user sees them.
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
  - Find `claude.exe` (or `claude.cmd`) the way `ClaudeCode.swift` finds `claude`.
  - Run it with the same flags as `ClaudeLaunch.swift`. Send the prompt on stdin.
  - Use the working folder `%LOCALAPPDATA%\Cueline\ask`, empty and readable only by the user.
  - On cancel, timeout or quit, kill the whole process tree (use a Job Object). A process that exits early fails at once, with the mapped message.
- **The page:** it already has the pills and cards (`mac/web/ask.js`). They show only when `configure` sends `ask: { available: true, hearing }`. The messages from the page are `askPress`, `hearSwitch`, `askCancel`, `askClose` and `askContext`. To the page, call `ask` (`state`, `note`, `question`, `answer`) and `askContext`. Mirror `AskController.swift` for the order of events.
- **Settings:** add an Ask section like `SettingsAsk.swift`, with:
  - Connect to Claude (shows "Connected (Claude Code x.y.z)" or a plain reason);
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
- **Settings:** add the "Claude plugin" row with an Install button, porting `PluginInstall.swift` and `PluginInstaller.swift`. The marketplace source is one constant. It is `Namans12/cueline#feat/presenter` until the branch is merged to main.
- **Do not install the plugin into the user's real Claude Code without asking.** Test the install in a scratch `CLAUDE_CONFIG_DIR`.

## Rules (on top of `windows_handoff.md` section 4)

- **No API key.** Use only the user's Claude Code login.
- **What leaves the PC:**
  - Audio never leaves it.
  - Only the heard words, the nearby script lines and this call's earlier exchanges go to Claude Code, and only after the user presses Ask.
  - Log no transcript or answer outside check modes.
- **Text and code style:**
  - Use plain English with no em or en dashes.
  - Keep files around 300 lines.
  - Commit in small steps on `feat/presenter-windows-ask`.
- **Pushing and publishing:** push your branch when done. Ask the user before merging into `feat/presenter`, and before uploading release files.
- **Things the Mac may still change:** the Mac may add answer formatting (steps as pointers, longer answers) and an option to save or continue Claude Code chats. If those have landed on `feat/presenter` when you start, include them. Otherwise leave them out.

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
  - the plugin from Claude Code.
- **When done, tell the user:**
  - what works;
  - what differs from the Mac, and why;
  - what they still need to test by hand.
