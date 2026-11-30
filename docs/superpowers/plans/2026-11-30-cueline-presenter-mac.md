# Cueline Presenter (Mac) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Mac menu bar app whose floating strip shows a Cueline script, hidden from screen sharing, moving at a steady pace or following the user's voice word for word.

**Architecture:** Swift (AppKit) owns the non-activating panel, global keys, menu bar, settings and on-device speech. The strip inside the panel is a bundled web page that reuses Cueline's `src/parse.js`; its logic (script loading, steady clock, controller, voice follower) is plain JS tested with Node like Cueline's other tests.

**Tech Stack:** Swift 6.4 with SwiftPM from the Command Line Tools (no Xcode), AppKit, WebKit (`WKWebView`), Carbon `RegisterEventHotKey`, Speech (`SpeechAnalyzer`/`SpeechTranscriber`, or `SFSpeechRecognizer` on-device). Plain browser JS, Node 22 for tests.

**Spec:** `docs/superpowers/specs/2026-11-30-cueline-presenter-mac-design.md` (approved 30 Nov 2026). Read it before any task.

## Global Constraints

- The panel always has `sharingType = .none`; there is no way to turn it off.
- The panel never becomes key or main and never activates the app: `NSPanel` with `.nonactivatingPanel`, `canBecomeKey == false`, `canBecomeMain == false`.
- No network. The web view loads only files inside the app bundle; any other navigation or request is cancelled. Speech recognition is on-device only, with no server fallback.
- Cueline's web app is unchanged: no edits to `index.html`, `src/*` or `sw.js`. Every existing `tests/*.test.js` still passes. No npm dependencies, no build step for the web app.
- New web files use Cueline's pattern: a plain script in an IIFE attaching to `window.Presenter` (so Node tests can `global.window = {}` and `require` them).
- Default keys: Control-Option-Space pause/resume, Control-Option-Up back a line, Control-Option-Down forward a line, Control-Option-Left slower, Control-Option-Right faster, Control-Option-H show/hide the strip.
- Pace factor: 0.80 to 1.50 in 0.05 steps, default 1.00. Gap between lines 0.35 s plus the line's `{pause}`. Line duration = words(say or text) / (line wpm x factor / 60) + 0.25 s. Script times are ignored.
- Visible lines 2 to 5 (default 3). App name "Cueline Presenter", bundle id `app.cueline.presenter`, `LSUIElement = true`, minimum macOS 14 for the shell (speech may require newer at runtime and must say so).
- `.docx` and `.doc` are refused with: "Word files are not supported here. Save it as .md or .txt, or open it in Cueline."
- User-facing text: plain English, no em or en dashes.
- `swift test` does not work on this Mac (Command Line Tools only). Swift logic is checked by an executable target, `swift run PresenterChecks`, which exits non-zero on failure.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Commit to `main` locally; do not push unless the user says so.

## Review Focus

1. **A full-screen PowerPoint slideshow or full-screen Teams:** the strip must stay visible above it, on every Space. Task 5 sets the panel level and collection behaviour; its manual check covers it.
2. **Clicking or dragging the strip while PowerPoint is presenting:** PowerPoint must stay the active app and keep receiving arrow keys. Task 5's manual check.
3. **A phrase that appears twice in the script** (for example "the decision behind it" in lines 3 and 9): voice following must not jump to the later one. Task 8 test `repeated phrase stays local`.
4. **A script with no readable lines** (only headings, notes or blank): loading must report "This script has no lines to read." and keep the previous script. Task 1 test `empty script`.
5. **Microphone or speech permission denied, or no on-device model for the language:** voice mode turns itself off and the strip says why in one line; steady mode still works. Task 9 manual check and its `VoiceStatus` check.

---

### Task 1: Script loading (`mac/web/script.js`)

**Files:**
- Create: `mac/web/script.js`
- Test: `tests/presenter-script.test.js`

**Interfaces:**
- Consumes: `window.Cueline.parse` from `src/parse.js` (`parseCueline`, `subtitlesToCueline`, `jsonToCueline`, `words`).
- Produces on `window.Presenter.script`:
  - `toCuelineText(name: string, text: string): string` (srt/vtt and WEBVTT text to Cueline text, json to Cueline text, otherwise the text; throws `Error` with the Word message for `.docx`/`.doc`)
  - `load(name: string, text: string, { defaultWpm = 150 } = {}): { title: string, lines: Line[], warnings: string[] }` throwing `Error('This script has no lines to read.')` when there are no lines
  - `Line = { i, text, say, scene, note, pause, wpm, shown: string[], spoken: string[] }` where `shown` is `text` split on whitespace and `spoken` is the tokens of `say || text`
  - `tokens(s: string): string[]` lower-cased words using Cueline's word pattern (`/[\p{L}\p{N}'’#@$%&+]+/gu`), with `’` folded to `'`
  - `duration(line: Line, factor: number): number` (seconds, per Global Constraints)
  - `GAP = 0.35`

