// Presenter line-end tests: a line whose last word is hard to match (a symbol, said differently, misheard) still
// finishes at its end. Run: node tests/presenter-lineend.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/numbers.js');
require('../mac/web/steady.js');
require('../mac/web/follow.js');
require('../mac/web/ask.js');
require('../mac/web/strip-ask.js');
require('../mac/web/strip.js');
const S = window.Presenter.script, P = window.Presenter;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

const load = text => S.load('a.md', text).lines;
/** Feed a transcript that grows one word at a time; returns every result. `base` is what was heard before. */
const grow = (f, words, base = '') => {
  const out = []; let heard = base;
  for (const w of words.split(' ')) { heard = heard ? heard + ' ' + w : w; out.push(f.hear(heard)); }
  return { out, heard };
};
const at = r => [r.line, r.word];
const mk = () => { const msgs = []; let html = ''; const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0 }); return { c, msgs, html: () => html }; };

// A line whose last word is hard to match (a symbol, said differently, misheard) still finishes at its end.
t('lineDone: 20% at a line end finishes the line when the word before it is heard', () => {
  const lines = load('Our sales grew by 20%.\nNext we hire.\n');
  const f = P.createFollower(lines);
  grow(f, 'our sales grew');
  assert.strictEqual(f.lineDone(), false);
  const r = grow(f, 'by', 'our sales grew');
  assert.deepStrictEqual(f.position(), { line: 0, word: 3 }); assert.strictEqual(f.lineDone(), true);
  grow(f, 'twenty percent', r.heard);   // said in full: still finished, still on line 0
  assert.deepStrictEqual(f.position(), { line: 0, word: 4 }); assert.strictEqual(f.lineDone(), true);
  f.hear('our sales grew by twenty percent next we');
  assert.deepStrictEqual(f.position(), { line: 1, word: 1 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: v2 at a line end finishes after "as", whether said as v2, "version two" or not at all', () => {
  const lines = load('We shipped it as v2.\nOur users love it.\n');
  for (const said of ['we shipped it as', 'we shipped it as version two', 'we shipped it as v2']) {
    const f = P.createFollower(lines);
    grow(f, said);   // a transcript grows a word at a time
    const word = said.endsWith('v2') ? 4 : 3;   // said as written, it is matched
    assert.deepStrictEqual(f.position(), { line: 0, word }, said); assert.strictEqual(f.lineDone(), true, said);
    f.hear(said + ' our users love');   // the next line goes on from its first word
    assert.deepStrictEqual(f.position(), { line: 1, word: 2 }, said); assert.strictEqual(f.lineDone(), false, said);
  }
});
t('lineDone: a misheard last word finishes the line; the next line goes on from its first word', () => {
  const lines = load('We deploy to Kubernetes.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to cubanetes');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), true);
  f.hear('we deploy to cubanetes then');   // the next line's first word, as before
  assert.deepStrictEqual(f.position(), { line: 1, word: 0 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to cubanetes then we test');
  assert.deepStrictEqual(f.position(), { line: 1, word: 2 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: an unmatched word in the middle of a line does not finish it', () => {
  const lines = load('We deploy to Kubernetes today.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to'); f.hear('we deploy to cubanetes');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: after the second-to-last word, a word that matches something else follows the normal rules', () => {
  const lines = load('We deploy to Kubernetes.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to'); f.hear('we deploy to then');   // the next line's first word: not a guess at the last word
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to then we'); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to then we test');   // the normal rules move on, as before
  assert.deepStrictEqual(f.position(), { line: 1, word: 2 });
});
t('lineDone: a line of one spoken token needs that token heard', () => {
  const f = P.createFollower(load('Hello everyone.\nv2.\nThen we start.\n'));
  f.jump(1); assert.strictEqual(f.lineDone(), false);
  f.hear('um'); assert.strictEqual(f.lineDone(), false);
  const g = P.createFollower(load('Hello.\nWorld peace.\n'));
  g.hear('hullo there'); assert.strictEqual(g.lineDone(), false);
});
t('lineDone: on a line reached by a jump, hearing the word before a symbol end finishes it', () => {
  const f = P.createFollower(load('Hello everyone.\nShip v2.\nThen we start.\n'));
  f.jump(1); f.hear('ship');
  assert.deepStrictEqual(f.position(), { line: 1, word: 0 }); assert.strictEqual(f.lineDone(), true);
});
t('"twenty percent" (or "per cent", or 20%) matches 20% in the middle of a line', () => {
  const lines = load('Sales grew 20% this year.\n');
  for (const said of ['sales grew twenty percent this', 'sales grew twenty per cent this', 'sales grew 20% this']) {
    const f = P.createFollower(lines);
    assert.deepStrictEqual(at(f.hear(said)), [0, 3], said);
  }
});

t('voice: the strip shows the next line when a hard last word finishes the line without a move', () => {
  const m = mk(); m.c.load('a.md', 'We deploy to Kubernetes.\nThen we test it.\n'); m.c.setMode('voice');
  m.c.speech('we deploy to');
  assert.strictEqual(m.msgs.at(-1).line, 0);
  m.c.speech('we deploy to cubanetes');
  assert.strictEqual(m.msgs.at(-1).line, 1); assert.doesNotMatch(m.html(), /w now|w said/);
});

t('lineDone: restarting the sentence after the second-to-last word does not finish the line', () => {
  const lines = load('Today we finally deploy the whole new service to Kubernetes.\nThen we test it.\n');
  const f = P.createFollower(lines);
  const r = grow(f, 'today we finally deploy the whole new service to');
  assert.deepStrictEqual(f.position(), { line: 0, word: 8 }); assert.strictEqual(f.lineDone(), false);
  let heard = r.heard;
  for (const w of 'today we finally deploy the whole'.split(' ')) {
    heard += ' ' + w; f.hear(heard);
    assert.strictEqual(f.lineDone(), false, heard);
    assert.strictEqual(f.position().line, 0, heard);
  }
});
t('voice: a restart after the second-to-last word keeps the strip on the line', () => {
  const m = mk(); m.c.load('a.md', 'Today we finally deploy the whole new service to Kubernetes.\nThen we test it.\n'); m.c.setMode('voice');
  let heard = 'today we finally deploy the whole new service to';
  m.c.speech(heard);
  for (const w of 'today we finally deploy the whole'.split(' ')) {
    heard += ' ' + w; m.c.speech(heard);
    assert.ok(m.msgs.filter(x => x.type === 'position').every(x => x.line === 0), heard);
  }
});

console.log(`${n} passed`);
