// Replays what the SAPI speech harness heard through the strip page's own follower, and times each line change.
// Run: node windows/tools/speech-harness.js [dir] [case ...]   (dir: SpeechHarness's --out, default
// %TEMP%\cueline-speech-harness). Plain Node, no dependencies. See windows/tools/README.md.
const fs = require('fs');
const os = require('os');
const path = require('path');

const repo = path.resolve(__dirname, '..', '..');
global.window = {};
for (const f of ['src/parse.js', 'mac/web/script.js', 'mac/web/numbers.js', 'mac/web/steady.js', 'mac/web/follow.js', 'mac/web/ask.js', 'mac/web/strip-ask.js', 'mac/web/strip.js'])
  require(path.join(repo, f));
const P = window.Presenter;

const args = process.argv.slice(2);
// --ideal SECONDS: replace what SAPI heard with a perfect recogniser that shows each spoken word that long after
// it ends, one word at a time (the Mac target), to check the harness and separate the recogniser from the page.
const ix = args.indexOf('--ideal');
const ideal = ix < 0 ? null : Number(args.splice(ix, 2)[1]);
const dir = args[0] && fs.existsSync(args[0]) && fs.statSync(args[0]).isDirectory()
  ? path.resolve(args.shift()) : path.join(os.tmpdir(), 'cueline-speech-harness');
const only = new Set(args);

/** A perfect recogniser's timeline: the transcript grows a word at a time, `lag` s after each word ends. */
function idealTimeline(d, lag) {
  const out = [{ t: 0, reset: true }], heard = [];
  for (const u of d.utterances) for (const w of u.words) {
    heard.push(w.text);
    const t = Math.max(w.end + lag, (out.at(-1).t || 0) + 0.1);   // the 0.1 s throttle, never dropping a word
    const all = heard.join(' ');
    out.push({ t: Math.round(t * 1000) / 1000, text: all.length > 200 ? all.slice(-200).replace(/^\S*\s/, '') : all });
  }
  return out;
}

