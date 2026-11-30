// Presenter steady clock tests. Run: node tests/presenter-steady.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/steady.js');
const S = window.Presenter.script, P = window.Presenter;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

// two lines of 4 words at 120 wpm: each 2.25 s, gap 0.35 s
const lines = S.load('a.md', 'One two three four.\nFive six seven eight.\n', { defaultWpm: 120 }).lines;
t('starts paused on line 0', () => { const c = P.createSteady(lines); assert.deepStrictEqual(c.at(5), { line: 0, progress: 0, done: false }); });
t('plays through a line and its gap', () => {
  const c = P.createSteady(lines); c.play(10);
  assert.ok(Math.abs(c.at(10 + 1.125).progress - 0.5) < 1e-9);
  assert.deepStrictEqual(c.at(10 + 2.4), { line: 0, progress: 1, done: false });
  assert.strictEqual(c.at(10 + 2.25 + 0.35 + 0.01).line, 1);
});
t('pause holds the position, resume continues', () => {
  const c = P.createSteady(lines); c.play(0); c.pause(1);
  assert.strictEqual(c.at(50).progress, c.at(1).progress);
  c.play(50); assert.ok(Math.abs(c.at(51).progress - 2 / 2.25) < 1e-9);
});
t('pause in a line pauses at that line', () => {
  const c = P.createSteady(lines); c.play(0); c.pause(3);
  assert.strictEqual(c.at(99).line, 1);
});
t('factor keeps the place and clamps', () => {
  const c = P.createSteady(lines); c.play(0);
  const before = c.at(1).progress; c.setFactor(1.5, 1);
  assert.ok(Math.abs(c.at(1).progress - before) < 1e-9);
  assert.strictEqual(c.setFactor(9, 1), 1.5); assert.strictEqual(c.setFactor(0.1, 1), 0.8);
  assert.strictEqual(c.setFactor(1.03, 1), 1.05);
});
t('jump clamps and resets progress', () => {
  const c = P.createSteady(lines); c.jump(7, 0);
  assert.deepStrictEqual(c.at(0), { line: 1, progress: 0, done: false });
  c.jump(-3, 0); assert.strictEqual(c.at(0).line, 0);
});
t('stops on the last line at the end', () => {
  const c = P.createSteady(lines); c.play(0);
  assert.deepStrictEqual(c.at(100), { line: 1, progress: 1, done: true });
  assert.strictEqual(c.playing(), false);
});
t('pause tag adds to the gap', () => {
  const ls = S.load('a.md', 'One two three four. {pause: 1}\nFive six.\n', { defaultWpm: 120 }).lines;
  const c = P.createSteady(ls); c.play(0);
  assert.strictEqual(c.at(2.25 + 0.35 + 0.9).line, 0);
  assert.strictEqual(c.at(2.25 + 0.35 + 1.1).line, 1);
});
console.log(n + ' passed');
