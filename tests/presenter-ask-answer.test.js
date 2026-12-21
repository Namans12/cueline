// Ask answer text (lists, escaping) and the answer card's scroller on the Presenter page. Run: node tests/presenter-ask-answer.test.js  (no dependencies)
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
