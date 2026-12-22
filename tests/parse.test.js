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

t('sentences are not split inside decimals, names or short titles', () => {
  const texts = s => P.parseCueline(s).cues.map(c => c.text);
  assert.deepStrictEqual(texts('In our own tests across four teams the new build is 2.5 times faster with Node.js than it was before the change.').length, 1);
  assert.deepStrictEqual(texts('.NET developers will find that this works the same way on every machine they own. Dr. Rao tried it with e.g. three laptops and version 1.2.3 of the tool.'),
    ['.NET developers will find that this works the same way on every machine they own.', 'Dr. Rao tried it with e.g. three laptops and version 1.2.3 of the tool.']);
  assert.deepStrictEqual(texts('She said “this is the one we want to ship.” Then the whole room went quiet for a while! Why? Nobody knew'),
    ['She said “this is the one we want to ship.”', 'Then the whole room went quiet for a while!', 'Why?', 'Nobody knew']);
});

t('rules, code fences and a second front matter are never spoken', () => {
  const texts = s => P.parseCueline(s).cues.map(c => c.text);
  assert.deepStrictEqual(texts('One.\n\n---\n\nTwo.\n***\n_ _ _\nThree.'), ['One.', 'Two.', 'Three.']);
  assert.deepStrictEqual(texts('- One.\n- Two.'), ['One.', 'Two.']);
  const chat = 'Here is your script:\n\n```markdown\n---\ntitle: T\nwpm: 120\n---\n# A\n[0:01] One.\nTwo.\n```\n\n- I was unsure about "Two".\n';
  const r = P.parseCueline(chat);
  assert.deepStrictEqual([r.title, r.settings.wpm, r.cues.map(c => c.text)], ['T', 120, ['One.', 'Two.']]);
  assert.ok(r.warnings.some(w => /only the script/i.test(w)), 'says that the text around the block is left out');
  assert.deepStrictEqual(P.parseCueline('```markdown\nOne.\n```').warnings, []);        // nothing was left out
  assert.deepStrictEqual(texts('```\nOne.\nTwo.'), ['One.', 'Two.']);                     // a fence that never closes
  assert.deepStrictEqual(texts('---\ntitle: A\n---\nOne.\n\n---\ntitle: B\nwpm: 100\n---\nTwo.'), ['One.', 'Two.']);   // two files joined
  assert.deepStrictEqual(texts('One.\n\n---\nNote: this is spoken.\n---\nTwo.'), ['One.', 'Note: this is spoken.', 'Two.']);
});

t("a script's own wpm wins over the app's rate, which fills in when there is none", () => {
  const ten = 'one two three four five six seven eight nine ten';
  const dur = c => c.end - c.start;
  assert.ok(Math.abs(dur(P.parseCueline(`---\nwpm: 60\n---\n${ten}`, {}, { wpm: 150 }).cues[0]) - 10.25) < 1e-9);
  assert.ok(Math.abs(dur(P.parseCueline(ten, {}, { wpm: 120 }).cues[0]) - 5.25) < 1e-9);
  assert.strictEqual(P.parseCueline('---\nwpm: fast\n---\nOne.', {}, { wpm: 120 }).settings.wpm, 120);   // not a number
});

t('writing a script back keeps its settings and its last note', () => {
  const src = '---\ntitle: T\nwpm: 100\ngap: 2\nlead: 3\n---\n\nOne two three.\nFour five six.\nSeven eight.\n> The end card holds here.\n';
  const a = P.parseCueline(src);
  const text = P.toCueline(a.title, a.cues, { keepUntimed: true, front: a.front, tail: a.tail }), b = P.parseCueline(text);
  assert.deepStrictEqual(b.cues.map(c => [c.text, c.start, c.end]), a.cues.map(c => [c.text, c.start, c.end]));
  assert.deepStrictEqual([b.title, b.settings, b.tail], [a.title, a.settings, 'The end card holds here.']);
  assert.strictEqual(P.toCueline('T', P.parseCueline('One.').cues, { keepUntimed: true }), '---\ntitle: T\n---\n\nOne.\n');
});

