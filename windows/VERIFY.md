# Cueline for Windows: verification

## The rest of Ask (23 Dec 2026, not released)

Branch `feat/windows-ask`, on the same PC as below: prompts on the card, modes and My instructions, earlier answers, typed follow-ups, the recap, screen pictures and Keep listening. Run on this PC:

- **Checks:** 363 logic checks and all 24 Node test files pass. Every part of `--windows-check` passes, one part at a time. For most parts the code was also broken on purpose, to see that a check fails.
- **On the real page,** with a stand-in for the assistant: the card with its buttons and pager, typing with the keyboard going to the strip and back, the recap card and its file, the Screen tag, and the dot of Keep listening on the pill and the tray icon (hollow while locked, back after the page starts again).
- **Real answers** (`--ask-check`), each from the user's own plan: Smarter with a follow-up from Claude Code 2.1.296 (first word 3.6 s and 1.9 s) and Codex 0.162.1 (7.3 s and 5.0 s). The recap from Claude Code (3.5 s), Codex (5.9 s) and Antigravity 1.6.3 (19.9 s). A picture of a made-up chart, read right by Claude Code (3.3 s) and Codex (6.5 s).
- **The picture** (`--only screen`): 1600 x 1000 and 122 KB of a 3840 x 2400 screen. Cueline's own windows are left out, and it is refused when one of them would show. The file written for Codex was gone afterwards.
- **Hearing** (`--hear-check`): a sentence from another program is heard, Cueline's own is not, and with the fallback it is, as expected. With `--fresh`, the next transcript has only the next sentence. With `--mic`, two of three runs passed. In the third the microphone also heard 10 other words, and 4 words of the caller's echo stayed as "Me". An echo mixed with other voices can be taken for you; the Mac has the same rule.

