// Presenter strip tests. Run: node tests/presenter-strip.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
require('../mac/web/numbers.js');
require('../mac/web/follow.js');
require('../mac/web/ask.js');
require('../mac/web/strip-ask.js');
require('../mac/web/strip.js');
const S = window.Presenter.script, P = window.Presenter;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

// Pieces of the rendered strip.
const pill = h => (h.match(/class="pill mode[^"]*"[^>]*><i class="pp [a-z]+"><\/i>([^<]*)</) || [])[1];
const glyph = h => (h.match(/class="pill mode[^"]*"[^>]*><i class="pp ([a-z]+)">/) || [])[1];
const count = h => (h.match(/class="pill count">([^<]*)</) || [])[1];
const prog = h => Number((h.match(/class="prog"><i style="width:([\d.]+)%/) || [])[1]);
const kinds = h => h.match(/class="l [a-z]+"/g) || [];
const view = (o) => Object.assign({ title: 'Demo', lines, current: 0, progress: 0, word: null, pill: '' }, o);

const lines = S.load('a.md', '# Intro\n> smile\nOne <two> three four.\nFive six.\nSeven eight.\nNine ten.\n', { defaultWpm: 120 }).lines;
t('renders the past line, the current line and the following lines', () => {
  const h = P.renderStrip(view({ current: 1, progress: 0.5 }));
  assert.deepStrictEqual(kinds(h), ['class="l past"', 'class="l cur"', 'class="l next"', 'class="l next"']);
  assert.match(h, /--p:50%/); assert.match(h, /One/);
});
t('escapes text', () => { assert.match(P.renderStrip(view({})), /&lt;two&gt;/); });
t('word mode marks said and current words', () => {
  const h = P.renderStrip(view({ word: 1 }));
  assert.strictEqual((h.match(/class="w said"/g) || []).length, 1); assert.strictEqual((h.match(/class="w now"/g) || []).length, 1);
});

t('word mode with no word lit yet (a finished line moved on) and with every word said (the last line finished)', () => {
  const none = P.renderStrip(view({ word: -1 }));
  assert.doesNotMatch(none, /w said|w now/); assert.strictEqual((none.match(/class="w"/g) || []).length, lines[0].shown.length);
  const all = P.renderStrip(view({ word: lines[0].shown.length }));
  assert.strictEqual((all.match(/class="w said"/g) || []).length, lines[0].shown.length); assert.doesNotMatch(all, /w now/);
});
t('each line and note carries a stable key, so the page can animate it between renders', () => {
  const h = P.renderStrip(view({ current: 1 }));
  assert.match(h, /data-k="l0" class="l past"/); assert.match(h, /data-k="l1" class="l cur"/); assert.match(h, /data-k="l2" class="l next"/);
  assert.match(h, /data-k="s0" class="note scene"/); assert.match(h, /data-k="n0" class="note"/);
});
const many = S.load('m.md', Array.from({ length: 23 }, (_, i) => `Line ${i + 1}.`).join('\n')).lines;
t('how many lines render is not fixed: from the line before the current one, up to 8 after it', () => {
  assert.strictEqual(kinds(P.renderStrip(view({ lines: many, current: 0 }))).length, 9);
  const h = P.renderStrip(view({ lines: many, current: 5 }));
  assert.strictEqual(kinds(h).length, 10); assert.match(h, /Line 5\./); assert.doesNotMatch(h, /Line 4\./); assert.match(h, /Line 14\./); assert.doesNotMatch(h, /Line 15\./);
  assert.strictEqual(kinds(P.renderStrip(view({ lines: many, current: 22 }))).length, 2);
});
t('counter shows the current line and the total', () => {
  assert.strictEqual(count(P.renderStrip(view({ lines: many, current: 1 }))), '2 / 23');
});
t('progress line is the fraction of the script done', () => {
  assert.strictEqual(prog(P.renderStrip(view({ lines: many, current: 0, progress: 0 }))), 0);
  assert.strictEqual(prog(P.renderStrip(view({ lines: many, current: 1, progress: 0.5 }))), Math.round(1.5 / 23 * 1000) / 10);
  assert.strictEqual(prog(P.renderStrip(view({ lines: many, current: 22, progress: 1 }))), 100);
});
t('top bar shows the title and the current section', () => {
  const h = P.renderStrip(view({ title: 'Talk <1>', current: 0 }));
  assert.match(h, /class="title">· Talk &lt;1&gt; · Intro</);
  assert.match(P.renderStrip(view({ title: 'Talk', lines: many })), /class="title">· Talk</);
});
t('the mode pill shows the text it is given', () => {
  assert.strictEqual(pill(P.renderStrip(view({ pill: 'Steady · 100%' }))), 'Steady · 100%');
});

t('the pill toggles and the logo and wordmark open Settings, by data-act', () => {
  const h = P.renderStrip(view({ pill: 'Paused', paused: true }));
  assert.match(h, /<span class="pill mode paused" data-act="toggle">/);
  assert.match(h, /<span class="logo" data-act="settings">/);
  assert.match(h, /<span class="word" data-act="settings">Cueline<\/span>/);
  assert.doesNotMatch(h, /class="title"[^>]*data-act/); assert.doesNotMatch(h, /class="pill count"[^>]*data-act/);
});
t('the look pill sits between the mode pill and the line count, and switches the look by data-act', () => {
  const h = P.renderStrip(view({ pill: 'Paused', paused: true }));
  const mode = h.indexOf('class="pill mode'), look = h.indexOf('<span class="pill look" data-act="look"'), count = h.indexOf('class="pill count"');
  assert.ok(mode >= 0 && look > mode && count > look, 'mode, then look, then count');
  assert.match(h, /<span class="pill look" data-act="look" title="Switch look \(Paper or Glass\)"><i class="lk"><\/i><\/span>/);
  assert.strictEqual(P.clickAct({ getAttribute: k => (k === 'data-act' ? 'look' : null), parentElement: null }), 'look');
});
t('the pill shows play while paused and pause while playing', () => {
  assert.strictEqual(glyph(P.renderStrip(view({ pill: 'Paused', paused: true }))), 'play');
  assert.strictEqual(glyph(P.renderStrip(view({ pill: 'Steady · 100%', paused: false }))), 'pause');
});
// A fake DOM element: its own data-act (or none) and its parent.
const elem = (act, parent = null) => ({ getAttribute: k => (k === 'data-act' ? act : null), parentElement: parent });
t('clickAct finds the data-act of the element or the nearest parent that has one', () => {
  assert.strictEqual(P.clickAct(elem('toggle')), 'toggle');
  assert.strictEqual(P.clickAct(elem(null, elem(null, elem('settings')))), 'settings');
  assert.strictEqual(P.clickAct(elem(null, elem(null))), '');
  assert.strictEqual(P.clickAct(null), '');
  assert.strictEqual(P.clickAct(elem('reload')), '');   // only the known acts
});
t('clickAt toggles on the pill, asks for Settings on the logo and ignores the rest', () => {
  let target = null; const msgs = [];
  const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0, hit: (x, y) => target && target(x, y) });
  c.load('a.md', 'A b.\nC d.\n'); const at = [];
  target = (x, y) => { at.push([x, y]); return elem(null, elem('toggle')); };
  c.clickAt(12, 30); assert.deepStrictEqual(at, [[12, 30]]); assert.strictEqual(msgs.at(-1).playing, true);
  c.clickAt(12, 30); assert.strictEqual(msgs.at(-1).playing, false);
  target = () => elem('settings'); c.clickAt(5, 5); assert.deepStrictEqual(msgs.at(-1), { type: 'openSettings' });
  const playing = msgs.filter(m => m.type === 'position').at(-1).playing;
  target = () => elem(null, elem('look')); c.clickAt(400, 12); assert.deepStrictEqual(msgs.at(-1), { type: 'switchLook' });
  assert.strictEqual(msgs.filter(m => m.type === 'position').at(-1).playing, playing, 'switching the look never pauses or plays');
  const n = msgs.length; target = () => elem(null); c.clickAt(300, 80); target = () => null; c.clickAt(-1, -1);
  assert.strictEqual(msgs.length, n);
});
t('clickAt works without a hit hook and before a script loads', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.clickAt(1, 1); assert.deepStrictEqual(msgs, []);
  const d = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0, hit: () => elem('settings') });
  d.clickAt(1, 1); assert.deepStrictEqual(msgs, [{ type: 'openSettings' }]);
});

