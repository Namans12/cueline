// Parser tests. Run: node tests/parse.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
const P = window.Cueline.parse;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

t('times', () => {
  assert.strictEqual(P.parseTime('1:02.5'), 62.5);
  assert.strictEqual(P.parseTime('0:01:02.5'), 62.5);
  assert.strictEqual(P.parseTime('62.5s'), 62.5);
  assert.strictEqual(P.fmtTime(62.5), '1:02.5');
});

t('timed, partial and untimed lines', () => {
  const r = P.parseCueline('---\ntitle: T\nwpm: 120\n---\n# A\n[0:01 - 0:03] One two three.\n[0:05] Four five six.\nSeven eight nine ten.\n');
  assert.strictEqual(r.title, 'T');
  const [a, b, c] = r.cues;
  assert.deepStrictEqual([a.start, a.end, a.scene, a.timed], [1, 3, 'A', true]);
  assert.strictEqual(b.start, 5); assert.ok(b.end > 5 && b.end < 7.5);
  assert.ok(Math.abs(c.start - (b.end + 0.35)) < 1e-9); assert.strictEqual(c.timed, false);
  assert.ok(Math.abs((c.end - c.start) - (4 / 2 + 0.25)) < 1e-9);   // 4 words at 120 wpm + 0.25 s
});

t('say, notes, list markers, comments, bare times', () => {
  const r = P.parseCueline('<!-- x -->\n> look here\n- Check #64. {say: Check sixty-four.}\n0:09.5 Bare time works.\n');
  assert.strictEqual(r.cues[0].text, 'Check #64.');
  assert.strictEqual(r.cues[0].say, 'Check sixty-four.');
  assert.strictEqual(r.cues[0].note, 'look here');
  assert.strictEqual(r.cues[1].start, 9.5);
  assert.strictEqual(r.cues[1].text, 'Bare time works.');
});

t('auto end never runs into the next timed line', () => {
  const r = P.parseCueline('[0:00] A very long line with many many words in it that would take a while.\n[0:02] Next.');
  assert.ok(r.cues[0].end <= 1.85 + 1e-9);
  assert.ok(r.cues[0].tight);
  assert.ok(r.warnings.length >= 1);
});

t('long untimed paragraphs split into sentences', () => {
  const r = P.parseCueline('This is the first sentence of a paragraph. And this is the second one, which is long enough to split.');
  assert.strictEqual(r.cues.length, 2);
});

t('srt and vtt', () => {
  const srt = '1\n00:00:01,000 --> 00:00:02,500\nHello\nthere\n\n2\n00:00:03,000 --> 00:00:04,000\nBye\n';
  const r = P.parseCueline(P.subtitlesToCueline(srt));
  assert.deepStrictEqual(r.cues.map(c => [c.start, c.end, c.text]), [[1, 2.5, 'Hello there'], [3, 4, 'Bye']]);
  const vtt = 'WEBVTT\n\n00:01.000 --> 00:02.000\n<v Me>Hi</v>\n';
  assert.strictEqual(P.parseCueline(P.subtitlesToCueline(vtt)).cues[0].text, 'Hi');
});

t('json round trip and srt export', () => {
  const md = P.jsonToCueline(JSON.stringify({ title: 'J', lines: [{ start: 1, end: 2, text: 'A', say: 'ay' }, { start: 3, text: 'B' }] }));
  const r = P.parseCueline(md);
  assert.strictEqual(r.title, 'J'); assert.strictEqual(r.cues[0].say, 'ay'); assert.strictEqual(r.cues[1].start, 3);
  assert.ok(P.toSRT(r.cues).startsWith('1\n00:00:01,000 --> 00:00:02,000\nA\n'));
  const again = P.parseCueline(P.toCueline(r.title, r.cues));
  assert.deepStrictEqual(again.cues.map(c => c.start), r.cues.map(c => c.start));
});

console.log(`\n${n} tests passed`);
