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
  for (const a of ['ask', 'hear', 'askCancel', 'askClose', 'askMore']) assert.strictEqual(P.clickAct(elem(null, elem(a))), a);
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
t('the answer card shows the question dimmed and the escaped answer; only its x closes it', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: 'Them: when?', answer: 'In <b>March</b>.' });
  assert.match(m.html(), /class="askcard answer"><span class="ax" data-act="askClose" title="Close">\u00D7<\/span>/);
  assert.strictEqual((m.html().match(/data-act="askClose"/g) || []).length, 1, 'the x is the only close target on the card');
  assert.match(m.html(), /<div class="aq">Them: when\?<\/div>/);
  assert.match(m.html(), /<div class="aa"><p>In &lt;b&gt;March&lt;\/b&gt;\.<\/p><\/div>/); assert.doesNotMatch(m.html(), /<b>/);
  m.click(elem(null, elem(null))); assert.strictEqual(m.posted('askClose').length, 0, 'a click elsewhere on the card does nothing');
  assert.match(m.html(), /askcard answer/, 'the answer stays up');
  m.click(elem('askClose')); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' });
  assert.doesNotMatch(m.html(), /askcard/); assert.doesNotMatch(m.html(), /lines covered/);
  assert.match(m.html(), /class="pill ask"/);
});
t('an answer with no question shows the answer and no empty question', () => {
  const m = mk(); m.c.ask({ state: 'answer', answer: 'Hi' });
  assert.match(m.html(), /<div class="aa"><p>Hi<\/p><\/div>/); assert.doesNotMatch(m.html(), /class="aq"/);
  assert.match(A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'answer', answer: 'Hi' } }), /<div class="aa"><p>Hi<\/p><\/div>/);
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
t('the error card shows the note and only its x closes it', () => {
  const m = mk(); m.c.ask({ state: 'error', note: 'No answer in 30 s' });
  assert.match(m.html(), /class="askcard error"><span class="ax" data-act="askClose"/); assert.match(m.html(), /No answer in 30 s/);
  m.click(elem(null, elem(null))); assert.strictEqual(m.posted('askClose').length, 0); assert.match(m.html(), /askcard error/);
  m.click(elem('askClose')); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' }); assert.doesNotMatch(m.html(), /askcard/);
});
t('idle hides any card and resets the Ask pill; an unknown state is idle', () => {
  const m = mk(); m.c.ask({ state: 'listening', note: 'x' }); m.c.ask({ state: 'idle' });
  assert.doesNotMatch(m.html(), /askcard/); assert.doesNotMatch(m.html(), /lines covered/);
  assert.match(m.html(), /class="pill ask"[^>]*>(<i[^>]*><\/i>)?Ask</);
  m.c.ask({ state: 'answer', answer: 'x' }); m.c.ask({ state: 'bogus' }); assert.doesNotMatch(m.html(), /askcard/);
  m.c.ask(); assert.doesNotMatch(m.html(), /askcard/);
});
t('the line keys step through an answer and never close it; the pause key goes back to the script', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: 'q', answer: 'One. Two.' });
  m.c.forward(); assert.strictEqual(m.posted('askClose').length, 0); assert.match(m.html(), /askcard answer/);
  assert.match(m.html(), /<div class="aa reading"><p><span class="ap cur">One\.<\/span> <span class="ap">Two\.<\/span><\/p>/);
  m.c.forward(); m.c.forward(); m.c.forward();   // past the end: stays on the last part
  assert.match(m.html(), /<span class="ap">One\.<\/span> <span class="ap cur">Two\.<\/span>/);
  m.c.back(); m.c.back(); m.c.back(); assert.match(m.html(), /<span class="ap cur">One\.<\/span>/);
  assert.strictEqual(m.posted('askClose').length, 0); assert.strictEqual(pos(m), 0, 'the script line never moved');
  m.c.toggle(); assert.deepStrictEqual(m.msgs.at(-1), { type: 'askClose' }); assert.doesNotMatch(m.html(), /askcard/);
  m.c.forward(); assert.strictEqual(pos(m), 1, 'with the card gone the keys move the script again');
  m.c.ask({ state: 'error', note: 'x' }); m.c.back(); assert.strictEqual(m.posted('askClose').length, 2, 'an error card closes on a key');
  assert.strictEqual(pos(m), 1); m.c.back(); assert.strictEqual(pos(m), 0);
});
t('the step through an answer: back from the start does nothing, a new answer starts over, a growing one keeps its place', () => {
  const st = A.createAskState(); st.configure({ available: true });
  st.set({ state: 'answer', question: 'q', answer: '1. a\n2. b\n3. c' });
  assert.strictEqual(st.move(-1), true); assert.strictEqual(st.view().part, -1, 'back before any step stays on none');
  st.move(1); st.move(1); assert.strictEqual(st.view().part, 1);
  st.set({ state: 'answer', question: 'q', answer: '1. a\n2. b\n3. c\n4. d' }); assert.strictEqual(st.view().part, 1, 'more text, same place');
  st.set({ state: 'answer', question: 'other', answer: 'x' }); assert.strictEqual(st.view().part, -1, 'a new question starts over');
  st.set({ state: 'error', note: 'e' }); assert.strictEqual(st.move(1), false, 'nothing to step through on an error');
  st.set({ state: 'answer', question: 'q', answer: '' }); assert.strictEqual(st.move(1), false, 'or on an empty answer');
});
t('answer parts: each step or point, and each sentence of a paragraph', () => {
  assert.deepStrictEqual(A.sentences('Yes. It ships in June! Ready? "Quote." Then (more.) done'), ['Yes.', 'It ships in June!', 'Ready?', '"Quote."', 'Then (more.)', 'done']);
  assert.deepStrictEqual(A.sentences('Version 2.5 is out.'), ['Version 2.5 is out.'], 'a decimal point is no sentence end');
  assert.strictEqual(A.answerParts('Intro line. Second.\n1. a\n2. b\n- p'), 5);
  assert.strictEqual(A.answerParts(''), 0);
  assert.strictEqual(A.formatAnswer('1. a\n2. b'), '<ol class="steps"><li value="1">a</li><li value="2">b</li></ol>', 'unchanged until a key is pressed');
  assert.strictEqual(A.formatAnswer('1. a\n2. b', 1), '<ol class="steps"><li value="1"><span class="ap">a</span></li><li value="2"><span class="ap cur">b</span></li></ol>');
  assert.strictEqual(A.formatAnswer('Hi there. Bye.\n- x', 2), '<p><span class="ap">Hi there.</span> <span class="ap">Bye.</span></p><ul class="points"><li><span class="ap cur">x</span></li></ul>');
  assert.doesNotMatch(A.formatAnswer('<b>A.</b> B.', 0), /<b>/, 'parts are escaped too');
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
  assert.match(css, /\.askcard\.more \.more-mark\s*\{[^}]*display:\s*block[^}]*right:\s*0[^}]*bottom:\s*0[^}]*padding:/, 'shown bottom right with room to click');
  assert.match(css, /\.askcard\.more \.aa\s*\{[^}]*padding-right:/, 'while the mark shows, the answer leaves its column free');
});


