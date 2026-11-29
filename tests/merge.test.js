// Voice levelling and length tests for the in-browser merge. Run: node tests/merge.test.js
global.window = {};
require('../src/merge.js');
const { loudnessGain, fitLength } = window.Cueline.merge;
const assert = require('assert');
const sr = 48000;
const db = x => 20 * Math.log10(x);

// A quiet 440 Hz "voice" at 0.05 peak, with long silences: brought to about -19 dBFS RMS.
const pcm = new Float32Array(sr * 4);
for (let i = sr; i < sr * 2; i++) pcm[i] = 0.05 * Math.sin(2 * Math.PI * 440 * i / sr);
const g = loudnessGain(pcm, sr);
const rmsAfter = 0.05 / Math.SQRT2 * g;
assert.ok(Math.abs(db(rmsAfter) - -19) < 0.3, `rms ${db(rmsAfter)}`);   // silence did not count
console.log('ok quiet voice raised to -19 dBFS');

// A loud, peaky signal is capped so its peak stays under -1 dBFS.
const loud = new Float32Array(sr); loud.fill(0.01); loud[100] = 0.99;
assert.ok(db(0.99 * loudnessGain(loud, sr)) <= -1 + 1e-9);
console.log('ok peak never above -1 dBFS');

// Silence is left alone.
assert.strictEqual(loudnessGain(new Float32Array(sr), sr), 1);
console.log('ok silence untouched');

// Fit to the video's length.
assert.strictEqual(fitLength(new Float32Array(10), 4).length, 4);
const padded = fitLength(new Float32Array([1, 2]), 5);
assert.deepStrictEqual([...padded], [1, 2, 0, 0, 0]);
console.log('ok padded and cut to length');

// Loudness (BS.1770): a 1 kHz sine at peak 0.1 (-20 dBFS) reads -23.01 LUFS.
{
  const { loudness, limit, level } = window.Cueline.merge;
  const sr = 48000, sine = new Float32Array(sr * 5);
  for (let i = 0; i < sine.length; i++) sine[i] = 0.1 * Math.sin(2 * Math.PI * 1000 * i / sr);
  assert.ok(Math.abs(loudness(sine, sr) - -23.01) < 0.1, `sine loudness ${loudness(sine, sr)}`);
  assert.strictEqual(loudness(new Float32Array(sr), sr), -Infinity);

  // The limiter keeps every sample under the ceiling and leaves quiet audio alone.
  const spiky = Float32Array.from(sine, (v, i) => (i % 9600 === 4800 ? 0.95 : v));
  const lim = limit(spiky, sr, -6);
  assert.ok(lim.reduce((m, v) => Math.max(m, Math.abs(v)), 0) <= Math.pow(10, -6 / 20) + 1e-6);
  assert.ok(Math.abs(lim[100] - spiky[100]) < 1e-6, 'far from a peak, nothing changes');

  // Speech-like bursts with a loud click come out at -16 LUFS, peaks at or under -1.5 dBFS.
  const speech = new Float32Array(sr * 8);
  let seed = 7; const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647) * 2 - 1;
  for (let i = 0; i < speech.length; i++) speech[i] = (Math.floor(i / (sr * 0.6)) % 2 ? 0 : 0.03 * rnd());
  speech[sr * 2] = 0.9;
  const lv = level(speech, sr);
  assert.ok(Math.abs(loudness(lv, sr) - -16) < 0.5, `levelled to ${loudness(lv, sr)}`);
  assert.ok(lv.reduce((m, v) => Math.max(m, Math.abs(v)), 0) <= Math.pow(10, -1.5 / 20) + 1e-6);
}
console.log('merge loudness: ok');
