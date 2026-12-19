// The typed follow-up on the Ask card: the field and the Type chip show only when the app says typing is available,
// only on an answer card (or the card that holds only the field), Return and Escape post their messages, other keys
// report activity at most once a second, and nothing typed is ever put into HTML.
// Run: node tests/presenter-ask-type.test.js  (no dependencies)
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
const ASK = { available: true, hearing: 'caller', presets: true, history: true, typing: true };
const mk = (ask = ASK) => {
  let html = '', target = null, clock = 0; const msgs = [];
  const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => clock, hit: () => target });
  c.load('a.md', script(5)); if (ask) c.configure({ ask });
  return { c, msgs, html: () => html, click: el => { target = el; c.clickAt(1, 1); }, posted: type => msgs.filter(m => m.type === type),
    at: s => { clock = s; } };
};
const ANSWER = { state: 'answer', question: 'When does it launch?', answer: 'In June.' };
const OPEN = Object.assign({}, ANSWER, { input: true });
const hasField = h => /<input id="askin"/.test(h);
const hasType = h => /data-act="askType"/.test(h);

t('the field shows only with typing from the app and an open field, in the chip row\'s place', () => {
  const m = mk(); m.c.ask(ANSWER);
  assert.ok(!hasField(m.html()) && hasType(m.html()), 'closed: the Type chip, no field');
  m.c.ask(OPEN);
  assert.ok(hasField(m.html()), 'open: the field');
  assert.doesNotMatch(m.html(), /class="chips"/, 'the chips give way to the field');
  assert.match(m.html(), /<div class="aa"><p>In June\.<\/p><\/div><div data-k="askin" class="typebox"><input id="askin" class="askin" type="text" maxlength="500" placeholder="Type a follow-up"[^>]*><\/div><span class="more-mark"/);
  assert.strictEqual(A.TYPE_LIMIT, 500);
});
t('without typing from the app (Windows never sends it) there is no field and no Type chip, even if a card says input', () => {
  for (const ask of [{ available: true, hearing: 'caller', presets: true }, Object.assign({}, ASK, { typing: 'yes' }), Object.assign({}, ASK, { typing: false })]) {
    const m = mk(ask);
    for (const o of [ANSWER, OPEN, { state: 'answer', typeCard: true, input: true }]) {
      m.c.ask(o); assert.ok(!hasField(m.html()) && !hasType(m.html()) && !/Ask a question/.test(m.html()), JSON.stringify([ask, o]));
    }
  }
  const m = mk({ available: true, hearing: 'caller' }); m.c.ask(OPEN);
  assert.match(m.html(), /<div class="aa"><p>In June\.<\/p><\/div><span class="more-mark"/, 'the card is exactly as before');
});
t('never on the listening, thinking or error cards; no Type chip on a plugin card or an older answer', () => {
  const m = mk();
  for (const o of [{ state: 'listening', input: true }, { state: 'thinking', input: true }, { state: 'error', note: 'No answer in 30 s', input: true },
    { state: 'idle', input: true }]) {
    m.c.ask(o);
    assert.ok(!hasField(m.html()), 'no field: ' + JSON.stringify(o));
    assert.ok(!hasType(m.html()), 'no Type chip: ' + JSON.stringify(o));
  }
  m.c.ask({ state: 'answer', answer: 'Hello from Claude' }); assert.ok(!hasType(m.html()) && !hasField(m.html()), 'a plugin card has no Type chip');
  m.c.ask({ state: 'listening' }); assert.match(m.html(), /class="chip"/, 'the listening card keeps its preset chips');
  assert.strictEqual(A.renderChips({ types: true, state: 'listening' }), '', 'no Type chip on the listening card');
  m.c.ask(Object.assign({}, ANSWER, { history: { index: 0, count: 2 } })); assert.ok(!hasType(m.html()), 'no Type chip on an older answer, like the presets');
  m.c.ask(Object.assign({}, OPEN, { history: { index: 0, count: 2 } })); assert.ok(hasField(m.html()), 'but the key may open the field there');
  m.c.ask(Object.assign({}, ANSWER, { history: { index: 1, count: 2 } })); assert.ok(hasType(m.html()), 'the newest answer has the chip');
});
t('the field shows whenever the app says it is open, even on a card with no question line (the two sides agree)', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: '', answer: 'In June.', input: true });
  assert.ok(hasField(m.html()), 'no question line, field drawn: the app made the strip key, so the keys have somewhere to go');
  assert.doesNotMatch(m.html(), /class="aq"/);
  m.c.ask({ state: 'answer', question: '', answer: 'In June.' });
  assert.ok(!hasField(m.html()) && !hasType(m.html()), 'closed: neither the field nor a Type chip');
});
t('the Type chip comes first in the chip row, and with typing but no presets it is alone', () => {
  const m = mk(); m.c.ask(ANSWER);
  assert.match(m.html(), /<div class="chips"><span class="chip type" data-act="askType">Type<\/span><span class="chip" data-act="askPreset" data-preset="say">/);
  const only = mk(Object.assign({}, ASK, { presets: false })); only.c.ask(ANSWER);
  assert.match(only.html(), /<div class="chips"><span class="chip type" data-act="askType">Type<\/span><\/div>/);
});
t('the Type a follow-up key from idle: a card that holds only the field', () => {
  const m = mk(); m.c.ask({ state: 'answer', typeCard: true, input: true });
  assert.match(m.html(), /<div data-k="ask" class="askcard answer asking"><span class="ax" data-act="askClose"[^>]*>\u00D7<\/span><div class="ah"><span class="at">Ask a question<\/span><\/div><div data-k="askin" class="typebox"><input id="askin"[^>]*placeholder="Type a question"/);
  assert.doesNotMatch(m.html(), /class="chips"|class="aq"|more-mark/);
  assert.ok(A.covers({ ask: { available: true, types: true, state: 'answer', typeCard: true, input: true } }), 'it covers the lines like any card');
});
t('Return posts the text once, trimmed; an empty field posts nothing; Escape asks to close', () => {
  const m = mk(); m.c.ask(OPEN);
  assert.strictEqual(m.c.askKey('Enter', '  What about pricing?  '), true);
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'askTyped', text: 'What about pricing?' });
  const before = m.msgs.length;
  assert.strictEqual(m.c.askKey('Enter', '   '), true, 'still stops the key');
  assert.strictEqual(m.c.askKey('Enter', ''), true);
  assert.strictEqual(m.msgs.length, before, 'nothing posted for an empty field');
  assert.strictEqual(m.c.askKey('Escape', 'half typed'), true);
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'askTypeClose' });
  assert.strictEqual(m.posted('askClose').length, 0, 'Escape closes the field, not the card');
});
t('an input method owns its keys: a composing Return or Escape neither sends nor closes, and counts as activity', () => {
  const m = mk(); m.c.ask(OPEN); m.at(5);
  assert.strictEqual(m.c.askKey('Enter', 'にほんご', true), false, 'the Return that picks a conversion is left to the input method');
  assert.strictEqual(m.c.askKey('Escape', 'にほんご', true), false, 'and so is the Escape that cancels one');
  assert.strictEqual(m.posted('askTyped').length, 0); assert.strictEqual(m.posted('askTypeClose').length, 0);
  assert.strictEqual(m.posted('askTypeActivity').length, 1, 'once, throttled like any key');
  m.at(6); m.c.askActivity(); assert.strictEqual(m.posted('askTypeActivity').length, 2, 'a conversion or a paste counts as activity');
  m.at(6.5); m.c.askActivity(); m.c.askKey('a', 'a'); assert.strictEqual(m.posted('askTypeActivity').length, 2, 'one throttle for keys and other edits');
  assert.strictEqual(m.c.askKey('Enter', '日本語'), true, 'once the conversion is done, Return sends');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'askTyped', text: '日本語' });
});
t('other keys report activity at most once a second; arrows stay in the field and never move the answer or the script', () => {
  const m = mk(); m.c.ask(OPEN); m.at(10);
  const html = m.html(), pos = m.posted('position').length;
  assert.strictEqual(m.c.askKey('a', 'a'), false);
  assert.strictEqual(m.c.askKey('ArrowLeft', 'a'), false); assert.strictEqual(m.c.askKey('ArrowUp', 'a'), false); assert.strictEqual(m.c.askKey('ArrowDown', 'a'), false);
  assert.strictEqual(m.posted('askTypeActivity').length, 1, 'one report in the first second');
  m.at(10.9); m.c.askKey('b', 'ab'); assert.strictEqual(m.posted('askTypeActivity').length, 1);
  m.at(11); m.c.askKey('c', 'abc'); assert.strictEqual(m.posted('askTypeActivity').length, 2, 'the next second, the next report');
  m.at(40); m.c.askKey('ArrowRight', 'abc'); assert.strictEqual(m.posted('askTypeActivity').length, 3);
  assert.strictEqual(m.html(), html, 'no redraw: the answer did not move'); assert.strictEqual(m.posted('position').length, pos, 'the script did not move');
  assert.strictEqual(m.c.askKey('Tab', 'abc'), true, 'Tab is stopped, so the focus stays in the field');
  assert.ok(m.msgs.every(x => ['position', 'loaded', 'askTypeActivity'].includes(x.type)), 'no other message: ' + JSON.stringify(m.msgs.map(x => x.type)));
});
t('the Type chip posts askType and leaves the card up; with typing off it posts nothing', () => {
  assert.ok(['askType', 'askTyped', 'askTypeClose', 'askTypeActivity', 'askTypeBox'].every(a => P.ASK_ACTS.includes(a)), 'every new type is in the page\'s list');
  assert.strictEqual(P.clickAct(elem({}, elem({ 'data-act': 'askType' }))), 'askType');
  const m = mk(); m.c.ask(ANSWER);
  m.click(elem({ 'data-act': 'askType' }));
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'askType' });
  assert.strictEqual(m.posted('askClose').length, 0); assert.match(m.html(), /askcard answer/);
  const off = mk(Object.assign({}, ASK, { typing: false })); off.c.ask(ANSWER); const k = off.msgs.length;
  off.click(elem({ 'data-act': 'askType' })); assert.strictEqual(off.msgs.length, k);
  const m2 = mk(); m2.c.ask(ANSWER); const k2 = m2.msgs.length;
  for (const act of ['askTyped', 'askTypeClose', 'askTypeActivity', 'askTypeBox']) m2.click(elem({ 'data-act': act }));
  assert.strictEqual(m2.msgs.length, k2, 'the message names are not clicks');
});
t('escaping: the question line is text, the placeholder is escaped, and what is typed never reaches the HTML', () => {
  const m = mk(); m.c.ask({ state: 'answer', question: '<img src=x onerror=1> & "quotes"', answer: 'A <b>bold</b> claim', input: true });
  assert.doesNotMatch(m.html(), /<img|<b>/);
  assert.match(m.html(), /<div class="aq">&lt;img src=x onerror=1&gt; &amp; &quot;quotes&quot;<\/div>/);
  m.c.askKey('Enter', '</script><img src=x onerror=alert(1)>');
  assert.doesNotMatch(m.html(), /onerror=alert|<\/script>/, 'the typed text is posted, not drawn');
  assert.doesNotMatch(A.renderTypeBox(), /value=/, 'the field has no value attribute, so a redraw never resets what is typed');
  assert.match(A.renderTypeBox('"><b>x</b>'), /placeholder="&quot;&gt;&lt;b&gt;x&lt;\/b&gt;"/);
});
t('the field keeps its key across renders, so the typed text and the caret survive a growing answer', () => {
  const m = mk(); m.c.ask(Object.assign({}, OPEN, { answer: 'In' }));
  assert.match(m.html(), /data-k="askin"/);
  m.c.ask(Object.assign({}, OPEN, { answer: 'In June, and' }));
  assert.match(m.html(), /<div data-k="askin" class="typebox">/);
});
t('where the field is goes to the app once per change, rounded, and again after it was gone', () => {
  const m = mk();
  m.c.askBox({ left: 22.4, top: 120.6, width: 300.2, height: 24.5 });
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'askTypeBox', x: 22, y: 121, w: 300, h: 25 });
  m.c.askBox({ left: 22.4, top: 120.6, width: 300.2, height: 24.5 });
  assert.strictEqual(m.posted('askTypeBox').length, 1, 'unchanged: not sent again');
  m.c.askBox({ left: 22, top: 140, width: 300, height: 25 });
  assert.strictEqual(m.posted('askTypeBox').length, 2);
  m.c.askBox(null); m.c.askBox({ left: 22, top: 140, width: 300, height: 25 });
  assert.strictEqual(m.posted('askTypeBox').length, 3, 'a field drawn again is reported again');
  m.c.askBox({ left: 0, top: 0, width: 0, height: 0 }); assert.strictEqual(m.posted('askTypeBox').length, 3, 'an empty box is not sent');
});
t('fitCard gives the answer what the field leaves, like the chip row', () => {
  global.getComputedStyle = () => ({ lineHeight: '20px' });
  const el = () => { const cls = new Set(), st = {}; return { cls, st, classList: { add: c => cls.add(c), remove: c => cls.delete(c), contains: c => cls.has(c) }, style: { setProperty: (k, v) => (st[k] = v) } }; };
  const aa = el(), box = el(), cardEl = el(); box.offsetHeight = 24; aa.scrollTop = 0;
  Object.defineProperty(aa, 'scrollHeight', { get: () => 100 }); Object.defineProperty(aa, 'clientHeight', { get: () => 100 });
  const parts = { '.aa': aa, '.typebox': box };
  const card = { clientHeight: 200, classList: cardEl.classList, style: cardEl.style, querySelector: s => parts[s] || null };
  A.fitCard({ querySelector: s => (s === '.askcard' ? card : null) }, P.FIT_SCALES);
  assert.strictEqual(cardEl.st['--chips-h'], '30px', 'the more mark sits above the field');
  delete global.getComputedStyle;
});
t('the page CSS lets the field take text, at the bottom of the card', () => {
  const css = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.css'), 'utf8');
  const box = /\.typebox\s*\{([^}]*)\}/.exec(css)[1]; assert.match(box, /margin-top:\s*auto/); assert.match(box, /flex:\s*none/);
  const f = /\.askin\s*\{([^}]*)\}/.exec(css)[1]; assert.match(f, /-webkit-user-select:\s*text/); assert.match(f, /min-width:\s*0/);
});
t('the strip page focuses the field when it is drawn and sends its keys to the controller', () => {
  const html = require('fs').readFileSync(require('path').join(__dirname, '../mac/web/strip.html'), 'utf8');
  assert.match(html, /getElementById\('askin'\)/);
  assert.match(html, /c\.askKey\(e\.key, e\.target\.value, e\.isComposing \|\| e\.keyCode === 229\)/, 'WebKit sends the converting Return after compositionend with keyCode 229');
  assert.match(html, /\['input', 'compositionupdate'\]/); assert.match(html, /c\.askActivity\(\)/);
  assert.match(html, /preventDefault/);
  for (const s of ['Type a follow-up', 'Type a question', 'Ask a question', 'Type']) assert.doesNotMatch(s, /[\u2013\u2014]/);
});

console.log(`${n} passed`);