const fmt = A.formatAnswer;
t('formatAnswer: numbered lines become one ordered list that keeps its numbers', () => {
  assert.strictEqual(fmt('1. Open Settings\n2) Press Add\n3. Done'),
    '<ol class="steps"><li value="1">Open Settings</li><li value="2">Press Add</li><li value="3">Done</li></ol>');
  assert.strictEqual(fmt('  4. Later step'), '<ol class="steps"><li value="4">Later step</li></ol>');
});
t('formatAnswer: dash, star and bullet lines become one list of points', () => {
  assert.strictEqual(fmt('- one\n* two\n• three'), '<ul class="points"><li>one</li><li>two</li><li>three</li></ul>');
});
t('formatAnswer: anything else is a paragraph, and lists and paragraphs mix in order', () => {
  assert.strictEqual(fmt('Hello there.'), '<p>Hello there.</p>');
  assert.strictEqual(fmt('Steps:\n1. a\n2. b\n\nBullets\n- x\n- y\nBye'),
    '<p>Steps:</p><ol class="steps"><li value="1">a</li><li value="2">b</li></ol><p>Bullets</p><ul class="points"><li>x</li><li>y</li></ul><p>Bye</p>');
  assert.strictEqual(fmt('1. a\n- b\n2. c'), '<ol class="steps"><li value="1">a</li></ol><ul class="points"><li>b</li></ul><ol class="steps"><li value="2">c</li></ol>');
  assert.strictEqual(fmt(''), ''); assert.strictEqual(fmt(null), ''); assert.strictEqual(fmt('\n  \n'), '');
  assert.strictEqual(fmt('First line\r\nSecond line'), '<p>First line</p><p>Second line</p>');
});
t('formatAnswer: every piece of text is escaped, and a number never lets markup in', () => {
  const evil = '<script>alert("x")</script> \'quoted\' & more';
  for (const text of [evil, '1. ' + evil, '- ' + evil, '# ' + evil]) {
    const h = fmt(text); assert.doesNotMatch(h, /<script|"x"|'quoted'/); assert.match(h, /&lt;script&gt;alert\(&quot;x&quot;\)&lt;\/script&gt; &#39;quoted&#39; &amp; more/);
  }
});
t('formatAnswer: bold, underline and heading marks are removed', () => {
  assert.strictEqual(fmt('**Bold** and __under__ text'), '<p>Bold and under text</p>');
  assert.strictEqual(fmt('## A heading\n### Another'), '<p>A heading</p><p>Another</p>');
  assert.strictEqual(fmt('1. **Open** the app\n2. __Press__ Add'), '<ol class="steps"><li value="1">Open the app</li><li value="2">Press Add</li></ol>');
  assert.strictEqual(fmt('**1.** First'), '<ol class="steps"><li value="1">First</li></ol>');
  assert.strictEqual(fmt('Use C# here'), '<p>Use C# here</p>', 'a # inside a line stays');
});
t('formatAnswer: partial text while streaming renders without errors', () => {
  assert.strictEqual(fmt('1. Open the'), '<ol class="steps"><li value="1">Open the</li></ol>');
  assert.strictEqual(fmt('1. Open the app\n2'), '<ol class="steps"><li value="1">Open the app</li></ol><p>2</p>', 'a bare number is a paragraph for now');
  assert.strictEqual(fmt('1. Open the app\n2.'), '<ol class="steps"><li value="1">Open the app</li></ol><p>2.</p>');
  assert.strictEqual(fmt('1. Open the app\n2. '), '<ol class="steps"><li value="1">Open the app</li></ol><p>2.</p>');
  assert.strictEqual(fmt('1. Open the app\n2. Pre'), '<ol class="steps"><li value="1">Open the app</li><li value="2">Pre</li></ol>');
  assert.strictEqual(fmt('-'), '<p>-</p>'); assert.strictEqual(fmt('**'), ''); assert.strictEqual(fmt('#'), '<p>#</p>');
  const whole = '1. Open it\n2. Press Add\n- **x**\nDone';
  for (let i = 0; i <= whole.length; i++) assert.doesNotThrow(() => fmt(whole.slice(0, i)));
});
t('the answer card draws steps as a list, for answers and for plugin cards alike', () => {
  const h = A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'answer', question: 'q', answer: 'Do this:\n1. Open\n2. Press' } });
  assert.match(h, /<div class="aa"><p>Do this:<\/p><ol class="steps"><li value="1">Open<\/li><li value="2">Press<\/li><\/ol><\/div>/);
  const m = mk(); m.c.ask({ state: 'answer', answer: '- a\n- b' }); assert.match(m.html(), /<ul class="points"><li>a<\/li><li>b<\/li><\/ul>/);
});

