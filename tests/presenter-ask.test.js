// Ask pills, cards and script context on the Presenter page. Run: node tests/presenter-ask.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
require('../mac/web/numbers.js');
require('../mac/web/follow.js');
require('../mac/web/ask.js');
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

t('no Ask pills unless configured available', () => {
  const m = mk(script(3), null);
  assert.doesNotMatch(m.html(), /data-act="ask"|data-act="hear"|askcard/);
  m.c.configure({ ask: { available: false, hearing: 'caller' } }); m.c.ask({ state: 'listening' });
  assert.doesNotMatch(m.html(), /data-act="ask"|data-act="hear"|askcard/, 'a card never shows while Ask is unavailable');
  m.c.configure({ ask: ASK });
  assert.deepStrictEqual(pills(m.html()), ['mode', 'look', 'hearpill', 'ask', 'count']);
  assert.match(m.html(), /data-act="hear"/); assert.match(m.html(), /data-act="ask"/);
  assert.strictEqual(A.renderAskPills({}), ''); assert.strictEqual(A.renderAskCard({}), '');
});
t('configuring something else keeps Ask as it was', () => {
  const m = mk(); m.c.configure({ theme: 'glass' }); m.c.configure({ textSize: 30 });
  assert.match(m.html(), /data-act="ask"/);
});
t('the hear pill shows the caller icon or the mic icon', () => {
  const m = mk(script(3), { available: true, hearing: 'caller' });
  assert.match(m.html(), /title="Hearing: the caller only"[^>]*><i class="hear caller">/);
  assert.doesNotMatch(m.html(), /hear mic/);
  m.c.configure({ ask: ASK });
  assert.match(m.html(), /title="Hearing: the caller and you"[^>]*><i class="hear mic">/);
  assert.doesNotMatch(m.html(), /hear caller/);
  m.c.configure({ ask: { available: true, hearing: 'whatever' } });
  assert.match(m.html(), /hear caller/, 'an unknown value is the caller only');
});
t('clickAct knows ask, hear and the card acts', () => {
  for (const a of ['ask', 'hear', 'askCancel', 'askClose']) assert.strictEqual(P.clickAct(elem(null, elem(a))), a);
});
t('clicks on the Ask and hear pills post their messages and never pause or play', () => {
  const m = mk(); const before = m.posted('position').length;
  m.click(elem(null, elem('ask'))); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askPress' });
  m.click(elem('hear')); assert.deepStrictEqual(m.msgs.at(-1), { type: 'hearSwitch' });
  assert.strictEqual(m.posted('position').length, before, 'no play or pause');
});
t('the Ask pill shows its state', () => {
  const m = mk(); const ask = () => m.html().match(/<span class="pill ask[^"]*" data-act="ask">.*?<\/span>/)[0];
  assert.match(ask(), /class="pill ask"/); assert.match(ask(), />Ask<\/span>$/); assert.doesNotMatch(ask(), /hear /);
  m.c.ask({ state: 'listening' });
  assert.match(ask(), /class="pill ask on"/); assert.match(ask(), /<i class="hear mic">/); assert.match(ask(), />Listening<\/span>$/);
  m.c.configure({ ask: { available: true, hearing: 'caller' } }); assert.match(ask(), /<i class="hear caller">/);
  m.c.ask({ state: 'thinking' }); assert.match(ask(), />Thinking<\/span>$/);
  m.c.ask({ state: 'answer', answer: 'x' }); assert.match(ask(), /class="pill ask"/); assert.match(ask(), />Ask<\/span>$/);
});
t('the listening card shows the note and Cancel, and Cancel is posted', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: 'Nothing from the call yet' });
  assert.match(m.html(), /class="askcard listening"/); assert.match(m.html(), /Listening/);
  assert.match(m.html(), /Nothing from the call yet/); assert.match(m.html(), /<span class="ac" data-act="askCancel">Cancel<\/span>/);
  assert.match(m.html(), /class="lines covered"/, 'the script lines are hidden while a card shows');
  m.click(elem('askCancel')); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askCancel' });
  m.click(elem(null, elem(null))); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askCancel' }, 'other clicks on a listening card do nothing');
  assert.strictEqual(m.posted('askClose').length, 0);
});
t('the thinking card has Cancel too', () => {
  const m = mk(); m.c.ask({ state: 'thinking' });
  assert.match(m.html(), /class="askcard thinking"/); assert.match(m.html(), /data-act="askCancel"/);
});
t('the answer card shows the question dimmed and the escaped answer; a click closes it', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: 'Them: when?', answer: 'In <b>March</b>.' });
  assert.match(m.html(), /class="askcard answer" data-act="askClose"/);
  assert.match(m.html(), /<div class="aq">Them: when\?<\/div>/);
  assert.match(m.html(), /<div class="aa">In &lt;b&gt;March&lt;\/b&gt;\.<\/div>/); assert.doesNotMatch(m.html(), /<b>/);
  m.click(elem(null, elem('askClose'))); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' });
  assert.doesNotMatch(m.html(), /askcard/); assert.doesNotMatch(m.html(), /lines covered/);
  assert.match(m.html(), /class="pill ask"/);
});
t('an answer with no question shows the answer and no empty question', () => {
  const m = mk(); m.c.ask({ state: 'answer', answer: 'Hi' });
  assert.match(m.html(), /<div class="aa">Hi<\/div>/); assert.doesNotMatch(m.html(), /class="aq"/);
  assert.match(A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'answer', answer: 'Hi' } }), /<div class="aa">Hi<\/div>/);
});
t('heard text and answers with quotes, backslashes or script tags render as text, never HTML', () => {
  const evil = '"quoted" \\back\\slash </script><script>alert(1)</script> <img src=x onerror=1> \'q\' &amp;';
  const m = mk();
  for (const o of [{ state: 'answer', question: evil, answer: evil }, { state: 'listening', note: evil }, { state: 'error', note: evil }]) {
    m.c.ask(o);
    assert.doesNotMatch(m.html(), /<script|<img/); assert.match(m.html(), /&lt;\/script&gt;&lt;script&gt;alert\(1\)/);
    assert.match(m.html(), /&quot;quoted&quot; \\back\\slash/); assert.match(m.html(), /&amp;amp;/);
  }
});
t('the error card shows the note and a click closes it', () => {
  const m = mk(); m.c.ask({ state: 'error', note: 'No answer in 30 s' });
  assert.match(m.html(), /class="askcard error" data-act="askClose"/); assert.match(m.html(), /No answer in 30 s/);
  m.click(elem(null, elem('askClose'))); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' }); assert.doesNotMatch(m.html(), /askcard/);
});
t('idle hides any card and resets the Ask pill; an unknown state is idle', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: 'x' }); m.c.ask({ state: 'idle' });
  assert.doesNotMatch(m.html(), /askcard/); assert.doesNotMatch(m.html(), /lines covered/);
  assert.match(m.html(), /class="pill ask"[^>]*>(<i[^>]*><\/i>)?Ask</);
  m.c.ask({ state: 'answer', answer: 'x' }); m.c.ask({ state: 'bogus' }); assert.doesNotMatch(m.html(), /askcard/);
  m.c.ask(); assert.doesNotMatch(m.html(), /askcard/);
});
t('a key closes an answer card without moving the line; the next one moves', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: 'q', answer: 'a' });
  m.c.forward(); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' }); assert.doesNotMatch(m.html(), /askcard/);
  assert.strictEqual(pos(m), 0); m.c.forward(); assert.strictEqual(pos(m), 1);
  m.c.ask({ state: 'error', note: 'x' }); m.c.back(); assert.strictEqual(m.posted('askClose').length, 2); assert.strictEqual(pos(m), 1);
  m.c.back(); assert.strictEqual(pos(m), 0);
});
t('keys still move the line while listening', () => {
  const m = mk(); m.c.ask({ state: 'listening' }); m.c.forward(); assert.strictEqual(pos(m), 1); assert.strictEqual(m.posted('askClose').length, 0);
});
t('script context: 10 lines either side of the current one, and the current index', () => {
  const m = mk(script(30)); m.c.restore({ line: 15 }); m.c.askContext();
  const a = m.posted('askContext').at(-1);
  assert.strictEqual(a.lines.length, 21); assert.strictEqual(a.current, 10);
  assert.strictEqual(a.lines[0], 'Line 6.'); assert.strictEqual(a.lines[20], 'Line 26.'); assert.strictEqual(a.lines[a.current], 'Line 16.');
  assert.strictEqual(a.title, 'a'); assert.strictEqual(a.section, '');
  m.c.restore({ line: 2 }); m.c.askContext();
  const b = m.posted('askContext').at(-1);
  assert.strictEqual(b.lines.length, 13); assert.strictEqual(b.current, 2); assert.strictEqual(b.lines[0], 'Line 1.');
  m.c.restore({ line: 29 }); m.c.askContext();
  const e = m.posted('askContext').at(-1); assert.strictEqual(e.lines.length, 11); assert.strictEqual(e.current, 10);
});
t('script context carries the section, the shown text (not {say:}) and single-line strings', () => {
  const m = mk('---\ntitle: Big\n---\n# Part\nOne  two\nthree.\nFour five. {say: fore five}\nSix.\n');
  m.c.restore({ line: 1 }); m.c.askContext(); const a = m.posted('askContext').at(-1);
  assert.strictEqual(a.section, 'Part'); assert.ok(a.lines.some(l => l === 'Four five.') && !a.lines.some(l => l.includes('{say')));
  const s = P.script.load('x.md', '# Sec\nA.\nB.\n'); s.lines[0].text = 'one\ntwo\r\nthree\u2028four';
  const w = A.contextWindow(s, 0, 10); assert.strictEqual(w.lines[0], 'one two three four');
  const m2 = mk(script(3)); m2.c.askContext(); const c = m2.posted('askContext').at(-1); assert.ok(c.lines.every(l => !/[\r\n]/.test(l)));
  assert.deepStrictEqual(A.contextWindow({ lines: [{ text: 'a' }, { text: 'b' }, { text: 'c' }] }, 1, 1), { lines: ['a', 'b', 'c'], current: 1 });
});
t('the title and section sent are single-line too', () => {
  const m = mk('---\ntitle: placeholder\n---\n# S\nA.\n'); m.c.askContext();
  const a = m.posted('askContext').at(-1); assert.ok(!/[\r\n]/.test(a.title) && !/[\r\n]/.test(a.section));
  const s = { title: 'T\nU', lines: [{ text: 'a', scene: 'S\nV' }] };
  assert.deepStrictEqual(A.contextMessage(s, 0), { type: 'askContext', title: 'T U', section: 'S V', lines: ['a'], current: 0 });
});
t('askContext before a script loads posts nothing', () => {
  const msgs = []; const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0 });
  c.askContext(); assert.deepStrictEqual(msgs, []);
});

