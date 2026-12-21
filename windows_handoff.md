# Windows handoff: Cueline Presenter for Windows

You are the agent building the Windows version of Cueline Presenter. A working Mac version is finished, reviewed and signed off on the Mac. Your job is to build the same app for Windows 10 and 11, to the same standard, and to verify it on this Windows PC. Read this whole file before you start.

## 1. What the app is

Cueline Presenter is a teleprompter strip for presenting on calls (Teams, Zoom, Meet). It shows the presenter's script in a strip at the top of the screen:

- **The audience never sees it.** It is hidden from screen sharing, recording and screenshots.
- **It never takes focus.** The slides stay the active app.
- **It sits above everything,** including a full-screen slideshow.

It has two modes:

- **Steady pace:** lines move at a steady words-per-minute pace that the speaker can speed up, slow down and pause.
- **Follow my voice:** the strip follows the speaker word by word using speech recognition that runs **on this PC only**.

Nothing ever leaves the machine.

## 2. Where everything is

- **Repository:** `https://github.com/Namans12/cueline`, branch **`main`** (21 Dec 2026: the Mac and Windows apps are both on main; `feat/presenter` and `feat/presenter-windows` are retired). Create your branch from main, as `windows_prompt.md` says.
- **Read these first, in this order:**
  1. `docs/superpowers/specs/2026-11-30-cueline-presenter-mac-design.md`: the design, updated to match what was built. It is the behaviour spec. Where it says Mac, read Windows.
  2. `mac/README.md`: what the user sees, the default keys, file types and voice mode.
  3. `mac/web/`: the strip page (HTML, CSS, JS). **Reuse it as is.** It is the whole strip: layout, both looks, steady pace, the voice follower, number matching and click handling. The native app is a shell around it.
  4. `mac/Sources/`: the Swift app. Read it as the reference for every native behaviour you port.
     - `PresenterCore` holds the pure logic: settings and their JSON, geometry, key combos, transcript handling, the AI prompt text, the page lifecycle and panel state.
     - `CuelinePresenter` holds the AppKit glue.
     - `PresenterChecks` holds the logic checks.
  5. `tests/presenter-*.test.js`: Node tests for the page, with no dependencies. Run them with `node tests/<file>`.
- **Never change `src/`.** It is the Cueline web app, and the strip only reuses `src/parse.js`.

## 3. Architecture to build

Build a native Windows shell around the same page, in a new top-level folder **`windows/`**. The Mac app is `mac/`, a Swift shell around a WKWebView.

**Recommended stack:**
- C# on **.NET 8** (LTS), WinForms or WPF, with **WebView2**. WebView2 comes with Windows 11 and current Windows 10.
- The output is one self-contained, unsigned `.exe` (or a folder) from `dotnet publish`.
- If you choose another stack, explain why in your report.

**Before installing anything** (the .NET SDK, a NuGet package, a speech model), check what is already on this PC and ask the user first. Downloads need the user's OK.

Layout:

```
windows/
  Cueline.sln
  Cueline/           the app (tray icon, strip window, settings window, hot keys, speech)
  Cueline.Core/      pure logic, no UI (port of mac/Sources/PresenterCore)
  Cueline.Checks/    a console app of checks, like mac/Sources/PresenterChecks (no test framework needed)
  build.ps1          builds, runs the checks, publishes to windows/build/
  README.md          the Windows version of mac/README.md
```

Load the page from the repo's `mac/web/` folder. Copy it next to the exe at build time; do not fork it. The page loads `src/parse.js` as a fallback; read `strip.html` for how it finds it, and copy that file too.

### 3.1 The bridge (the one shared change you may make to the page)

**Page to native.**
- The page posts messages through `window.webkit.messageHandlers.presenter.postMessage(m)`. This happens in `mac/web/strip.html`, in the `post` function and the `log` helper.
- Add a small shim there: if `window.chrome && window.chrome.webview` exists, post with `window.chrome.webview.postMessage(m)`. Otherwise keep the WebKit path.
- This is the only change to `mac/web/` you should need. Keep the Mac path working, and keep every `tests/presenter-*.test.js` passing.

**Messages the page sends:**