t('scrollStep: down and up by two lines, capped, and close at the ends or when nothing overflows', () => {
  const s = (o) => A.scrollStep(Object.assign({ top: 0, scrollHeight: 300, clientHeight: 100, lineHeight: 20, dir: 1 }, o));
  assert.deepStrictEqual(s({}), { top: 40 });
  assert.deepStrictEqual(s({ top: 40 }), { top: 80 });
  assert.deepStrictEqual(s({ top: 180 }), { top: 200 }, 'capped at the bottom');
  assert.deepStrictEqual(s({ top: 170 }), { top: 200 });
  assert.strictEqual(s({ top: 200 }), 'close', 'already at the bottom');
  assert.strictEqual(s({ top: 199.5 }), 'close', 'within a pixel of the bottom');
  assert.deepStrictEqual(s({ top: 198 }), { top: 200 });
  assert.deepStrictEqual(s({ top: 100, dir: -1 }), { top: 60 });
  assert.deepStrictEqual(s({ top: 30, dir: -1 }), { top: 0 }, 'capped at the top');
  assert.strictEqual(s({ top: 0, dir: -1 }), 'close'); assert.strictEqual(s({ top: 0.8, dir: -1 }), 'close');
  assert.strictEqual(s({ scrollHeight: 100, clientHeight: 100 }), 'close', 'nothing overflows');
  assert.strictEqual(s({ scrollHeight: 100.6, clientHeight: 100, dir: -1 }), 'close');
  assert.strictEqual(s({ top: 5, scrollHeight: 100, clientHeight: 100, dir: -1 }), 'close');
});
t('showMore sets the more mark while there is content below the shown part', () => {
  const cls = new Set(); const card = { classList: { add: c => cls.add(c), remove: c => cls.delete(c) } };
  A.showMore(card, { scrollTop: 0, scrollHeight: 300, clientHeight: 100 }); assert.ok(cls.has('more'));
  A.showMore(card, { scrollTop: 199.5, scrollHeight: 300, clientHeight: 100 }); assert.ok(!cls.has('more'));
  A.showMore(card, { scrollTop: 0, scrollHeight: 100, clientHeight: 100 }); assert.ok(!cls.has('more'));
});
t('scrollCard moves an overflowing answer and says so; at the ends and for other cards it declines', () => {
  global.getComputedStyle = () => ({ lineHeight: '25px' });
  const cls = new Set(), aa = { scrollTop: 0, scrollHeight: 300, clientHeight: 100 };
  const card = { classList: { add: c => cls.add(c), remove: c => cls.delete(c) }, querySelector: sel => (sel === '.aa' ? aa : null) };
  const root = { querySelector: sel => (sel === '.askcard.answer' ? card : null) };
  assert.strictEqual(A.scrollCard(root, 1), true); assert.strictEqual(aa.scrollTop, 50); assert.ok(cls.has('more'));
  A.scrollCard(root, 1); A.scrollCard(root, 1); A.scrollCard(root, 1); assert.strictEqual(aa.scrollTop, 200); assert.ok(!cls.has('more'));
  assert.strictEqual(A.scrollCard(root, 1), false, 'at the bottom the key closes');
  assert.strictEqual(A.scrollCard(root, -1), true); assert.strictEqual(aa.scrollTop, 150);
  aa.scrollTop = 0; assert.strictEqual(A.scrollCard(root, -1), false, 'at the top the key closes');
  assert.strictEqual(A.scrollCard({ querySelector: () => null }, 1), false, 'no answer card');
  assert.strictEqual(A.scrollCard(null, 1), false);
  delete global.getComputedStyle;
});
t('the line keys never use the scroller on an answer; the more mark still does', () => {
  const scrolled = [], msgs = [];
  const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0, scroll: d => { scrolled.push(d); return false; } });
  c.load('a.md', script(5)); c.configure({ ask: ASK });
  c.ask({ state: 'answer', answer: '1. a\n2. b' });
  c.forward(); c.back(); c.forward(); c.forward(); c.forward();
  assert.deepStrictEqual(scrolled, [], 'the card keeps the lit part in view itself (fitCard)');
  assert.strictEqual(msgs.filter(m => m.type === 'askClose').length, 0);
  c.askMore(); assert.deepStrictEqual(scrolled, [1]);
});
t('the answer card has a real more mark (askMore); an error card has none', () => {
  const html = A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'answer', question: 'q', answer: '1. a\n2. b' } });
  assert.match(html, /<span class="more-mark" data-act="askMore">\u25BE<\/span><\/div>$/, 'inside the card, after the answer');
  assert.match(html, /^<div data-k="ask" class="askcard answer"><span class="ax" data-act="askClose"/, 'the card itself is no close target; its x is');
  assert.strictEqual((html.match(/data-act="askMore"/g) || []).length, 1);
  assert.doesNotMatch(A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'error', note: 'x' } }), /more-mark|askMore/);
  assert.doesNotMatch(A.renderAskCard({ ask: { available: true, hearing: 'caller', state: 'thinking' } }), /more-mark|askMore/);
});
t('a click on the more mark scrolls the answer one step and never closes the card; elsewhere on the card it closes', () => {
  const scrolled = [], msgs = []; let target = null;
  const c = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0, hit: () => target, scroll: d => { scrolled.push(d); return false; } });
  c.load('a.md', script(5)); c.configure({ ask: ASK });
  const closes = () => msgs.filter(m => m.type === 'askClose').length, click = el => { target = el; c.clickAt(1, 1); };
  const card = elem(null);
  c.ask({ state: 'answer', answer: '1. a\n2. b' });
  click(elem('askMore', card));
  assert.deepStrictEqual(scrolled, [1], 'scrolled down one step, as the forward key does'); assert.strictEqual(closes(), 0, 'not closed');
  click(elem('askMore', card));   // already at the end: scroll declines, and the card still stays
  assert.strictEqual(scrolled.length, 2); assert.strictEqual(closes(), 0);
  click(elem(null, card)); assert.strictEqual(closes(), 0, 'a click on the card body leaves it up');
  click(elem('askClose', card)); assert.strictEqual(closes(), 1, 'the x closes it');
  assert.deepStrictEqual(msgs.at(-1), { type: 'askClose' });
  c.ask({ state: 'error', note: 'x' }); click(elem('askMore', card)); assert.strictEqual(scrolled.length, 2, 'an error card never scrolls'); assert.strictEqual(closes(), 1);
  const plain = P.createController({ render() {}, post: m => msgs.push(m), now: () => 0, hit: () => elem('askMore', card) });
  plain.load('a.md', script(3)); plain.configure({ ask: ASK }); plain.ask({ state: 'answer', answer: 'a' }); plain.clickAt(1, 1);
  assert.strictEqual(closes(), 1, 'with no scroller the mark does nothing and never closes');
});

console.log(`${n} passed`);
