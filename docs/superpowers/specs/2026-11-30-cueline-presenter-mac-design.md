# Cueline Presenter (Mac): design

Date: 30 Nov 2026. Status: approved by the user on 30 Nov 2026, with the proposed default keys and the name "Cueline Presenter". Updated 1 Dec 2026 to match what was built and signed off; the sections "As built" and "Known limits" below are the current word where they differ from earlier text.

## Why

The user presents on video calls (Microsoft Teams first) and wants to read a script while doing it. The script must sit on their own screen and never be seen by the people on the call, even when they share their whole screen. Cueline today is a browser teleprompter for voice-overs; this is a separate, small Mac app for live presenting that reuses Cueline's script format and look.

A test on the user's Mac (macOS 27, 30 Nov 2026) settled the key risk: a window with `NSWindow.sharingType = .none` was not seen by the other side of a Teams whole-screen share, while a normal window was.

## What it is

A floating strip near the top of the screen (under the camera) that shows a few lines of the script, with the current line lit the way Cueline lights it. Two ways of moving through the script:

1. **Steady pace:** lines advance at a speaking rate the user can change while it runs.
2. **Follow my voice, word for word:** the app listens through the microphone, recognises speech on the Mac, and moves word by word as the user reads. It waits while the user is silent.

A later milestone adds a third mode, **follow by points**, for users who glance at a point and talk around it (see Milestones). The user asked for both voice modes, word for word first.

One key pauses at the current line and the same key resumes from there. Keys work from any app, because PowerPoint or Teams has focus while presenting.

```
  ┌──────────────── (just under the camera) ─────────────────┐
  │ ≡ Cueline  Talk · Intro          (Steady · 100%)  2 / 23 │  top bar
  │   Every codebase is built on decisions.                  │  past, dimmed
  │   A patch can pass review and still break one.           │  current, lit as spoken
  │   Patch Precedent checks it against the ADR behind it.   │  next
  │ ───────────                                            ◢ │  progress, grip
  └──────────────────────────────────────────────────────────┘
```

## Goals

