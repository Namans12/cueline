// Ask card fitting (the question, the text scale, the line clamp) on the Presenter page. Run: node tests/presenter-ask-fit.test.js  (no dependencies)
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
const elem = (act, parent = null) => ({ getAttribute: k => (k === 'data-act' ? act : null), parentElement: parent });
const ASK = { available: true, hearing: 'callerAndMe' };
// A controller with a loaded script; `hit` picks the element a click lands on.
const mk = (text = script(5), ask = ASK) => {
  let html = '', target = null; const msgs = [];
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0, hit: () => target });
  c.load('a.md', text); if (ask) c.configure({ ask });
  return { c, msgs, html: () => html, click: el => { target = el; c.clickAt(1, 1); }, posted: type => msgs.filter(m => m.type === type) };
};
const pills = h => (h.match(/class="pill [a-z ]+"/g) || []).map(s => s.slice(12, -1).split(' ')[0]);
const pos = m => m.posted('position').at(-1).line;
t('fitAnswer: the question goes first, then the answer steps down, and only at the smallest does it scroll, never clamp', () => {
  const sc = P.FIT_SCALES;   // 1 .. 0.6
  const fit = (avail, question, heights) => A.fitAnswer({ avail, question, heights, scales: sc });
  assert.deepStrictEqual(fit(200, 40, [150, 130, 110, 90, 70]), { hideQuestion: false, scale: 1, scroll: false }, 'everything fits');
  assert.deepStrictEqual(fit(200, 40, [180, 150, 130, 110, 90]), { hideQuestion: true, scale: 1, scroll: false }, 'drop the question before shrinking');
  assert.deepStrictEqual(fit(100, 40, [180, 150, 130, 100, 80]), { hideQuestion: true, scale: 0.7, scroll: false }, 'the first step that fits');
  assert.deepStrictEqual(fit(60, 40, [180, 150, 130, 100, 80]), { hideQuestion: true, scale: 0.6, scroll: true }, 'smallest step, still too tall: scroll');
  assert.deepStrictEqual(fit(80, 0, [180, 150, 130, 100, 80]), { hideQuestion: false, scale: 0.6, scroll: false }, 'no question to hide; exact fit');
  assert.deepStrictEqual(fit(50, 0, [180, 150, 130, 100, 80]), { hideQuestion: false, scale: 0.6, scroll: true });
  for (const r of [fit(60, 40, [180, 150, 130, 100, 80]), fit(200, 40, [150, 130, 110, 90, 70])]) assert.ok(!('clamp' in r), 'an answer is never clamped');
});
t('clampLines: whole lines that fit, never fewer than one', () => {
  assert.strictEqual(A.clampLines(100, 30), 3); assert.strictEqual(A.clampLines(20, 30), 1); assert.strictEqual(A.clampLines(0, 30), 1);
});
t('fitCard does nothing without a card or without layout', () => {
  A.fitCard({ querySelector: () => null }, P.FIT_SCALES);
  A.fitCard({ querySelector: () => ({ clientHeight: 0, querySelector: () => { throw new Error('touched'); } }) }, P.FIT_SCALES);
});

