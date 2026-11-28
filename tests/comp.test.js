// Final-track tests: which take each line uses, and how the stitched track is built. Run: node tests/comp.test.js
global.window = {};
require('../src/comp.js');
const { defaultChoice, bounds, stitch, describe } = window.Cueline.comp;
const assert = require('assert');
const t = (name, fn) => { fn(); console.log('ok', name); };
const sr = 1000;   // 1 kHz keeps the arrays small; the logic does not depend on the rate
const cues = [{ start: 1, end: 2 }, { start: 3, end: 4 }, { start: 5, end: 6 }];

t('the newest covering take wins; uncovered lines get none', () => {
  const takes = [{ n: 1, from: 0, until: 6.5 }, { n: 2, from: 2.5, until: 4.3 }, { n: 3, from: 0, until: 3.5 }];
  assert.deepStrictEqual(defaultChoice(cues, takes), [3, 2, 1]);
  assert.deepStrictEqual(defaultChoice(cues, [{ n: 1, from: 0, until: 4.1 }]), [1, null, null]);   // stopped too early for line 2
});

t('line stretches split halfway through each gap', () => {
  assert.deepStrictEqual(bounds(cues, 7), [0, 2.5, 4.5, 7]);
});

t('stitch copies each stretch from its take and crossfades the joins', () => {
  const one = new Float32Array(7 * sr).fill(1), two = new Float32Array(7 * sr).fill(2);
  const out = stitch(cues, { 1: one, 2: two }, [1, 2, 1], sr, 7);
  assert.strictEqual(out.length, 7000);
  assert.strictEqual(out[1000], 1); assert.strictEqual(out[3500], 2); assert.strictEqual(out[6000], 1);
  assert.ok(out[2500] > 1 && out[2500] < 2.5);              // mid-fade: both takes contribute
  assert.strictEqual(out[2489], 1); assert.strictEqual(out[2511], 2);   // the fade is 20 ms wide
});

t('a line with no take is silent, and the same take on both sides needs no fade', () => {
  const one = new Float32Array(7 * sr).fill(1);
  const out = stitch(cues, { 1: one }, [1, 1, null], sr, 7);
  assert.strictEqual(out[2500], 1);                          // no dip at a same-take join
  assert.strictEqual(out[6000], 0);
  assert.ok(out[4500] < 1 && out[4500] > 0);                 // fading out into silence
});

t('a take shorter than the track reads as silence past its end', () => {
  const out = stitch(cues, { 1: new Float32Array(3000).fill(1) }, [1, 1, 1], sr, 7);
  assert.strictEqual(out[2999], 1); assert.strictEqual(out[3000], 0);
});

t('describe', () => {
  assert.strictEqual(describe([3, 3, 5, null, 3]), 'Take 3: lines 1 to 2, 5. Take 5: line 3. Not recorded: line 4.');
});
