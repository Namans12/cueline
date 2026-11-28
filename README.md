# Cueline

A teleprompter for voice-overs. Each line fills in, like synced lyrics, at the moment you should say it. Your voice is recorded in sync with your video, and every take exports as a WAV that starts exactly at 0:00 of the video, so it lines up in any editor with no fiddling.

Everything runs in your browser. Nothing is uploaded.

## Quick start

```bash
git clone https://github.com/Namans12/cueline.git && cd cueline
node tools/serve.js
```

Open http://127.0.0.1:5173 in Chrome or Edge. (Any static server works. The microphone needs `localhost` or `https`.)

The page opens on a welcome screen; press **Enter** to go in. It shows once per browser tab. Add `#app` to the URL to skip it.

1. **Load a script.** Drop files on the page, or use **Open files**: Markdown, plain text, Word (`.docx`), subtitles (`.srt`, `.vtt`) or JSON. Several files are joined in the order you pick them, and you can reorder them. Or **Paste / edit** a script.
2. **Add your video** (optional). Drop an `.mp4` or `.webm`. Without one, the script runs on its own clock.
3. **Allow microphone.** Speak and watch the level bar: aim for the middle.
4. **Rehearse.** The video plays silently and each line fills in at speaking pace. A pulsing dot means the next line is about to start.
5. **Record.** After a countdown, read along. Stop any time, or let it run to the end. Click a line first and tick **Start from the selected line** to re-record just one part.
6. **Check and download.** **Play with video** plays the take over the video. If it feels early or late, nudge the **Sync** slider. Then download **Voice WAV (starts at 0:00)**.

## Writing a script with an agent

**Write with an agent** builds a prompt from a few answers (what the video is, length, audience, tone, facts to use, and the on-screen moments if the video exists). Paste it into any AI chat or coding agent; it answers with a script in Cueline's format, which you paste back with **Paste / edit**. A coding agent that can read your project writes the most accurate scripts.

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
Check #64 caught it. {say: Check sixty-four caught it.}
```

The full reference is [FORMAT.md](FORMAT.md). Examples are in [examples/](examples/). From a loaded script you can also download a **timed script** (every time written out) and **captions (.srt)** for YouTube or your editor.

## Putting the voice on the video

Every WAV starts at video time 0:00, including takes recorded from the middle (they begin with silence). So:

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

Settings: text size, reading-line height, speaking rate for untimed lines, countdown, rehearsal speed (0.75x to 1x), microphone, noise suppression, and mirrored text for teleprompter glass.

Keys: **P** rehearse, **R** record, **Esc** stop, **Left/Right** move 5 seconds.

## Browser support

Built and tested in Chrome. Edge works the same. Safari and Firefox load scripts and rehearse; recording there is less tested (Firefox has no `requestVideoFrameCallback`, so the sync falls back to the `playing` event and the slider matters more).

## Tests

```bash
node tests/parse.test.js
node tests/align.test.js
```

No dependencies. `.docx` support loads JSZip from cdnjs the first time you open a Word file.

## License

MIT
