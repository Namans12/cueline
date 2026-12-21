// Paging through the call's answers: the pager on the answer card (shown only with 2 or more answers and only when the
// app sends where this one is), the pace keys paging while an answer card is up (and changing pace when none is), the
// clicks on the arrows, and escaping. Run: node tests/presenter-ask-history.test.js  (no dependencies)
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
const elem = (attrs, parent = null) => ({ getAttribute: k => (k in attrs ? attrs[k] : null), parentElement: parent });
const ASK = { available: true, hearing: 'caller', presets: true, history: true };
const mk = (ask = ASK) => {
  let html = '', target = null; const msgs = [];
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0, hit: () => target });
  c.load('a.md', script(5)); if (ask) c.configure({ ask });
  return { c, msgs, html: () => html, click: el => { target = el; c.clickAt(1, 1); }, posted: type => msgs.filter(m => m.type === type),
    factor: () => msgs.filter(m => m.type === 'position').at(-1).factor };
};
const entry = (i, count, extra = {}) => Object.assign({ state: 'answer', question: `Question ${i + 1}`, answer: `Answer ${i + 1}.`, history: { index: i, count } }, extra);
const pagerText = h => { const m = /<span class="pager">(.*?)<\/span><\/span>/.exec(h); return m ? m[1].replace(/<[^>]*>/g, '') : null; };