t('controller loads, plays and posts positions', () => {
  let now = 0; const msgs = []; let html = '';
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => now });
  assert.strictEqual(c.load('a.md', 'One two three four.\nFive six seven eight.\n'), true);
  assert.deepStrictEqual(msgs[0].type, 'loaded'); assert.strictEqual(msgs[0].lines, 2);
  c.play(); now = 3; c.tick();
  assert.deepStrictEqual(msgs.at(-1), { type: 'position', line: 1, factor: 1, playing: true, mode: 'steady' });
});
t('a bad load keeps the old script', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.load('a.md', 'Hello there.\nSecond line.\n'); assert.strictEqual(c.load('b.md', ''), false);
  assert.strictEqual(msgs.at(-1).type, 'error'); c.forward(); // still works on the old script
  assert.strictEqual(msgs.at(-1).type, 'position'); assert.strictEqual(msgs.at(-1).line, 1);
});
t('faster and slower step by 0.05 within limits', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.load('a.md', 'A b.\nC d.\n'); c.faster(); assert.strictEqual(msgs.at(-1).factor, 1.05);
  for (let i = 0; i < 30; i++) c.slower(); assert.strictEqual(msgs.at(-1).factor, 0.8);
});

const sec = S.load('s.md', '# Intro\nOne.\nTwo.\n# Next\nThree.\nFour.\n', { defaultWpm: 120 }).lines;
const hd = h => (h.match(/class="note scene">[^<]*/g) || []).map(x => x.split('>')[1]);
t('section headings show when the section changes or opens the window', () => {
  assert.deepStrictEqual(hd(P.renderStrip(view({ lines: sec, current: 0 }))), ['Intro', 'Next']);
  assert.deepStrictEqual(hd(P.renderStrip(view({ lines: sec, current: 2 }))), ['Intro', 'Next']);
  assert.deepStrictEqual(hd(P.renderStrip(view({ lines: sec, current: 3 }))), ['Next']);
});
const mk = () => { let now = 0; const msgs = [], styles = []; let html = ''; const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => now, style: v => styles.push(v) }); return { c, msgs, styles, html: () => html, at: v => (now = v) }; };
const five = 'A b.\nC d.\nE f.\nG h.\nI j.\n';
t('voice mode marks the bar, so only voice mode animates between words (the steady fill is already continuous)', () => {
  assert.match(P.renderStrip(view({ word: 0, voice: true })), /^<div class="bar voice">/);
  assert.match(P.renderStrip(view({})), /^<div class="bar">/);
  const m = mk(); m.c.load('a.md', five); assert.match(m.html(), /^<div class="bar">/);
  m.c.setMode('voice'); assert.match(m.html(), /^<div class="bar voice">/);
});
t('mode pill: Paused, then Steady with the pace factor', () => {
  const m = mk(); m.c.load('a.md', five);
  assert.strictEqual(pill(m.html()), 'Paused'); assert.match(m.html(), /class="pill mode paused"/);
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, true); assert.strictEqual(pill(m.html()), 'Steady · 100%');
  m.c.faster(); assert.strictEqual(pill(m.html()), 'Steady · 105%');
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, false); assert.strictEqual(pill(m.html()), 'Paused');
});
t('voice mode keeps the line and says Listening', () => {
  const m = mk(); m.c.load('a.md', five); m.c.forward(); m.c.forward();
  m.c.setMode('voice');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 2, factor: 1, playing: true, mode: 'voice' });
  assert.strictEqual(pill(m.html()), 'Voice · Listening');
  m.c.pause(); assert.strictEqual(pill(m.html()), 'Paused');
  m.c.setMode('steady'); assert.strictEqual(m.msgs.at(-1).line, 2); assert.strictEqual(m.msgs.at(-1).mode, 'steady');
  m.c.forward(); assert.strictEqual(m.msgs.at(-1).line, 3);
});
t('voice mode has no pace: no percentage, and slower and faster do nothing and post nothing', () => {
  const m = mk(); m.c.load('a.md', five); m.c.faster();
  m.c.setMode('voice'); const n = m.msgs.length, html = m.html();
  assert.strictEqual(pill(html), 'Voice · Listening'); assert.doesNotMatch(pill(html), /%/);
  m.c.faster(); m.c.slower(); m.c.slower(); m.c.tick();
  assert.strictEqual(m.msgs.length, n); assert.strictEqual(m.html(), html);
  m.c.pause(); assert.strictEqual(pill(m.html()), 'Paused');
  m.c.setMode('steady'); assert.strictEqual(m.msgs.at(-1).factor, 1.05);   // the steady pace is kept as it was
  m.c.play(); assert.strictEqual(pill(m.html()), 'Steady · 105%');
  m.c.slower(); assert.strictEqual(m.msgs.at(-1).factor, 1); assert.strictEqual(pill(m.html()), 'Steady · 100%');
});
t('a Swift status replaces the pill text while it is set', () => {
  const m = mk(); m.c.load('a.md', five); m.c.setStatus('Mic off');
  assert.strictEqual(pill(m.html()), 'Mic off');
  m.c.setStatus(''); assert.strictEqual(pill(m.html()), 'Paused');
});
t('pausing or resuming clears a Swift status, so a failure message never stays in the pill', () => {
  const m = mk(); m.c.load('a.md', five); m.c.setStatus('Listening stopped.');
  m.c.toggle(); assert.strictEqual(pill(m.html()), 'Steady · 100%');
  m.c.setStatus('Mic off'); m.c.toggle(); assert.strictEqual(pill(m.html()), 'Paused');
});
t('voice mode can be entered paused, so a restarted page keeps the microphone off', () => {
  const m = mk(); m.c.load('a.md', five);
  m.c.setMode('voice', true);
  assert.deepStrictEqual(m.msgs.filter(x => x.type === 'position' && x.mode === 'voice').map(x => x.playing), [false]);
  assert.strictEqual(pill(m.html()), 'Paused');
  m.c.toggle(); assert.strictEqual(pill(m.html()), 'Voice · Listening');
  const n = mk(); n.c.load('a.md', five); n.c.setMode('voice');
  assert.strictEqual(pill(n.html()), 'Voice · Listening', 'listening unless asked to start paused');
});
t('a reloaded page restores its script paused in steady pace', () => {
  const m = mk(); m.c.load('a.md', five); m.c.restore({ line: 2, factor: 1.1 });
  assert.strictEqual(m.msgs.at(-1).playing, false); assert.strictEqual(pill(m.html()), 'Paused');
});
t('restore sets line and factor', () => {
  const m = mk(); m.c.load('a.md', five); m.c.restore({ line: 3, factor: 1.25 });
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 3, factor: 1.25, playing: false, mode: 'steady' });
  m.c.restore({ line: 99 }); assert.strictEqual(m.msgs.at(-1).line, 4);
});
t('configure passes text size, opacity and theme to the style hook', () => {
  const m = mk(); m.c.load('a.md', five);
  m.c.configure({ textSize: 40, opacity: 0.5, theme: 'glass' });
  const st = m.styles.at(-1);
  assert.strictEqual(st.textSize, 40); assert.strictEqual(st.theme, 'glass'); assert.strictEqual(st.vars['--opacity'], 0.5);
  m.c.configure({ theme: 'paper' }); assert.strictEqual(m.styles.at(-1).theme, 'paper');
  m.c.configure({ theme: 'neon' }); assert.strictEqual(m.styles.at(-1).theme, undefined);
  assert.strictEqual(kinds(m.html()).length, 5);   // line count is not a setting any more
});
t('see-through: paper at a low opacity sets its background alpha and turns the halo on; at 0.97 it does not', () => {
  const m = mk(); m.c.load('a.md', five);
  m.c.configure({ theme: 'paper', opacity: 0.85, paperOpacity: 0.3 });
  let st = m.styles.at(-1);
  assert.strictEqual(st.vars['--paper-alpha'], 0.3); assert.strictEqual(st.halo, true);
  assert.ok(st.vars['--paper-border'] < 0.35 && st.vars['--paper-border'] > 0.25, 'the border fades with it');
  m.c.configure({ theme: 'paper', paperOpacity: 0.97 });
  st = m.styles.at(-1);
  assert.strictEqual(st.vars['--paper-alpha'], 0.97); assert.strictEqual(st.halo, false); assert.strictEqual(st.vars['--paper-border'], 1);
  m.c.configure({}); assert.strictEqual(m.styles.at(-1).halo, false);   // a resize keeps the look
});
t('see-through: each look keeps its own value; glass at its default is unchanged, the halo comes below 60%', () => {
  const m = mk(); m.c.load('a.md', five);
  m.c.configure({ theme: 'glass', opacity: 0.85, paperOpacity: 0.2 });
  let st = m.styles.at(-1);
  assert.strictEqual(st.halo, false); assert.strictEqual(st.vars['--opacity'], 0.85); assert.strictEqual(st.vars['--glass-border'], 0.14);
  m.c.configure({ theme: 'glass', opacity: 0.6 }); assert.strictEqual(m.styles.at(-1).halo, false);
  m.c.configure({ theme: 'glass', opacity: 0.59 }); assert.strictEqual(m.styles.at(-1).halo, true);
  m.c.configure({ theme: 'paper' }); st = m.styles.at(-1);
  assert.strictEqual(st.halo, true); assert.strictEqual(st.vars['--paper-alpha'], 0.2);   // paper's own value
  m.c.configure({ theme: 'paper', paperOpacity: 0.05 }); assert.strictEqual(m.styles.at(-1).vars['--paper-alpha'], 0.1);   // 10% at least
});
t('configure defaultWpm applies to the next load', () => {
  const m = mk(); m.c.configure({ defaultWpm: 100 }); m.c.load('a.md', 'A b.\n'); m.c.play(); m.c.tick();
  assert.strictEqual(m.c.wpm(), 100);
});
t('title falls back to the file name', () => {
  const m = mk(); m.c.load('My talk.md', five); assert.match(m.html(), /class="title">· My talk</);
  m.c.load('b.md', '---\ntitle: Launch\n---\nA b.\n'); assert.match(m.html(), /class="title">· Launch</);
});
t('a load error with no script posts the error and nothing else works', () => {
  const m = mk(); m.c.load('b.md', ''); assert.strictEqual(m.msgs.length, 1); assert.strictEqual(m.msgs[0].type, 'error');
  m.c.play(); m.c.forward(); m.c.faster(); m.c.tick(); assert.strictEqual(m.msgs.length, 1);
});