Not checked: a real call; Bluetooth earbuds; a headset unplugged or changed while it listens; a real lock, sleep or user switch with Keep listening (the check only sends itself those events); hours of listening; typing with PowerPoint or Teams in front; and the buttons, modes and My instructions with a real assistant (their text is compared with the Mac's source).

### By hand

1. Ask something, then click **Sum up** on the answer, and **What should I say?**. Each sends at once.
2. After two answers, press Ctrl+Alt+Left and Right. The number on the card changes. Close the card and press Ctrl+Alt+R: the newest comes back.
3. Start a PowerPoint slideshow, ask something, press Ctrl+Alt+T, type a question and press Enter. The slides must not move while you type. Then press an arrow key: the slide changes.
4. Settings, Ask: choose **Sales**, write "Answer in one sentence" in My instructions, and ask. The answer should follow it.
5. Settings, Chats: choose a folder for recaps. After two Asks, choose **End Call and Write Recap** in the tray menu. The recap shows on the strip and a file is in the folder.
6. Turn on **Ask can include my screen**, open a chart, press Ctrl+Alt+S, let a question about it play, and press it again. The answer should be about the chart.
7. Turn on **Keep listening during a call** and ask once. The dot shows on the pill and the tray icon. Let another question play and press Ctrl+Alt+A once: it answers at once.
8. With it on, lock the PC for a few seconds and unlock it. After about 2 seconds the dot is solid again. Try the same with sleep.
9. With it on, unplug your headset and plug it in again. It should go on listening.
10. Click the hear pill to the phone. The words from your microphone must not be in the next answer or in the recap.
11. Choose **End Call and Write Recap**. The recap covers the whole call, and the dot goes.
12. Do steps 1, 3 and 7 in a real Teams call while you share your screen. The other person must not see the strip. They can see the tray icon and its dot.

## Steps, other assistants and chats (22 Dec 2026, not released)

Branch `feat/windows-ask`, on the same PC as below. Run on this PC:

- **Checks:** 264 logic checks pass, and every part of `--windows-check` that does not take focus.
- **Real answers** (`--ask-check`), with Claude Code 2.1.296, Codex 0.162.1 and Antigravity 1.6.2, each signed in with the user's own plan. Time to the first word: Claude 2 to 4 s, Codex 5 to 8 s, Antigravity 21 to 25 s (its limit is 60 s). Claude and Codex gave steps as a numbered list.
- **Chats,** only with chats made for the test: a saved call remembers its first question in all three. For Claude and Codex, a copy knew the chat and left its file unchanged, and "The chat itself" added to it. A chat that is gone is left out, and the question is still answered. Unsaved Asks left no chat in Claude Code or Codex.
- **The chat lists** (`--chat-list-check`) are found for all three, 25 each, in under half a second. Only counts were printed.
- **Not signed in,** with empty scratch profiles: Claude Code and Codex each say what to run. Codex takes 20 s to say so. Too long a question for Antigravity's command line is refused with a message.
- **Settings and the strip** (`--windows-check --only chats`): each choice is kept, the open-later line shows only once a saved call has answered, the line keys go through the steps while the script stays, and another script is a new call. With `--with <claude.exe>`, Check connection connected for real, and choosing another assistant stopped a second check.
- **Add** (`--only plugin-add`) worked for Codex and Antigravity in scratch homes, twice each. The user's own MCP lists were not changed.

Not checked: Codex or Antigravity calling the strip's tools from a real session, Antigravity when it is not signed in, a reached usage limit in Codex or Antigravity (only its wording, in the logic checks), and continuing one of the user's own long chats.

### By hand

1. Settings, Ask: choose Codex, press **Check connection**, then ask something on the strip. The same with Antigravity, if you use it.
2. Ask "how do I ..." so the answer has steps, and press Ctrl+Alt+Down and Up.
3. Pick a recent chat, leave **A copy of the chat**, and ask about something from it. Your chat should be as it was.
4. Turn on **Save calls as chats**, ask twice, open Settings, press **Copy**, and paste the line in PowerShell. The call should open.
5. Settings, Plugins: press **Add** beside Codex, start a new Codex session, and ask "what is on my Cueline strip".

## The Claude Code plugin (22 Dec 2026, not released)

Branch `feat/windows-ask`, on the same PC as below. Run on this PC:

- **Checks:** 221 logic checks pass. The tools' descriptions and the marketplace are compared with the Mac's source.
- **The helper and the app** (`--windows-check --only plugin`): the real `cueline-mcp.exe`, spoken to as Claude Code does, with a strip off the screen. All three tools, every refusal (too long, wrong file type, no lines, Ask busy, over 1 MB, Cueline not open), and accents and HTML shown as plain text. Only this user may open the pipe, not over the network. Half a request is given up after 5 s, a second program cannot take the pipe's name, eight calls at once all get an answer, and the helper ends when Claude Code closes it. A new helper takes the place of one that is running.
- **Real Claude Code 2.1.296** called `strip_status` and `show_on_strip` in the open Cueline, once through a scratch `mcp.json` and once through a scratch copy of the plugin. The app's log shows all four calls.
- **Install** (`--only plugin-install`) worked in a scratch `CLAUDE_CONFIG_DIR`, from the repo on GitHub, and a second Install did no harm. Nothing was installed in the user's own Claude Code.

- **The shared plugin files** now start a launcher (`bin/cueline-mcp` on the Mac, `bin/cueline-mcp.cmd` on Windows; plugin version 0.1.1). Two fresh clones of the branch, with and without Windows line endings, installed and connected in scratch profiles, and a real session called `strip_status`. A copy in a folder with spaces and `&` in its name works too.

**On `main` the plugin does not connect on Windows until this branch is merged:** there its `.mcp.json` still names the Mac's folder. The Mac's launcher was only run with a stand-in helper in Git Bash, not on a Mac.

Not checked: another Windows account trying the pipe (only its rights were read), Cueline or Claude Code run as administrator, and the changed uninstaller line that removes the helper.

### By hand

1. Settings, Plugins: the Claude plugin row says "Not installed" or "Installed".
2. Once this branch is merged to `main`: press **Install**, start a new Claude Code session, run `/mcp` (`cueline` is connected), and ask "what is on my Cueline strip".
3. Ask Claude Code to write a short script and put it on the strip.
4. On a Mac, before merging: with Cueline open, run `claude --plugin-dir claude-plugin` in this branch. `/mcp` should show `cueline` as connected.

## Ask, the basic part (22 Dec 2026, not released)

Branch `feat/windows-ask`, on the same PC as below.

Run on this PC:

- **Checks:** 206 logic checks and all 24 Node test files pass; `--self-check` and every part of `--windows-check` pass. The prompt rules are compared with the Mac's source, word for word.
- **Hearing the call** (`--hear-check`): a sentence said by another program was heard whole (8 of 8 words); Cueline's own was not (0 of 6). With the caller icon the microphone was not opened. With the microphone icon, the call's echo on the microphone was dropped. The fallback works too, and hears Cueline's own sound, as expected. 15 seconds of a quiet room gave no words, twice.
- **On the strip** (`--windows-check --only ask`): listening, thinking, the streamed answer, the x, Cancel and the hear pill, by clicks on the real page. The strip pauses and plays on. When the page's process is ended during an Ask, Ask stops and the strip comes back playing.
- **A whole Ask** (`--windows-check --only ask-live`), with a stand-in for Claude Code: the real global key, a sentence from another program, the answer on the card; Follow my voice pauses and listens again; holding the key cancels; nothing said sends nothing.
- **Hidden from capture:** with an answer card on the screen, 0.0% of a screen capture of that place changed. With `--show-in-capture`, 99.8% did.
- **Running Claude Code,** with a stand-in started through an npm-style `claude.cmd`: accents arrive whole, API keys are not passed on, an early exit and a reached limit give their messages, and a run that hangs is ended after 30 s with the program it had started.

- **A real answer** (`--ask-check`, one question each): Faster 2.6 s to the first word, 4.1 s for all of it; Smarter 3.8 s and 6.6 s. The user also tried Ask by hand, and it works. Before they signed in, Cueline said "Claude Code is not signed in. Open a terminal, run claude and type /login."

Not checked: a real call, Bluetooth earbuds, changing the headset while Ask listens, a PC without process loopback, and a real npm install of Claude Code.

### By hand

1. Open a terminal, run `claude`, type `/login` and sign in. In Cueline, open Settings and press **Check connection**. It should say "Connected (Claude Code ...)".
2. Play any video where someone asks a question. Press Ctrl+Alt+A, let the question play, and press it again. The answer should be about that question. Try Faster and Smarter.
3. Load your script, go to a line, and ask about something written near it. The answer should use your script.
4. Ask a follow-up, such as "and how much does it cost?". It should know what "it" is.
5. Join a real Teams call with a second person. Let them ask, once with the phone icon and once with the microphone icon, on headphones and on speakers.
6. With the phone icon, check that Windows shows no microphone icon in the taskbar for Cueline while it listens (Teams shows its own).
7. While Ask listens, unplug or switch your headset. It should keep listening, and the words from before should still count.
8. Try Bluetooth earbuds with the microphone icon. The sound drops to call quality while Ask listens, then comes back.
9. Hold Ctrl+Alt+A for a second while it listens. It should cancel and send nothing.
10. In Follow my voice, ask something, then close the card. The strip should follow you again.
11. Share your whole screen or record it with an answer card up. The strip and the card must not be there.
12. Choose another Ask key in Settings, Keys, and use it.

## 0.2.3 (22 Dec 2026)

Branch `fix/windows-0.2.3`, on the same PC as below: Windows 11 Home build 26320, WebView2 Runtime 160.0.4443.27, .NET 8 SDK 8.0.319, two monitors (250% and 150%), built-in Realtek microphone array. The 0.1.0 results further down still stand except where this section says otherwise; they were not all run again.

Automated: all 24 Node test files pass; `build.ps1` gives 0 warnings, `checks: 140 ok, 0 failed, 0 skipped` and `self-check: all required items ok`; `--windows-check` passes in every part, including the new `choices` part.

Each bug was confirmed before it was fixed:

| Bug | How it was confirmed | How the fix was checked |
|---|---|---|
| A script open in Word did not load (`.docx`, `.txt`, `.rtf`) | Real Word, a document with unsaved edits: "used by another process" | The app loaded that document while Word had it open. A file locked completely says to close it (`--windows-check`); in the Open dialog Windows itself says "This file is in use" |
| Windows-1252 text lost curly quotes and dashes | Failing check | Check, and a 1252 `.txt` on the strip shows them |
| A speech model that cannot be loaded ended Cueline | Vosk returns an empty object without an error; using it stops the process. Same for a path outside the ANSI code page and for a damaged graph file | `--speech-check` in a folder named in Cyrillic and Japanese loads the model; with `final.mdl` or `HCLr.fst` damaged it gives the message |
| Deeply nested RTF overflowed the stack | The check program itself crashed | Refused over 100 levels; 60 levels read as before |
| A locked or damaged `settings.json` was replaced by defaults | Failing checks | Checks: tried again while locked, kept as `settings.json.bad`, flushed to disk. With a damaged file the strip says so and the old file is kept |
| A script chosen while the page starts or restarts was dropped | Failing checks | Checks, and `--windows-check` in the real page. Two scripts chosen quickly no longer restart the page |
| The strip's size ignored a new display scale | Read in code | Checks, and a frame saved as 800 x 250 at 100% opened as 2000 x 625 on the 250% monitor |
| Tracked moves appeared twice | A move made by real Word has the text in `w:moveFrom` and `w:moveTo` | Check with the same XML |
| No size limit on scripts | Failing checks | 1 million characters, also for a `.docx` that unpacks to 300 MB, for pasted text, and for a script saved by an older version (it stays in the settings, and the strip says why it is not shown) |
| Uninstall, then No, still closed Cueline | A throwaway installer with the old code | The same installer with the new code: No leaves it running, Yes closes it. Then the real installer, see below |
| The look pill did nothing | Failing check | `--windows-check`: a click switches Paper and Glass in the page, the settings and the open Settings window |

Also found and fixed: half a surrogate pair in `settings.json` stopped Cueline from starting.

**The real installer** (SHA-256 `8643fab5...`, the file on the release), driven through its own windows on 22 Dec, starting from the published 0.2.1 (installed silently):

- Upgrade with 0.2.1 open: it says Cueline will be closed, installs, and opens 0.2.3. Every setting is the same, the strip is in the same place, and every installed file matches the build.
- Uninstall, No: the same Cueline keeps running. Uninstall, Yes: it closes, and the app folder, the Start menu shortcut and the entry in Settings, Apps are gone. The settings file stays.
- The uninstaller was started directly, not from Settings, Apps.

Found by the user's own hand test on 22 Dec, and fixed:

- **A new Word file that was never saved** gave "Try saving it as .docx". Windows makes such a file with 0 bytes, and the text is only in Word until it is saved. The strip now says "That file is still empty. Save it in Word, then try again."
- **The sample in Paper flashed up at every start** before the user's look and script. A 60 frames a second recording showed it for about 1.5 s. The page now stays see-through until it is ready; two recordings after the fix show no other look first. `--windows-check` checks it.

The user also checked by hand: a `.docx` open in Word loads, the look pill and Settings stay in step, and the script and look come back after quitting. With Ctrl+Alt+Space free on this PC, all 6 keys register and it pauses and resumes the strip.

The Mac changes in Part 1 of `windows_prompt.md`:

- `984aa01` (Settings drop-downs hidden from capture): Windows already did this. `--windows-check --only capture` shows 0x11 on every window at first show, drop-down lists, menus and tooltips included.
- `182971d` (look pill, "Paper", drop-downs open downward): the pill works, Settings follows it and says Paper. Windows drop-downs already open below their box when there is room.
- `b8d7466` (Glass fades evenly): the formula is ported and checked, but Windows draws no blur behind Glass, so only the page's own tint applies. Not compared by eye.

On screen, with the published app: a recording of the strip's area (Desktop Duplication, as screen recorders use) shows only the plain window behind it; with `--show-in-capture` the strip is there. A `.docx` and a `.txt` were loaded through Settings, Open Script. Follow my voice went from line 1 to line 3 while the PC's own voice read the first two lines through the speakers. The speech harness (`--engine app`) was run again on all three scripts: no wrong jumps; the next line came up +0.13 s to +0.20 s after the last word (median), worst +0.32 s.

## 0.1.0 (1 Dec 2026)

Checked on 1 Dec 2026 on one PC: Windows 11 Home, build 26320 (version 26H2), x64, WebView2 Runtime 159.0.4402.13, .NET 8 SDK 8.0.319, two monitors (250% and 150% scaling), built-in Realtek microphone array. Branch `feat/presenter-windows`.

Result for each check from section 5 of `windows_handoff.md`: **pass**, **fail**, **partly** (some of it checked, the rest listed for a hand check) or **not run**. Nothing below failed.

## Automated

### 1. Node tests: pass

All 13 files in `tests/` exit 0 after the bridge shim in `mac/web/strip.html`:
`align, comp, merge, pace, parse, presenter-follow, presenter-lineend, presenter-numbers, presenter-script, presenter-steady, presenter-strip, shell, timeline`.

The only changes outside `windows/` compared with `feat/presenter`: `mac/web/strip.html` (the shim: one `send` helper that posts through `chrome.webview` when it exists, else WebKit as before), `.gitignore` (build, dist, bin, obj and models folders under `windows/`) and two lines of the root `README.md` (download links). `src/` is unchanged.

### 2. build.ps1: pass

```
    0 Warning(s)
    0 Error(s)
checks: 118 ok, 0 failed, 0 skipped
self-check: all required items ok
build.ps1: done
```

The checks in `Cueline.Checks` cover the settings JSON and clamps, geometry, key parsing and duplicates, key recording, transcript, throttle, page lifecycle and its restart budget, bridge calls (NaN and Infinity), the `.docx` reader, RTF clean-up, the drop refusal message (compared with `mac/web/strip.js` at run time), speech results and languages, and the Copy AI Prompt text (compared byte for byte with `mac/Sources/PresenterCore/ScriptPrompt.swift` at run time).

### 3. Self-check: pass

`Cueline.exe --self-check` on the published exe (exit 0):

```
ok   crashes not reported to Microsoft: WER ExcludedApplications has this exe for this user: yes
ok   os build: 10.0.26320.0 (needs 19041 or later)
     strip ex styles: 0x08200088
ok     WS_EX_NOACTIVATE: yes
ok     WS_EX_TOOLWINDOW: yes
ok     WS_EX_TOPMOST: yes
ok     WS_EX_APPWINDOW (taskbar button): no
ok   display affinity: 0x11 EXCLUDEFROMCAPTURE=yes
ok   --show-in-capture: not set
ok   other windows excluded before they show: yes
ok   webview2 runtime: 159.0.4402.13 beta
ok   input hosting: visual (composition controller), child windows that can take clicks=0
ok   dev tools off: yes
ok   context menus off: yes
ok   browser accelerator keys off: yes
ok   zoom off: yes
ok   autofill and password saving off: yes
ok   web folder mapping: cueline.example -> web, page https://cueline.example/strip.html, loaded=yes
ok   network block: yes (refused http://127.0.0.1:9/cueline-self-check)
ok   drop target on the strip window: yes
     global keys: registered 5 of 6, refused [toggle]
ok   settings window display affinity: EXCLUDEFROMCAPTURE=yes title="Cueline"
ok   settings window not in the taskbar: yes
ok   speech model: ...\models\vosk-model-small-en-us-0.15 (found, 13 files)
ok   libvosk: loaded, model loads in 0.46 s, a recogniser runs
self-check: all required items ok
```

On this PC another app already holds Ctrl+Alt+Space, so Windows refuses the default pause key and Settings shows "This key is taken by another app" next to it. That is the intended behaviour; choose another key in Settings, Keys.

`Cueline.exe --speech-check` (exit 0):

```
ok   speech model: found, 13 files
ok   libvosk: loaded, model loads in 0.38 s, a recogniser runs
ok   speech languages: en-US (the bundled model's)
ok   microphone access: allowed
ok   default microphone: Microphone Array (Realtek(R) Audio) (1 recording device(s))
ok   microphone opens: yes (16 kHz mono 16-bit through the wave mapper; closed at once, nothing recorded)
speech-check: ready
```

`Cueline.exe --windows-check` (run by hand, not by build.ps1, because it opens Cueline's own menus and dialogs): every window Cueline shows (Settings, tray menu and submenus, drop-down list, tooltip, TaskDialog, Open dialog and their shadow windows) already had affinity 0x11 when it first became visible. Before the fix in commit 582d7e5 all of them were 0x0 for a moment.

### 4. Speech harness: pass

`windows/tools/` synthesises each test script with the Windows David voice, plays it to the recogniser in real time, and replays what the strip would receive into the page's own follower (`mac/web/follow.js`) in Node. "Moved on" is when the next line showed, minus the end of the line's last spoken word.

Through the app's own speech code (`--engine app`, David, rate -3):

| Script | Moved on, median / worst | Words lit, median / p90 | Wrong jumps |
|---|---|---|---|
| `mac/web/sample.md` | +0.06 s / +0.26 s | +0.31 s / +0.47 s | none |
| v2 line ("v2" said "version two") | +0.14 s / +0.31 s | +0.36 s / +0.57 s | none |
| ad-lib between two lines | +0.14 s / +0.18 s | +0.34 s / +1.48 s | none, nothing moved during the ad-lib |

On the v2 line the strip moved on at "as", 0.28 s before "two" began, as on the Mac. The Mac's target is about 0.3 s.

Why Vosk and not Windows' built-in SAPI dictation: both are offline, but SAPI misheard more words, and one misheard word left the strip a line behind (worst +3.5 s on the v2 line, +10.6 s on the ad-lib script; the v2 line never moved at "as"). Vosk won on every run with two voices and two speeds. Full tables are in `windows/tools/README.md`. A grammar limited to the script's words was tried and rejected: it forced ad-libs onto script words.

## By hand

The agent could not use real people, Teams, PowerPoint or a second person, and was told not to click into other apps while the PC was in use. What it checked is marked; the rest is in "Still to check by hand" below.

### 5. Hidden from capture: partly

- Checked: with the normal exe, a screen capture of the strip's area shows only what is behind it; with the verification-only flag `--show-in-capture` the strip appears. The Open dialog and the strip were both absent from a full-screen capture. Affinity 0x11 on every Cueline window before it shows (item 3).
- Not run: a Teams whole-screen share seen by a second person, Win+Shift+S, PrintScreen, OBS display capture.

### 6. Above slideshows: partly

- Checked: the strip stayed above a full-screen browser video. It re-asserts topmost on every foreground change and on a timer.
- Not run: PowerPoint slideshow (F5), Google Slides full screen (F11).

### 7. Focus: pass for the strip, hand check for the tray

- Checked: typed in Notepad, then clicked the pill, dragged the strip and resized it from the grip. The foreground window stayed Notepad after each, and later typing landed in Notepad. Clicks on the strip over Chrome left Chrome in front.
- Not run: arrow keys changing slides in a slideshow while the strip is used; focus going back to the front app after a tray menu action (fixed in c25574a, checked only by a logic check).

### 8. Clicks: pass

The pill pauses and resumes. The logo opens Settings. A right-click shows nothing. Ctrl+wheel does not zoom. A pill click on the 150% monitor lands on the pill.

### 9. Drag and resize: pass

On the 250% monitor: a drag moved the strip exactly +200, +150 pixels; the right edge changed width only; the left edge kept the right side fixed; the grip resized both with the top edge fixed; the smallest size was 360 wide and 70 + 2.9 x text size high (in DIPs). The frame is saved.

### 10. Drop: pass

Real drags of `.md`, `.rtf` and `.docx` onto the strip loaded each. A `.pdf` showed the page's own refusal ("Cueline opens .md, ..."). "Drop to load" shows while a file is over the strip. `.txt` uses the same path as `.md` and was not dragged separately.

### 11. Keys: partly

- Checked: 5 of 6 default keys register; a key used twice is refused ("Already used by a key above"); a key another app holds is refused ("This key is taken by another app"); recording a key pauses the global keys, Esc cancels, a key without Ctrl or Win is refused; Reset to Defaults works.
- Not run: pressing each key from another app and watching the strip react; changing a key in Settings and using it.

### 12. Tray menu and Settings: partly

- Checked: Paste Script, Copy AI Prompt, Open Script (dialog above the strip, Cancel returns focus), Faster and Slower (105%, saved), Pause and Resume, Hide and Show Strip, Follow my voice, Recent Scripts, Settings, Quit (no Cueline or WebView2 process left). In Settings: hide and show, pause and resume, pace, look switch keeps each look's opacity, speech language list, Open Script closes Settings and shows the Open dialog. Settings is above the strip, excluded from capture and not in the taskbar.
- Not run: Settings opening in front of Notepad and returning focus on close; Open from Settings during a slideshow returning to the slideshow. Windows refuses focus changes that do not come from real input, so these need a person.

### 13. Looks: partly

- Checked: Paper at 97% shows the screen behind the rounded corners; Glass at 40% shows the halo; each look keeps its own opacity in `settings.json`.
- Not run: the full list 10%, 59%, 60%, 85%, 97%, 100% for both looks.

### 14. Memory: pass

After quit and reopen the last script, its line and the strip's frame came back; pace (1.05), look and recents were read back from `settings.json`.

### 15. Displays: partly

- Checked: clicks land correctly at 250% and 150%; a strip dragged from the 250% monitor to the 150% one keeps its size in DIPs and the grabbed point stays under the mouse. A display change that leaves the strip on no screen moves it to the top of the main screen at the same size (simulated display change, commit 7d5add8).
- Not run: 100% and 200% scaling; really unplugging the monitor that holds the strip.

### 16. Voice: partly

- Checked: the speech harness (item 4); `--speech-check`; in a test build with a stand-in page: choosing Follow my voice starts listening and sends `speechReset`; pause closes the microphone (the process's capture session goes inactive, which is what the Windows microphone indicator follows) and resume opens it with a new recogniser and `speechReset`; Steady pace closes it. The recogniser needs no network.
- Not run: reading the sample aloud; an ad-lib spoken live; the microphone icon in the taskbar; Wi-Fi off; a headset plugged in or removed mid-talk; sleep and wake; microphone access turned off in Windows Settings.

### 17. Crash recovery: pass

Ending the strip's WebView2 renderer brought the strip back on the same script at line 4 of 6. Ending the parent WebView2 browser process brought it back at line 3. Four deaths in a minute hid the strip and showed the alert with OK and Quit Cueline; the app kept running after OK. A hung renderer is not counted, as on the Mac.

### 18. Unsigned exe and SmartScreen: not run

Files built on this PC carry no Mark of the Web, so SmartScreen does not appear here. The README describes what users will see ("Windows protected your PC", More info, Run anyway). Needs a check on a downloaded copy.

## Packaging: pass

| File | Size | SHA-256 |
|---|---|---|
| `Cueline-0.1.0-windows-x64-setup.exe` | 91,235,249 bytes | `7d9919292ece4b0bd9e341e09f7231922bd742daec6d93e39b287064387489e4` |
| `Cueline-0.1.0-windows-x64.zip` | 123,174,055 bytes | `c0a01f7abc3a9c81b6d54e9677353f12478deafe20743450806fb1456b52a6cc` |

Made by `windows/package.ps1` (Inno Setup 6 for the installer). On the final files:

```
install exit 0
files: 42
shortcut: True
apps entry: Cueline 0.1.0
installed self-check exit 0
installed speech-check exit 0
uninstall exit 0
folder left: False
shortcut left: False
apps entry left: False
portable self-check exit 0
```

Earlier runs also checked installing over a running copy (it is closed first) and the "Start Cueline when Windows starts" option (the Run entry is added, and removed when unticked or on uninstall). After uninstall, `%APPDATA%\Cueline\settings.json` and `%LOCALAPPDATA%\Cueline` (log and WebView2 data) stay, as the README says.

No Arm64 build: the Vosk package has no Windows Arm64 library.

## Where Windows differs from the Mac, and why

- **Speech engine.** Vosk with a bundled US English model, not the system's recogniser. Windows' online dictation sends audio to Microsoft and is not used; its offline SAPI dictation was measured as too inaccurate (item 4). One language (English, US) for now; the download is about 118 MB bigger for it.
- **Glass has no real blur.** Windows 11 acrylic and the older blur-behind both left square corners outside the rounded strip and cannot fade with opacity, so Glass is see-through without blur. Paper is unchanged.
- **Keys** are Ctrl+Alt plus Space, Up, Down, Left, Right and H. Some Intel graphics drivers rotate the screen on Ctrl+Alt+arrows; the README and Settings say so.
- **`.doc`** (old Word) is refused with a suggestion to save as `.docx`. Windows has no built-in reader for it.
- **Two refusal messages for keys:** "Already used by a key above" for a key used twice, "This key is taken by another app" for a key held elsewhere. The Mac uses the second for both.
- **Settings** has two columns (Keys on the right) so it fits a 250% screen, a Reset to Defaults button for keys, and drops behind another app when that app comes to the front, as the Mac's level switching does.
- **Crash reports** are turned off for Cueline.exe for this user (Windows Error Reporting excluded list), so a crash cannot send script text to Microsoft.
- **RTF** is cleaned before reading: embedded objects, pictures and fields that pull in other files are removed and their shown text kept. No network access was seen without this, but it removes the risk.
- **Settings file** is `%APPDATA%\Cueline\settings.json` with the Mac's field names; key strings are Windows ones (`ctrl+alt+space`), and the frame is in Windows screen coordinates, so a Mac file does not carry over keys or position.

## Still to check by hand

New in 0.2.3:

- **Glass.** In Settings, move Glass from 85% down to 10%. The screen behind should show more and more, evenly.
- **Display scaling.** Quit Cueline, change Windows display scaling (for example 150% to 200%), open Cueline: the strip should look the same size against other apps.

Everything from 0.1.0 not yet done by a person:

1. **Teams.** Start a Teams meeting with a second person (or a test call). Show the strip, open the tray menu and Settings, and share your whole screen. Ask the other person whether they see any of it. They should see only your desktop and slides.
2. **Screenshots.** Press Win+Shift+S and take a full-screen snip, then press PrintScreen and paste into Paint. Neither should show the strip, Settings or the tray menu.
3. **OBS.** If you have OBS, add a Display Capture. The strip should not appear in the preview.
4. **PowerPoint.** Open a deck and press F5. The strip should stay on top. Press the arrow keys: the slides should change. Click the pill and drag the strip, then press the arrow keys again: the slides should still change.
5. **Google Slides or a browser in full screen (F11).** The strip should stay on top.
6. **Tray focus.** With Notepad in front, open the tray menu and choose Pause. Keep typing: the text should go to Notepad.
7. **Settings focus.** With Notepad in front, click the strip's logo: Settings opens in front. Close it with the X and keep typing: the text should go to Notepad. During a slideshow, open Settings, click Open Script and choose a file: the new script shows and the slideshow has the keyboard again.
8. **Keys.** Press each key from another app and watch the strip: Ctrl+Alt+Up and Down (line), Left and Right (pace), H (hide and show). Ctrl+Alt+Space is taken on this PC by another app, so set Pause or resume to another key in Settings, Keys and try it.
9. **Looks.** In Settings, Look, try Paper and Glass at 10%, 59%, 60%, 85%, 97% and 100%. Below 60% the words get a soft halo. Switch looks and back: each keeps its own opacity.
10. **Displays.** Set Windows display scaling to 100%, then 200%, and click the pill each time: it should pause and resume. Move the strip to the other monitor. Unplug the monitor that holds the strip: it should come back at the top of the main screen.
11. **Voice.** Choose Follow my voice and read the sample aloud. Words should light as you say them and the next line should come up at each line's end. Say a sentence that is not in the script: the strip should stay put. Pause: the microphone icon in the taskbar should go away. Resume: it comes back.
12. **Voice without the network.** Turn Wi-Fi off and repeat step 11.
13. **Headset.** While reading, plug in or remove a headset. After a moment the strip should keep following.
14. **Sleep.** While in Follow my voice, put the PC to sleep and wake it. It should keep following.
15. **Microphone off.** In Windows Settings, Privacy & security, Microphone, turn off "Let desktop apps access your microphone". Choose Follow my voice: the pill says so in plain words and steady pace keeps working. Turn it back on afterwards.
16. **SmartScreen.** Download the installer and the zip from the release page on another PC (or this one, after they are uploaded). Run each: Windows should say "Windows protected your PC"; click More info, then Run anyway. Note anything different.
17. **Installer by hand.** Run the installer normally: check the tasks page, "Start Cueline when Windows starts", and that Cueline appears in Settings, Apps with its icon and uninstalls from there.
