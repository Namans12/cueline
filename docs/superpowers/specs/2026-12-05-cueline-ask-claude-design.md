# Cueline Presenter: Ask Claude during a call (design)

Date: 5 Dec 2026. Status: has the user's decisions of 5 Dec 2026 (one Ask button, caller and mic icons, nearby lines sent); waiting for the user's approval of the whole document. Builds on `2026-11-30-cueline-presenter-mac-design.md`
(the strip, its looks, Follow my voice, the keys, hidden from capture).

## Why

The user presents on calls with the Cueline strip. When someone on the call asks a question, or the user wants a
quick fact mid-talk, they want an answer from their own Claude to appear on the strip, where only they can see it,
in a few seconds, without leaving the slideshow. Generating a script before the call is not the goal: the user
already does that with Claude and drops the Markdown file on the strip.

## What the user decided (5 Dec 2026)

- **During the call, not before it.**
- **One Ask button** starts and stops listening. While it listens, Cueline hears the call audio (the other person,
  through what the computer plays, so it works with headphones) and, if the user wants, the user's own microphone.
- **A caller icon and a mic icon, not an on/off switch,** decide who Ask hears. Caller icon: Ask only ever hears
  the call, so the user can talk freely without it being sent. Mic icon: Ask hears the caller and the user, each
  labelled. Icons, so it is clear at a glance mid-call.
- **Nearby script lines go to Claude with the question** (agreed 5 Dec 2026), so answers fit the talk. This replaces,
  for Ask only, the first design's "no script text leaves the Mac": a window of the script around the current line
  is sent, and only when the user presses Ask.
- **No API key.** Answers come from the user's own Claude, through Claude Code, which is installed on the user's Mac
  and signed in with their Claude account.
- **A Claude Code plugin**, as easy as possible for a new user to set up.

## Checked on the user's Mac (5 Dec 2026)

- Claude Code 2.1.292 at `~/.local/bin/claude`, no `ANTHROPIC_API_KEY` set.
- `claude -p "<question>" --output-format json --no-session-persistence --model haiku` answered through the user's
  login: 2.7 s of model time, 6.8 s wall time including Claude Code's own start-up.
- `claude plugin marketplace add <source>` and `claude plugin install <plugin>@<marketplace>` exist as plain commands,
  so Cueline can run them for the user.

## How it works

```
 call audio (what the Mac plays) ──► on-device speech ──► "Them: ..." ┐
 microphone (only with the mic icon) ────► on-device speech ──► "Me: ..." ┤──► question text
                                                                           │
 nearby script lines (title, section, current line +/- 10 lines) ─────────┤
                                                                           ▼
                                        claude -p (the user's login), answer streamed word by word
                                                                           ▼
                                                   Answer card on the strip (hidden from capture)
```

1. The user presses **Ask** (the Ask pill on the strip, or Control-Option-A, changeable in Settings like the
   other keys). While it listens, the Ask pill shows the icon in use and `Listening`.
2. Speech is recognised on the Mac, as Follow my voice does. Audio never leaves the Mac and is never saved.
3. The user presses Ask again to send. (Also sent after 60 s, so it never listens for ever.) There is also a way to
   throw it away without sending (for example Ask held for a second); the builder picks the gesture, but there must
   be one, and it must work from another app, as the keys do.
4. Cueline sends Claude the labelled words and the script context, and asks for an answer the presenter can say:
   short, plain, at most about 3 sentences, using the script where it applies and saying so when it does not know.
5. The answer streams onto the strip as an **Answer card** over the lines: the question on top (dimmed), the answer
   below in the strip's line style. The script's position is kept. The card closes on Ask (start the next question),
   on a click on the card, or on any script key (next line, back a line); then the script shows where it was.
6. Follow my voice pauses while Ask listens and while the card shows (so the user's answer to the caller does not
   move the script), and picks up again when the card closes.

### Hearing the call

- macOS: a Core Audio process tap of the system output (macOS 14.2 and later), excluding Cueline itself. macOS asks
  once for "System Audio Recording". Any call app works (Teams, Zoom, Meet in a browser), with speakers or headphones.