t('dropCheck allows script files and explains the rest', () => {
  for (const f of ['a.md', 'b.MARKDOWN', 'c.txt', 'd.srt', 'e.vtt', 'f.json', 'g.docx', 'h.DOC', 'i.rtf']) assert.strictEqual(P.dropCheck(f), '', f);
  for (const f of ['deck.pdf', 'noext', 'a.md.zip', 'x.pages', '']) assert.strictEqual(P.dropCheck(f), 'Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts.', f);
});
t('a drop of a script file asks Swift to read it, without reading it in the page', () => {
  const m = mk(); m.c.load('a.md', five); const before = m.msgs.length;
  assert.strictEqual(m.c.requestDrop('talk.md'), true);
  assert.strictEqual(m.msgs.length, before + 1); assert.deepStrictEqual(m.msgs.at(-1), { type: 'dropRequest', name: 'talk.md' });
  assert.strictEqual(pill(m.html()), 'Paused');   // nothing loaded or shown yet
});
t('a drop with no file name still asks Swift, which checks the file itself', () => {
  const m = mk(); m.c.load('a.md', five);
  assert.strictEqual(m.c.requestDrop(''), true); assert.deepStrictEqual(m.msgs.at(-1), { type: 'dropRequest', name: '' });
  assert.strictEqual(m.c.requestDrop(undefined), true); assert.deepStrictEqual(m.msgs.at(-1), { type: 'dropRequest', name: '' });
});
t('a refused drop shows its message in the pill and posts nothing', () => {
  const m = mk(); m.c.load('a.md', five); const before = m.msgs.length;
  assert.strictEqual(m.c.requestDrop('deck.pdf'), false);
  assert.strictEqual(m.msgs.length, before); assert.strictEqual(pill(m.html()), 'Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts.');
  assert.strictEqual(m.c.requestDrop('talk.docx'), true); assert.deepStrictEqual(m.msgs.at(-1), { type: 'dropRequest', name: 'talk.docx' });
});
t('a drop request works before any script has loaded', () => {
  const m = mk(); assert.strictEqual(m.c.requestDrop('talk.md'), true);
  assert.deepStrictEqual(m.msgs, [{ type: 'dropRequest', name: 'talk.md' }]);
});