// A fake card whose measured heights depend on what fitCard set on it: the answer's height follows its scale (and
// the clamp), the question takes space unless it has the `hide` class. So the test fails if hide, scroll or clamp is
// decided but not applied.
const fakeCard = (clientHeight, { question = true, note = false } = {}) => {
  const TABLE = { 1: 300, 0.9: 240, 0.8: 200, 0.7: 160, 0.6: 118 }, LH = 20, QH = 34;
  const el = () => { const cls = new Set(), st = {}; return { cls, st, classList: { add: c => cls.add(c), remove: c => cls.delete(c), contains: c => cls.has(c) }, style: { setProperty: (k, v) => (st[k] = v) } }; };
  const aa = el(), aq = el(), an = el(), ah = el(), cardEl = el(); ah.offsetHeight = 22; aq.offsetHeight = QH; aa.scrollTop = 0;
  Object.defineProperty(aa, 'scrollHeight', { get: () => (aa.cls.has('clamp') ? aa.st['--lines'] * LH : TABLE[aa.st['--aa-scale'] === undefined ? 1 : aa.st['--aa-scale']]) });
  // What is left for the answer in the card (a scrolling answer is as tall as that, never taller).
  Object.defineProperty(aa, 'clientHeight', { get: () => Math.min(aa.scrollHeight, clientHeight - (question && !aq.cls.has('hide') ? QH + 6 : 0)) });
  const parts = { '.aa': note ? null : aa, '.aq': question && !note ? aq : null, '.an': note ? an : null, '.ah': note ? ah : null };
  const card = { clientHeight, classList: cardEl.classList, querySelector: sel => parts[sel] || null };
  // What the layout would show: the question (unless hidden) plus the answer, or the head plus the note's lines.
  const used = () => (note ? ah.offsetHeight + 6 + (an.cls.has('clamp') ? an.st['--lines'] : 9) * LH
    : (question && !aq.cls.has('hide') ? QH + 6 : 0) + aa.clientHeight);
  return { root: { querySelector: sel => (sel === '.askcard' ? card : null) }, aa, aq, an, used, more: () => cardEl.cls.has('more') };
};
t('fitCard applies what fitAnswer decides: the question is hidden, then the scale, then scrolling with a more mark', () => {
  global.getComputedStyle = () => ({ lineHeight: '20px' });
  const roomy = fakeCard(400); A.fitCard(roomy.root, P.FIT_SCALES);
  assert.ok(!roomy.aq.cls.has('hide') && !roomy.aa.cls.has('scroll') && !roomy.aa.cls.has('clamp')); assert.strictEqual(roomy.aa.st['--aa-scale'], 1);
  assert.ok(!roomy.more(), 'nothing below, no more mark');
  const tight = fakeCard(133); A.fitCard(tight.root, P.FIT_SCALES);
  assert.ok(tight.aq.cls.has('hide'), 'the question is hidden'); assert.strictEqual(tight.aa.st['--aa-scale'], 0.6);
  assert.ok(!tight.aa.cls.has('scroll') && !tight.aa.cls.has('clamp') && !tight.more()); assert.ok(tight.used() <= 133, 'it fits');
  const tiny = fakeCard(100); A.fitCard(tiny.root, P.FIT_SCALES);
  assert.ok(tiny.aq.cls.has('hide')); assert.strictEqual(tiny.aa.st['--aa-scale'], 0.6);
  assert.ok(tiny.aa.cls.has('scroll') && !tiny.aa.cls.has('clamp'), 'a long answer scrolls, it is never clamped');
  assert.ok(tiny.more(), 'the more mark shows while content remains below'); assert.ok(tiny.used() <= 100);
  tiny.aa.scrollTop = 18; A.showMore(tiny.root.querySelector('.askcard'), tiny.aa); assert.ok(!tiny.more(), 'at the bottom the mark goes');
  const noQ = fakeCard(100, { question: false }); A.fitCard(noQ.root, P.FIT_SCALES); assert.ok(noQ.aa.cls.has('scroll') && !noQ.aa.cls.has('clamp'));
  const note = fakeCard(80, { note: true }); A.fitCard(note.root, P.FIT_SCALES);
  assert.ok(note.an.cls.has('clamp') && note.an.st['--lines'] === 2 && note.used() <= 80, 'a long note is clamped under the head');
  assert.ok(!note.more());
  delete global.getComputedStyle;
});
t('the page CSS lets `hide` and the clamp take effect on the card (a later `.aq { display }` must not undo them)', () => {
  const css = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.css'), 'utf8');
  assert.match(css, /\.askcard \.hide\s*\{[^}]*display:\s*none/);
  assert.match(css, /\.an\.clamp\s*\{[^}]*-webkit-line-clamp:\s*var\(--lines/);
  assert.doesNotMatch(css, /\.aa\.clamp/, 'an answer is never clamped');
  assert.doesNotMatch(css, /::after/, 'the more mark is a real element, not a pseudo-element a click cannot tell from the card');
  assert.match(css, /\.more-mark\s*\{[^}]*display:\s*none/, 'hidden unless the card has more below');
  assert.match(css, /\.ax\s*\{[^}]*position:\s*absolute[^}]*top:\s*0[^}]*right:\s*0[^}]*cursor:\s*pointer/, 'the close x sits top right');
  assert.match(css, /\.askcard\.answer \.aq, \.askcard\.answer \.aa, \.askcard\.error \.an\s*\{\s*padding-right:/, 'text keeps clear of the x');
  assert.match(css, /\.askcard\.more \.more-mark\s*\{[^}]*display:\s*block[^}]*right:\s*0[^}]*bottom:\s*var\(--chips-h, 0px\)[^}]*padding:/, 'shown bottom right (above the chip row) with room to click');
  assert.match(css, /\.askcard\.more \.aa\s*\{[^}]*padding-right:/, 'while the mark shows, the answer leaves its column free');
});



console.log(`${n} passed`);
