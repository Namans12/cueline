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
console.log(`${n} passed`);
