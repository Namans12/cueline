# Cueline for Windows (Presenter)

Cueline is a small tray app that shows your script in a strip at the top of the screen, above your slides. The strip is hidden from screen sharing and recordings, never takes focus from your slides (except while you type a follow-up), and works with no network. Only Ask, which is optional, needs one.

## Download

- [Cueline-0.2.3-windows-x64-setup.exe](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.3/Cueline-0.2.3-windows-x64-setup.exe): the installer (about 87 MB).
- [Cueline-0.2.3-windows-x64.zip](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.3/Cueline-0.2.3-windows-x64.zip): the same app as a portable folder (about 117 MB).

Needs Windows 10 version 2004 or later, or Windows 11, on a 64-bit (x64) PC. There is no Arm build: the speech library Cueline uses (Vosk) ships no Arm version for Windows. Windows 11 on Arm can run the x64 build under emulation, but that has not been tested. The strip uses the Microsoft Edge WebView2 Runtime, which comes with Windows 11 and with an up to date Windows 10. If it is missing, Cueline says so and does not show the strip; install the WebView2 Runtime from https://developer.microsoft.com/microsoft-edge/webview2/.

## Install

**Installer:** run `Cueline-0.2.3-windows-x64-setup.exe`. It installs for you only, with no administrator rights, into `%LOCALAPPDATA%\Programs\Cueline`, and adds Cueline to the Start menu. Tick **Start Cueline when Windows starts** if you want that (it is off unless you tick it). Installing a newer version over it closes Cueline first and keeps your settings.

**Portable:** unzip the zip anywhere and run `Cueline\Cueline.exe`. Keep the files in the `Cueline` folder together: the exe needs the `web`, `models` and `licenses` folders and the DLLs beside it.

### The first run: "Windows protected your PC"

Cueline is not signed with a code signing certificate, so Windows SmartScreen stops the first run of a downloaded copy:

1. Windows shows **Windows protected your PC** with only a **Don't run** button.
2. Click **More info**. The app name and "Publisher: Unknown publisher" appear.
3. Click **Run anyway**.

You only need to do this once per download. Your browser may also warn that the file is not commonly downloaded; in Edge, open the **...** menu on the download, choose **Keep**, then **Show more** and **Keep anyway**. For the zip, you can avoid the warning for every file inside by right-clicking the zip before you unzip it, choosing **Properties** and ticking **Unblock**.

### Uninstall

Settings, Apps, Installed apps, Cueline, **Uninstall**. If Cueline is open, the uninstaller closes it. It removes the app, the Start menu shortcut and the start with Windows entry. It leaves two folders, so a reinstall picks up where you left off; delete them by hand to remove everything (a recap folder you chose is yours and is not touched):

- `%APPDATA%\Cueline`: your settings (`settings.json`: the script and line, pace, look, size, strip position, keys and recent scripts).
- `%LOCALAPPDATA%\Cueline`: the log and the strip's browser data. (The plugin's helper there is removed.)

For the portable copy, quit Cueline and delete its folder; the same two folders hold its settings and data.

## Using it

Cueline lives in the tray: the icons at the right end of the taskbar (it may be under the **^** arrow; drag it onto the taskbar to keep it in view). Click the icon for the menu: Open Script, Paste Script, Recent Scripts, Copy AI Prompt, Mode, Slower, Faster, Pause or Resume, Hide Strip, Settings and Quit Cueline.

Drop a script onto the strip, or use Open Script, to load it. Cueline opens `.md`, `.markdown`, `.txt`, `.srt`, `.vtt`, `.json`, `.rtf` and `.docx` files. Word and RTF files are read on this PC, one paragraph per line. Old Word `.doc` files are refused with a note: open the file in Word, save it as `.docx`, then open that.

Copy AI Prompt copies a prompt you can paste into any chat AI or coding agent; it turns your script, slides, notes or draft into a Cueline presenting script (`<talk-name>.cueline.md`) you can drop on the strip. Click the strip's mode pill to pause or resume, and its logo to open Settings. Settings (the window titled Cueline) is also a control panel: everything in the menu is there too, and it stays in step with the keys and the pill. Cueline's windows open above the strip and, like the strip, never show in a screen share or screenshot.

### Keys

Default keys, which work while any app is in front:

