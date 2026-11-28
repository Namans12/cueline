// Pacing tests: speech found by level, per-line lateness and overrun. Run: node tests/pace.test.js
global.window = {};
require('../src/pace.js');
const { analyse, summary, live } = window.Cueline.pace;
const assert = require('assert');
const t = (name, fn) => { fn(); console.log('ok', name); };
const sr = 8000;
// room tone everywhere, "speech" (a louder tone) in the given [start, end] spans
function take(spans, len = 10) {
  const pcm = new Float32Array(len * sr);
  let seed = 1; const noise = () => ((seed = (seed * 16807) % 2147483647) / 2147483647 - 0.5) * 0.004;
  for (let i = 0; i < pcm.length; i++) pcm[i] = noise();
  for (const [a, b] of spans) for (let i = a * sr; i < b * sr; i++) pcm[i] += 0.2 * Math.sin(2 * Math.PI * 200 * i / sr);
  return pcm;
}
const cues = [{ start: 1, end: 3 }, { start: 4, end: 6 }, { start: 7, end: 8 }];

t('on time', () => {
  const r = analyse(take([[1, 3], [4, 6], [7, 8]]), sr, cues);
  r.forEach(x => { assert.ok(Math.abs(x.late) < 0.05 && Math.abs(x.over) < 0.05, JSON.stringify(x)); });
  assert.strictEqual(summary(r), 'On pace for all 3 lines.');
});

t('late start, overrun and a silent line', () => {
  const r = analyse(take([[1.8, 3], [4, 6.9]]), sr, cues);
  assert.ok(Math.abs(r[0].late - 0.8) < 0.05);
  assert.ok(Math.abs(r[1].over - 0.9) < 0.05);
  assert.strictEqual(r[2].late, null);
  assert.strictEqual(summary(r), 'Ran long on line 2 (up to 0.9 s); started late on line 1; nothing heard on line 3.');
});

t('short pauses between words do not split a line', () => {
  const r = analyse(take([[1, 1.8], [1.95, 3]]), sr, cues);
  assert.ok(Math.abs(r[0].over) < 0.05);
});

t('lines outside the take are skipped', () => {
  const r = analyse(take([[4, 6]]), sr, cues, 3.5, 6.5);
  assert.deepStrictEqual(r.map(x => x && x.line), [null, 1, null]);
});

t('live: ok while speaking in a line, late when silent, long when speaking past the end', () => {
  const u = live(cues);
  for (let s = 0; s < 1; s += 0.02) u(s, 0.002);                // room tone sets the floor
  assert.strictEqual(u(1.1, 0.002), '');                        // line just started, not yet late
  assert.strictEqual(u(1.8, 0.002), 'late');
  assert.strictEqual(u(1.9, 0.1), 'ok');
  assert.strictEqual(u(3.1, 0.1), 'ok');                        // a little past the end is fine
  assert.strictEqual(u(3.6, 0.1), 'long');
  assert.strictEqual(u(4.2, 0.1), 'ok');                        // next line, speaking
  assert.strictEqual(u(8.2, 0.1), 'ok');                        // just past the last line: same grace
  assert.strictEqual(u(8.6, 0.1), 'long');
});
