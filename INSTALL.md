# Install and set up Cueline Presenter (Mac 0.2.3, Windows 0.2.1)

A step-by-step guide for your own Mac and for anyone else's Mac or Windows PC. Cueline is a teleprompter strip at the top of the screen. It is hidden from screen shares and recordings. On a Mac (macOS 26), Ask answers questions during a call through your own Claude Code, Codex or Antigravity.

Downloads: https://github.com/Namans12/cueline/releases/latest for Mac, https://github.com/Namans12/cueline/releases/tag/presenter-v0.2.1 for Windows (0.2.2 and 0.2.3 changed only the Mac app). Full details: [mac/README.md](mac/README.md) and [windows/README.md](windows/README.md). Known issues: [fixes.md](fixes.md). A 4-page version to send with the app: [docs/Cueline-Quick-Start.pdf](docs/Cueline-Quick-Start.pdf).

| Computer | File | Needs |
|---|---|---|
| Mac | `Cueline-0.2.3-mac.dmg` (or `.zip`) | macOS 14 or later, Apple silicon (M1 or later). Ask needs macOS 26. |
| Windows | `Cueline-0.2.1-windows-x64-setup.exe` (or the portable `.zip`) | Windows 10 version 2004 or later, or Windows 11, 64-bit x64. No Ask yet. |

## Mac

### 1. Install

Pick one way.

**A. One line in Terminal (easiest; no "damaged" warning).** Open Terminal (Applications, Utilities), paste this line and press Return:

```bash
curl -fsSL https://raw.githubusercontent.com/Namans12/cueline/main/mac/install.sh | bash
```

It downloads the latest release, puts Cueline in Applications and opens it.

**B. The disk image.**
1. Download `Cueline-0.2.3-mac.dmg` from the release page and open it.
2. Drag Cueline onto Applications.
3. Open Cueline from Applications. If macOS says it is "damaged" or offers only "Move to Bin", nothing is wrong: the app is not signed by an Apple developer. Run this in Terminal, then open it again:

   ```bash
   xattr -dr com.apple.quarantine /Applications/Cueline.app
   ```

   If macOS instead says Apple cannot check it, go to System Settings, Privacy & Security, scroll down and click **Open Anyway**.

**C. Build it yourself** (also works on Intel Macs):

```bash
xcode-select --install
git clone https://github.com/Namans12/cueline.git && cd cueline
./mac/build.sh
open mac/build/Cueline.app
```

Updating: quit Cueline (menu bar icon, Quit), then do A or B again. Your settings stay.

### 2. First run

Cueline lives in the menu bar (top right). There is no Dock icon. Its strip appears at the top of the screen.

1. Drop a script (`.md`, `.txt`, `.docx`, `.rtf`, `.srt`, `.vtt`, `.json`) on the strip, or use Open Script in the menu.
2. Keys: Control-Option-Space pauses or resumes, Control-Option-Up or Down moves a line, Control-Option-Left or Right changes the pace, Control-Option-H shows or hides the strip. All keys can be changed in Settings, Keys.

### 3. Permissions

macOS asks for each one the first time a feature needs it. Click Allow. If you missed a prompt, turn it on in System Settings, Privacy & Security.

| Permission | Needed for |
|---|---|
| Microphone | Follow my voice; Ask with the mic icon |
| Speech Recognition | Follow my voice; Ask |
| Screen & System Audio Recording | Ask hearing the other person on the call; Ask about my screen |

After installing a new version, macOS may ask again. If a feature says it has no permission but the switch looks on, remove Cueline from that list with the minus button, add it again with the plus button, and reopen Cueline.

### 4. Set up Ask (macOS 26)

1. Install and sign in to at least one assistant on that Mac:
   - **Claude Code:** install it, then run `claude` in Terminal and type `/login`.
   - **Codex:** install it, then run `codex login` (ChatGPT login).
   - **Antigravity:** install it and sign in with Google (`agy`).
2. Open Cueline's Settings, Ask. Choose the Assistant and press **Check connection**. It should say `Connected (...)`.
3. On a call, press Ask on the strip (or Control-Option-A) when a question comes up, then again when it is finished. The answer shows on the strip.
4. Optional, all off by default, in Settings, Ask: Mode and My instructions, Keep listening during a call, Ask about my screen, saving calls as chats, and the recap file.

Nothing leaves the Mac until you press Ask, a chip or End Call. Audio never leaves it. No API key is used, only your own login.

### 5. Optional: the plugin

It lets Claude Code, Codex or Antigravity put text or a script on your strip. In Settings, press **Install** on the Claude plugin row, or **Add** on the Codex or Antigravity row. Then start a new session of that assistant.

## Windows

1. Download `Cueline-0.2.1-windows-x64-setup.exe` from the [0.2.1 release page](https://github.com/Namans12/cueline/releases/tag/presenter-v0.2.1) and run it.
2. If Windows says "Windows protected your PC", click **More info**, then **Run anyway**. Your browser may also ask you to keep the file: choose Keep.
3. The installer needs no administrator rights. Tick **Start Cueline when Windows starts** if you want that.
4. Cueline lives in the tray at the right end of the taskbar (maybe under the **^** arrow). Drop a script on the strip, or use Open Script.
5. Keys: Ctrl+Alt+Space, Ctrl+Alt+Up or Down, Ctrl+Alt+Left or Right, Ctrl+Alt+H. If the screen turns sideways on Ctrl+Alt+arrows (some Intel graphics drivers), pick other keys in Settings, Keys.

Portable instead: right-click the zip, Properties, tick **Unblock**, unzip it anywhere and run `Cueline\Cueline.exe`. Keep the folder's files together.

If the strip does not show and Cueline says WebView2 is missing, install the Microsoft Edge WebView2 Runtime from https://developer.microsoft.com/microsoft-edge/webview2/.

## Problems

| What you see | What to do |
|---|---|
| Mac: "Cueline is damaged" or "Move to Bin" | `xattr -dr com.apple.quarantine /Applications/Cueline.app`, or install with the one line in Terminal |
| Mac: no strip, no menu bar icon | Open Cueline from Applications; check the menu bar is not full (hidden by the notch) |
| Mac: Ask says the assistant is not signed in | Run `claude` and `/login` (or `codex login`, or sign in to `agy`), then Check connection |
| Mac: Ask hears only you, never the caller | Allow Screen & System Audio Recording for Cueline and reopen it |
| Mac: Ask is not offered | It needs macOS 26; Settings, Ask says so on older macOS |
| Windows: SmartScreen blocks it | More info, Run anyway |
| A key does nothing | Another app has it: choose another key in Settings, Keys |

## Remove Cueline

**Mac:** quit Cueline, then delete these. Each line is safe to skip if the path is not there.

```bash
rm -rf /Applications/Cueline.app
defaults delete app.cueline.presenter
rm -rf ~/Library/Application\ Support/Cueline ~/Library/Caches/app.cueline.presenter ~/Library/WebKit/app.cueline.presenter
tccutil reset All app.cueline.presenter
```

If you added the plugin, also take it away:

```bash
claude plugin uninstall cueline@cueline
claude plugin marketplace remove cueline
codex mcp remove cueline
agy mcp remove cueline
```

Chats that Ask saved stay in your assistant's own history; delete them there like any other chat.

**Windows:** Settings, Apps, Installed apps, Cueline, Uninstall. Then delete `%APPDATA%\Cueline` and `%LOCALAPPDATA%\Cueline` to remove settings and data.