const median = a => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
const pct = (a, p) => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.ceil(p * s.length) - 1)]; };
const f2 = v => (v == null || Number.isNaN(v) ? '-' : (v >= 0 ? '+' : '') + v.toFixed(2));
const s2 = v => (v == null || Number.isNaN(v) ? '-' : v.toFixed(2));
const words = s => (String(s).toLowerCase().match(/[\p{L}\p{N}']+/gu) || []);
const pad = (s, n) => String(s).padEnd(n);
const lpad = (s, n) => String(s).padStart(n);

/** Word error rate: edits / reference words. */
function wer(ref, hyp) {
  const d = Array.from({ length: ref.length + 1 }, (_, i) => [i]);
  for (let j = 1; j <= hyp.length; j++) d[0][j] = j;
  for (let i = 1; i <= ref.length; i++)
    for (let j = 1; j <= hyp.length; j++)
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (ref[i - 1] === hyp[j - 1] ? 0 : 1));
  return d[ref.length][hyp.length] / Math.max(1, ref.length);
}

/** Drives the page's controller with the timeline; returns line changes and the follower's position over time. */
function replay(d) {
  const text = fs.readFileSync(d.script, 'utf8');
  let follower = null;
  const make = P.createFollower;
  P.createFollower = (...a) => (follower = make(...a));
  let t = 0;
  const strip = [];   // { t, line } each time the strip's current line changes
  const c = P.createController({ render: () => {}, post: m => { if (m.type === 'position') strip.push({ t, line: m.line }); }, now: () => 0 });
  const ok = c.load(path.basename(d.script), text);
  P.createFollower = make;
  if (!ok) throw new Error('script did not load: ' + d.script);
  c.setMode('voice');
  const lines = P.script.load(path.basename(d.script), text).lines;
  const trace = [];   // { t, line, word, done } after each send
  for (const s of d.timeline) {
    t = s.t;
    if (s.reset) { c.speechReset(); continue; }
    c.speech(s.text);
    const p = follower.position();
    trace.push({ t, line: p.line, word: p.word, done: follower.lineDone() });
  }
  return { lines, strip, trace };
}

function analyse(d) {
  const { lines, strip, trace } = replay(d);
  const said = d.utterances.filter(u => !u.adLib);
  const out = { name: d.name, rows: [], wrong: [], skips: [], adlib: [], notes: [] };
  if (said.length !== lines.length) out.notes.push(`${said.length} script utterances for ${lines.length} lines: check the .say.txt`);
  // Strip line changes: each should be to the next line. Showing line L means line L-1 is finished, so it is a
  // wrong jump when L-1 has not begun to be said, or when the strip goes back. Passing over a line that was
  // already read (the strip caught up late) is a skip.
  let prev = 0;
  for (const s of strip) {
    const what = `at ${s2(s.t)} s the strip went from line ${prev + 1} to ${s.line + 1}`;
    const done = said[s.line - 1];
    if (s.line < prev || (done && s.t < done.words[0].start)) out.wrong.push(what);
    else if (s.line > prev + 1) out.skips.push(`${what} (line ${prev + 2} was read while the strip was behind)`);
    prev = s.line;
  }
  for (let i = 0; i < Math.min(said.length, lines.length); i++) {
    const u = said[i], last = u.words.at(-1);
    const nextU = d.utterances[d.utterances.indexOf(u) + 1];
    const nextLine = said[i + 1];
    let moved = null;
    if (i < lines.length - 1) moved = (strip.find(s => s.line > i) || {}).t;
    else moved = (trace.find(x => x.line === i && x.done) || {}).t;
    const row = { line: i + 1, text: lines[i].text, end: last.end, moved, delta: moved == null ? null : moved - last.end };
    if (nextLine) row.beforeNext = moved != null && moved < nextLine.words[0].start;
    if (moved != null && moved < last.start) row.note = `moved ${s2(last.start - moved)} s before "${last.text}" started`;
    // Per word: when the follower first reached each word of a line read as written.
    const shown = lines[i].shown;
    if (!lines[i].say && u.words.length === lines[i].spoken.length && shown.length === u.words.length) {
      row.wordLags = [];
      shown.forEach((_, w) => {
        const hit = trace.find(x => x.line > i || (x.line === i && (x.word >= w || x.done)));
        if (hit) row.wordLags.push(hit.t - u.words[w].end);
      });
    }
    out.rows.push(row);
    // An ad-lib after this line: while it is heard (from 0.6 s into it, once this line's own last words are in,
    // to 0.4 s after it ends) the follower must not move, and the strip may only move on from this line.
    if (nextU && nextU.adLib) {
      const after = d.utterances[d.utterances.indexOf(nextU) + 1];
      const from = nextU.start + 0.6, to = (after ? after.words[0].start : Infinity) + 0.4;
      const base = [...trace].reverse().find(x => x.t <= from) || { line: 0, word: 0 };
      const moves = [
        ...strip.filter(s => s.t > from && s.t < to && s.line !== i + 1).map(s => `strip to line ${s.line + 1} at ${s2(s.t)} s`),
        ...trace.filter(x => x.t > from && x.t < to && (x.line !== base.line || x.word !== base.word))
          .map(x => `line ${x.line + 1} word ${x.word + 1} lit at ${s2(x.t)} s`),
      ];
      out.adlib.push({ text: nextU.text, from: nextU.start, to: after ? after.words[0].start : null, moves });
    }
  }
  // Raw recogniser cadence and lag.
  const hyps = d.events.filter(e => e.kind === 'hyp');
  const gaps = [];
  for (let k = 1; k < hyps.length; k++) { const g = hyps[k].t - hyps[k - 1].t; if (g < 1) gaps.push(g); }
  const finals = d.events.filter(e => e.kind === 'final');
  const lastLag = [];
  for (const u of d.utterances) {
    const lw = u.words.at(-1);
    const fin = finals.find(f => f.resultStart != null && f.resultStart < lw.end && f.resultEnd > lw.start);
    if (!fin) continue;
    const tok = words(fin.text).at(-1);
    const first = d.events.find(e => e.t >= lw.start && e.t <= fin.t && (e.kind === 'hyp' || e.kind === 'final') && words(e.text).at(-1) === tok);
    if (first) lastLag.push(first.t - lw.end);
  }
  out.raw = {
    hyps: hyps.length, finals: finals.length, rejected: d.events.filter(e => e.kind === 'rejected').length,
    gapMedian: median(gaps), gapP90: pct(gaps, 0.9),
    behindEngine: median(d.events.map(e => e.t - e.enginePos)),
    lastWordLagMedian: median(lastLag), lastWordLagMax: Math.max(...lastLag),
    finalLag: median(said.map(u => { const lw = u.words.at(-1); const f = finals.find(x => x.resultStart != null && x.resultStart < lw.end && x.resultEnd > lw.start); return f ? f.t - lw.end : NaN; }).filter(x => !Number.isNaN(x))),
    wer: wer(words(d.utterances.map(u => u.text).join(' ')), words(finals.map(f => f.text).join(' '))),
  };
  return out;
}

function print(d, r) {
  console.log(`\n== ${r.name}  (${path.relative(repo, d.script)}; ${d.voice}, rate ${d.rate}; ${d.settings.input}; ${d.audioSeconds} s)`);
  console.log(`${pad('line', 5)}${pad('text', 44)}${lpad('last word ends', 15)}${lpad('strip moved', 13)}${lpad('delta', 8)}${lpad('before next', 13)}${lpad('word lag med', 14)}`);
  for (const x of r.rows) {
    const txt = x.text.length > 42 ? x.text.slice(0, 41) + '…' : x.text;
    console.log(`${pad(x.line, 5)}${pad(txt, 44)}${lpad(s2(x.end), 15)}${lpad(s2(x.moved), 13)}${lpad(f2(x.delta), 8)}`
      + `${lpad(x.beforeNext == null ? '(last)' : x.beforeNext ? 'yes' : 'NO', 13)}${lpad(x.wordLags ? f2(median(x.wordLags)) : '-', 14)}`
      + (x.note ? `   ${x.note}` : ''));
  }
  const ds = r.rows.map(x => x.delta).filter(v => v != null);
  const missed = r.rows.filter(x => x.delta == null).map(x => x.line);
  console.log(`moved-on delta: median ${f2(median(ds))} s, worst ${f2(Math.max(...ds))} s` + (missed.length ? `; never moved on: line ${missed.join(', ')}` : ''));
  const wl = r.rows.flatMap(x => x.wordLags || []);
  if (wl.length) console.log(`word lit after its end: median ${f2(median(wl))} s, p90 ${f2(pct(wl, 0.9))} s (${wl.length} words)`);
  console.log(`wrong jumps: ${r.wrong.length ? r.wrong.join('; ') : 'none'}`);
  if (r.skips.length) console.log(`skipped lines: ${r.skips.join('; ')}`);
  for (const a of r.adlib)
    console.log(`ad-lib "${a.text}" (${s2(a.from)}-${s2(a.to)} s): ${a.moves.length ? 'MOVED: ' + a.moves.join('; ') : 'no jump, no word lit'}`);
  const w = r.raw;
  if (ideal == null) console.log(`recogniser: ${w.hyps} partials, ${w.finals} finals, ${w.rejected} rejected; partial every ${s2(w.gapMedian)} s (p90 ${s2(w.gapP90)});`
    + ` last word shown ${f2(w.lastWordLagMedian)} s after it ends (worst ${f2(w.lastWordLagMax)}); final ${f2(w.finalLag)} s after;`
    + ` results ${s2(w.behindEngine)} s after the engine's own audio position; word error rate ${(w.wer * 100).toFixed(0)}%`);
  for (const n of r.notes) console.log('note: ' + n);
}

const files = fs.existsSync(dir) ? fs.readdirSync(dir).filter(f => f.endsWith('.json')).sort() : [];
if (!files.length) { console.error(`No harness output in ${dir}. Run SpeechHarness first (see windows/tools/README.md).`); process.exit(2); }
let bad = 0;
for (const f of files) {
  const d = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8'));
  if (only.size && !only.has(d.name)) continue;
  if (ideal != null) { d.timeline = idealTimeline(d, ideal); d.settings.input = `IDEAL recogniser, ${ideal} s after each word`; }
  const r = analyse(d);
  print(d, r);
  if (r.wrong.length || r.adlib.some(a => a.moves.length)) bad++;
}
process.exit(bad ? 1 : 0);