t('the pager reads ‹ 2/5 › and sits beside the close x, with its two arrows as acts', () => {
  const m = mk(); m.c.ask(entry(1, 5));
  assert.strictEqual(pagerText(m.html()), '\u2039 2/5 \u203A');
  assert.match(m.html(), /data-act="askOlder"/); assert.match(m.html(), /data-act="askNewer"/);
  assert.match(m.html(), /<span class="ax" data-act="askClose" title="Close">\u00D7<\/span><span class="pager">/, 'right after the x');
  assert.match(m.html(), /class="askcard answer paged"/);
});
t('the pager is hidden with fewer than 2 answers, with no history from the app, with a bad one, and off an answer card', () => {
  const m = mk();
  for (const h of [{ index: 0, count: 1 }, undefined, null, {}, { index: 5, count: 3 }, { index: -1, count: 3 }, { index: 'a', count: 3 }, { index: 0.5, count: 3 }, { index: 0, count: 0 }]) {
    m.c.ask(entry(0, 1, { history: h })); assert.doesNotMatch(m.html(), /pager|askOlder|paged/, JSON.stringify(h));
  }
  m.c.ask({ state: 'answer', answer: 'From Claude Code' }); assert.doesNotMatch(m.html(), /pager/);
  m.c.ask({ state: 'error', note: 'No answer', history: { index: 1, count: 3 } }); assert.doesNotMatch(m.html(), /pager/);
  m.c.ask({ state: 'thinking', history: { index: 1, count: 3 } }); assert.doesNotMatch(m.html(), /pager/);
  const w = mk({ available: true, hearing: 'caller' }); w.c.ask(entry(1, 5, { history: undefined })); assert.doesNotMatch(w.html(), /pager/, 'a host that never sends history');
});
t('the first and last arrows are dimmed, the middle ones are not', () => {
  const m = mk();
  m.c.ask(entry(0, 3)); assert.match(m.html(), /class="pg off" data-act="askOlder"[^>]*>\u2039/); assert.match(m.html(), /class="pg" data-act="askNewer"/);
  m.c.ask(entry(2, 3)); assert.match(m.html(), /class="pg" data-act="askOlder"/); assert.match(m.html(), /class="pg off" data-act="askNewer"/);
  m.c.ask(entry(1, 3)); assert.doesNotMatch(m.html(), /pg off/);
});
t('a paged-to entry shows its question and answer like any answer card, and the line keys still step its parts', () => {
  const m = mk(); m.c.ask(entry(1, 3, { answer: 'First part. Second part.' }));
  assert.match(m.html(), /<div class="aq">Question 2<\/div>/); assert.match(m.html(), /First part\./);
  m.c.forward(); assert.match(m.html(), /class="ap cur">First part\./); m.c.forward(); assert.match(m.html(), /class="ap cur">Second part\./);
  m.c.back(); assert.match(m.html(), /class="ap cur">First part\./);
  assert.strictEqual(m.posted('askClose').length, 0, 'the line keys never close it');
  m.click(elem({ 'data-act': 'askClose' })); assert.strictEqual(m.posted('askClose').length, 1, 'the x closes it');
  assert.doesNotMatch(m.html(), /askcard/);
});
t('Left and Right page older and newer while an answer card is up, and pace does not change', () => {
  const m = mk(); const f0 = m.factor(); m.c.ask(entry(2, 5));
  m.c.slower(); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askOlder' });
  m.c.faster(); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askNewer' });
  m.c.slower(); m.c.slower(); m.c.faster(); assert.deepStrictEqual(m.posted('askOlder').length, 3); assert.strictEqual(m.posted('askNewer').length, 2);
  m.c.tick(); assert.strictEqual(m.factor(), f0, 'pace is as it was');
  assert.match(m.html(), /askcard answer/, 'the card stays');
});
t('Left and Right change pace as usual under a plugin card, an answer still arriving, a card with one answer or a bad history', () => {
  const cases = [
    { state: 'answer', answer: 'From Claude Code' },                                              // a plugin card
    { state: 'answer', question: 'Q', answer: 'Still arriving' },                                 // no history yet
    entry(0, 1),                                                                                  // the first answer of a call
    entry(0, 2, { history: { index: 5, count: 2 } }),                                             // not a valid place
  ];
  for (const o of cases) {
    const m = mk(); m.c.ask(o);
    m.c.faster(); assert.strictEqual(m.factor(), 1.05, JSON.stringify(o)); m.c.slower(); m.c.slower(); assert.strictEqual(m.factor(), 0.95);
    assert.strictEqual(m.posted('askOlder').length + m.posted('askNewer').length, 0, JSON.stringify(o));
  }
  const m = mk(); m.c.ask({ state: 'answer', question: 'Q', answer: 'A.' }); m.c.faster();
  m.c.ask(entry(1, 2)); m.c.faster(); assert.strictEqual(m.posted('askNewer').length, 1, 'a finished answer with 2 or more in the call pages');
  assert.strictEqual(m.factor(), 1.05, 'and the pace is what the first press made it');
});
t('with no card, Left and Right change pace as before and post nothing', () => {
  const m = mk(); m.c.faster(); assert.strictEqual(m.factor(), 1.05); m.c.slower(); m.c.slower(); assert.strictEqual(m.factor(), 0.95);
  for (const o of [{ state: 'idle' }, { state: 'listening' }, { state: 'thinking' }, { state: 'error', note: 'x' }]) {
    m.c.ask(o); m.c.faster(); assert.strictEqual(m.factor(), 1, JSON.stringify(o)); m.c.slower(); assert.strictEqual(m.factor(), 0.95);
  }
  assert.strictEqual(m.posted('askOlder').length + m.posted('askNewer').length, 0);
});
t('a host that never sends history keeps the old behaviour: pace changes even under an answer card', () => {
  const m = mk({ available: true, hearing: 'caller' }); m.c.ask(entry(1, 5, { history: undefined }));
  m.c.faster(); assert.strictEqual(m.factor(), 1.05); assert.strictEqual(m.posted('askNewer').length, 0);
  const none = mk(null); none.c.faster(); assert.strictEqual(none.factor(), 1.05);
});
t('the pager arrows post one message each, never close the card, and a dimmed arrow still only asks the app', () => {
  assert.ok(P.ASK_ACTS.includes('askOlder') && P.ASK_ACTS.includes('askNewer'));
  assert.strictEqual(P.clickAct(elem({}, elem({ 'data-act': 'askOlder' }))), 'askOlder');
  const m = mk(); m.c.ask(entry(1, 5));
  m.click(elem({ 'data-act': 'askOlder' })); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askOlder' });
  m.click(elem({ 'data-act': 'askNewer' })); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askNewer' });
  assert.strictEqual(m.posted('askClose').length, 0); assert.match(m.html(), /askcard answer/);
});
t('the pause key still closes an answer card, and escape works with paging on', () => {
  const m = mk(); m.c.ask(entry(1, 5)); m.c.toggle(); assert.strictEqual(m.posted('askClose').length, 1); assert.doesNotMatch(m.html(), /askcard/);
});
t('two entries with the same question do not share the lit part; a growing answer keeps it', () => {
  const m = mk(); m.c.ask(entry(0, 3, { question: 'Sum up', answer: 'One. Two. Three.' })); m.c.forward();
  assert.match(m.html(), /class="ap cur">One\./); m.c.forward(); assert.match(m.html(), /class="ap cur">Two\./);
  m.c.ask(entry(1, 3, { question: 'Sum up', answer: 'One. Two. Three.' }));
  assert.doesNotMatch(m.html(), /class="ap cur"/, 'another entry starts with nothing lit');
  m.c.forward(); m.c.forward(); assert.match(m.html(), /class="ap cur">Two\./);
  m.c.ask(entry(1, 3, { question: 'Sum up', answer: 'One. Two. Three. Four.' }));
  assert.match(m.html(), /class="ap cur">Two\./, 'the same entry, longer: the place is kept');
  m.c.ask({ state: 'answer', question: 'Sum up', answer: 'One. Two. Three. Four.' });
  assert.match(m.html(), /class="ap cur">Two\./, 'history arriving on a finished answer keeps the place too');
});
t('history text is escaped: question, answer and numbers', () => {
  const m = mk(); m.c.ask(entry(1, 3, { question: '<img src=x onerror=1>', answer: '<script>x</script>' }));
  assert.doesNotMatch(m.html(), /<img|<script>/);
  assert.strictEqual(A.renderPager({ index: '1<b>', count: 3 }), '', 'a non-number is no pager');
  assert.strictEqual(pagerText(A.renderPager({ index: 0, count: 20 })), '\u2039 1/20 \u203A');
});
t('chips are hidden on an older entry (they would work from the latest words) and shown on the newest', () => {
  const m = mk();
  m.c.ask(entry(0, 3)); assert.doesNotMatch(m.html(), /class="chip"/);
  m.c.ask(entry(1, 3)); assert.doesNotMatch(m.html(), /class="chip"/);
  m.c.ask(entry(2, 3)); assert.match(m.html(), /class="chip"/);
  m.c.ask({ state: 'answer', question: 'Q', answer: 'A' }); assert.match(m.html(), /class="chip"/);
});
t('a paged-to answer opens at its top: the card says which entry it shows, and fitCard resets the scroll when that changes', () => {
  assert.match(A.renderAskCard({ ask: { available: true, state: 'answer', question: 'Q', answer: 'A', history: { index: 2, count: 5 } } }), /class="askcard answer paged" data-h="2"/);
  assert.doesNotMatch(A.renderAskCard({ ask: { available: true, state: 'answer', question: 'Q', answer: 'A' } }), /data-h/, 'no history, no marker');
  global.getComputedStyle = () => ({ lineHeight: '20px' });
  const el = () => { const cls = new Set(), st = {}; return { cls, st, classList: { add: c => cls.add(c), remove: c => cls.delete(c), contains: c => cls.has(c) }, style: { setProperty: (k, v) => (st[k] = v) } }; };
  const aa = el(), cardEl = el(); aa.scrollTop = 0; aa.scrollHeight = 300; aa.clientHeight = 100;
  let h = '4';
  const card = { clientHeight: 100, classList: cardEl.classList, style: cardEl.style, getAttribute: k => (k === 'data-h' ? h : null), querySelector: sel => (sel === '.aa' ? aa : null) };
  const root = { querySelector: sel => (sel === '.askcard' ? card : null) };
  A.fitCard(root, P.FIT_SCALES); aa.scrollTop = 200;                       // the presenter stepped answer 5 to its end
  A.fitCard(root, P.FIT_SCALES); assert.strictEqual(aa.scrollTop, 200, 'the same entry keeps its place (a redraw)');
  h = '3'; A.fitCard(root, P.FIT_SCALES); assert.strictEqual(aa.scrollTop, 0, 'paged to another entry: back at the top');
  aa.scrollTop = 90; h = null; A.fitCard(root, P.FIT_SCALES); assert.strictEqual(aa.scrollTop, 90, 'a card with no history is left alone');
  h = '1'; A.fitCard(root, P.FIT_SCALES); assert.strictEqual(aa.scrollTop, 90, 'the first entry marker after none is not a change of entry');
  h = '2'; A.fitCard(root, P.FIT_SCALES); assert.strictEqual(aa.scrollTop, 0);
  delete global.getComputedStyle;
  const m = mk(); m.c.ask(entry(2, 5, { answer: 'One. Two. Three.' })); m.c.forward(); m.c.forward();
  m.c.ask(entry(1, 5, { answer: 'One. Two. Three.' })); assert.doesNotMatch(m.html(), /class="ap cur"|class="aa reading"/, 'and no step is lit on the new entry');
});
t('the CSS puts the pager left of the x, and gives the question room for it', () => {
  const css = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.css'), 'utf8');
  const pager = /\.pager\s*\{([^}]*)\}/.exec(css)[1];
  assert.match(pager, /position:\s*absolute/); assert.match(pager, /top:\s*0/); assert.match(pager, /right:\s*calc\(var\(--font\) \* \.7\)/);
  assert.match(css, /\.askcard\.paged \.aq\s*\{[^}]*padding-right/);
  assert.match(css, /\.pg\.off\s*\{[^}]*opacity/);
});

console.log(`${n} passed`);