t('the clock never shows 60 seconds', () => {
  assert.deepStrictEqual([P.fmtTime(59.6, 0), P.fmtTime(59.97), P.fmtTime(59.4, 0), P.fmtTime(119.96)], ['1:00', '1:00.0', '0:59', '2:00.0']);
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

t('tap to time: tapped lines get times, the rest keep theirs', () => {
  const r = P.parseCueline('# A\n> note\nOne two.\n[0:20 - 0:22] Fixed line.\nThree four. {say: three four}\nFive six.\n');
  const cues = P.applyTaps(r.cues, { 0: 2.04, 2: 10, 3: 12.5 });
  assert.deepStrictEqual([cues[0].start, cues[0].end, cues[0].timed], [2.04, undefined, true]);
  assert.strictEqual(cues[1], r.cues[1]);                                                            // untouched
  assert.deepStrictEqual([cues[2].start, cues[2].end], [10, undefined]);   // the parser ends it from its words
  assert.deepStrictEqual([cues[3].start, cues[3].end], [12.5, undefined]);
  const md = P.toCueline('T', cues, { keepUntimed: true });
  assert.ok(md.includes('# A\n> note\n[0:02.04] One two.\n[0:20.0 - 0:22.0] Fixed line.\n[0:10.0] Three four. {say: three four}\n[0:12.5] Five six.'));
  const back = P.parseCueline(md).cues;
  assert.deepStrictEqual(back.map(c => c.start), [2.04, 20, 10, 12.5]);
  assert.ok(back[0].end < 3.5);                          // a far-off next tap does not stretch the line
  assert.ok(back[2].end <= 12.35 + 1e-9);                // and a close one is never run into
  assert.strictEqual(back[0].note, 'note'); assert.strictEqual(back[2].say, 'three four');
  // an untimed, untapped line stays untimed
  const keep = P.toCueline('', P.applyTaps(r.cues, { 0: 1 }), { keepUntimed: true });
  assert.ok(/\nFive six\.\n$/.test(keep));
});

t('written times keep hundredths only when needed', () => {
  const md = P.toCueline('', [{ start: 4.55, end: 8.55, text: 'A', timed: true }, { start: 9, end: 9.5, text: 'B', timed: true }]);
  assert.ok(md.includes('[0:04.55 - 0:08.55] A\n[0:09.0 - 0:09.5] B'));
});

t('pause adds silence after a line', () => {
  const r = P.parseCueline('---\nwpm: 120\n---\nOne two three four. {pause: 1.5}\nFive six.');
  const [a, b] = r.cues;
  assert.strictEqual(a.pause, 1.5);
  assert.ok(Math.abs(b.start - (a.end + 0.35 + 1.5)) < 1e-9);
});

t('say and pause in either order', () => {
  const r = P.parseCueline('Check #64. {pause: 1} {say: Check sixty-four.}\nNext. {say: Next one.} {pause: 0.5}');
  assert.deepStrictEqual([r.cues[0].text, r.cues[0].say, r.cues[0].pause], ['Check #64.', 'Check sixty-four.', 1]);
  assert.deepStrictEqual([r.cues[1].text, r.cues[1].say, r.cues[1].pause], ['Next.', 'Next one.', 0.5]);
});

t('a section can set its own speaking rate', () => {
  const r = P.parseCueline('---\nwpm: 120\n---\n# Slow {wpm: 60}\nOne two three four.\n# Normal\nOne two three four.');
  const [a, b] = r.cues;
  assert.strictEqual(a.scene, 'Slow'); assert.strictEqual(a.sceneWpm, 60);
  assert.ok(Math.abs((a.end - a.start) - (4 + 0.25)) < 1e-9);    // 4 words at 60 wpm
  assert.ok(Math.abs((b.end - b.start) - (2 + 0.25)) < 1e-9);    // back to 120 wpm
  // and the app's speaking-rate setting does not override a section's own rate
  const o = P.parseCueline('# Slow {wpm: 60}\nOne two three four.', { wpm: 200 });
  assert.ok(Math.abs((o.cues[0].end - o.cues[0].start) - 4.25) < 1e-9);
});

t('pause and section rate survive a round trip', () => {
  const src = '# Slow {wpm: 60}\nOne two. {say: one two} {pause: 1.5}\nThree.';
  const again = P.parseCueline(P.toCueline('', P.parseCueline(src).cues, { keepUntimed: true }));
  assert.strictEqual(again.cues[0].pause, 1.5); assert.strictEqual(again.cues[0].say, 'one two');
  assert.strictEqual(again.cues[0].sceneWpm, 60); assert.strictEqual(again.cues[1].scene, 'Slow');
});

console.log(`\n${n} tests passed`);
