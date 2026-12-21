// The one-tap prompt chips on the Ask card: shown only when the app says presets are available, on the listening and
// answer cards, one message per tap, escaped, and laid out under the answer. Run: node tests/presenter-ask-chips.test.js  (no dependencies)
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
const ASK = { available: true, hearing: 'caller', presets: true };
const mk = (ask = ASK) => {
  let html = '', target = null; const msgs = [];
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0, hit: () => target });
  c.load('a.md', script(5)); if (ask) c.configure({ ask });
  return { c, msgs, html: () => html, click: el => { target = el; c.clickAt(1, 1); }, posted: type => msgs.filter(m => m.type === type) };
};
const chipCount = h => (h.match(/class="chip"/g) || []).length;
const ANSWER = { state: 'answer', question: 'When does it launch?', answer: 'In June.' };

t('the four chips, with their labels and ids', () => {
  assert.deepStrictEqual(A.PRESETS.map(p => [p.id, p.label]),
    [['say', 'What should I say?'], ['followups', 'Follow-ups'], ['check', 'Fact check'], ['sumup', 'Sum up']]);
  const m = mk(); m.c.ask(ANSWER);
  assert.deepStrictEqual((m.html().match(/data-preset="[a-z]+"/g) || []).map(s => s.slice(13, -1)), ['say', 'followups', 'check', 'sumup']);
  assert.match(m.html(), /data-act="askPreset" data-preset="say">What should I say\?</);
});
t('chips show on the listening card and on an answer card, in a row of their own at the end of the card', () => {
  const m = mk(); m.c.ask({ state: 'listening' });
  assert.strictEqual(chipCount(m.html()), 4);
  assert.match(m.html(), /class="ac" data-act="askCancel">Cancel<\/span><\/div><div class="chips">/, 'under the head');
  m.c.ask({ state: 'listening', note: 'Nothing from the call yet' });
  assert.match(m.html(), /<div class="an">Nothing from the call yet<\/div><div class="chips">/, 'under the note');
  m.c.ask(ANSWER);
  assert.strictEqual(chipCount(m.html()), 4);
  assert.match(m.html(), /<div class="aa">[^]*<\/div><div class="chips">[^]*<\/div><span class="more-mark"/, 'under the answer, before the more mark');
});
t('no chips while thinking, on an error card, on a card from Claude Code (no question) or when idle', () => {
  const m = mk();
  for (const o of [{ state: 'thinking' }, { state: 'error', note: 'No answer in 30 s' }, { state: 'answer', answer: 'Hello from Claude' }, { state: 'idle' }]) {
    m.c.ask(o); assert.strictEqual(chipCount(m.html()), 0, JSON.stringify(o));
  }
  assert.strictEqual(A.renderChips({}), ''); assert.strictEqual(A.renderChips({ presets: true, state: 'idle' }), '');
});
t('without presets from the app (Windows never sends it) there are no chips, and the cards are as before', () => {
  for (const ask of [{ available: true, hearing: 'caller' }, { available: true, hearing: 'caller', presets: 'yes' }, { available: true, hearing: 'caller', presets: false }]) {
    const m = mk(ask);
    for (const o of [{ state: 'listening' }, ANSWER]) {
      m.c.ask(o); assert.doesNotMatch(m.html(), /chip|askPreset/, JSON.stringify(ask));
    }
  }
  const m = mk({ available: true, hearing: 'caller' }); m.c.ask(ANSWER);
  assert.match(m.html(), /<div class="aa"><p>In June\.<\/p><\/div><span class="more-mark"/);
});
t('presets stay on when the app configures something else, and go when it says so', () => {
  const m = mk(); m.c.configure({ theme: 'glass' }); m.c.configure({ textSize: 30 }); m.c.ask(ANSWER);
  assert.strictEqual(chipCount(m.html()), 4);
  m.c.configure({ ask: { available: true, hearing: 'caller' } });
  assert.strictEqual(chipCount(m.html()), 0);
});
t('askPreset is a known act, and a tap posts one message with the chip\'s id and leaves the card up', () => {
  assert.ok(P.ASK_ACTS.includes('askPreset'));
  assert.strictEqual(P.clickAct(elem({}, elem({ 'data-act': 'askPreset' }))), 'askPreset');
  for (const id of ['say', 'followups', 'check', 'sumup']) {
    const m = mk(); m.c.ask(ANSWER); const before = m.posted('position').length;
    m.click(elem({ 'data-preset': id }, elem({ 'data-act': 'askPreset', 'data-preset': id })));
    assert.deepStrictEqual(m.msgs.at(-1), { type: 'askPreset', preset: id });
    assert.strictEqual(m.msgs.filter(x => x.type === 'askPreset').length, 1);
    assert.strictEqual(m.posted('askClose').length, 0, 'a chip never closes the card');
    assert.match(m.html(), /askcard answer/, 'the card is still up'); assert.strictEqual(m.posted('position').length, before);
  }
  const m = mk(); m.c.ask({ state: 'listening' });
  m.click(elem({ 'data-act': 'askPreset', 'data-preset': 'sumup' })); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askPreset', preset: 'sumup' });
  assert.match(m.html(), /askcard listening/);
});
t('a chip with an unknown or missing preset posts nothing', () => {
  const m = mk(); m.c.ask(ANSWER); const n0 = m.msgs.length;
  m.click(elem({ 'data-act': 'askPreset', 'data-preset': 'delete-everything' })); m.click(elem({ 'data-act': 'askPreset' })); m.click(elem({ 'data-act': 'askPreset', 'data-preset': '' }));
  assert.strictEqual(m.msgs.length, n0);
  assert.strictEqual(A.presetOf(null), ''); assert.strictEqual(A.presetOf(elem({ 'data-preset': 'say' })), 'say');
});
t('chip text is escaped, and the answer card\'s question line shows the chip label as text', () => {
  const hostile = [{ id: '"><img src=x onerror=1>', label: '<b>"Fact" & \'check\'</b>' }];
  const h = A.renderChips({ presets: true, state: 'listening' }, hostile);
  assert.doesNotMatch(h, /<img|<b>/);
  assert.match(h, /data-preset="&quot;&gt;&lt;img src=x onerror=1&gt;"/); assert.match(h, /&lt;b&gt;&quot;Fact&quot; &amp; &#39;check&#39;&lt;\/b&gt;/);
  const m = mk(); m.c.ask({ state: 'answer', question: 'What should I say?', answer: 'Say <script>x</script>' });
  assert.match(m.html(), /<div class="aq">What should I say\?<\/div>/); assert.doesNotMatch(m.html(), /<script>/);
  assert.strictEqual(A.presetOf(elem({ 'data-preset': '"><img>' })), '', 'an id that is not one of the four is no preset');
});

// A fake card like the one in presenter-ask-fit.test.js, with a chip row of `chips` px (0: none).
const fakeCard = (clientHeight, { chips = 0, note = false } = {}) => {
  const TABLE = { 1: 300, 0.9: 240, 0.8: 200, 0.7: 160, 0.6: 118 }, LH = 20, QH = 34, GAP = 6;
  const el = () => { const cls = new Set(), st = {}; return { cls, st, classList: { add: c => cls.add(c), remove: c => cls.delete(c), contains: c => cls.has(c) }, style: { setProperty: (k, v) => (st[k] = v) } }; };
  const aa = el(), aq = el(), an = el(), ah = el(), ch = el(), cardEl = el(); ah.offsetHeight = 22; aq.offsetHeight = QH; ch.offsetHeight = chips; aa.scrollTop = 0;
  Object.defineProperty(aa, 'scrollHeight', { get: () => TABLE[aa.st['--aa-scale'] === undefined ? 1 : aa.st['--aa-scale']] });
  const room = () => clientHeight - (chips ? chips + GAP : 0);
  Object.defineProperty(aa, 'clientHeight', { get: () => Math.min(aa.scrollHeight, room() - (!aq.cls.has('hide') ? QH + GAP : 0)) });
  const parts = { '.aa': note ? null : aa, '.aq': note ? null : aq, '.an': note ? an : null, '.ah': note ? ah : null, '.chips': chips ? ch : null };
  const card = { clientHeight, classList: cardEl.classList, style: cardEl.style, querySelector: sel => parts[sel] || null };
  return { root: { querySelector: sel => (sel === '.askcard' ? card : null) }, aa, aq, an, ch, cardEl, more: () => cardEl.cls.has('more') };
};
t('fitCard gives the answer what the chip row leaves: the question goes sooner, the answer scrolls sooner, the more mark moves up', () => {
  global.getComputedStyle = () => ({ lineHeight: '20px' });
  const none = fakeCard(133); A.fitCard(none.root, P.FIT_SCALES);
  assert.ok(!none.aa.cls.has('scroll') && none.aa.st['--aa-scale'] === 0.6, 'without chips it fits at the smallest size');
  assert.strictEqual(none.cardEl.st['--chips-h'], undefined, 'no chip row, no variable');
  const withChips = fakeCard(133, { chips: 20 }); A.fitCard(withChips.root, P.FIT_SCALES);
  assert.ok(withChips.aq.cls.has('hide'), 'the question is hidden first');
  assert.ok(withChips.aa.cls.has('scroll'), 'the same card with a chip row of 20 px has 26 px less, so the answer scrolls');
  assert.strictEqual(withChips.cardEl.st['--chips-h'], '26px', 'the more mark is lifted by the row and its gap');
  assert.ok(withChips.more(), 'and it shows while more is below');
  const roomy = fakeCard(400, { chips: 20 }); A.fitCard(roomy.root, P.FIT_SCALES);
  assert.ok(!roomy.aq.cls.has('hide') && !roomy.aa.cls.has('scroll') && roomy.aa.st['--aa-scale'] === 1, 'a tall card still shows everything');
  const mid = fakeCard(354, { chips: 20 }); A.fitCard(mid.root, P.FIT_SCALES);   // 354 - 26 = 328: answer 300 + question 40 does not fit
  assert.ok(mid.aq.cls.has('hide') && mid.aa.st['--aa-scale'] === 1 && !mid.aa.cls.has('scroll'), 'the chip row counts: the question is dropped before the answer shrinks');
  const note = fakeCard(80, { note: true, chips: 20 }); A.fitCard(note.root, P.FIT_SCALES);
  assert.strictEqual(note.an.st['--lines'], 1, 'a note on the listening card is clamped to the room above the chips: (80 - 26 - 28) / 20');
  const noteNone = fakeCard(80, { note: true }); A.fitCard(noteNone.root, P.FIT_SCALES);
  assert.strictEqual(noteNone.an.st['--lines'], 2);
  delete global.getComputedStyle;
});
t('the page CSS keeps the chip row on one line at the bottom, scrolling sideways, and lifts the more mark by its height', () => {
  const css = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.css'), 'utf8');
  const chips = /\.chips\s*\{([^}]*)\}/.exec(css)[1];
  assert.match(chips, /flex-wrap:\s*nowrap/); assert.match(chips, /overflow-x:\s*auto/); assert.match(chips, /margin-top:\s*auto/); assert.match(chips, /flex:\s*none/);
  assert.doesNotMatch(chips, /flex-wrap:\s*wrap\b/);
  const chip = /\.chip\s*\{([^}]*)\}/.exec(css)[1];
  assert.match(chip, /white-space:\s*nowrap/); assert.match(chip, /flex:\s*none/); assert.match(chip, /font:\s*600 clamp\(9\.5px, calc\(var\(--font\) \* \.38\), 15px\)/, 'scales with the text size, with a floor and a ceiling');
  assert.match(css, /\.chips::-webkit-scrollbar\s*\{\s*display:\s*none/);
  assert.match(css, /\.more-mark\s*\{[^}]*bottom:\s*var\(--chips-h, 0px\)/);
});
t('no dashes in the chip labels', () => {
  for (const p of A.PRESETS) assert.doesNotMatch(p.label, /[\u2013\u2014]/);
});

console.log(`${n} passed`);