- If nothing is heard from the call for 10 s while listening, the pill says so ("Nothing from the call yet"), so a
  missing permission or a muted call is obvious.
- With speakers and the mic icon chosen, the microphone also picks up the caller. Lines from the microphone that
  repeat what the call audio said in the same moment are dropped, so the caller is not sent twice.
- Windows (later phase): WASAPI loopback of the default output, Vosk on both streams.

### Who Ask hears: the caller icon and the mic icon

- A small pill on the strip, just left of the Ask pill, shows a **caller icon** (a phone handset: the caller only) or
  a **mic icon** (the caller and me). A click switches it, as the look pill switches Paper and Glass: it never takes
  focus and is hidden from capture like the rest of the strip. Its tooltip says "Hearing: the caller only" or
  "Hearing: the caller and you".
- Settings (a new Ask section) has the same choice as two icon buttons side by side, labelled "Caller only" and
  "Caller and me"; the menu bar menu has the same two items. All three stay in step.
- Default: the **mic icon** (so a first try works even without a call, for example while practising).
- With the caller icon the microphone is not opened at all for Ask (Follow my voice still uses it as today).

### Talking to Claude

- Cueline runs `claude -p` with: `--output-format stream-json` (words arrive as they are written),
  `--no-session-persistence` (nothing kept in Claude Code's history), no tools (`--tools` with none), its own short
  system prompt (`--append-system-prompt`), and the question plus script context on stdin. It runs in an empty
  folder Cueline owns, so no project files or CLAUDE.md are read. The user's own settings (model, plugins, hooks) are
  skipped where Claude Code allows (`--setting-sources`, `--strict-mcp-config`) to keep it fast and predictable.
- Model: a "Faster / Smarter" choice in Settings, default Faster (Haiku). Builder confirms the model names Claude Code
  accepts.
- Start-up cost (about 3 s of the 6.8 s measured) is worth removing: the builder should measure keeping one Claude Code
  process warm (`--input-format stream-json`) against starting one per question, and keep the warm one only if it is
  clearly faster and stays private (no history kept between questions unless the user asks a follow-up).
- Errors in plain words on the card: "Claude Code is not installed", "Claude Code is not signed in, open Claude Code
  once and sign in", "No answer in 30 s", "Your Claude plan's limit is reached".

### Settings: Ask section

- **Connect to Claude**: finds Claude Code (the usual install paths and the login shell's PATH), runs a one-word test
  question, and shows `Connected (Claude Code 2.1.292)` or the plain-words reason it is not.
- **Caller only / Caller and me** (the two icons), **Faster / Smarter**, the Ask key.
- **Install the Claude plugin** (see below), with its state.
- One line on privacy: "When you press Ask, the words heard and the nearby lines of your script are sent to Claude,
  through your own Claude Code. Audio never leaves this Mac."

### The Claude Code plugin

- Lives in the cueline repo: a marketplace file at `.claude-plugin/marketplace.json` (marketplace name `cueline`) and
  the plugin in `claude-plugin/` (plugin name `cueline`). Installed by Cueline's button, which runs
  `claude plugin marketplace add Namans12/cueline` then `claude plugin install cueline@cueline`, or by hand with the
  same two commands.
- It gives Claude Code an MCP server with three tools: `show_on_strip(text)` (an Answer card with that text),
  `load_script(name, markdown)` (a new script on the strip, as a drop does), `strip_status()` (script name, line,
  mode). So the user can say in Claude Code: "put these three talking points on my strip".
- The MCP server is a small command-line tool inside `Cueline.app` that talks to the running app over a Unix socket in
  Cueline's Application Support folder, readable by the user only. If Cueline is not running, the tools say so.
- The plugin is for the user driving Claude. The live answers during a call do not need it.

## Goals

- Press, speak (or let the caller speak), press, read the answer: first words on the strip within about 5 s of the
  second press on the user's Mac.
- Nothing about Ask is ever visible to the call: the strip, the card, the pill, Settings and their menus stay hidden
  from capture, as everything in Cueline is.
- Works with headphones.
- Setup for a new user with Claude Code installed: one button.

## Non-goals

- Any API key, or any Anthropic account other than the user's own Claude Code login.
- Listening all the time, or answering without the user pressing Ask.
- Saving audio, transcripts or answers (the last answer stays until the card closes; nothing is written to disk).
- Generating whole scripts (the user does that in Claude already).
- Windows in the first phase.

## Anti-goals (a failure even if it works)

- Anything Ask shows reaching the screen share or a recording.
- Words or script lines sent to Claude when the user did not press Ask, or the user's voice sent while the caller
  icon is chosen.
- Ask breaking or slowing Follow my voice, steady pace, the keys, drops or the looks.
- An answer that invents facts with confidence: the prompt must tell Claude to say it does not know.

## Constraints

- On-device speech only. The only things that leave the Mac are the words heard and the nearby script lines, sent
  through the user's Claude Code, and only after the user presses Ask.
- The strip still never takes focus; the Ask pill works like the mode and look pills.
- User-facing text in plain English with no em or en dashes, as the rest of Cueline.
- Pure logic (labelling, de-duplicating the two streams, the prompt built from the script, parsing Claude's stream,
  the 60 s and 10 s timers) lives in PresenterCore or the page's JS with checks, as before.

## Phases

1. **Ask on Mac**: call audio tap, the caller and mic icons, `claude -p` answers, the Answer card, the Ask section in Settings.
2. **The plugin**: marketplace, MCP tool, socket, the Install button.
3. **Windows**: the same with WASAPI loopback and Vosk, `claude.exe -p`.

## Risks to settle first (a short spike before phase 1)

- Two on-device speech sessions at once (call and microphone) on macOS 26+: does it work, and at what CPU?
- The process tap's permission prompt and behaviour on the user's macOS 27, with Teams in a real call.
- `--tools` with none, `--setting-sources` and a warm process: confirm the flags behave as above on Claude Code
  2.1.292, and that answers stay under about 5 s to first word.

## Approaches considered

- **How it hears the caller:** tap the call audio (chosen: works with headphones) or the microphone only (simpler, but
  the user would have to repeat every question).
- **Buttons:** one Ask button that hears both, with a caller icon / mic icon choice for the user's own voice (chosen: one thing to press
  under pressure, and the caller icon guarantees the user is never heard when they do not want to be); or two buttons,
  one per speaker (more exact, one more thing to remember mid-call).
- **Reaching Claude:** the user's Claude Code login with `claude -p` (chosen: no key, uses their plan); an API key
  (rejected by the user); Claude desktop through the plugin alone (it cannot start an answer by itself when a question
  comes in, so it cannot do live answers).

## Calls made for the user (from the builder check, 5 Dec 2026; the user may overrule any)

- **macOS 26 and later only for Ask.** It uses the same on-device speech as Follow my voice there; on older macOS the
  Ask pill and Settings say "Ask needs macOS 26 or later" and nothing else changes.
- **Steady pace pauses too** while Ask listens and while the Answer card shows, and resumes when the card closes if it
  was playing before. So the position really is kept in both modes.
- **Nothing heard means nothing sent.** Pressing Ask to send, or the 60 s limit, with no words heard just stops with
  "Nothing heard" in the pill. The 30 s answer limit counts from the send.
- **If the call-audio tap fails** (permission refused, or it stops working), Ask falls back to the microphone only and
  says so in the pill ("Can't hear the call, using your microphone"), so it is still useful with speakers. Info.plist
  gets an `NSAudioCaptureUsageDescription`. The spike checks whether macOS asks again after each rebuild of the
  ad-hoc signed app; if it does, that goes in the README as a known limit.
- **Where the plugin finds Cueline:** at each launch the app copies its helper to a fixed place,
  `~/Library/Application Support/Cueline/cueline-mcp`, and the plugin's `.mcp.json` points there, so it works wherever
  the app is (/Applications, ~/Applications, the build folder). `build.sh` builds and bundles the helper.
- **Which branch the plugin installs from:** `feat/presenter` while the presenter lives on that branch (the builder
  confirms Claude Code's syntax for a branch), the default branch once it is merged.

## Left to the builder

The exact cancel gesture, the Answer card's styling within the two looks, the socket protocol, the prompt wording
(within the rules above), and where Claude Code is searched for.