- Ctrl+Alt+Space: pause or resume
- Ctrl+Alt+Up: previous line
- Ctrl+Alt+Down: next line
- Ctrl+Alt+Left: slower
- Ctrl+Alt+Right: faster
- Ctrl+Alt+H: show or hide the strip
- Ctrl+Alt+A: Ask (hold it for a second while it listens to cancel)
- Ctrl+Alt+T: type a follow-up
- Ctrl+Alt+R: show the last answer
- Ctrl+Alt+S: ask about my screen (only while that is switched on)

**If your screen turns sideways** when you press Ctrl+Alt and an arrow key, your graphics driver (some Intel drivers do this) is using those keys to rotate the screen. Turn it back in Windows Settings, System, Display, Display orientation, then choose other keys for Cueline (or turn off the driver's own hot keys in its control panel). To change a key, open Settings, Keys, click the key and press the new keys (Escape cancels); Reset to Defaults puts them all back. A key that another app already uses is refused, and so is one used twice.

### Follow my voice

Choose Follow my voice under Mode and the strip moves word by word as you read; when you say a line's last word, the next line comes up at once. Words and lines ease into place (no motion if Animation effects is off in Windows Settings, Accessibility, Visual effects).

Speech is recognised on this PC only, by Vosk with a small US English model that comes with Cueline. It works offline, and nothing you say leaves the PC. For now it understands English (US) only. Pause with the pause key or the pill: the microphone stops until you resume.

If Windows blocks the microphone, the strip says so and Steady pace still works. To allow it: Windows Settings, Privacy & security, Microphone, turn on **Microphone access**, **Let apps access your microphone** and **Let desktop apps access your microphone**.

### Ask during a call

Not in 0.2.3; it comes with the next version. Ask needs one of these on this PC, signed in with your own plan: [Claude Code](https://claude.com/claude-code), Codex (your ChatGPT login) or Antigravity (your Google login). Choose it in Settings on the Ask page. No API key is used. Antigravity is the slowest: in our tests its answers took 20 to 25 seconds to start, against 2 to 8 for the other two.

1. Press Ctrl+Alt+A, or click **Ask** on the strip. The strip pauses and Cueline listens to the call.
2. When the question has been asked, press it again. The answer appears on the strip.
3. When the answer has steps or points, the line keys (Ctrl+Alt+Down and Up) go through them one by one.
4. Click the **x**, or press the pause key, to go back to your script.

The icon beside Ask says who is heard: the phone is the caller only, and then the microphone is never opened; the microphone is the caller and you. Click it to switch. The call is heard whether you use headphones or speakers.

**What leaves the PC:** speech is turned into words on this PC, and audio never leaves it. When you press Ask the second time, the words heard since the first press, the script lines around your place and this call's last 5 questions and answers go to the assistant you chose, through your own login. If you continue a chat, that chat's history goes too. Cancel, or nothing heard, sends nothing. Cueline keeps none of it after you quit, but a chat you save or continue is kept by the assistant. The parts below say what else can go, and when.

The Ask page has the assistant, **Check connection**, who is heard, and Faster or Smarter answers. If the assistant is not signed in, it says what to run in a terminal.

**Prompts.** While it listens, and on an answer, the card has small buttons: **What should I say?**, **Follow-ups**, **Fact check** and **Sum up**. One click sends the words heard with that instruction. Fact check uses only what the assistant already knows, not the web.

**Earlier answers.** The last 20 answers of the call stay in memory. While a finished answer is up, Ctrl+Alt+Left and Right, or the arrows on the card, go through them. Ctrl+Alt+R brings back the newest.

**Type a follow-up.** Click **Type** on an answer, or press Ctrl+Alt+T, type and press Enter. This is the one time the strip takes the keyboard. Enter, Escape, the x, a click in another app or 30 seconds without a key gives it back.

**Mode and My instructions** (Ask page): the kind of call (General, Sales, Demo, Interview or Support) and up to 1,000 characters of your own. They go with every Ask.

**End Call and Write Recap** (tray menu): sends the call's questions, answers and heard words to your assistant once, and shows a summary and action items on the strip. Then a new call starts. If it fails, the call is kept so you can try again. A file is written only if you choose a folder under **Save recaps to** on the Chats page. Check a recap before you pass it on: names and promises can be heard wrong.

**Ask about my screen** (Ask page, off at first): with **Ask can include my screen** on, Ctrl+Alt+S works like Ask but also takes one picture of the screen under your mouse. Cueline's own windows are not in it; other windows and notifications are. The picture is never saved: Claude Code gets it directly, and for Codex a file is written in `%LOCALAPPDATA%\Cueline\ask` and deleted when the answer ends. Antigravity can't take pictures.

**Keep listening during a call** (Ask page, off at first): from your first Ask until End Call, a new script or quitting, Cueline goes on hearing the call, and your microphone too unless the phone icon is chosen. One press then sends the last 90 seconds at once. The words are kept only in memory, up to 3 hours, and leave the PC only when you Ask or choose End Call. A dot on the hear pill and on the tray icon shows it is on; the dot is hollow while it can't hear, for example while the PC is locked or asleep.

**Chats** (Settings, Chats):

- **Chat:** start a new chat each call, or continue one of your 25 most recent chats, so the answers know what you worked on there.
- **Continue in:** a copy leaves your chat as it was. The chat itself adds your Asks to that chat. Antigravity can only add to the chat itself.
- **Save calls as chats:** off at first. When it is on, the call becomes a chat, and Settings shows the PowerShell line that opens it later, with a Copy button. Antigravity keeps every chat, also with this off and also the one **Check connection** makes.

### The Claude Code plugin

Not in 0.2.3; it comes with the next version. The plugin lets Claude Code show a text on your strip, load a script into it, and see which line you are on. Open Settings, Plugins, and press **Install** beside Claude plugin; it runs your own Claude Code's plugin commands. Then start a new Claude Code session and try "what is on my Cueline strip". Cueline must be open.

Each time it starts, Cueline puts a small helper at `%LOCALAPPDATA%\Cueline\cueline-mcp.exe`, which Claude Code runs. The helper talks to Cueline over a named pipe that only your Windows account can open, and never from another PC. What Claude Code sends to the strip, and the script's name and line, stay between the two programs and your own Claude Code session.

To take it away: `claude plugin uninstall cueline@cueline`, then `claude plugin marketplace remove cueline`.

**Codex and Antigravity** can use the same tools. In Settings, Plugins, press **Add** on their row, then start a new session. It runs their own command, which you can also run yourself in PowerShell: `codex mcp add cueline -- "$env:LOCALAPPDATA\Cueline\cueline-mcp.exe"` or `agy mcp add cueline "$env:LOCALAPPDATA\Cueline\cueline-mcp.exe"`. To take it away: `codex mcp remove cueline` or `agy mcp remove cueline`. Codex may ask before it uses a tool; the [plugin's notes](../claude-plugin/README.md) say how to change that.

## How it differs from the Mac

- **Ask** hears the call with Windows' process loopback, which leaves out Cueline's own sound. If a PC does not offer that, it hears everything the default output device plays. Everything else in Ask works as on the Mac, with these differences:
  - Windows has no permission for screen pictures, so nothing asks. If a picture can't be taken, or Cueline's own windows can't be left out of it, nothing is sent and the card says so.
  - If the microphone is unplugged while Ask listens, Cueline goes on with the call and opens a microphone again when one is there.
  - Antigravity takes its question on a command line, which Windows limits, so its recap gets less of a long call.
- **Settings** has five pages: Strip, Keys, Ask, Chats and Plugins.
- **Glass** is see-through but has no blur behind it. Windows cannot fade a blur with the strip's opacity or clip it to the strip's rounded corners.
- **Old Word `.doc` files** are not read. Save them as `.docx`.
- **One speech language:** English (US), from the bundled model. The Mac uses the languages macOS can recognise on device.
- **Keys** use Ctrl+Alt where the Mac uses Control-Option.
- **Settings** are in `%APPDATA%\Cueline\settings.json` (the Mac keeps them in its preferences; a damaged file is kept there as `settings.json.bad`), and the strip's browser data and the log are in `%LOCALAPPDATA%\Cueline`.
- **The menu** is in the tray at the right of the taskbar, not in a menu bar.

## Checks from the command line

Each prints a report (to the file if you give one) and exits 0 when all is well:

- `Cueline.exe --self-check [file]`: checks the strip window (hidden from capture, never takes focus, always on top), the WebView2 runtime, the page, the tray menu, the keys and the speech model.
- `Cueline.exe --speech-check [file]`: what Follow my voice would use: the model, whether the speech library loads it, the microphone privacy settings and the default microphone (opened and closed at once; nothing is recorded).
- `Cueline.exe --windows-check [file] [--no-focus]`: opens Cueline's own menus, a drop-down, a tooltip, an alert and the Open dialog for a moment, closes them by itself, and checks that each was hidden from capture before it first showed. It opens the tray menu as a tray click does, chooses Resume, and checks that focus goes back to the window that was in front (skipped when Windows does not let it put its own test window in front). It opens the tray menu and its submenus 25 times and checks that no window handles are left behind. Then it ends the strip's own WebView2 processes and checks that the strip comes back on the same line, and that it gives up after 3 restarts in a minute. It sends a display change to its own process with the strip on no screen, and checks that the strip moves to the primary screen with the same size. Last it points WebView2 at an empty folder (in its own process only) and checks that the strip says to install the WebView2 Runtime. The dialogs take focus while they are up, so run it when you are not typing, or add `--no-focus` to leave them out.
- `Cueline.exe --windows-check [file] --only <part>`: one part of it: `capture`, `focus`, `typing`, `menus`, `recovery`, `choices`, `ask`, `recap`, `screen`, `live`, `chats`, `plugin`, `displays` or `startup`. `typing` needs the keyboard for a moment, so `--no-focus` leaves it out too.
- `Cueline.exe --ask-check "question" [file] [--assistant codex] [--model sonnet]`: asks your own assistant (`claude` unless you name `codex` or `antigravity`) that question, as Ask would, and prints where it is, its version, the answer and the times. `--save` keeps the chat, `--twice` or `--second "question"` asks again in it, and `--chat <id>` continues a chat, as a copy unless you add `--in-place`. `--recap` ends with a recap of those questions, and `--picture <file.jpg>` sends that picture along.
- `Cueline.exe --chat-list-check [file]`: reads each assistant's list of recent chats, as Settings does, and prints how many there are. It prints no titles.
- `Cueline.exe --hear-check [file] [--mic] [--plain] [--quiet] [--fresh]`: says one sentence out loud from Cueline, which Ask must not hear, and one from another program, which it must. `--mic` opens the microphone too, `--plain` tests the fallback, `--quiet` plays nothing and listens for 15 seconds, and `--fresh` begins a new transcript between two sentences, as Keep listening does. Run `--mic` in a quiet room: other voices can make its echo check fail.
- `Cueline.exe --windows-check [file] --only ask-live`: one whole Ask from the global key to the card, with a sentence said out loud. Not part of the plain `--windows-check`.
- `Cueline.exe --windows-check [file] --only plugin`: runs the plugin's helper as Claude Code does, against a strip off the screen. It is part of the plain `--windows-check` too. `--only plugin-install` runs Install in the scratch Claude Code folder that `CLAUDE_CONFIG_DIR` names, and does nothing without one. `--only plugin-add` does the same for Codex and Antigravity, with `CODEX_HOME` and `USERPROFILE`.
- `Cueline.exe --settings-snapshot settings.png`: draws the Settings window's five pages into `settings.png`, `settings.keys.png`, `settings.ask.png`, `settings.chats.png` and `settings.plugins.png` without showing it.

## Build from source

Needs the .NET 8 SDK, Windows PowerShell 5.1 or PowerShell 7, and the speech model:

1. The model is not in git. Download `vosk-model-small-en-us-0.15.zip` from https://alphacephei.com/vosk/models, check its SHA-256 against the one in [tools/README.md](tools/README.md#vosk-model) (`30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498`), and unzip it into `windows\models\` so that `windows\models\vosk-model-small-en-us-0.15\am\final.mdl` exists.
2. `windows\build.ps1` builds, runs the logic checks, publishes `windows\build\Cueline\Cueline.exe` with everything beside it, and self-checks it.
3. `windows\package.ps1` runs build.ps1 (or add `-NoBuild` to reuse its output) and makes the download files in `windows\dist\`: the portable zip, the installer and their SHA-256. The installer needs Inno Setup 6 (https://jrsoftware.org/isdl.php); pass `-Iscc <path to ISCC.exe>` if it is not found. The installer script is `windows\installer\Cueline.iss`.
4. Without a Windows PC: the **Windows downloads** workflow (`.github/workflows/release-windows.yml`, run it from the Actions tab) does steps 1 to 3 on a GitHub Windows runner, without the self-check, and keeps the files as an artifact named `cueline-windows`.

## Licences

Cueline comes with Vosk, Kaldi, OpenFst, the Vosk English model, OpenBLAS, CLAPACK, the GCC runtime and winpthreads. Their licences, and which file each covers, are in the `licenses` folder beside `Cueline.exe` (in the repo: `windows\Cueline\licenses\`).