| `type` | When | Fields |
|---|---|---|
| `loaded` | a script loaded | `title`, `lines`, `warnings` |
| `position` | line, pace, playing or mode changed | `line`, `factor`, `playing`, `mode` |
| `openSettings` | the logo was clicked | |
| `dropRequest` | a file was dropped on the page | `name` |
| `error` | a script failed to parse | `message` |

**Native to page.**
- Native calls `window.presenter.<fn>(...)` with JSON-encoded arguments. On Mac this is `Bridge.call` in `PresenterCore/Bridge.swift`; port it with the same NaN and Infinity handling.
- The functions are in `mac/web/strip.js` (the `api` object):
  - `load(name, text)`
  - `configure({ theme, opacity, paperOpacity, textSize, defaultWpm })`
  - `restore({ line, factor })`
  - `setMode(mode, paused)`
  - `play()`, `pause()`, `toggle()`
  - `back()`, `forward()`, `slower()`, `faster()`
  - `clickAt(x, y)`
  - `speech(text)`, `speechReset()`
  - `setStatus(text)`
  - `requestDrop(name)`
- Follow the exact order the Mac app uses at start and after a reload: wait for the sample to load, then configure, then restore the last script and its line. That logic is in `PresenterCore/PageLifecycle.swift` and `AppDelegate.swift`.

### 3.2 The strip window (the core requirement)

