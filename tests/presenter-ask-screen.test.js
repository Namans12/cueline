// Ask about my screen: the listening card shows a small "Screen" tag while a picture of the screen waits to go with the Ask.
// The app sends `screen: true` only on that card; the page sends no new message for it, and a host that never sends the field
// (Windows) draws what it always did. Run: node tests/presenter-ask-screen.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
require('../mac/web/numbers.js');
require('../mac/web/follow.js');
require('../mac/web/ask.js');
require('../mac/web/strip-ask.js');
require('../mac/web/strip.js');
const fs = require('fs');
const P = window.Presenter, A = window.PresenterAsk;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

const script = k => Array.from({ length: k }, (_, i) => `Line ${i + 1}.`).join('\n');
const ASK = { available: true, hearing: 'caller', presets: true, history: true, typing: true };
const mk = (ask = ASK) => {
  let html = '';
  const c = P.createController({ render: h => (html = h), post: () => {}, now: () => 0, hit: () => null });
  c.load('a.md', script(5)); if (ask) c.configure({ ask });
  return { c, html: () => html };
};
const tags = h => (h.match(/class="atag"/g) || []).length;

t('the listening card has the Screen tag between the title and Cancel when the app says screen', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: '', screen: true });
  assert.strictEqual(tags(m.html()), 1);
  assert.match(m.html(), /<span class="at">Listening<\/span><span class="atag">Screen<\/span><span class="ac" data-act="askCancel">Cancel<\/span>/);
});
t('no tag without the field, with a field that is not exactly true, or on any other card', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: '' });
  assert.strictEqual(tags(m.html()), 0, 'a host that never sends it (Windows)');
  for (const bad of ['yes', 1, 'true', null, undefined, {}, []]) {
    m.c.ask({ state: 'listening', note: '', screen: bad }); assert.strictEqual(tags(m.html()), 0, String(bad));
  }
  m.c.ask({ state: 'thinking', screen: true }); assert.strictEqual(tags(m.html()), 0, 'thinking');
  m.c.ask({ state: 'answer', question: 'Screen: q', answer: 'a', screen: true }); assert.strictEqual(tags(m.html()), 0, 'answer');
  m.c.ask({ state: 'error', note: 'x', screen: true }); assert.strictEqual(tags(m.html()), 0, 'error');
  m.c.ask({ state: 'listening', note: '', screen: true }); assert.strictEqual(tags(m.html()), 1);
  m.c.ask({ state: 'listening', note: '' }); assert.strictEqual(tags(m.html()), 0, 'not sticky');
});
t('the state keeps screen only for the listening card', () => {
  const s = A.createAskState(); s.configure(ASK);
  s.set({ state: 'listening', screen: true }); assert.strictEqual(s.view().screen, true);
  s.set({ state: 'thinking', screen: true }); assert.strictEqual(s.view().screen, false);
  s.set({ state: 'idle', screen: true }); assert.strictEqual(s.view().screen, false);
  assert.strictEqual(A.createAskState().view().screen, false, 'off at the start');
});
t('the chips still show on a listening card with the tag, and the question line "Screen: ..." is plain escaped text', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: 'Heard something', screen: true });
  assert.strictEqual((m.html().match(/data-act="askPreset"/g) || []).length, 4);
  m.c.ask({ state: 'answer', question: 'Screen: <b>x</b>', answer: 'ok', history: { index: 0, count: 1 } });
  assert.match(m.html(), /<div class="aq">Screen: &lt;b&gt;x&lt;\/b&gt;<\/div>/);
});
t('no new page message: the screen key is a global key, so nothing is added to the whitelist', () => {
  assert.ok(!P.ASK_ACTS.some(a => /screen/i.test(a)), 'no screen act');
  const app = fs.readFileSync(__dirname + '/../mac/Sources/CuelinePresenter/AppDelegate.swift', 'utf8');
  assert.ok(!/case "askScreen"|"screen"/.test(app), 'AppDelegate.handle has no screen message');
});
t('the CSS has the tag', () => {
  const css = fs.readFileSync(__dirname + '/../mac/web/strip.css', 'utf8');
  assert.match(css, /\.atag \{[^}]*border-radius: 999px/);
});
console.log(`${n} tests passed`);