t('fitAnswer: the question goes first, then the answer steps down, and only the smallest step clamps', () => {
  const sc = P.FIT_SCALES;   // 1 .. 0.6
  const fit = (avail, question, heights) => A.fitAnswer({ avail, question, heights, scales: sc });
  assert.deepStrictEqual(fit(200, 40, [150, 130, 110, 90, 70]), { hideQuestion: false, scale: 1, clamp: false }, 'everything fits');
  assert.deepStrictEqual(fit(200, 40, [180, 150, 130, 110, 90]), { hideQuestion: true, scale: 1, clamp: false }, 'drop the question before shrinking');
  assert.deepStrictEqual(fit(100, 40, [180, 150, 130, 100, 80]), { hideQuestion: true, scale: 0.7, clamp: false }, 'the first step that fits');
  assert.deepStrictEqual(fit(60, 40, [180, 150, 130, 100, 80]), { hideQuestion: true, scale: 0.6, clamp: true }, 'smallest step, still too tall: clamp');
  assert.deepStrictEqual(fit(80, 0, [180, 150, 130, 100, 80]), { hideQuestion: false, scale: 0.6, clamp: false }, 'no question to hide; exact fit');
  assert.deepStrictEqual(fit(50, 0, [180, 150, 130, 100, 80]), { hideQuestion: false, scale: 0.6, clamp: true });
});
t('clampLines: whole lines that fit, never fewer than one', () => {
  assert.strictEqual(A.clampLines(100, 30), 3); assert.strictEqual(A.clampLines(20, 30), 1); assert.strictEqual(A.clampLines(0, 30), 1);
});
t('fitCard does nothing without a card or without layout', () => {
  A.fitCard({ querySelector: () => null }, P.FIT_SCALES);
  A.fitCard({ querySelector: () => ({ clientHeight: 0, querySelector: () => { throw new Error('touched'); } }) }, P.FIT_SCALES);
});