| Requirement | Mac way | Windows way to try (verify each) |
|---|---|---|
| Hidden from capture | `sharingType = .none` | `SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)` (0x11, Windows 10 2004 and later). If it is unavailable, do **not** fall back to `WDA_MONITOR`, which shows a black box to viewers. Refuse to show the strip and say why. |
| Above everything, including slideshows | NSPanel at level 499 | `HWND_TOPMOST`. Re-assert it when a slideshow starts (PowerPoint's slideshow window can take topmost); check on a timer or on `EVENT_SYSTEM_FOREGROUND`. |
| Never takes focus | non-activating panel, never key (key only while a follow-up is typed, since 18 Dec 2026; the app is still never activated) | `WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW` (no taskbar button, no Alt-Tab), `ShowWindow(SW_SHOWNOACTIVATE)`, and answer `WM_MOUSEACTIVATE` with `MA_NOACTIVATE`. |
| Page never gets real mouse input | `StripWebView` takes every mouse event, decides click versus drag versus resize, and sends clicks as `presenter.clickAt(x, y)` | Best: host WebView2 with a `CoreWebView2CompositionController` (visual hosting), so your window owns all input. Fallback: keep the WebView2 child window disabled, so mouse input goes to your window. Either way, a click calls `clickAt` in page CSS pixels (mind DPI scaling). A drag moves the window, and the edges and the bottom-right grip resize it. |
| Free resize, top edge fixed, minimum height | `Geometry.swift` | Port `Geometry` as is. Use the same limits: width from 360 up to the monitor's work area; minimum height 70 + 2.9 × text size. |
| Transparent, rounded, two looks | clear window, page draws the look, `NSVisualEffectView` blur for Glass | WebView2 `DefaultBackgroundColor` transparent on a borderless window (for example with `DwmExtendFrameIntoClientArea` margins of -1). For Glass, Windows 11 acrylic (`DWMWA_SYSTEMBACKDROP_TYPE`), with its strength following opacity as on Mac. Where blur is unavailable, Glass is translucent without blur. The page already draws both looks, the halo and the border. |
| No context menu, no reload, no dev tools | context menus blocked, inspector off | `AreDefaultContextMenusEnabled = false`, `AreDevToolsEnabled = false`, `AreBrowserAcceleratorKeysEnabled = false`, zoom control off. |
| No network | content rule list blocks non-file URLs; navigation limited to the web folder | Use `SetVirtualHostNameToFolderMapping` to a local host name, or `file://`. Cancel every `NavigationStarting` outside the web folder. Block every `WebResourceRequested` that is not local. Set the WebView2 user data folder under `%LOCALAPPDATA%\Cueline`. |
| Recovery | the page process dies, so reload and restore the script and line; give up after 3 deaths in a minute, tell the user and show "Strip unavailable" | `CoreWebView2.ProcessFailed`, with the same budget (`PageLifecycle.swift`). |

### 3.3 Everything else to port

- **Tray icon** (Mac: menu bar icon) with the same menu as `StatusMenu.swift`:
  - Open Script, Paste Script, Copy AI Prompt, Recent Scripts (5, newest first)
  - Mode: Steady pace or Follow my voice
  - Pace (disabled in voice mode, shown as a percentage)
  - Pause or Resume, Show or Hide Strip, Settings, Quit Cueline
  - Make the icon from `assets/icon-512.png` (a multi-size `.ico` built at build time). The Mac menu bar icon is a drawn template mark; on Windows use the app icon, or a light and a dark mark following the taskbar theme.
- **Settings window** (Mac: `SettingsWindow.swift`, `SettingsSections.swift`, `SettingsKeys.swift`):
  - The same sections: Script, Playback, Look, Speech, Keys.
  - It is a control panel that stays in step with the strip, the keys and the pill.
  - It opens above the strip and is also excluded from capture.
  - Closing it returns focus to the app that was in front.
  - Open Script from Settings closes Settings, shows the Open dialog, then returns to the slideshow.
- **Global keys** with `RegisterHotKey`:
  - The Mac defaults are Control-Option plus Space, Up, Down, Left, Right and H. On Windows use **Ctrl+Alt** plus the same keys.
  - Warn in the README that Ctrl+Alt+arrows rotate the screen on some Intel graphics drivers.
  - A key that is already taken is refused and shown in Settings, as on Mac.
  - Keys can be changed in Settings.
- **Settings file:**
  - Store it at `%APPDATA%\Cueline\settings.json`, using the **same JSON fields** as `PresenterSettings` in `Settings.swift`, with the same defaults and clamps:
    - theme `paper`
    - `opacity` 0.85 (Glass) and `paperOpacity` 0.97, both clamped 0.1 to 1.0
    - text size and wpm clamps
    - keys
    - `speechLocale`
    - frame
    - `lastScript` (name, text, line)
    - `recents`
  - Old or partial files must decode with defaults.
- **Script files:**
  - `.md`, `.markdown`, `.txt`, `.srt`, `.vtt`, `.json`, `.rtf`, `.docx`, `.doc`.
  - For `.docx`, read `word/document.xml` with `System.IO.Compression` and an XML reader, one paragraph per line, so no package is needed.
  - For `.rtf`, use a hidden WinForms `RichTextBox`.
  - For `.doc` (old binary Word), there is no built-in reader. Refuse with a plain message suggesting saving as .docx, unless the user agrees to another way.
  - Text encodings fall back as in `ScriptFile.swift`.
  - The refusal message for other types matches the page's `dropCheck`.
- **Drop:**
  - The page shows the "Drop to load" hint and posts `dropRequest`; native reads the file.
  - In WebView2, get the dropped file's path with `chrome.webview.postMessageWithAdditionalObjects` (the page passes the `File`; the host reads `CoreWebView2File.Path`), or handle the drop on your window if you own input.
  - Keep a small shim in the page if needed, with the Mac path unchanged.
- **Copy AI Prompt:** port `PresenterCore/ScriptPrompt.swift` **word for word**, and add a check that the text is identical to the Mac text.
- **Memory:** last script, its line and pace, the strip's frame per monitor, recents, look and keys, all restored at start. A frame off-screen (a monitor was unplugged) is moved back onto a visible screen, as `Geometry` does.

### 3.4 Speech on Windows (Follow my voice)

**The hard rule: audio is recognised on this PC only, never sent to a server.** This is why the Windows choice differs from the Mac:

- `Windows.Media.SpeechRecognition` dictation uses Microsoft's online service. **Do not use it.**
- **Option A (no download): `System.Speech` (SAPI) with `DictationGrammar`.**
  - It runs offline and is installed with Windows for its desktop languages (en-US, and others where a desktop recogniser is installed).
  - `SpeechHypothesized` events give live partial results; `SpeechRecognized` gives finals.
  - In .NET 8 it is the `System.Speech` NuGet package from Microsoft.
- **Option B (better accuracy, needs a download): Vosk** (Apache 2.0) with a small model (about 40 to 50 MB per language). It gives live partial results offline.
- **Recommendation:**
  - Start with A.
  - Measure it with the harness below.
  - If it follows clearly worse than the Mac, present B to the user with its size and licence, and download only on their yes.
  - Either way, the Settings Speech language list shows only languages available offline.

**How to feed the page:**
- Port `RunningTranscript` and `Transcript.running` (`PresenterCore/Transcript.swift`): final text plus the latest partial, never losing its last words when a final arrives.
- Send at most one `presenter.speech(text)` every 0.1 s (`Throttle`).
- Call `presenter.speechReset()` whenever the recogniser starts a new transcript, when voice mode is entered, and after a restart.
- Pause stops the microphone; resume starts it.
- On a microphone denial, a missing recogniser or an audio device change:
  - say so in the pill, using `setStatus` with a clear after about 8 s;
  - fall back to steady pace;
  - restart cleanly when a headset is plugged in or removed, and after sleep and wake.
- See `VoiceMode.swift`, `Speech.swift` and `SpeechSessions.swift`.

**Automated speech harness:**
- On Mac, the `say` command was recorded and fed to the recogniser.
- On Windows, use `System.Speech.Synthesis` to write a WAV of a sample script, then feed it with `SpeechRecognitionEngine.SetInputToWaveFile`, or Vosk from the same WAV.
- Drive the page in a hidden WebView2, or drive `follow.js` in Node with the transcript the recogniser produced.
- Record when each line changes. Lines must change at each line's last word, and an ad-lib must not jump lines.
- The Mac numbers to compare against:
  - About 0.3 s latency.
  - A line ending in "v2", said as "version two", moves on at "as" before the next line starts.

## 4. Rules

- **User-facing text:** plain English, short. No em dashes or en dashes anywhere the user can read them (UI, README, messages); use normal hyphens.
- **Nothing leaves the PC:** no telemetry, no update checks, no network calls by the app. The page's network blocking stays.
- **Do not change** `src/`, the Mac app's behaviour, or the page's logic. The only page change is the bridge shim, which must keep the Mac path working, with all Node tests passing.
- **Pure logic gets checks first** (TDD) in `Cueline.Checks`: settings JSON and clamps, geometry, key parsing, transcript, throttle, page lifecycle, prompt text, the docx reader.
- **Keep files under about 300 lines,** one responsibility each, mirroring the Mac split.
- **Git:** commit in small logical steps on `feat/presenter-windows`. Push that branch when done. Ask the user before merging anything into `main` or `feat/presenter`.
- **If the app looks broken, find the cause before changing code.** On Mac, every bad fix came from guessing.

## 5. Verify on this PC (all of it, and write down the results)

### Automated

1. `node` every file in `tests/`: all pass, including the presenter tests, after your page shim.
2. `windows/build.ps1`: builds, runs `Cueline.Checks` with all ok, and publishes the exe.
3. A self-check flag (like the Mac's `--self-check`) that prints:
   - the strip window's extended styles (`NOACTIVATE`, `TOOLWINDOW`, `TOPMOST`);
   - its display affinity (`EXCLUDEFROMCAPTURE`);
   - the WebView2 runtime version;
   - whether dev tools and context menus are off.
4. The speech harness from section 3.4, with its line-change timings.

### By hand

Do what you can yourself and list the rest for the user with clear steps.

5. **Hidden from capture.** The strip and Settings must not appear in:
   - a Teams screen share of the whole screen, with a second person or a test meeting checking;
   - Win+Shift+S;
   - PrintScreen;
   - an OBS display capture.
6. **Above slideshows:**
   - PowerPoint slideshow (F5);
   - Google Slides or a browser in full screen (F11).
7. **Focus:**
   - Click, drag and resize the strip while typing in Notepad. Typing must continue in Notepad.
   - The slideshow keeps keyboard control, so arrow keys still change slides.
8. **Clicks:**
   - The pill pauses and resumes.
   - The logo opens Settings.
   - A right-click shows nothing.
   - No zoom with Ctrl+wheel.
9. **Drag** the strip; **resize** from the edges and the grip. Width and height are free and the top edge stays fixed.
10. **Drop** each file type on the strip: `.md`, `.txt`, `.docx`, `.rtf`. A `.pdf` is refused with the plain message.
11. **Every key**, and changing a key in Settings. A taken key is refused.
12. **Tray menu and Settings:**
    - every item works;
    - the two stay in step with the strip;
    - Settings opens above the strip;
    - Open from Settings returns to the slideshow.
13. **Looks:**
    - Paper and Glass at 10%, 59%, 60%, 85%, 97% and 100%;
    - the halo appears below 60%;
    - each look keeps its own opacity.
14. **Memory:** quit and reopen. The script, line, pace, frame, look and recents all come back.
15. **Displays:**
    - DPI at 100%, 150% and 200%: clicks land where they should;
    - two monitors, and moving the strip between them;
    - unplug the monitor that holds the strip.
16. **Voice:**
    - reads the sample word by word;
    - the next line comes up at each line's end;
    - an ad-lib does not jump;
    - pause stops the microphone (the Windows microphone indicator goes off);
    - works with Wi-Fi off;
    - a headset plugged in or removed mid-talk;
    - sleep and wake;
    - with the microphone turned off for Cueline in Settings, Privacy, Microphone: a plain message and steady pace still works.
17. **Crash recovery:** end the WebView2 process in Task Manager. The strip comes back on the same script and line.
18. **Unsigned exe:** note what SmartScreen shows on first run ("More info", then "Run anyway") and put it in the README.

## 6. Deliverables and report

- `windows/` as above, `windows/README.md`, and the bridge shim in `mac/web/strip.html`.
- **Download files, so anyone can install it without building.** The Mac app is already published on the GitHub release `presenter-v0.1.0` (made by `mac/package.sh`). Do the same for Windows:
  - **Script:** `windows/package.ps1` builds a self-contained `win-x64` publish (and `win-arm64` if it builds and runs). It writes `windows/dist/Cueline-0.1.0-windows-x64.zip`, a portable folder with `Cueline.exe`.
  - **Installer:** also make an installer, `Cueline-0.1.0-windows-x64-setup.exe` or `.msi`. It installs to `%LOCALAPPDATA%\Programs\Cueline`, adds a Start menu shortcut, offers to start with Windows, and uninstalls cleanly from Settings, Apps. Ask the user before installing an installer tool (for example Inno Setup or WiX). If they say no, ship the zip only.
  - **Ignore** `windows/dist/` and `windows/build/` in `.gitignore`.
  - **Verify on this PC:**
    - Install from the installer and run.
    - Uninstall.
    - Unzip the portable zip and run.
    - Note what SmartScreen shows.
  - **Upload** with `gh release upload presenter-v0.1.0 <files> -R Namans12/cueline` (ask the user first; it publishes), then add a "Windows (0.1.0)" line to the release notes.
  - **Links:** replace "Windows: coming soon" in the root `README.md` "Download the presenter app" section with direct links to the files, on `feat/presenter-windows`. Ask the user before changing `main` or `feat/presenter` to match. Add the same links to `windows/README.md`.
- Write `windows/VERIFY.md`:
  - every check from section 5, with pass, fail or not run, the evidence (command output, timings), and screenshots where useful (take them with the strip shown to you, not hidden);
  - any Windows behaviour that differs from the Mac, and why;
  - everything the user still needs to test by hand, as numbered plain steps.
- Push `feat/presenter-windows`, then tell the user:
  - what works;
  - what differs from the Mac;
  - what they still need to check.

## 7. Ask Claude (later phase, not part of the first Windows release)

The Mac app has "Ask Claude during a call" (spec: `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md`). The page (`mac/web/ask.js`, `strip.js`) already draws the Ask and hearing pills and the cards. They stay hidden unless the native side sends `ask.available: true` in the `configure` message, so the Windows app does not change until this phase is built. Build it later with:

- **Call audio:** WASAPI loopback of the default output device. It carries the other people on the call and works with headphones or speakers.
- **Speech:** Vosk on two streams: the loopback ("Them") and the microphone ("Me"). Apply the same transcript turn rule and echo test as `mac/Sources/PresenterCore/AskTranscript.swift`, and never open the microphone when the caller icon is chosen.
- **Claude Code:** run `claude.exe -p` with the same flags and rules as the Mac (`ClaudeLaunch.swift`, `AskPrompt.swift`), prompt on stdin, an empty working folder, API key variables removed. Only the words heard and the script lines near the current line leave the PC, only after the user presses Ask.
- **Page messages:** the same ones as the Mac. From the page: `askPress`, `hearSwitch`, `askCancel`, `askClose`, `askContext`. To the page: `configure` (with `ask: { available, hearing }`), `ask` (the card state: `state`, `note`, `question`, `answer`) and `askContext` (a request for the script lines).
- **Hidden from capture:** every Ask card is part of the strip, so it is covered by the strip's display affinity. Check it in a recording.
