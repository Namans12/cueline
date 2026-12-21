// The recap card at the call's end: the app marks it (`recap: true`), and the page leaves the chips and the Type chip off it,
// since a chip or a typed follow-up there would start a new call from a card that looks like part of this one. A host that never
// sends the flag (Windows) is unchanged. Run: node tests/presenter-ask-recap.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
require('../mac/web/numbers.js');
require('../mac/web/follow.js');
require('../mac/web/ask.js');
require('../mac/web/strip-ask.js');
require('../mac/web/strip.js');
const P = window.Presenter, A = window.PresenterAsk;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

const script = k => Array.from({ length: k }, (_, i) => `Line ${i + 1}.`).join('\n');
const ASK = { available: true, hearing: 'caller', presets: true, history: true, typing: true };
const mk = (ask = ASK) => {
  let html = ''; const msgs = [];
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0, hit: () => null });
  c.load('a.md', script(5)); if (ask) c.configure({ ask });
  return { c, msgs, html: () => html };
};
const chipCount = h => (h.match(/class="chip( type)?"/g) || []).length;
const RECAP = { state: 'answer', question: 'Recap', answer: 'Summary\nThey agreed to ship in June.\nAction items\n- Sam sends the quote.',
  history: { index: 2, count: 3 }, recap: true };
const ASKED = { state: 'answer', question: 'When does it launch?', answer: 'In June.', history: { index: 2, count: 3 } };

t('the recap card shows its question line and the pager but no chips and no Type chip', () => {
  const m = mk(); m.c.ask(RECAP);
  assert.match(m.html(), /<div class="aq">Recap<\/div>/);
  assert.match(m.html(), /class="pager"/, 'the recap is in history, so it can be paged away from');
  assert.strictEqual(chipCount(m.html()), 0);
  assert.doesNotMatch(m.html(), /data-act="askType"|data-act="askPreset"/);
  assert.match(m.html(), /Action items/);
});
t('the same card without the flag has all five chips (so the flag is what removes them)', () => {
  const m = mk(); m.c.ask(Object.assign({}, ASKED, { question: 'Recap' }));
  assert.strictEqual(chipCount(m.html()), 5);
  m.c.ask(ASKED);
  assert.strictEqual(chipCount(m.html()), 5);
});
t('only a recap flag that is exactly true counts, and only on an answer card', () => {
  const m = mk();
  for (const bad of ['yes', 1, 'true', null, undefined, {}]) {
    m.c.ask(Object.assign({}, ASKED, { recap: bad })); assert.strictEqual(chipCount(m.html()), 5, String(bad));
  }
  const s = A.createAskState(); s.configure(ASK);
  s.set(RECAP); assert.strictEqual(s.view().recap, true);
  s.set({ state: 'error', note: 'x', recap: true }); assert.strictEqual(s.view().recap, false);
  s.set({ state: 'idle', recap: true }); assert.strictEqual(s.view().recap, false);
  s.set(ASKED); assert.strictEqual(s.view().recap, false, 'the next card is an ordinary answer again');
});
t('an older entry of the call, paged to after the recap, has no chips either, and the recap flag is not sticky', () => {
  const m = mk(); m.c.ask(Object.assign({}, ASKED, { history: { index: 1, count: 3 } }));
  assert.strictEqual(chipCount(m.html()), 0, 'an older answer: no chips (as before)');
  m.c.ask(RECAP); assert.strictEqual(chipCount(m.html()), 0);
  m.c.ask(ASKED); assert.strictEqual(chipCount(m.html()), 5);
});
t('a host that never sends recap (or presets, history or typing) draws what it always did', () => {
  const m = mk({ available: true, hearing: 'caller' }); m.c.ask(Object.assign({}, RECAP, { recap: undefined, history: undefined }));
  assert.strictEqual(chipCount(m.html()), 0); assert.match(m.html(), /<div class="aq">Recap<\/div>/);
  assert.strictEqual(A.renderChips({ presets: true, types: true, state: 'answer', question: 'Recap', recap: true }), '');
  assert.notStrictEqual(A.renderChips({ presets: true, types: true, state: 'answer', question: 'Recap' }), '');
});
t('the recap text is escaped like any answer', () => {
  const m = mk(); m.c.ask(Object.assign({}, RECAP, { answer: 'Summary\n<img src=x onerror=alert(1)>\nAction items\n- <b>x</b>', question: 'Re<cap>' }));
  assert.doesNotMatch(m.html(), /<img|<b>x/);
  assert.match(m.html(), /Re&lt;cap&gt;/);
});
t('strip-ask whitelist: nothing new is needed for the recap (no new page message)', () => {
  assert.ok(Array.isArray(P.ASK_ACTS));
  for (const a of ['ask', 'askClose', 'askOlder', 'askNewer', 'askPreset', 'askType']) assert.ok(P.ASK_ACTS.includes(a), a);
  assert.ok(!P.ASK_ACTS.some(a => /recap|endcall/i.test(a)), 'End Call is a menu item, so the page sends nothing for it');
});
console.log(`${n} tests passed`);