// A fake card whose measured heights depend on what fitCard set on it: the answer's height follows its scale (and
// the clamp), the question takes space unless it has the `hide` class. So the test fails if hide or clamp is decided
// but not applied.
const fakeCard = (clientHeight, { question = true, note = false } = {}) => {
  const TABLE = { 1: 300, 0.9: 240, 0.8: 200, 0.7: 160, 0.6: 118 }, LH = 20, QH = 34;
  const el = () => { const cls = new Set(), st = {}; return { cls, st, classList: { add: c => cls.add(c), contains: c => cls.has(c) }, style: { setProperty: (k, v) => (st[k] = v) } }; };
  const aa = el(), aq = el(), an = el(), ah = el(); ah.offsetHeight = 22; aq.offsetHeight = QH;
  Object.defineProperty(aa, 'scrollHeight', { get: () => (aa.cls.has('clamp') ? aa.st['--lines'] * LH : TABLE[aa.st['--aa-scale'] === undefined ? 1 : aa.st['--aa-scale']]) });
  const parts = { '.aa': note ? null : aa, '.aq': question && !note ? aq : null, '.an': note ? an : null, '.ah': note ? ah : null };
  const card = { clientHeight, querySelector: sel => parts[sel] || null };
  // What the layout would show: the question (unless hidden) plus the answer, or the head plus the note's lines.
  const used = () => (note ? ah.offsetHeight + 6 + (an.cls.has('clamp') ? an.st['--lines'] : 9) * LH
    : (question && !aq.cls.has('hide') ? QH + 6 : 0) + aa.scrollHeight);
  return { root: { querySelector: sel => (sel === '.askcard' ? card : null) }, aa, aq, an, used };
};
t('fitCard applies what fitAnswer decides: the question is hidden, then the scale, then the clamp', () => {
  global.getComputedStyle = () => ({ lineHeight: '20px' });
  const roomy = fakeCard(400); A.fitCard(roomy.root, P.FIT_SCALES);
  assert.ok(!roomy.aq.cls.has('hide') && !roomy.aa.cls.has('clamp')); assert.strictEqual(roomy.aa.st['--aa-scale'], 1);
  const tight = fakeCard(133); A.fitCard(tight.root, P.FIT_SCALES);
  assert.ok(tight.aq.cls.has('hide'), 'the question is hidden'); assert.strictEqual(tight.aa.st['--aa-scale'], 0.6);
  assert.ok(!tight.aa.cls.has('clamp')); assert.ok(tight.used() <= 133, 'it fits');
  const tiny = fakeCard(100); A.fitCard(tiny.root, P.FIT_SCALES);
  assert.ok(tiny.aq.cls.has('hide')); assert.strictEqual(tiny.aa.st['--aa-scale'], 0.6);
  assert.ok(tiny.aa.cls.has('clamp') && tiny.aa.st['--lines'] === 5, 'clamped to the whole lines that fit'); assert.ok(tiny.used() <= 100);
  const noQ = fakeCard(100, { question: false }); A.fitCard(noQ.root, P.FIT_SCALES); assert.ok(noQ.aa.cls.has('clamp'));
  const note = fakeCard(80, { note: true }); A.fitCard(note.root, P.FIT_SCALES);
  assert.ok(note.an.cls.has('clamp') && note.an.st['--lines'] === 2 && note.used() <= 80, 'a long note is clamped under the head');
  delete global.getComputedStyle;
});
t('the page CSS lets `hide` and the clamp take effect on the card (a later `.aq { display }` must not undo them)', () => {
  const css = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.css'), 'utf8');
  assert.match(css, /\.askcard \.hide\s*\{[^}]*display:\s*none/);
  assert.match(css, /\.aa\.clamp, \.an\.clamp\s*\{[^}]*-webkit-line-clamp:\s*var\(--lines/);
});

console.log(`${n} passed`);
