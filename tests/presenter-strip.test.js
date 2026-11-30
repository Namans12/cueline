// Presenter strip tests. Run: node tests/presenter-strip.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
require('../mac/web/strip.js');
const S = window.Presenter.script, P = window.Presenter;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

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
  c.load('a.md', 'Hello there.\nSecond line.\n'); c.load('b.docx', '');
  assert.strictEqual(msgs.at(-1).type, 'error'); c.forward(); // still works on the old script
  assert.strictEqual(msgs.at(-1).type, 'position'); assert.strictEqual(msgs.at(-1).line, 1);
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

const sec = S.load('s.md', '# Intro\nOne.\nTwo.\n# Next\nThree.\nFour.\n', { defaultWpm: 120 }).lines;
const hd = h => (h.match(/class="note scene">[^<]*/g) || []).map(x => x.split('>')[1]);
t('section headings show when the section changes or opens the window', () => {
  assert.deepStrictEqual(hd(P.renderStrip({ lines: sec, current: 0, progress: 0, visible: 4, word: null, status: '' })), ['Intro', 'Next']);
  assert.deepStrictEqual(hd(P.renderStrip({ lines: sec, current: 2, progress: 0, visible: 3, word: null, status: '' })), ['Intro', 'Next']);
  assert.deepStrictEqual(hd(P.renderStrip({ lines: sec, current: 2, progress: 0, visible: 2, word: null, status: '' })), ['Next']);
});
const mk = () => { let now = 0; const msgs = [], styles = []; let html = ''; const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => now, style: v => styles.push(v) }); return { c, msgs, styles, html: () => html, at: v => (now = v) }; };
const five = 'A b.\nC d.\nE f.\nG h.\nI j.\n';
t('paused status, toggle and play/pause', () => {
  const m = mk(); m.c.load('a.md', five);
  assert.match(m.html(), /class="status">Paused</);
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, true); assert.match(m.html(), /Steady · 100% · 150 wpm/);
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, false); assert.match(m.html(), /class="status">Paused</);
});
t('voice mode keeps the line and says Listening', () => {
  const m = mk(); m.c.load('a.md', five); m.c.forward(); m.c.forward();
  m.c.setMode('voice');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 2, factor: 1, playing: true, mode: 'voice' });
  assert.match(m.html(), /Voice · Listening/);
  m.c.pause(); assert.match(m.html(), /class="status">Paused</);
  m.c.setMode('steady'); assert.strictEqual(m.msgs.at(-1).line, 2); assert.strictEqual(m.msgs.at(-1).mode, 'steady');
  m.c.forward(); assert.strictEqual(m.msgs.at(-1).line, 3);
});
t('restore sets line and factor', () => {
  const m = mk(); m.c.load('a.md', five); m.c.restore({ line: 3, factor: 1.25 });
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 3, factor: 1.25, playing: false, mode: 'steady' });
  m.c.restore({ line: 99 }); assert.strictEqual(m.msgs.at(-1).line, 4);
});
t('configure clamps visible lines and passes style', () => {
  const m = mk(); m.c.load('a.md', five);
  m.c.configure({ visible: 9, textSize: 40, opacity: 0.5 });
  assert.strictEqual((m.html().match(/class="l /g) || []).length, 5);
  assert.deepStrictEqual(m.styles.at(-1), { visible: 5, textSize: 40, opacity: 0.5 });
  m.c.configure({ visible: 0 }); assert.strictEqual((m.html().match(/class="l /g) || []).length, 2);
});
t('configure defaultWpm applies to the next load', () => {
  const m = mk(); m.c.configure({ defaultWpm: 100 }); m.c.load('a.md', 'A b.\n'); m.c.play(); m.c.tick();
  assert.match(m.html(), /100% · 100 wpm/);
});
t('a load error with no script posts the error and nothing else works', () => {
  const m = mk(); m.c.load('b.docx', ''); assert.strictEqual(m.msgs.length, 1); assert.strictEqual(m.msgs[0].type, 'error');
  m.c.play(); m.c.forward(); m.c.faster(); m.c.tick(); assert.strictEqual(m.msgs.length, 1);
});
t('swift status is appended', () => {
  const m = mk(); m.c.load('a.md', five); m.c.setStatus('Mic off');
  assert.match(m.html(), /class="status">Paused · Mic off</);
  m.c.setStatus(''); assert.match(m.html(), /class="status">Paused</);
});
console.log(`${n} passed`);
