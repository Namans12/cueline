// Presenter script loading tests. Run: node tests/presenter-script.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
const S = window.Presenter.script;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

t('front matter wpm wins over the default', () => {
  const r = S.load('a.md', '---\nwpm: 140\n---\nOne two three.\n', { defaultWpm: 120 });
  assert.strictEqual(r.lines[0].wpm, 140);
});
t('default wpm when the script sets none', () => {
  assert.strictEqual(S.load('a.md', 'One two three.\n', { defaultWpm: 120 }).lines[0].wpm, 120);
});
t('heading wpm wins for its section', () => {
  const r = S.load('a.md', 'A b.\n# Results {wpm: 130}\nC d.\n');
  assert.deepStrictEqual(r.lines.map(l => l.wpm), [150, 130]);
});
t('times are ignored for duration', () => {
  const [l] = S.load('a.md', '[0:00 - 0:01] One two three four.\n', { defaultWpm: 120 }).lines;
  assert.ok(Math.abs(S.duration(l, 1) - (4 / 2 + 0.25)) < 1e-9);
  assert.ok(Math.abs(S.duration(l, 1.5) - (4 / 3 + 0.25)) < 1e-9);
});
t('say text is what is spoken, text is what is shown', () => {
  const [l] = S.load('a.md', 'Check #64 caught it. {say: Check sixty-four caught it.}\n').lines;
  assert.deepStrictEqual(l.shown, ['Check', '#64', 'caught', 'it.']);
  assert.deepStrictEqual(l.spoken, ['check', 'sixty', 'four', 'caught', 'it']);
});
t('notes and scenes ride on lines', () => {
  const [l] = S.load('a.md', '# Intro\n> smile\nHello there.\n').lines;
  assert.deepStrictEqual([l.scene, l.note], ['Intro', 'smile']);
});
t('subtitles and json convert', () => {
  assert.match(S.toCuelineText('a.srt', '1\n00:00:01,000 --> 00:00:02,000\nHi there\n'), /Hi there/);
  assert.match(S.toCuelineText('a.json', '{"lines":[{"text":"Hi"}]}'), /Hi/);
});
t('word and rtf files arrive as plain text from Swift and load as Cueline text', () => {
  for (const f of ['a.docx', 'a.doc', 'a.rtf']) assert.strictEqual(S.toCuelineText(f, '# Intro\nHello there.'), '# Intro\nHello there.');
  assert.deepStrictEqual(S.load('talk.docx', '# Intro\nHello there.\nSecond line.\n').lines.map(l => l.text), ['Hello there.', 'Second line.']);
});
t('empty script', () => {
  assert.throws(() => S.load('a.md', '# Only a heading\n> a note\n'), /no lines to read/);
});

console.log(`\n${n} tests passed`);