- [ ] **Step 1: Write the failing tests** in `tests/presenter-script.test.js`, same harness as `tests/parse.test.js` (`global.window = {}; require('../src/parse.js'); require('../mac/web/script.js');`):

```js
t('front matter wpm wins over the default', () => {
  const r = S.load('a.md', '---\nwpm: 140\n---\nOne two three.\n', { defaultWpm: 120 });
  assert.strictEqual(r.lines[0].wpm, 140);
});
t('default wpm when the script sets none', () => {
  assert.strictEqual(S.load('a.md', 'One two three.\n', { defaultWpm: 120 }).lines[0].wpm, 120);
});
t('heading wpm wins for its section', () => {
  const r = S.load('a.md', 'A b.\n# Results {wpm: 130}\nC d.\n');
  assert.deepStrictEqual(r.lines.map(l => l.wpm), [150, 130]);
});
t('times are ignored for duration', () => {
  const [l] = S.load('a.md', '[0:00 - 0:01] One two three four.\n', { defaultWpm: 120 }).lines;
  assert.ok(Math.abs(S.duration(l, 1) - (4 / 2 + 0.25)) < 1e-9);
  assert.ok(Math.abs(S.duration(l, 1.5) - (4 / 3 + 0.25)) < 1e-9);
});
t('say text is what is spoken, text is what is shown', () => {
  const [l] = S.load('a.md', 'Check #64 caught it. {say: Check sixty-four caught it.}\n').lines;
  assert.deepStrictEqual(l.shown, ['Check', '#64', 'caught', 'it.']);
  assert.deepStrictEqual(l.spoken, ['check', 'sixty', 'four', 'caught', 'it']);
});
t('notes and scenes ride on lines', () => {
  const [l] = S.load('a.md', '# Intro\n> smile\nHello there.\n').lines;
  assert.deepStrictEqual([l.scene, l.note], ['Intro', 'smile']);
});
t('subtitles and json convert', () => {
  assert.match(S.toCuelineText('a.srt', '1\n00:00:01,000 --> 00:00:02,000\nHi there\n'), /Hi there/);
  assert.match(S.toCuelineText('a.json', '{"lines":[{"text":"Hi"}]}'), /Hi/);
});
t('word files are refused', () => {
  assert.throws(() => S.toCuelineText('a.docx', ''), /Word files are not supported here/);
});
t('empty script', () => {
  assert.throws(() => S.load('a.md', '# Only a heading\n> a note\n'), /no lines to read/);
});
```

(`sixty-four` splits into `sixty`, `four`: hyphens are not in the word pattern.)

- [ ] **Step 2: Run to verify it fails:** `node tests/presenter-script.test.js` → fails with `Cannot find module '../mac/web/script.js'`.
- [ ] **Step 3: Implement `mac/web/script.js`.** Pass `{ wpm: defaultWpm }` to `parseCueline` only when the front matter has no `wpm:` key (overrides beat front matter in `parseCueline`). A line's `wpm` is `cue.sceneWpm || settings.wpm`.
- [ ] **Step 4: Run to verify it passes:** `node tests/presenter-script.test.js` → every line `ok`; then `for f in tests/*.test.js; do node "$f" || break; done` → all pass.
- [ ] **Step 5: Commit:** `git add mac/web/script.js tests/presenter-script.test.js && git commit -m "feat(presenter): load Cueline scripts for the Mac strip"`

### Task 2: Steady clock (`mac/web/steady.js`)

**Files:**
- Create: `mac/web/steady.js`
- Test: `tests/presenter-steady.test.js`

