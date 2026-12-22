// Final-track tests: which take each line uses, and how the stitched track is built. Run: node tests/comp.test.js
global.window = {};
require('../src/comp.js');
const { defaultChoice, bounds, stitch, joins, describe } = window.Cueline.comp;
const assert = require('assert');
const t = (name, fn) => { fn(); console.log('ok', name); };
const sr = 1000;   // 1 kHz keeps the arrays small; the logic does not depend on the rate
const cues = [{ start: 1, end: 2 }, { start: 3, end: 4 }, { start: 5, end: 6 }];

t('the newest covering take wins; uncovered lines get none', () => {
  const takes = [{ n: 1, from: 0, until: 6.5 }, { n: 2, from: 2.5, until: 4.3 }, { n: 3, from: 0, until: 3.5 }];
  assert.deepStrictEqual(defaultChoice(cues, takes), [3, 2, 1]);
  assert.deepStrictEqual(defaultChoice(cues, [{ n: 1, from: 0, until: 4.1 }]), [1, null, null]);   // stopped too early for line 2
});

t('a line that ends with the video is covered by a take that reached the end', () => {
  const last = [{ start: 1, end: 4 }, { start: 55, end: 60 }];
  const full = { n: 1, from: 0, until: 60 }, redo = { n: 2, from: 54, until: 59.98 };
  assert.deepStrictEqual(defaultChoice(last, [full], 60), [1, 1]);
  assert.deepStrictEqual(defaultChoice(last, [full, redo], 60), [1, 2]);
  assert.deepStrictEqual(defaultChoice(last, [{ n: 1, from: 0, until: 59.96 }], 59.96), [1, 1]);   // the script rounds the end up
  assert.deepStrictEqual(defaultChoice(last, [{ n: 1, from: 0, until: 59.5 }], 60), [1, null]);    // stopped mid-line
  assert.deepStrictEqual(defaultChoice(last, [full], 90), [1, null]);                              // the video goes on: the margin counts
  assert.deepStrictEqual(defaultChoice([{ start: 58, end: 64 }], [full], 60), [null]);             // the line runs past the video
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

// ---------- joins placed by listening to the takes, not by the script's timings ----------
const SR = 8000;
let seed = 7;
const rnd = () => ((seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff) * 2 - 1;
/** An aligned take: exact zeros before `from` (alignment padding), room noise until `until`, plus "words": [start, end, amplitude] noise bursts. */
function take(from, until, words, sr = SR) {
  const pcm = new Float32Array(Math.round(until * sr));
  for (let i = Math.round(from * sr); i < pcm.length; i++) pcm[i] = 0.002 * rnd() || 1e-6;
  for (const [a, b, amp] of words) for (let i = Math.round(a * sr); i < Math.round(b * sr); i++) pcm[i] += amp * rnd();
  return pcm;
}
const S = t => Math.round(t * SR);
/** out matches src sample for sample over [a, b) seconds */
const same = (out, src, a, b, what) => {
  for (let i = S(a); i < S(b); i++) if (out[i] !== src[i]) assert.fail(`${what}: sample ${i} (${(i / SR).toFixed(3)} s) is ${out[i]}, take has ${src[i]}`);
};
const rms = (x, a, b) => { let s = 0; for (let i = S(a); i < S(b); i++) s += x[i] * x[i]; return Math.sqrt(s / (S(b) - S(a))); };
const lines = [{ start: 1, end: 2 }, { start: 2.4, end: 3.6 }, { start: 4, end: 5 }];
const full = take(0, 6, [[1, 2, 0.3], [2.4, 3.6, 0.3], [4, 5, 0.3]]);   // take 1: the whole script, on time

t('a re-take spoken early keeps its first word (the "Looks" bug)', () => {
  // take 2 re-records line 2 alone (1.5 s before to 1 s after), and the first word starts 300 ms before the
  // script says, with a 250 ms pause after it. The script's split point (2.2 s) is inside that word.
  const re = take(0.9, 4.6, [[2.1, 2.3, 0.5], [2.55, 3.6, 0.5]]);
  const choice = defaultChoice(lines, [{ n: 1, from: 0, until: 6 }, { n: 2, from: 0.9, until: 4.6 }]);
  assert.deepStrictEqual(choice, [1, 2, 1]);
  const out = stitch(lines, { 1: full, 2: re }, choice, SR, 6);
  same(out, re, 2.1, 3.6, 'line 2 from the re-take, first word included');
  assert.ok(Math.abs(rms(out, 2.1, 2.3) - rms(re, 2.1, 2.3)) < 1e-6);
  same(out, full, 0, 2.0, 'line 1 from take 1');
  same(out, full, 4.0, 6.0, 'line 3 back on take 1');
  const j = joins(lines, { 1: full, 2: re }, choice, SR, 6);
  assert.strictEqual(j.length, 2);
  assert.ok(j[0].at - j[0].fade / 2 >= 2.0 && j[0].at + j[0].fade / 2 <= 2.1, `join into the re-take at ${j[0].at}`);
  assert.ok(j[1].at - j[1].fade / 2 >= 3.6 && j[1].at + j[1].fade / 2 <= 4.0, `join back to take 1 at ${j[1].at}`);
});

t('a join lands in the silence between the lines, even far from the script\'s split point', () => {
  // take 1 runs line 1 long (to 2.3 s), the re-take starts line 2 late (2.5 s): only 2.3 to 2.5 is quiet in both
  const long = take(0, 6, [[1, 2.3, 0.3], [2.4, 3.6, 0.3], [4, 5, 0.3]]);
  const re = take(0.9, 4.6, [[2.5, 3.6, 0.5]]);
  const out = stitch(lines, { 1: long, 2: re }, [1, 2, 1], SR, 6);
  const [j] = joins(lines, { 1: long, 2: re }, [1, 2, 1], SR, 6);
  assert.ok(j.at - j.fade / 2 >= 2.3 && j.at + j.fade / 2 <= 2.5, `join at ${j.at}`);
  assert.strictEqual(j.fade, 0.02);                          // short fade: nothing to hear there
  same(out, long, 1, 2.3, 'all of line 1, overrun included');
  same(out, re, 2.5, 3.6, 'all of line 2');
  assert.ok(rms(out, j.at - j.fade / 2, j.at + j.fade / 2) < 0.005);   // the fade itself is room tone
});

t('lines run together: the join finishes before the new take speaks, with a longer fade', () => {
  // take 1 is still on line 1 (to 2.25 s) when the re-take has already started line 2 (2.1 s): no silence anywhere
  const late = take(0, 6, [[1, 2.25, 0.3], [2.4, 3.6, 0.3], [4, 5, 0.3]]);
  const re = take(0.9, 4.6, [[2.1, 3.6, 0.5]]);
  const out = stitch(lines, { 1: late, 2: re }, [1, 2, 1], SR, 6);
  const [j] = joins(lines, { 1: late, 2: re }, [1, 2, 1], SR, 6);
  assert.ok(j.fade > 0.02, 'a longer fade where it is not silent');
  assert.ok(j.at + j.fade / 2 <= 2.1, `fade ends before the new line starts (${j.at})`);
  same(out, re, 2.1, 3.6, 'line 2 intact from its first sample');
});

t('lines from the same take are copied sample for sample, with no fade between them', () => {
  const other = take(0, 6, [[1, 2, 0.4], [2.4, 3.6, 0.4], [4, 5, 0.4]]);
  const out = stitch(lines, { 1: full, 3: other }, [1, 1, 3], SR, 6);
  const j = joins(lines, { 1: full, 3: other }, [1, 1, 3], SR, 6);
  assert.strictEqual(j.length, 1); assert.strictEqual(j[0].line, 2);
  same(out, full, 0, j[0].at - j[0].fade / 2, 'lines 1 and 2, across the split between them');
  same(out, other, j[0].at + j[0].fade / 2 + 1 / SR, 6, 'line 3');
});

t('a 2-minute track at 48 kHz stitches quickly', () => {
  const sr = 48000, total = 120, cs = [];
  for (let s = 1; s + 2 < total; s += 3) cs.push({ start: s, end: s + 2 });
  const mk = amp => take(0, total, cs.map(c => [c.start + 0.1, c.end - 0.1, amp]), sr);
  const tr = { 1: mk(0.3), 2: mk(0.4), 3: mk(0.5) };
  const choice = cs.map((c, i) => 1 + (i % 3));                // a change of take at every line: the worst case
  const t0 = Date.now();
  const out = stitch(cs, tr, choice, sr, total);
  const ms = Date.now() - t0;
  assert.strictEqual(out.length, total * sr);
  assert.ok(ms < 500, `took ${ms} ms`);
  console.log(`   (${cs.length} joins over ${total} s at ${sr} Hz in ${ms} ms)`);
});
