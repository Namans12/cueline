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
