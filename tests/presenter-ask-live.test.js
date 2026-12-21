// Keep listening: while it hears the call, the hear pill carries a small still dot and says so. The app sends `live: true` with
// every Ask state while it runs; the page sends no new message for it, and a host that never sends the field (Windows) draws
// what it always did. Run: node tests/presenter-ask-live.test.js  (no dependencies)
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
const dots = h => (h.match(/class="livedot"/g) || []).length;
const TITLE = 'Keep listening is on. Cueline is listening to the call.';

t('the hear pill has the dot and says the call is being heard when the app sends live', () => {
  const m = mk(); m.c.ask({ state: 'idle', live: true });
  assert.strictEqual(dots(m.html()), 1);
  assert.match(m.html(), /<span class="pill hearpill live" data-act="hear" title="Keep listening is on\. Cueline is listening to the call\. Hearing: the caller only">/);
  assert.match(m.html(), /<i class="livedot" aria-label="Listening to the call"><\/i><\/span>/);
});
t('no dot without the field, or with a field that is not exactly true (Windows never sends it)', () => {
  const m = mk(); m.c.ask({ state: 'idle' });
  assert.strictEqual(dots(m.html()), 0);
  assert.ok(!m.html().includes(TITLE) && !m.html().includes('hearpill live'));
  for (const bad of ['yes', 1, 'true', null, undefined, {}, []]) {
    m.c.ask({ state: 'idle', live: bad }); assert.strictEqual(dots(m.html()), 0, String(bad));
  }
});
t('the dot shows in every state while live, and goes when the app stops sending it', () => {
  const m = mk();
  for (const o of [{ state: 'idle' }, { state: 'listening', note: '' }, { state: 'thinking' }, { state: 'answer', question: 'q', answer: 'a' },
    { state: 'error', note: 'x' }]) {
    m.c.ask(Object.assign({ live: true }, o)); assert.strictEqual(dots(m.html()), 1, o.state);
  }
  m.c.ask({ state: 'idle' }); assert.strictEqual(dots(m.html()), 0, 'not sticky');
});
t('the hear pill still switches hearing with the dot on, and the caller and you title follows', () => {
  const posted = []; let html = '';
  const hear = { getAttribute: k => (k === 'data-act' ? 'hear' : null), closest() { return this; } };
  const c = P.createController({ render: h => (html = h), post: m => posted.push(m), now: () => 0, hit: () => hear });
  c.load('a.md', script(5)); c.configure({ ask: Object.assign({}, ASK, { hearing: 'callerAndMe' }) });
  c.ask({ state: 'idle', live: true });
  assert.match(html, /title="Keep listening is on\. Cueline is listening to the call\. Hearing: the caller and you"/);
  c.clickAt(1, 1); assert.strictEqual(posted.filter(p => p.type === 'hearSwitch').length, 1);
});
t('closing a card on the page keeps the dot until the app says otherwise', () => {
  const s = A.createAskState(); s.configure(ASK);
  s.set({ state: 'answer', question: 'q', answer: 'a', live: true }); assert.strictEqual(s.view().live, true);
  s.close(); assert.strictEqual(s.view().state, 'idle'); assert.strictEqual(s.view().live, true);
  s.set({ state: 'idle' }); assert.strictEqual(s.view().live, false);
  assert.strictEqual(A.createAskState().view().live, false, 'off at the start');
});
t('no new page message: keep listening is the app\'s own, so nothing is added to either whitelist', () => {
  assert.ok(!P.ASK_ACTS.some(a => /live|listen/i.test(a)), 'no live act');
  const app = fs.readFileSync(__dirname + '/../mac/Sources/CuelinePresenter/AppDelegate.swift', 'utf8');
  assert.ok(!/case "[^"]*(live|Live|listen)[^"]*"/.test(app), 'AppDelegate.handle has no live message');
});
t('the CSS has a small still dot (no animation)', () => {
  const css = fs.readFileSync(__dirname + '/../mac/web/strip.css', 'utf8');
  const rule = css.match(/\.livedot \{[^}]*\}/);
  assert.ok(rule, 'the dot rule');
  assert.match(rule[0], /width: 6px; height: 6px; border-radius: 50%/);
  assert.ok(!/livedot[^{]*\{[^}]*animation/.test(css), 'never animated');
});
t('livePaused: a hollow dot that says the call is not heard right now; without live it is ignored', () => {
  const m = mk(); m.c.ask({ state: 'idle', live: true, livePaused: true });
  assert.match(m.html(), /title="Keep listening is on, but not hearing the call right now\. Hearing: the caller only"/);
  assert.match(m.html(), /<i class="livedot paused" aria-label="Not hearing the call right now"><\/i><\/span>/);
  m.c.ask({ state: 'idle', livePaused: true });
  assert.ok(!m.html().includes('livedot') && !m.html().includes('hearpill live'), 'no dot without live');
  m.c.ask({ state: 'idle', live: true, livePaused: 'yes' });
  assert.ok(m.html().includes('<i class="livedot" aria-label="Listening to the call">'), 'only true pauses');
  const s = A.createAskState();
  s.set({ state: 'answer', question: 'q', answer: 'a', live: true, livePaused: true }); s.close();
  assert.strictEqual(s.view().livePaused, true, 'close keeps it');
});
console.log(`${n} tests passed`);