**Interfaces:**
- Consumes: `Presenter.script.duration`, `Presenter.script.GAP`, `Line[]` from Task 1.
- Produces: `Presenter.createSteady(lines: Line[], { factor = 1 } = {})` returning:
  - `play(now: number)`, `pause(now: number)`, `toggle(now: number)`, `playing(): boolean`
  - `setFactor(f: number, now: number): number` (clamps to 0.80..1.50, rounds to 0.05, keeps the current line and the fraction through it; returns the new factor)
  - `jump(line: number, now: number)` (to the start of that line, clamped to the script)
  - `at(now: number): { line: number, progress: number, done: boolean }` (`progress` 0..1 through the line's spoken part, 1 during the gap after it)
  - `factor(): number`
- All times are seconds from any monotonic clock the caller supplies.

- [ ] **Step 1: Write the failing tests:**

```js
// two lines of 4 words at 120 wpm: each 2.25 s, gap 0.35 s
const lines = S.load('a.md', 'One two three four.\nFive six seven eight.\n', { defaultWpm: 120 }).lines;
t('starts paused on line 0', () => { const c = P.createSteady(lines); assert.deepStrictEqual(c.at(5), { line: 0, progress: 0, done: false }); });
t('plays through a line and its gap', () => {
  const c = P.createSteady(lines); c.play(10);
  assert.ok(Math.abs(c.at(10 + 1.125).progress - 0.5) < 1e-9);
  assert.deepStrictEqual(c.at(10 + 2.4), { line: 0, progress: 1, done: false });
  assert.strictEqual(c.at(10 + 2.25 + 0.35 + 0.01).line, 1);
});
t('pause holds the position, resume continues', () => {
  const c = P.createSteady(lines); c.play(0); c.pause(1);
  assert.strictEqual(c.at(50).progress, c.at(1).progress);
  c.play(50); assert.ok(Math.abs(c.at(51).progress - 2 / 2.25) < 1e-9);
});
t('pause in a line pauses at that line', () => {
  const c = P.createSteady(lines); c.play(0); c.pause(3);
  assert.strictEqual(c.at(99).line, 1);
});
t('factor keeps the place and clamps', () => {
  const c = P.createSteady(lines); c.play(0);
  const before = c.at(1).progress; c.setFactor(1.5, 1);
  assert.ok(Math.abs(c.at(1).progress - before) < 1e-9);
  assert.strictEqual(c.setFactor(9, 1), 1.5); assert.strictEqual(c.setFactor(0.1, 1), 0.8);
  assert.strictEqual(c.setFactor(1.03, 1), 1.05);
});
t('jump clamps and resets progress', () => {
  const c = P.createSteady(lines); c.jump(7, 0);
  assert.deepStrictEqual(c.at(0), { line: 1, progress: 0, done: false });
  c.jump(-3, 0); assert.strictEqual(c.at(0).line, 0);
});
t('stops on the last line at the end', () => {
  const c = P.createSteady(lines); c.play(0);
  assert.deepStrictEqual(c.at(100), { line: 1, progress: 1, done: true });
  assert.strictEqual(c.playing(), false);
});
t('pause tag adds to the gap', () => {
  const ls = S.load('a.md', 'One two three four. {pause: 1}\nFive six.\n', { defaultWpm: 120 }).lines;
  const c = P.createSteady(ls); c.play(0);
  assert.strictEqual(c.at(2.25 + 0.35 + 0.9).line, 0);
  assert.strictEqual(c.at(2.25 + 0.35 + 1.1).line, 1);
});
```

- [ ] **Step 2: Run:** `node tests/presenter-steady.test.js` → fails, module missing.
- [ ] **Step 3: Implement `mac/web/steady.js`.** Hold the position as (line, seconds into the line's span) and an anchor time while playing; `at()` is pure apart from switching to stopped once `done`.
- [ ] **Step 4: Run:** the file passes, then the full test loop passes.
- [ ] **Step 5: Commit:** `feat(presenter): steady pace clock with pause, jump and speed`

### Task 3: The strip page (`mac/web/strip.*`)

**Files:**
- Create: `mac/web/strip.html`, `mac/web/strip.css`, `mac/web/strip.js`, `mac/web/fonts/` (Inter, see Step 0), `mac/web/sample.md` (a 6-line demo script shown before any script is loaded)
- Test: `tests/presenter-strip.test.js`

**Interfaces:**
- Consumes: `Presenter.script`, `Presenter.createSteady`.
- Produces:
  - `Presenter.renderStrip(view): string` (pure HTML string). `view = { lines: Line[], current: number, progress: number, visible: number, word: number | null, status: string }`. Renders `visible` lines with the current one second from the top when `visible >= 3`, first otherwise; classes `l past`, `l cur`, `l next`; the current line's text in a `.t` span with `style="--p:NN%"` (steady) or, when `word` is a number, each shown word in its own `span.w` with `class="w said"` before `word`, `w now` at `word`; text HTML-escaped; notes as `div.note`; status in `div.status`.
  - `Presenter.createController({ render(html), post(msg), now() })` with the bridge methods `load(name, text)`, `configure({ visible, textSize, opacity, defaultWpm })`, `restore({ line, factor })`, `setMode('steady' | 'voice')`, `toggle()`, `play()`, `pause()`, `back()`, `forward()`, `slower()`, `faster()`, `tick()`, and later (Task 8) `speech(text)`. It builds the status text itself: `Steady · 105% · 158 wpm` (effective wpm of the current line), `Voice · Listening`, or `Paused`, plus any status set by Swift. Switching mode keeps the current line. It posts `{ type: 'loaded', title, lines, warnings }`, `{ type: 'position', line, factor, playing, mode }` (only when one of those changes) and `{ type: 'error', message }` (a failed load keeps the previous script).
  - `strip.html` creates the controller with real DOM `render`, `post` = `webkit.messageHandlers.presenter.postMessage` (or `console.log` outside the app), `now` = `performance.now() / 1000`, drives `tick()` from `requestAnimationFrame`, assigns it to `window.presenter`, sets `--font` from `textSize`, and loads `sample.md` on start.
  - `strip.css`: Cueline's `.l`, `.t` fill gradient, `past`/`next` colours from `src/styles.css`, on a translucent dark background (`rgba(16,18,24,var(--opacity))`), Inter, no scrollbars, `user-select: none`, `-webkit-app-region` not used.

- [ ] **Step 0 (controller, before dispatching):** Inter is not on this Mac. Ask the user for permission to download the Inter variable font (`InterVariable.woff2`, SIL OFL 1.1, about 350 KB) from the official release at github.com/rsms/inter, into `mac/web/fonts/` with its `OFL.txt`. If they decline, `strip.css` uses `-apple-system` and the design's font note is recorded as changed.
- [ ] **Step 1: Write the failing tests** (`renderStrip` and the controller with a fake clock):

```js
const lines = S.load('a.md', '# Intro\n> smile\nOne <two> three four.\nFive six.\nSeven eight.\nNine ten.\n', { defaultWpm: 120 }).lines;
t('renders the visible window with the current line second', () => {
  const h = P.renderStrip({ lines, current: 2, progress: 0.5, visible: 3, word: null, status: '' });
  assert.deepStrictEqual((h.match(/class="l [a-z]+"/g)), ['class="l past"', 'class="l cur"', 'class="l next"']);
  assert.match(h, /--p:50%/); assert.doesNotMatch(h, /One/);
});
t('escapes text', () => { assert.match(P.renderStrip({ lines, current: 0, progress: 0, visible: 2, word: null, status: '' }), /&lt;two&gt;/); });
t('word mode marks said and current words', () => {
  const h = P.renderStrip({ lines, current: 0, progress: 0, visible: 2, word: 1, status: '' });
  assert.strictEqual((h.match(/class="w said"/g) || []).length, 1); assert.strictEqual((h.match(/class="w now"/g) || []).length, 1);
});
t('controller loads, plays and posts positions', () => {
  let now = 0; const msgs = []; let html = '';
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => now });
  c.load('a.md', 'One two three four.\nFive six seven eight.\n');
  assert.deepStrictEqual(msgs[0].type, 'loaded'); assert.strictEqual(msgs[0].lines, 2);
  c.play(); now = 3; c.tick();
  assert.deepStrictEqual(msgs.at(-1), { type: 'position', line: 1, factor: 1, playing: true, mode: 'steady' });
});
t('a bad load keeps the old script', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.load('a.md', 'Hello there.\n'); c.load('b.docx', '');
  assert.strictEqual(msgs.at(-1).type, 'error'); c.forward(); // still works on the old script
});
t('status shows mode, factor and wpm', () => {
  let html = ''; const c = P.createController({ render: h => (html = h), post() {}, now: () => 0 });
  c.load('a.md', '---\nwpm: 150\n---\nA b.\n'); c.faster(); c.play(); c.tick();
  assert.match(html, /Steady · 105% · 158 wpm/);
});
t('faster and slower step by 0.05 within limits', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.load('a.md', 'A b.\nC d.\n'); c.faster(); assert.strictEqual(msgs.at(-1).factor, 1.05);
  for (let i = 0; i < 30; i++) c.slower(); assert.strictEqual(msgs.at(-1).factor, 0.8);
});
```

- [ ] **Step 2: Run:** `node tests/presenter-strip.test.js` → fails.
- [ ] **Step 3: Implement** `strip.js`, then `strip.html` and `strip.css`.
- [ ] **Step 4: Run** the file and the full loop; then open `mac/web/strip.html` through `node tools/serve.js` in Chrome and check the sample script renders and `presenter.play()` in the console moves it.
- [ ] **Step 5: Commit:** `feat(presenter): strip page with Cueline's line style`

### Task 4: Swift package, core logic and checks

**Files:**
- Create: `mac/Package.swift` (targets `PresenterCore` library, `CuelinePresenter` executable depending on it, `PresenterChecks` executable depending on it), `mac/Sources/PresenterCore/{KeyCombo,Settings,ScriptFile,Bridge,Geometry}.swift`, `mac/Sources/PresenterChecks/main.swift`, `mac/Sources/CuelinePresenter/main.swift` (temporary: prints "ok")
- Modify: `.gitignore` (add `mac/.build/` and `mac/build/`)

**Interfaces (produced, `public`):**
- `enum Action: String, CaseIterable, Codable { case toggle, back, forward, slower, faster, showHide }`
- `struct KeyCombo: Equatable, Codable { init?(_ string: String); var string: String; var display: String; var keyCode: UInt32; var carbonModifiers: UInt32 }`. Strings like `"ctrl+opt+space"`, `"ctrl+opt+up"`, `"ctrl+opt+h"`, modifiers `ctrl opt shift cmd`, keys `space up down left right a-z 0-9 f1-f12`. `display` uses ⌃⌥⇧⌘ and `Space`, `↑`, `H`.
- `struct PresenterSettings: Codable, Equatable { var visible = 3; var textSize = 28.0; var opacity = 0.85; var defaultWpm = 150; var factor = 1.0; var keys: [Action: String] (defaults from Global Constraints); var speechLocale: String? = nil; var frame: [Double]? = nil; var lastScript: LastScript? = nil; static func load(_ d: UserDefaults) -> Self; func save(_ d: UserDefaults) }` with `struct LastScript: Codable, Equatable { var name: String; var text: String; var line: Int }`. `load` clamps `visible` to 2...5, `factor` to 0.8...1.5, `opacity` to 0.3...1.
- `enum ScriptFile { static let allowed = ["md","markdown","txt","srt","vtt","json"]; static func read(_ url: URL) throws -> (name: String, text: String) }`: refuses docx/doc with the Word message and other extensions with "Cueline Presenter opens .md, .txt, .srt, .vtt and .json scripts."; decodes UTF-8, then UTF-16 with a BOM, then ISO Latin-1.
- `enum Bridge { static func call(_ fn: String, _ args: [Any]) -> String }`: `presenter.<fn>(<JSON args>)`, args serialised with `JSONSerialization` (fragments allowed), so quotes, newlines and `</script>` are safe.
- `enum Geometry { static func height(visible: Int, textSize: Double) -> Double; static func defaultFrame(in visible: CGRect, width: Double, height: Double) -> CGRect }`: height = `visible * textSize * 1.28 + visible * textSize * 0.6 + 44` (line height, spacing, status row); default frame is centred horizontally, its top 8 pt below the top of `visible`; width default 760 clamped to the screen.

- [ ] **Step 1: Write the failing checks** in `PresenterChecks/main.swift` as `check("name") { ... }` closures using `precondition`, covering: every default key parses and round-trips its `string`; `KeyCombo("ctrl+opt+space")?.display == "⌃⌥Space"`; `KeyCombo("hyper+q") == nil`; settings save/load round-trip in a throwaway `UserDefaults(suiteName:)` and clamp `visible: 9` to 5 and `factor: 3` to 1.5; `ScriptFile.read` of a temp `.docx` throws the Word message, of a UTF-16 `.txt` with BOM returns its text, of `.pdf` throws the allowed-types message; `Bridge.call("load", ["a.md", "x\"</script>\n"])` contains no raw newline and parses back with `JSONSerialization` after stripping `presenter.load(` and `)`; `Geometry.defaultFrame` is centred and 8 pt from the top.
- [ ] **Step 2: Run:** `cd mac && swift run PresenterChecks` → build fails (types missing).
- [ ] **Step 3: Implement** the five files. Carbon key codes: `kVK_Space` 49, `kVK_UpArrow` 126, `kVK_DownArrow` 125, `kVK_LeftArrow` 123, `kVK_RightArrow` 124; modifiers `controlKey`, `optionKey`, `shiftKey`, `cmdKey` from `Carbon.HIToolbox`.
- [ ] **Step 4: Run:** `cd mac && swift run PresenterChecks` → prints one `ok <name>` per check and exits 0.
- [ ] **Step 5: Commit:** `feat(presenter): Swift package with settings, keys and script reading`

### Task 5: The hidden strip window and the app bundle

**Files:**
- Create: `mac/Sources/CuelinePresenter/{main,AppDelegate,StripPanel,StripController}.swift` (replace the temporary `main.swift`), `mac/Info.plist`, `mac/build.sh`, `mac/README.md`
- Modify: `README.md` (one short section, "Presenting on a Mac", pointing to `mac/README.md`)

**Interfaces:**
- Consumes: `PresenterSettings`, `Geometry`, `Bridge`, `ScriptFile`; the web page's `window.presenter` and its `presenter` message handler.
- Produces:
  - `final class StripPanel: NSPanel` with style `[.borderless, .nonactivatingPanel, .resizable]`, `sharingType = .none`, `level = .screenSaver` (above full-screen apps; lower it to `.statusBar` only if the Step 4 check shows the slideshow covers it), `collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]`, `isMovableByWindowBackground = true`, `hidesOnDeactivate = false`, `backgroundColor = .clear`, `isOpaque = false`, `hasShadow = true`; `canBecomeKey`/`canBecomeMain` return false; height fixed from `Geometry.height`, width resizable (min 360).
  - `final class StripController: NSObject, WKScriptMessageHandler, WKNavigationDelegate` owning the `WKWebView`; `func send(_ fn: String, _ args: Any...)` via `Bridge.call`; `var onMessage: ([String: Any]) -> Void`; navigation policy allows only `file://` URLs inside `Bundle.main.resourceURL/web`; drag-and-drop of a file onto the strip reads it with `ScriptFile.read` and calls `load`.
  - `build.sh`: `swift build -c release --package-path mac`, then assembles `mac/build/Cueline Presenter.app` (`Contents/MacOS/CuelinePresenter`, `Contents/Info.plist`, `Contents/Resources/web/` = `mac/web/*` plus `src/parse.js` copied to `web/parse.js`), then `codesign --force --sign - --entitlements` (none needed for M1) and prints the app path. `strip.html` loads `parse.js`, `script.js`, `steady.js`, `strip.js` by relative path, so the same page also works from the repo with `parse.js` loaded from `../../src/parse.js` (use a fallback `<script>` that tries `parse.js` then `../../src/parse.js`).
  - `Info.plist`: `CFBundleName` "Cueline Presenter", `CFBundleIdentifier` `app.cueline.presenter`, `CFBundleExecutable` `CuelinePresenter`, `LSUIElement` true, `LSMinimumSystemVersion` 14.0, `NSMicrophoneUsageDescription` "Cueline Presenter listens to follow your script as you read it. Audio never leaves this Mac.", `NSSpeechRecognitionUsageDescription` "Speech is recognised on this Mac to follow your script. Nothing is sent anywhere."
  - The app saves the panel frame to `PresenterSettings.frame` on move/resize and restores it if it is still on a connected screen, otherwise `Geometry.defaultFrame` on the screen with the menu bar.

- [ ] **Step 1:** `cd mac && swift run PresenterChecks` still passes and `./mac/build.sh` produces the app.
- [ ] **Step 2:** `open "mac/build/Cueline Presenter.app"`: the strip appears top centre with the sample script; there is no Dock icon.
- [ ] **Step 3 (automated property check):** add a hidden launch flag `--self-check` to the app that prints `sharingType`, `level`, `collectionBehavior`, `canBecomeKey` and exits; run `"mac/build/Cueline Presenter.app/Contents/MacOS/CuelinePresenter" --self-check` → `sharingType=none canBecomeKey=false` and the expected level and behaviour.
- [ ] **Step 4 (manual, with the user; the controller asks them):** open a PowerPoint deck in slideshow (full screen) and full-screen Teams: the strip stays visible on top. Click and drag the strip while the slideshow runs, then press the Right arrow: the slide advances (PowerPoint kept focus). Drag a `.md` script onto the strip: it loads.
- [ ] **Step 5: Commit:** `feat(presenter): hidden, non-activating strip window and app bundle`

### Task 6: Keys, menu bar, settings and memory

**Files:**
- Create: `mac/Sources/CuelinePresenter/{HotKeys,StatusMenu,SettingsWindow}.swift`
- Modify: `mac/Sources/CuelinePresenter/AppDelegate.swift`, `mac/web/strip.js` only if a bridge method is missing

**Interfaces:**
- Consumes: `Action`, `KeyCombo`, `PresenterSettings`, `StripController.send`.
- Produces:
  - `final class HotKeys { init(handler: @escaping (Action) -> Void); func register(_ keys: [Action: KeyCombo]) -> [Action] }` using `RegisterEventHotKey` and one `InstallEventHandler`; returns the actions whose combo the system refused (shown in Settings as "This key is taken by another app").
  - Actions map to `presenter.toggle/back/forward/slower/faster` and show/hide the panel (`orderFrontRegardless` / `orderOut`).
  - `StatusMenu` (an `NSStatusItem` with an SF Symbol `text.alignleft`): Open Script…, Paste Script, Recent Scripts (last 5 names; selecting reloads the stored text), Mode (Steady pace / Follow my voice, the latter disabled until Task 9), Pace (shows the factor; Slower / Faster items show their keys), Show/Hide Strip, Settings…, Quit.
  - Open uses `NSOpenPanel` limited to `ScriptFile.allowed`; Paste reads `NSPasteboard.general.string(forType: .string)` and loads it as `Pasted script.md`. Before showing any window, remember `NSWorkspace.shared.frontmostApplication`; when it closes, call `activate()` on it.
  - `SettingsWindow`: visible lines (2 to 5), text size (18 to 48), opacity (30% to 100%), default pace (100 to 200 wpm), each key with a recorder field (press a combination to set it; Escape cancels), speech language (disabled until Task 9). Changes apply live via `presenter.configure` and `Geometry.height`.
  - Memory: on every `position` message store `lastScript.line` and `factor`; on launch load the last script and `restore({ line, factor })`; the recent list stores up to 5 `LastScript` entries.

- [ ] **Step 1:** extend `PresenterChecks` with: a recents list keeps 5 newest, de-duplicated by name; `[Action: String]` with a bad string falls back to that action's default.
- [ ] **Step 2:** `swift run PresenterChecks` fails, then implement, then passes.
- [ ] **Step 3:** `./mac/build.sh`, launch, and check with PowerPoint (or Keynote/TextEdit) frontmost: each default key does its action and the frontmost app does not react to it; Open and Paste load scripts and return focus to the previous app; quitting and relaunching restores the script, the line and the pace.
- [ ] **Step 4: Commit:** `feat(presenter): global keys, menu bar, settings and remembered state`

### Milestone 1 gate (controller)

Run `for f in tests/*.test.js; do node "$f" || break; done` and `cd mac && swift run PresenterChecks`. Ask the user to repeat the 30 Nov Teams test with the real app: share the entire screen and confirm the strip is not seen. Record the answer in the ledger. Do not start Task 7 until it passes.

### Task 7: Speech-friendly numbers (`mac/web/numbers.js`)

**Files:**
- Create: `mac/web/numbers.js`
- Test: `tests/presenter-numbers.test.js`

**Interfaces:**
- Produces: `Presenter.numbers.toWords(n: number): string[]` for whole numbers 0 to 999999 (`64` → `['sixty', 'four']`, `2026` → `['two', 'thousand', 'twenty', 'six']`, `105` → `['one', 'hundred', 'five']`), and `Presenter.numbers.expand(tokens: string[]): string[][]` giving, per token, the alternatives to accept (a token of digits, optionally with a leading `#`, yields `[[digits], words]`; others yield `[[token]]`).

- [ ] **Step 1: Tests:** the three examples above; `0` → `['zero']`; `expand(['#64'])` contains `['64']` and `['sixty', 'four']`; `expand(['v2'])` is `[[['v2']]]`; numbers over 999999 yield only the digits.
- [ ] **Step 2: Run** (fails), **Step 3: implement**, **Step 4: run** (passes, full loop passes).
- [ ] **Step 5: Commit:** `feat(presenter): read numbers both ways for voice following`

### Task 8: Word-for-word follower (`mac/web/follow.js`)

**Files:**
- Create: `mac/web/follow.js`
- Modify: `mac/web/strip.js` (voice mode: `speech(text)`, render with `word`), `mac/web/strip.html` (load `numbers.js`, `follow.js`)
- Test: `tests/presenter-follow.test.js`

**Interfaces:**
- Consumes: `Line.spoken`, `Line.shown`, `Presenter.script.tokens`, `Presenter.numbers.expand`.
- Produces: `Presenter.createFollower(lines: Line[], { behind = 4, ahead = 40, agree = 3 } = {})` with `hear(text: string): { line: number, word: number, moved: boolean }` (text is the recogniser's running transcript; the follower looks only at its last 8 tokens), `jump(line: number)` (to that line's first word), `position(): { line, word }`, and `paused` handling left to the controller (it stops calling `hear`). `word` indexes `Line.shown` (map spoken tokens to shown words by order, clamped to the last shown word when `say` has more tokens than the text).
- Matching rules from the spec: align the transcript tail against script tokens from `behind` before to `ahead` after the current word; a script token matches a heard token when equal, when one of its number alternatives matches the heard sequence, or when their edit distance is at most 1 for tokens of 5+ letters; move forward only when the last `agree` heard tokens match consecutive script tokens (or 3 of the last 4); move back only when 5 consecutive tokens match behind; a script token that is not letters/digits only (e.g. `#64` handled by numbers, `v2.1`) may be skipped once without breaking agreement. Silence (same transcript) and off-script words never move it.
- Controller in voice mode: `toggle()` pauses/resumes listening (posts `playing`), `back()`/`forward()` call `follower.jump`, steady `tick()` is off, `speech(text)` calls `hear` and re-renders when `moved`.

- [ ] **Step 1: Tests** (each with a small script and a sequence of growing transcripts):
  - `exact reading moves word by word`: reading line 1 aloud ends at line 1's last word, then the first words of line 2 move to line 2.
  - `misheard words still move`: "every code base is built on decision" follows "Every codebase is built on decisions." (codebase vs code base: treat a heard pair that concatenates to the script token as a match).
  - `numbers match both ways`: "check sixty four caught it" follows `Check #64 caught it.`; "check 64 caught it" also does.
  - `skipped sentence`: jumping straight to line 3's first 4 words moves to line 3 when it is within `ahead`.
  - `repeated phrase stays local`: with "the decision behind it" in lines 2 and 6, reading line 2 never moves past line 2.
  - `ad-libs do not move`: "so um as I was saying" between lines leaves the position unchanged.
  - `silence does not move`: the same transcript twice returns `moved: false`.
  - `say lines`: `{say:}` tokens are what is matched; `word` stays within `shown`.
  - `re-reading moves back`: reading the 5 first words of the current line again after finishing it moves back to its start.
  - `mode switch keeps the line`: in steady mode at line 2, `setMode('voice')` posts `line: 2`, and switching back keeps the line the voice mode reached.
  - `controller voice mode`: `setMode('voice')`, `speech('one two three')` posts a `position` with the new line and `mode: 'voice'`; `toggle()` then `speech(...)` does not move.
- [ ] **Step 2: Run** (fails), **Step 3: implement**, **Step 4: run** (passes; full loop passes).
- [ ] **Step 5: Commit:** `feat(presenter): follow the script word for word from a transcript`

### Task 9: On-device speech and the voice mode

**Files:**
- Create: `mac/Sources/CuelinePresenter/Speech.swift`, `mac/Sources/PresenterCore/VoiceStatus.swift`
- Modify: `StatusMenu.swift` (enable Follow my voice), `SettingsWindow.swift` (enable speech language), `AppDelegate.swift`

**Interfaces:**
- Produces:
  - `public enum VoiceStatus: Equatable { case off, listening, needsMicrophone, needsSpeech, noOnDeviceModel(String), unsupportedSystem; var message: String }` with these messages: listening "Listening"; needsMicrophone "Microphone access is off. Turn it on in System Settings, Privacy, Microphone."; needsSpeech "Speech recognition is off. Turn it on in System Settings, Privacy, Speech Recognition."; noOnDeviceModel(lang) "No on-device speech for \(lang) on this Mac."; unsupportedSystem "Following your voice needs a newer macOS."
  - `final class Speech { var onText: (String) -> Void; var onStatus: (VoiceStatus) -> Void; func start(locale: Locale) async; func stop() }`. Prefer `SpeechAnalyzer` + `SpeechTranscriber` with volatile results (`#available(macOS 26, *)`); install the locale's on-device asset through `AssetInventory` when needed (Apple's system download; report progress as "Getting speech ready…"). Otherwise `SFSpeechRecognizer` with `requiresOnDeviceRecognition = true` and `shouldReportPartialResults = true`, restarting the request when it ends. Never create a request without on-device recognition; if it is not supported, report `noOnDeviceModel`.
  - The running transcript sent to `presenter.speech(text)` is finalized text plus the current volatile text, trimmed to its last 200 characters. Calls are throttled to at most 10 per second.
  - Choosing Follow my voice requests microphone then speech permission on first use; any failure switches back to steady mode and shows `status.message` in the strip (via `presenter.configure({ status })` or a dedicated `setStatus(text)`; add it to `strip.js` with a test if needed). Pausing stops the audio engine; resuming starts it.
  - Settings' speech language lists only locales with on-device support (`SpeechTranscriber.supportedLocales` or `SFSpeechRecognizer.supportedLocales()` filtered by `supportsOnDeviceRecognition`); default as in the spec.
- [ ] **Step 1:** extend `PresenterChecks`: every `VoiceStatus` has a non-empty message without em or en dashes; default locale choice returns the system language when supported, else `en-US` (factor the choice into a pure `func chooseLocale(system: Locale, supported: [Locale]) -> Locale` in `PresenterCore`).
- [ ] **Step 2:** run (fails), implement, run (passes).
- [ ] **Step 3 (manual, with the user):** build and launch; turn on Follow my voice; read the sample script aloud: the current word follows; stop talking: it waits; ad-lib: it stays; press the pause key: it stops listening; turn Wi-Fi off and repeat: it still follows. Deny microphone access once (System Settings) and check the strip's message and the switch back to steady.
- [ ] **Step 4: Commit:** `feat(presenter): on-device speech drives word-for-word following`

### Milestone 2 gate (controller)

Full JS test loop and `swift run PresenterChecks` pass; the user confirms a real read-through on a Teams call with screen sharing (strip unseen, following works). Then use superpowers:finishing-a-development-branch. Follow by points (milestone 3) gets its own short design later.