// fitPlan: spaces of what comes before the current line, the current line's bottom, bottoms of what follows.
t('fitPlan keeps everything when it fits', () => {
  assert.deepStrictEqual(P.fitPlan({ avail: 200, before: [30, 20], curBottom: 120, after: [160, 200] }), { hide: 0, clip: [], shrink: false });
});
t('fitPlan hides from the top until the current line fits and clips lines that would show in part', () => {
  assert.deepStrictEqual(P.fitPlan({ avail: 100, before: [30, 20], curBottom: 120, after: [125, 190] }), { hide: 1, clip: [1], shrink: false });
  assert.deepStrictEqual(P.fitPlan({ avail: 100, before: [30, 20], curBottom: 145, after: [180] }), { hide: 2, clip: [0], shrink: false });
});
t('fitPlan asks to shrink the current line when it cannot fit even alone', () => {
  assert.deepStrictEqual(P.fitPlan({ avail: 100, before: [30], curBottom: 140, after: [170] }), { hide: 1, clip: [0], shrink: true });
  assert.deepStrictEqual(P.fitPlan({ avail: 100, before: [], curBottom: 101, after: [] }), { hide: 0, clip: [], shrink: true });
});
t('current line shrink steps go down to 60% and no further', () => {
  assert.strictEqual(P.FIT_SCALES[0], 1); assert.strictEqual(Math.min(...P.FIT_SCALES), 0.6);
  for (let i = 1; i < P.FIT_SCALES.length; i++) assert.ok(P.FIT_SCALES[i] < P.FIT_SCALES[i - 1]);
});

console.log(`${n} passed`);