- The strip is always excluded from screen capture (`sharingType = .none`). There is no setting to turn this off.
- The strip floats above every window, including a full-screen PowerPoint slideshow and full-screen Teams, and shows on every Space.
- The strip never takes focus, except while you type a follow-up (18 Dec 2026, Ask ruling R3: the panel is key only while its follow-up field is open, and the app is never activated). Clicking it, dragging it or pressing the app's keys leaves PowerPoint or Teams as the active app.
- Scripts in Cueline's formats load by Open, by drag-and-drop onto the strip, or by paste: Cueline Markdown, plain text, `.srt`, `.vtt`, JSON. They are read by Cueline's own `src/parse.js`, so both apps read a script the same way. Word (`.docx`, `.doc`) and `.rtf` files are converted to plain text on the Mac by Swift, one paragraph per line, then read the same way.
- Section headings and `>` notes show dimmed and are never followed by voice. `{say: ...}` text is what the voice mode listens for; the written text is what is shown.
- Video times in a script are ignored: there is no video while presenting. Every line is timed from its word count at the current pace (`wpm` from the script or the app's setting; `{wpm: n}` on a heading and `{pause: n}` still apply).
- Steady pace and word-for-word voice following, both with pause and resume.
- Global keys for: pause/resume, back one line, forward one line, slower, faster, show/hide the strip.
- A menu bar icon for: Open script, Paste script, recent scripts, Copy AI Prompt, mode (Steady / Follow my voice), pace, show/hide the strip, settings, quit.
- Settings: the full control panel (see "As built"): the script, playback, the look, text size, the speech language and the keys.
- The app remembers the strip's position and size, the last script, the line reached in it, and the settings.

## Non-goals

- Windows or Linux.
- Recording audio or video, or anything to do with Cueline's video sync, takes or exports.
- Editing scripts inside the app (paste replaces; editing happens in Cueline or a text editor).
- Any network use for scripts (Cueline's web app loads JSZip from a CDN for `.docx`; this app converts Word files with macOS instead and makes no network requests).
- App Store, notarisation or distribution to others. It is built and run on the user's Mac.

## Anti-goals (a failure even if it works)

- The strip appears in any screen share or recording on the user's Mac.
- Any audio or script text leaves the Mac. Speech recognition is on-device only; if on-device recognition is unavailable, the voice mode is unavailable and says why. It never falls back to a server.
- The app steals focus from PowerPoint or Teams, or a default key clashes with presenting (arrow keys, Space, Page Up/Down and F5 belong to PowerPoint).
- The voice mode jumps to the wrong place on its own. Staying put is always better than a wrong jump; the user can press forward.
- Cueline's web app changes behaviour, gains a build step, or its tests break.

## Approaches considered

- **A. Fully native (Swift draws the strip).** Smoothest word highlighting, one language. Duplicates Cueline's look in Swift.
- **B. Native shell with a Cueline web view inside (chosen by the user).** Swift owns the window, keys, menu and speech; the strip is a small web page built from Cueline's code (its `parse.js` and its line styles), so the look and the parsing stay identical to Cueline. Costs a bridge between Swift and JavaScript; every position update crosses it.
- **C. Electron or Tauri.** Dropped: cross-platform buys nothing for a Mac-only app; Electron cannot use the browser speech API and would need Vosk (about 40 MB, slower); Tauri needs Rust installed.

## How it is built (decided)

**Where:** in the Cueline repository, in a new `mac/` folder, so the strip page can use Cueline's `src/parse.js` and styles directly instead of a copy that drifts. Cueline's web app files are not changed, except that `parse.js` may gain extra exports (for example its timing function) if every existing test still passes. (My call: same repo, to keep one parser.)

**Swift side (`mac/`)**, built with Swift Package Manager from the command line plus a script (`mac/build.sh`) that assembles and ad-hoc signs `Cueline.app` (the app is named Cueline). No Xcode project; the Mac has the Swift toolchain but not Xcode.
- The window: an `NSPanel`, borderless and non-activating, `sharingType = .none`, a window level above full-screen apps, collection behaviour that joins all Spaces and full-screen spaces, movable by dragging, resizable, in one of two looks (see "As built").
- The content: a `WKWebView` that loads only files bundled in the app. All other navigation and network requests are blocked.
- Keys: registered with Carbon's `RegisterEventHotKey`, which needs no Accessibility permission.
- Menu bar: an `NSStatusItem`. The app runs as a menu bar app with no Dock icon (`LSUIElement`). (My call.)
- Speech: Apple's on-device speech recognition, streaming partial results. On macOS 26 and later the builder should prefer `SpeechAnalyzer` with `SpeechTranscriber`; `SFSpeechRecognizer` with `requiresOnDeviceRecognition = true` is acceptable if it is better on macOS 27. Either way, recognition is on-device only, and the first use may download Apple's on-device model through the system.
- Permissions: microphone and speech recognition, asked only when the user first turns on the voice mode, with plain usage strings.

**Web side (`mac/web/`)**
- `strip.html`, `strip.css`, `strip.js`: draws the visible lines in Cueline's style (the `.l` line, its fill gradient, past and next colours, dimmed notes), scrolls so the current line stays at the reading position, and shows a small status pill (see "As built").
- Steady pace runs its clock in the page, like Cueline, so the fill is smooth; Swift sends play, pause, pace and jump commands.
- `follow.js`: the word matcher (below). It runs in the page so it shares Cueline's word splitting and can be tested with Node like Cueline's other tests. Swift sends it the recogniser's partial transcripts; it decides the position and redraws.
- Fonts: Inter is bundled with the app (SIL Open Font License) so the strip looks like Cueline with no network. (My call.)

**The bridge:** Swift calls named functions on a `window.presenter` object (load script text and file name, set mode, pause, resume, pace, back, forward, speech partial); the page posts messages back through `webkit.messageHandlers` (script loaded with N lines, parse warnings, position changed, errors). The builder defines the exact message shapes.

**Following word for word (`follow.js`):**
- The script becomes a list of spoken tokens (lower case, punctuation removed, `{say:}` text used where present, numbers kept as written in `{say:}`), each knowing its line and its index in the shown words.
- Each partial transcript is tokenised the same way. Its last few words are aligned against a window of the script from a little behind the current word to a few dozen words ahead, allowing for misheard words (fuzzy match on tokens).
- The position moves forward only when several recent words agree (for example 3 in a row, or most of the last 4), so repeated phrases and ad-libs do not cause jumps. A small step back is allowed only on a strong match (the user re-reads a sentence).
- Silence or off-script talk leaves the position where it is. Pausing ignores speech until resumed.
- Shown: spoken words in full ink, the current word marked, the rest unread.
- The builder sets the exact window sizes and thresholds and proves them with tests.

## Calls made after the builder check (mine, open to correction)

- **Pace.** The script's own `wpm` (front matter and `{wpm:}` headings) sets each line's base timing, as in Cueline; the app's default pace applies only when the script sets none. Slower and faster change a speed factor on top (for example 80% to 150%, in 5% steps), so sections keep their relative pace. The strip shows the factor as a percent ("Steady · 100%"), with no words per minute. The factor is remembered.
- **Speech language.** Default: the Mac's system language if on-device recognition supports it, otherwise English (US). Settings has a picker limited to languages with on-device support. Tests are written in English.
- **Numbers.** `follow.js` normalises simple numbers both ways (digits and words for whole numbers, so "64", "sixty four" and "sixty-four" match) and treats a script token it cannot match (an acronym, a version) as a skippable word, so it never blocks progress. `{say:}` remains the exact fix. Test cases cover both.
- **Strip size.** (Changed 30 Nov after the user's hands-on test.) The user sets the strip's size by dragging a resize grip drawn inside the strip's bottom-right corner (both width and height, freely) or its left/right edges (width). The strip shows as many lines as fit; text size comes from Settings. There is no visible-lines setting.
- **Displays.** The strip starts top centre on the display with the menu bar. A saved position on a display that is gone falls back to that default.
- **Focus.** Open, Paste and Settings may activate the app (they happen before presenting); when their window closes, the previously active app is reactivated. Only the strip and the keys must never take focus, except while you type a follow-up into an Ask card.
- **Smaller calls:** at the end of the script the strip stops on the last line; switching mode continues from the current line; the last script is remembered as text with its file name, so pasted scripts come back too; `strip.css` copies only Cueline's line rules it needs rather than loading all of `styles.css`.

## Look (decided 30 Nov after the hands-on test, extended 1 Dec)

- **Cueline paper (default):** Cueline's light look: warm paper background (#FAF7F2), a thin top bar with the Cueline logo mark and the italic orange "Cueline" wordmark (Fraunces, bundled, SIL OFL), the script title and section, a mode pill, a line counter ("2 / 23"); past line pale, current line large with Cueline's fill, next line grey; a thin orange progress line; the grip inside the rounded corner.
- **Glass:** the same layout on a frosted dark translucent background, with a real macOS blur behind it.
- **Opacity, per look:** Settings, Look has one Opacity slider, 10% to 100%, that edits the look in use; each look keeps its own value (Cueline paper 97% and Glass 85% by default, so the signed-off looks did not change). The words, pills and progress line stay fully opaque; only the background and its border fade.
- **Halo below 60%:** below 60% opacity the words get a soft halo in the look's background colour, so they stay readable over a busy screen.
- **Glass blur follows opacity:** Glass's real blur is full at 85% and above and fades with the opacity below it, so a see-through Glass strip shows the screen behind.
- Reference image: the preview shown to the user on 30 Nov (A Glass / C Cueline paper).
- **Drop level finding:** windows at `.screenSaver` level never receive drags; level 499 (just under the dragging window level) does in a plain test window.

## As built (signed off 1 Dec 2026)

- **The pill** shows "Steady · 100%" while steady pace runs (the pace factor as a percent), "Voice · Listening" in Follow my voice, and "Paused" when paused. It shows no words per minute. Clicking it pauses or resumes. A status (for example a voice failure) replaces the pill text for a while: pausing or resuming clears it, and a voice failure clears itself after about 8 seconds.
- **Size:** free resize by the grip in the bottom-right corner (width and height, top edge fixed) or the left and right edges (width). There is no visible-lines setting; the strip shows as many lines as fit and never cuts the current line.
- **Settings is the full control panel:** everything in the menu is there too (open or paste a script, Copy AI Prompt, recent scripts, mode, pace, pause, show or hide the strip), plus the look, opacity, text size, speech language and keys, and it stays in step with the keys and the pill. The Settings window, like the Open panel, opens above the strip and is hidden from screen capture too. Clicking the strip's logo or wordmark opens it.
- **Open from Settings** goes straight back to the strip: Settings closes, the Open panel shows above the strip, and afterwards focus returns to the app that was in front before Settings opened, with the new script on the strip.
- **Copy AI Prompt** is one click: it copies a fixed prompt (no form to fill in) that turns the user's script, slides, notes or draft into a Cueline presenting script, and the strip says it was copied.
- **Voice moves on at a line's end:** when the user says a line's last word, the next line shows at once with no word lit, ready to read. This includes a last word that is a symbol or is hard to recognise: reaching the second-to-last word and then saying one more word finishes the line.
- **Recovery:** if the strip's web content stops, the app loads the page again and brings back the look and the script at its line; a paused strip stays paused. If it keeps stopping (3 times in a minute), or cannot load at all, the strip is hidden, an alert says once that it stopped working and that quitting and reopening Cueline brings it back (with OK and Quit Cueline), and the menu and Settings show Strip unavailable. The strip never shows a context menu.

## Known limits

- Three words that echo the start of the next line move the strip one line ahead.
- A five-word re-read of the previous line steps the strip back one line.
- A percent said differently mid-line (for example "twenty percent" for "20%") makes the strip catch up a couple of words later.
- While the menu bar menu is open, the strip sits just below it (so the menu is never hidden behind the strip); it goes back to its usual level when the menu closes.

## Milestones

1. **The strip and steady pace:** the hidden, non-activating, always-on-top strip; loading scripts; steady pace; pause and resume; back and forward; the menu bar; settings; remembering state.
2. **Follow my voice, word for word:** on-device speech, `follow.js`, permissions, and the voice status in the strip.
3. **Follow by points (later, own short design):** moves one line or point at a time, triggered by the user's pauses in speech or by a key, for talking around points instead of reading.

## Testing and acceptance

- `follow.js` and any strip logic have Node tests in `tests/` (for example `tests/follow.test.js`), run by the existing loop and GitHub Actions. Cases include: exact reading; misheard words; a skipped sentence; a repeated phrase that appears twice in the script; ad-libs between lines; silence; `{say:}` lines; re-reading a sentence.
- Every existing Cueline test still passes.
- Manual checks on the user's Mac: the strip stays above a full-screen PowerPoint slideshow and on every Space; clicking it does not change the active app; each key works while PowerPoint has focus and does nothing in PowerPoint; the strip is absent from a Teams whole-screen share (the same check as the 30 Nov test); with the voice mode on, Wi-Fi off still works.

## Left to the builder

The Swift file layout, the bridge message shapes, the matcher's exact numbers, the strip's exact sizes and colours within Cueline's style, how settings are stored (for example `UserDefaults`), and the build script's details.

## Open for the user

- **Default keys.** On a Mac keyboard, F8 is the play/pause media key unless Fn is held, so plain F8 would not reach the app. Proposed defaults: Control-Option-Space pause/resume, Control-Option-Up/Down back/forward a line, Control-Option-Left/Right slower/faster, Control-Option-H show/hide. All can be changed in settings.
- **The name.** Proposed: "Cueline Presenter".
