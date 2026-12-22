// Sync math tests. Run: node tests/align.test.js
global.window = {};
require('../src/recorder.js');
const { align, wav } = window.Cueline.audio;
const assert = require('assert');
const sr = 48000;

// A take whose first sample hit the mic at perf 1000 ms, with a click at sample 1.5 s.
const pcm = new Float32Array(sr * 4); pcm[sr * 1.5] = 1;
const take = { pcm, sampleRate: sr, firstPerf: 1000 };

// Video time 0:00 was on screen at perf 1250 ms: 0.25 s of audio comes before it and is cut.
let a = align(take, 1250);
assert.strictEqual(a.offset, 0.25);
assert.strictEqual(a.pcm.indexOf(1), sr * 1.25);           // the click lands at video time 1.25 s
console.log('ok trims audio recorded before video 0:00');

// Recording started from 0:30: video 0:00 "was" on screen 29.6 s before the first sample, so silence is padded in front.
a = align(take, 1000 - 29600);
assert.ok(Math.abs(a.offset + 29.6) < 1e-9);
assert.strictEqual(a.pcm.length, pcm.length + sr * 29.6);
assert.strictEqual(a.pcm.indexOf(1), sr * (29.6 + 1.5));   // click at video time 31.1 s
console.log('ok pads silence for a take that starts mid-video');

// A +50 ms nudge moves the voice later.
a = align(take, 1250, 0.05);
assert.strictEqual(a.pcm.indexOf(1), sr * 1.3);
console.log('ok nudge shifts the voice');

// A take from another microphone can have another rate: it is brought to the track's rate, in the same place.
{
  const { resample } = window.Cueline.audio;
  const tone = (rate, sec) => Float32Array.from({ length: Math.round(rate * sec) }, (_, i) => (i / rate < 0.5 ? 0 : 0.5 * Math.sin(2 * Math.PI * 440 * i / rate)));
  for (const [from, to] of [[44100, 48000], [16000, 48000], [48000, 44100]]) {
    const out = resample(tone(from, 2), from, to), want = tone(to, 2);
    assert.strictEqual(out.length, want.length);
    let worst = 0;
    for (let i = Math.round(to * 0.52); i < to * 1.95; i++) worst = Math.max(worst, Math.abs(out[i] - want[i]));
    assert.ok(worst < 0.005, `${from} to ${to}: off by ${worst}`);
    assert.ok(out.subarray(0, Math.round(to * 0.49)).every(x => x === 0), 'the silence before the take stays exact');
  }
  const same = new Float32Array(10);
  assert.strictEqual(resample(same, 48000, 48000), same);
  const t0 = Date.now(); resample(new Float32Array(44100 * 120).fill(0.1), 44100, 48000);
  assert.ok(Date.now() - t0 < 1500, `two minutes took ${Date.now() - t0} ms`);
  console.log('ok a take at another sample rate is converted in place');
}

(async () => {
  const b = wav(new Float32Array([0, 1, -1]), sr), buf = Buffer.from(await b.arrayBuffer());
  assert.strictEqual(buf.toString('ascii', 0, 4), 'RIFF'); assert.strictEqual(buf.readUInt32LE(24), sr);
  assert.strictEqual(buf.readInt16LE(46), 32767); assert.strictEqual(buf.readInt16LE(48), -32768);
  console.log('ok 16-bit mono WAV');
})();
