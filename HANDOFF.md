# Cueline: brief for the next agent

You are taking over Cueline, a browser teleprompter for recording voice-overs against a video. Read this whole brief, then README.md and FORMAT.md, then the code (about 900 lines in `src/`). Ask me before changing anything listed under "Do not change".

## What it is for

I record narration for demo videos (hackathon submissions, product demos, tutorials). An AI agent writes the script; I read it in Cueline while the video plays silently; Cueline gives me a voice track that drops onto the video in perfect sync. I will use it for many projects, so it must work for any script and any video, not just one.

The experience I want: lines light up like Spotify's synced lyrics, I always know what to say next and how fast, and the audio I get out needs no manual alignment.

## Current state (v0.1, works end to end)

- Loads scripts from `.md`, `.txt`, `.docx`, `.srt`, `.vtt`, `.json`, several at once, reorderable; paste/edit in a dialog. Untimed lines are timed from word count (default 150 wpm); timed lines use the given times.
- Optional video (or a built-in clock). Karaoke-style fill per line, upcoming-line pulse, section labels, notes, pronunciation (`{say: ...}`), pacing warnings for lines faster than 3.2 words/s.
- Rehearse (optionally at 0.75x/0.9x), record from the start or from a selected line, takes list with playback over the video, a per-take sync nudge (plus or minus 500 ms), and downloads: aligned WAV, untrimmed backup (webm/m4a), sync.json.
- "Write with an agent" has two prompts: one for a coding agent inside the project (reads the repo, finds the video's timeline from its source or from ffmpeg frames, saves `voiceover.cueline.md`), the default; and one for a chat AI that only knows what is pasted in.
- Tap to time: the clock plays and Space (or a click on the script) sets each line's start; Backspace undoes. Tapped lines get a start only, so the parser ends them from the word count (`Cueline.parse.applyTaps`).
- The side panel is resizable (drag, arrow keys, double-click to reset; stored in localStorage).
- Exports: timed script (.md) and captions (.srt).
- `tools/merge.sh` muxes video + WAV with ffmpeg (cleans and levels the voice). `tools/serve.js` is a zero-dependency static server with HTTP Range support.
- Tests: `node tests/parse.test.js` (parser), `node tests/align.test.js` (sync math, WAV).

Measured sync accuracy (Chrome, fake microphone emitting a beep on an exact video frame): +16 ms from 0:00, +18 ms for a take started at 0:51, +34 ms in clock mode without video. Under one video frame.

## Architecture

No build step, no framework, no npm dependencies. The page opens on a welcome screen; the app sits behind it, `inert` until Enter. Plain scripts (not ES modules) so `index.html` can also be opened from disk. Everything hangs off `window.Cueline`.

| File | Role |
|---|---|
| `index.html` | Layout: header actions, side panel (video, mic, controls, files, pacing, takes), the prompter stage, three `<dialog>`s (edit, agent, settings). |
| `src/styles.css` | Paper and ink palette, CSS variables `--font` and `--readAt` drive the prompter. |
| `src/parse.js` | `Cueline.parse`: `parseCueline(text, {wpm})` returns `{title, settings, cues, warnings}`; converters for SRT/VTT, JSON, DOCX (lazy JSZip); `toSRT`, `toCueline`, `fmtTime`, `parseTime`. A cue is `{start, end, text, say, scene, note, timed, rate, tight}`. |
| `src/recorder.js` | `Cueline.Recorder` (mic, AudioWorklet PCM capture, compressed backup via MediaRecorder, level meter) and `Cueline.audio.align(take, zeroPerf, nudge)` / `wav(pcm, rate)`. |
| `src/prompt.js` | `Cueline.buildAgentPrompt({...})` (coding agent in the project) and `Cueline.buildPrompt({...})` (chat AI): the prompt texts. Keep them in step with FORMAT.md. |
| `src/example.js` | The built-in example script. |
| `src/welcome.js`, `src/welcome.css` | The welcome screen: three bands (one per logo bar) that fill like prompter lines, scrub with the pointer, and slide away on Enter. Shown once per browser tab (`sessionStorage`), skipped with `#app`. Also holds the profile card styles. |
| `src/profile.js` | The profile button and card (ported from ClipClap's ProfileButton/ProfileCard). Profile data is at the top of the file. |
| `src/store.js` | `Cueline.db`: projects (script, files, video Blob) and takes (raw PCM, timing, nudge, backup Blob) in IndexedDB. |
| `src/merge.js` | `Cueline.merge.videoWithVoice(video, pcm, sampleRate)`: copies the video's packets untouched and adds the voice as AAC (Opus in WebM for VP8), after a high-pass, compression (its look-ahead delay is measured and removed) and loudness levelling. Mediabunny 1.65.2 is imported lazily from jsDelivr. |
| `src/comp.js` | `Cueline.comp`: the final track. `defaultChoice` (newest take covering each line), `bounds` (each line's stretch runs to the middle of the gaps), `stitch` (copies samples, 20 ms equal-power crossfades where the take changes), `describe`. |
| `src/timeline.js` | `Cueline.timeline.mount(box, api)`: the block timeline under the video (drag edges or middle, click to select or seek) and `dragTimes` (keeps a line inside its neighbours, at least 0.3 s long). |
| `src/pace.js` | `Cueline.pace`: speech found by level (20 ms blocks, 12 dB over the recording's quiet tenth, short pauses bridged), `analyse` (per line: late start, overrun), `summary`, and `live` (the On pace / Start the line / Running long hint). |
| `src/tour.js` | The first-run tour (four steps, once per browser; Settings > Take the tour replays it). |
| `sw.js`, `manifest.webmanifest` | Offline support (network first for the app's files, cache first for fonts and pinned CDN libraries) and install. Add new `src/` files to `SHELL` in `sw.js`. `tools/icons.js` draws the PNG icons. |
| `src/app.js` | State, rendering, the clock (video or timer), rehearse/record/stop, takes, dialogs, drag and drop, keys, settings in localStorage. Exposes `window.CuelineApp` for tests. |

### How sync works (read before touching recording)

1. On Record, the AudioWorklet starts capturing. Its first message carries `currentFrame` of the first sample. `Recorder._frameToPerf` maps that frame to `performance.now()` using `AudioContext.getOutputTimestamp()`, minus the track's reported input latency (`getSettings().latency`, or 10 ms).
2. The video starts after samples are flowing. The first `requestVideoFrameCallback` gives `expectedDisplayTime - mediaTime * 1000`: the `performance.now()` moment at which video time 0:00 is (or would have been) on screen. In clock mode the same value comes from the timer.
3. `align()` converts the difference into a sample count and trims the front of the recording (or pads silence when the take started mid-video). Sample 0 of the WAV is video 0:00.
4. The nudge slider re-runs `align()` with an extra shift.

Never align from MediaRecorder timing, `Date.now()`, or the `play()` promise; those are tens to hundreds of milliseconds off.

## Do not change without asking

- The script format's existing syntax (people will have script files). Additions are fine.
- WAV-starts-at-0:00 as the export contract.
- Privacy: nothing leaves the browser. No analytics, no uploads, no accounts.
- No build step and no runtime dependencies beyond the lazy JSZip load. If something genuinely needs one (for example ffmpeg.wasm), load it lazily from cdnjs, jsdelivr or unpkg with a pinned version, and only when that feature is used.

## Roadmap, in priority order

1. **Host it.** Done: https://namans12.github.io/cueline/ (GitHub Pages, `main`, root; every push to `main` updates it). Static files, no build step (on Vercel: framework preset Other, no build command, output directory the root). Storage stays in each visitor's browser. GitHub Actions runs every `tests/*.test.js` on push. `tests/shell.test.js` fails if a file the page loads is missing from the offline list in `sw.js`.
2. **Merge in the browser.** Done (Mediabunny, no re-encode of the picture; checked that a burst at 3.000 s lands at 3.000 s in the MP4). A "Download video with voice" button that muxes the WAV into the user's MP4 without ffmpeg on the machine: either ffmpeg.wasm (`@ffmpeg/ffmpeg`, single-thread core so no COOP/COEP headers are needed) or WebCodecs plus an MP4 muxer (copy the video track, encode AAC). Apply the same voice chain as `tools/merge.sh` where feasible (high-pass, compression, loudness normalisation).
3. **Stitch punch-in takes.** Done: "Stop after that line", a Final track card with per-line take picks (kept per project, keyed by line text). Let me record a full take and then re-record single lines; build one WAV per project from the best take per line (crossfade 20 ms at the joins, which is possible because every take is aligned to 0:00).
4. **Timeline editing.** Done: tap to time, and the timeline under the video. Edits write exact times (hundredths when needed) into the script; Cmd/Ctrl+Z undoes.
5. **Better pacing feedback.** Done without speech recognition (Chrome's sends audio to Google, which breaks the privacy rule): a live hint and a per-take report from voice activity. While recording, show if I am ahead or behind (optional: a speech-to-text check with the Web Speech API, local only, off by default).
6. **Projects.** Done: script, files, video and takes per project in IndexedDB, a project list (open, rename, delete, delete everything). Settings stay global in localStorage.
7. **Script quality.** Done: `{pause: 1.5}` after a line and `# Section {wpm: 130}`, in the parser, the prompter, both agent prompts and FORMAT.md. (On-screen caption and B-roll notes in the prompt are still open.)
8. **Accessibility and polish.** Done: dark theme (tokens in `styles.css`, Settings > Theme), first-run tour, and a keyboard and screen-reader pass: script lines and timeline blocks are listboxes with roving focus (arrows, Enter; Alt/Shift+arrows retime a block), a focus ring everywhere, a polite live status line, labelled controls, single-key shortcuts that can be turned off (WCAG 2.1.4), 4.5:1 text contrast in both themes. The prompter highlight and the pacing hint are deliberately not announced, so a screen reader never talks over a take. Checked against Chrome's accessibility tree over CDP; not yet tried with VoiceOver by ear.
9. **Packaging.** Done: PWA manifest, icons and offline cache (checked in headless Chrome with the server stopped). No desktop wrapper: installing the web app covers it.

Each item is done when: it works in Chrome on macOS, the existing tests still pass, new logic has a test in `tests/` (plain Node, no framework), README.md and FORMAT.md describe it, and the sync accuracy check below still passes.

## How to check your work

```bash
node tools/serve.js          # http://127.0.0.1:5173
node tests/parse.test.js
node tests/align.test.js
node tests/merge.test.js
node tests/comp.test.js
node tests/timeline.test.js
node tests/pace.test.js
node tests/shell.test.js
```

End-to-end sync check (in Chrome's console, with a video loaded): replace `navigator.mediaDevices.getUserMedia` with a stream from an `OscillatorNode` through a gain node into `createMediaStreamDestination()`, click Allow microphone, start Record, and in a `requestVideoFrameCallback` switch the gain on for 30 ms when `mediaTime >= 3`. Stop, fetch the take's WAV, find the first sample above 0.1. It must sit within 40 ms of 3.000 s. Repeat for a take started from a later line.

## My preferences

- Plain, direct copy. No filler, no hype, no em dashes; use normal hyphens.
- Keep the paper-and-ink look (background #FAF7F2, ink #1B1F2A, accent #B4472A / #E36B47; colours are tokens on :root, with a dark set), Inter for UI, Fraunces (italic, SOFT 100, WONK 1) for the wordmark and headings, JetBrains Mono for times and code.
- Small, readable code over clever abstractions. Comments explain why, not what.
- Show me a short plan before large changes, then work in small commits.
