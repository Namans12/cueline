# Cueline

A teleprompter for voice-overs. Each line fills in, like synced lyrics, at the moment you should say it. Your voice is recorded in sync with your video, and every take exports as a WAV that starts exactly at 0:00 of the video, so it lines up in any editor with no fiddling.

Everything runs in your browser. Nothing is uploaded.

## Download the presenter app

Cueline Presenter is a desktop teleprompter for presenting on calls. Your script sits in a strip at the top of the screen, above your slides; it moves at a steady pace or follows your voice word by word, and it never shows in a screen share or recording. Speech is recognised on your computer only.

- **Mac** (macOS 14 or later, Apple silicon Macs (M1 or later); not Intel Macs): [Cueline-0.2.1-mac.dmg](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-mac.dmg), or the [zip](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-mac.zip). Open the disk image and drag Cueline into Applications. If macOS says Cueline is "damaged" or offers only "Move to Bin", it is the missing Apple signature, not a broken app. Install it with one line in Terminal instead: `curl -fsSL https://raw.githubusercontent.com/Namans12/cueline/main/mac/install.sh | bash`. Other ways, including building it yourself (also works on Intel Macs), are in [mac/README.md](https://github.com/Namans12/cueline/blob/main/mac/README.md#installing-on-another-mac).
- **Windows** (Windows 10 version 2004 or later, or Windows 11; 64-bit x64 PCs): [Cueline-0.2.1-windows-x64-setup.exe](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-windows-x64-setup.exe), or the portable [zip](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-windows-x64.zip). The installer needs no administrator rights. The first time, Windows SmartScreen says "Windows protected your PC" because the app is not signed: click More info, then Run anyway.

Step-by-step install and setup for Mac and Windows, and how to remove it: [INSTALL.md](INSTALL.md), or the 4-page [quick-start PDF](docs/Cueline-Quick-Start.pdf) to send along with the app.

The app's code is on the [`main`](https://github.com/Namans12/cueline/tree/main) branch: the Mac app in `mac/` (see [mac/README.md](mac/README.md)) and the Windows app in `windows/` (see [windows/README.md](windows/README.md)).

On a Mac, Ask answers questions during a call through your own Claude Code, Codex (ChatGPT login) or Antigravity (Google login), as numbered steps when you ask for them, and can continue one of your chats (in a copy of it or in the chat itself, your choice; Antigravity always adds to the chat itself. A Claude Code copy is a new chat given the picked chat's recent conversation as text, about the last 12,000 characters, with its tool lists and tool steps left out) or save each call as a chat to open later: see [mac/README.md](mac/README.md#ask). Ask runs your assistant answer-only, with its tools off and without your own MCP servers (if an assistant still tries to use a tool, Ask stops it and says so) (Antigravity's own web search stays on, and its MCP servers may start but every call to them is refused). The [plugin](claude-plugin/README.md) lets Claude Code, Codex or Antigravity put text and scripts on your strip: press Install or Add in Settings. Hand tests: [docs/TESTING.md](docs/TESTING.md).

## Quick start

```bash
git clone https://github.com/Namans12/cueline.git && cd cueline
node tools/serve.js
```

Open http://127.0.0.1:5173 in Chrome or Edge. (Any static server works. The microphone needs `localhost` or `https`.)

The page opens on a welcome screen; press **Enter** to go in. It shows once per browser tab. Add `#app` to the URL to skip it.

1. **Load a script.** Drop script files on the script (the right side), or use **Open files**: Markdown, plain text, Word (`.docx`), subtitles (`.srt`, `.vtt`) or JSON. Several files are joined in the order you pick them, and you can reorder them. Or **Paste / edit** a script.
2. **Add your video** (optional). Drop an `.mp4`, `.webm` or `.mov` on the video panel (the left side); dragging a video and a script together lights up both sides. Without one, the script runs on its own clock.
3. **Allow microphone.** Speak and watch the level bar: aim for the middle. Use the computer's own or a USB microphone: a Bluetooth headset (AirPods and the like) records at 16 or 24 kHz while its microphone is on, which sounds like a phone call, and Cueline warns you if it sees one. You can still listen on the headset.
4. **Rehearse.** The video plays silently and each line fills in at speaking pace. A pulsing dot means the next line is about to start.
5. **Record.** After a countdown, read along. Stop any time with **Esc**, or let it run to the end. Fluffed the opening? Press **R** (the button now says **Start over**) to stop and begin the take again; the take so far is kept in the list, and anything under a second is dropped. **Esc** during the countdown cancels it. If the microphone is not on yet, Record turns it on first; if it stalls, was unplugged or went to sleep, Record turns it on again by itself, and if that does not help it says exactly what to check. It never sits there frozen: every start-up step gives up after a few seconds. Click a line first and tick **Start from the selected line** to re-record just one part. While you rehearse or record with the microphone on, a small hint above the script says **On pace**, **Start the line** or **Running long**, and each take lists the lines you started late or ran over. It works from when you are speaking, measured on your machine: no speech recognition, nothing sent anywhere.
6. **Check and download.** **Play with video** plays the take over the video. If it feels early or late, nudge the **Sync** slider. Then download **Voice WAV (starts at 0:00)**.

## Projects

Your work is saved as you go, in this browser only: the script and its files, the video, and every take with its sync setting. A reload or a closed tab loses nothing. Click the script's name at the top (or the folder button) to see your projects, start a new one, rename, open or delete them. Clearing your browser's site data for Cueline deletes them, so download the WAVs you want to keep.

## Writing a script with an agent

**Write with an agent** gives you a prompt to copy. Cueline never calls an AI itself, and the hosted page never sees your project: the agent runs on your machine, and you bring its file back.

- **Agent in your project** (the default): for Claude Code, Codex or any agent working in your project's folder. Every field is optional. The prompt has the agent read the README and docs for facts, find the demo video and work out what is on screen and when (from the code or plan that made the video, or from frames it pulls with ffmpeg), then save a timed script such as `voiceover.cueline.md`. Drop that file and the video on Cueline.
- **Chat AI**: for a chat that cannot see your project. You describe the video, paste the facts and list the on-screen moments; it answers with a script you paste back with **Paste / edit**.

## The timeline

Under the video, every line is a block on a timeline (dark: timed, grey: timed from its word count, an orange underline: too fast to say). Drag a block's middle to move the line, or its left or right edge to change when it starts or ends; it never overlaps its neighbours. Click a block to select its line, or empty space to jump there. Each edit is written into the script with its exact times. **Cmd+Z** (Ctrl+Z on Windows) undoes timeline and tap-to-time edits, and brings back the script you replaced by pasting or opening another. **Shift+Cmd+Z** (Ctrl+Shift+Z) redoes. Undo stays within the open project.

## Timing a script by tapping

Have a script with no times, or with times that are off? Click **Tap to time** (or press **T**). The video plays (at the rehearsal speed, if you set a slower one) and you press **Space**, or click the script, as each line should start. **Backspace** undoes the last tap and rewinds a little. Press **Esc** to finish. If you change the script while tapping, tapping stops and those times are dropped. Tapped lines get their start times; each one's end comes from its word count and never runs into the next line. Lines you did not reach keep what they had. Download the timed script to keep the result. To redo one part, click a line, tick **Start from the selected line**, and tap from there.

## Script format

Plain Markdown. Times are optional.

```markdown
---
title: My demo
wpm: 150
---

# Opening
[0:00.8 - 0:03.4] Every codebase is built on decisions.
[0:03.6] A patch can pass review and still quietly break one.
A line with no time is timed from its word count.
> A note to yourself, never read aloud.
Check #64 caught it. {say: Check sixty-four caught it.} {pause: 1}

# Results {wpm: 140}
Lines in this section are paced at 140 words a minute.
```

The full reference is [FORMAT.md](FORMAT.md). Examples are in [examples/](examples/). From a loaded script you can also download a **timed script** (every time written out) and **captions (.srt)** for YouTube or your editor.

## Re-recording a line

Fluffed one line? Click it in the script, tick **Start from the selected line** and **Stop after that line**, and press **Record**: the take starts 1.5 seconds before the line and stops a second after it. The button always says where it will start (**Record**, **Record from 12**, **Record line 12**), and stays that way so you can redo the line. Press **Esc** (with nothing running) to drop the selected line and go back to recording the whole script. Once you have two or more takes, a **Final track** appears above them: it uses the newest take that covers each line, and each join goes in the pause between the two lines, found from the audio itself (so a line you started a little early keeps its first word), with a short crossfade, and you can play it, download it as a WAV or as your video with the voice, or pick a different take for any line under **Choose the take for each line**. Every take starts at 0:00, so the joins stay in sync. Each take says which lines it covers and which of them it gives the final track; the bin button deletes one, and **Delete unused takes** clears out the ones the final track does not use.

## Putting the voice on the video

**Download video with voice** on a take does it in the browser: your video's picture is copied untouched (no re-encode, so it takes a second or two), and the voice is cleaned up (high-pass, gentle compression, levelled to -16 LUFS measured the standard way, ITU-R BS.1770, with a peak limiter at -1.5 dBFS) and added as AAC (a 16 or 24 kHz headset recording is converted to 48 kHz first). The video tools load from jsDelivr the first time you use it.

Every WAV also starts at video time 0:00, including takes recorded from the middle (they begin with silence). So:

- **In an editor** (iMovie, CapCut, Premiere, DaVinci Resolve): place the WAV at the very start of the timeline.
- **From the terminal** (needs ffmpeg), which also cleans and levels the voice:

  ```bash
  tools/merge.sh my-video.mp4 my-take.wav
  ```

  Add a fourth argument to shift the voice, in seconds: `0.05` is 50 ms later, `-0.05` earlier.

### How the sync works

The app records raw audio samples through an AudioWorklet and knows, for the first sample, the exact moment it was captured on the browser's high-resolution clock. For the video it reads, from `requestVideoFrameCallback`, the moment each frame is shown on screen. From those two it computes where video time 0:00 falls inside the recording and trims (or pads) the audio to match. In tests with a scripted beep fired on an exact video frame, the beep landed 16 to 18 ms late in the exported WAV: under one frame of video. The **Sync** slider covers any remaining difference from your microphone or Bluetooth headset.

Each take also has a **backup recording** (the browser's own compressed file, untrimmed) and a **sync.json** describing how the WAV was cut.

## Settings and keys

Settings (the sliders button at the top right): text size, reading-line position, speaking rate for untimed lines, countdown, rehearsal speed (0.75x to 1x), microphone, noise suppression, mirrored text for teleprompter glass, single-key shortcuts on or off, and the theme (**Light**, **Dark**, or **Match the system**, the default). **Take the tour** in Settings replays the four-step tour shown on first use.

Keys: **P** rehearse, **R** record (or start over while recording), **T** tap to time, **Esc** stop or cancel the countdown (with nothing running, it drops the selected line), **Left/Right** move 5 seconds, **Cmd/Ctrl+Z** undo a timeline or tap edit or a replaced script, **Shift+Cmd/Ctrl+Z** redo.

Drag the divider between the side panel and the script to make the video bigger or smaller (or focus it and use the arrow keys). It stops where the whole video would no longer fit the window. Double-click it to reset. The width is remembered.

## Keyboard and screen readers

Everything works without a mouse, and every control has a visible focus ring.

- **Script:** Tab to the script, then **Up/Down** go from line to line (the prompter follows) and **Enter** or **Space** selects a line, like clicking it.
- **Timeline:** Tab to it, then **Left/Right** go from line to line and **Enter** selects. **Alt+Left/Right** moves the line, **Shift+Left/Right** moves its start, **Shift+Alt+Left/Right** moves its end, a tenth of a second per press. A run of presses on one line is one undo step.
- **Divider:** **Left/Right** resize the side panel (**Shift** for bigger steps), **Home** resets it.
- **Dialogs** keep focus inside until closed (**Esc**), then return it to the button that opened them. In **Write with an agent**, **Left/Right** switch between the two kinds of prompt.

For screen readers (tested against Chrome's accessibility tree, which VoiceOver reads): each line is read with its number, times and words; buttons say their shortcut; the status line under Record is announced (countdown, recording, take saved, video ready). The moving highlight and the pacing hint stay silent on purpose, so nothing talks over a take. If single-letter shortcuts clash with your screen reader, turn them off in Settings; the buttons still work. Text meets 4.5:1 contrast in both themes, and animations stop when the system asks for reduced motion.

## Install and offline use

Cueline is a web app you can install: in Chrome or Edge, use **Install** in the address bar (or the menu) to get it in its own window, with an icon. After one visit it also works offline: the app's files are kept by a service worker, and your projects are already in the browser. Online, it always loads the latest version first. The icons are drawn by `node tools/icons.js`.

## Hosting it

Cueline is static files with no build step, so any static host works. On Vercel: import the repository, choose the **Other** framework preset, leave the build command empty and the output directory as the root. Every push to main then redeploys.

Hosting changes nothing about privacy or storage. The server only sends the app's files; your scripts, videos and takes are saved in the visitor's own browser (IndexedDB), never on the server. That means:

- Projects belong to one browser on one device. Open the hosted page in another browser or on another computer and it starts empty.
- `localhost` and the hosted address are separate sites to the browser, so each has its own projects. Pick one for real work.
- Clearing the site's data in the browser deletes them. Download the WAVs or MP4s you want to keep.

## Browser support

Built and tested in Chrome. Edge works the same. Safari and Firefox load scripts and rehearse; recording there is less tested (Firefox has no `requestVideoFrameCallback`, so the sync falls back to the `playing` event and the slider matters more).

## Tests

```bash
for f in tests/*.test.js; do node "$f" || break; done
```

GitHub Actions runs the same on every push (`.github/workflows/test.yml`). No dependencies. `.docx` support loads JSZip from cdnjs the first time you open a Word file, and **Download video with voice** loads Mediabunny 1.65.2 from jsDelivr the first time you use it.

## License

MIT

## Presenting on a Mac

A small Mac menu bar app shows your script in a strip that stays out of screen shares and never steals focus from your slides (except while you type a follow-up to Ask). [Download it](#download-the-presenter-app), or see [mac/README.md](mac/README.md) to build it.
