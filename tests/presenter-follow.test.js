// Presenter word-for-word follower tests. Run: node tests/presenter-follow.test.js  (no dependencies)
global.window = {};
require('../src/parse.js');
require('../mac/web/script.js');
require('../mac/web/numbers.js');
require('../mac/web/steady.js');
require('../mac/web/follow.js');
require('../mac/web/strip.js');
const S = window.Presenter.script, P = window.Presenter;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

const load = text => S.load('a.md', text).lines;
/** Feed a transcript that grows one word at a time; returns every result. `base` is what was heard before. */
const grow = (f, words, base = '') => {
  const out = []; let heard = base;
  for (const w of words.split(' ')) { heard = heard ? heard + ' ' + w : w; out.push(f.hear(heard)); }
  return { out, heard };
};
const at = r => [r.line, r.word];

const story = load([
  'Every codebase is built on decisions.',
  'Some of them are written down.',
  'Nobody remembers the decision behind it.',
  'Then a bug comes back.',
  'You fix it again.',
  'And again.',
  'This time you keep the decision behind it.',
  'Cueline keeps it for you.',
].join('\n'));

t('exact reading moves word by word', () => {
  const f = P.createFollower(story);
  assert.deepStrictEqual(f.position(), { line: 0, word: 0 });
  const { out, heard } = grow(f, 'every codebase is built on decisions');
  assert.deepStrictEqual(out.map(at), [[0, 0], [0, 0], [0, 2], [0, 3], [0, 4], [0, 5]]);
  assert.deepStrictEqual(out.map(r => r.moved), [false, false, true, true, true, true]);
  const next = grow(f, 'some of', heard).out;
  assert.deepStrictEqual(next.map(at), [[1, 0], [1, 1]]);
  assert.deepStrictEqual(f.position(), { line: 1, word: 1 });
});

t('misheard words still move', () => {
  const f = P.createFollower(story);
  const { out } = grow(f, 'every code base is built on decision');
  assert.deepStrictEqual(at(out.at(-1)), [0, 5]);
  assert.ok(out.some(r => r.moved));
  // 3 of the last 4: one wrong word, or one extra word, in the middle.
  let g = P.createFollower(story); assert.deepStrictEqual(at(g.hear('every codebase is filled on')), [0, 4]);
  g = P.createFollower(story); assert.deepStrictEqual(at(g.hear('every codebase is um built')), [0, 3]);
});

const check = load('Check #64 caught it.\nThen we shipped.\n');
t('numbers match both ways', () => {
  for (const said of ['check sixty four caught it', 'check 64 caught it', 'check sixty-four caught it']) {
    const f = P.createFollower(check);
    assert.deepStrictEqual(at(f.hear(said)), [0, 3], said);
  }
});

t('recogniser number forms: commas, a hundred, a filler and', () => {
  const lines = load('We saw 1,000 users and 105 bugs and 100 fixes.\n');
  for (const said of ['we saw 1,000 users and 105 bugs and 100 fixes',
    'we saw a thousand users and one hundred and five bugs and a hundred fixes',
    'we saw one thousand users and one hundred five bugs and one hundred fixes']) {
    const f = P.createFollower(lines);
    assert.deepStrictEqual(at(f.hear(said)), [0, 9], said);
  }
});

t('a symbol token like v2 may be skipped without blocking progress', () => {
  const lines = load('We ship v2 today for everyone.\n');
  for (const said of ['we ship version two today for', 'we ship today for', 'we ship v2 today for']) {
    const f = P.createFollower(lines);
    assert.deepStrictEqual(at(f.hear(said)), [0, 4], said);
  }
});

t('skipped sentence', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, 'every codebase is built on decisions');
  const { out } = grow(f, 'nobody remembers the decision', heard);
  assert.strictEqual(out[0].line, 0);
  assert.deepStrictEqual(at(out.at(-1)), [2, 3]);
});

t('a line beyond ahead is not reached', () => {
  const far = load(['Alpha bravo charlie delta.', ...Array.from({ length: 12 }, (_, i) => `Filler line number ${i} here.`), 'Zulu yankee xray whiskey.'].join('\n'));
  const f = P.createFollower(far);
  const { out } = grow(f, 'zulu yankee xray whiskey');
  assert.ok(out.every(r => r.line === 0 && !r.moved));
});

t('repeated phrase stays local', () => {
  for (const words of ['nobody remembers the decision behind it', 'the decision behind it']) {
    const f = P.createFollower(story); f.jump(2);
    const { out } = grow(f, words);
    assert.ok(out.every(r => r.line === 2), words);
    assert.deepStrictEqual(f.position(), { line: 2, word: 5 }, words);
  }
  // Read straight through from line 2: still line 2 at its end, then on to line 3.
  const f = P.createFollower(story); f.jump(2);
  const { out, heard } = grow(f, 'nobody remembers the decision behind it');
  assert.ok(out.every(r => r.line === 2));
  assert.strictEqual(grow(f, 'then', heard).out[0].line, 3);
});

t('ad-libs do not move', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, 'every codebase is built on decisions');
  const { out, heard: more } = grow(f, 'so um as i was saying', heard);
  assert.ok(out.every(r => !r.moved && r.line === 0 && r.word === 5));
  assert.deepStrictEqual(at(grow(f, 'some of them', more).out.at(-1)), [1, 2]);
});

t('silence does not move', () => {
  const f = P.createFollower(story);
  assert.strictEqual(f.hear('every codebase is built').moved, true);
  assert.deepStrictEqual(f.hear('every codebase is built'), { line: 0, word: 3, moved: false });
});

t('say lines', () => {
  const lines = load('Check out PR 64 now. {say: check out pull request sixty four now}\nNext line here.\n');
  const f = P.createFollower(lines);
  const { out } = grow(f, 'check out pull request sixty four now');
  assert.ok(out.every(r => r.line === 0 && r.word >= 0 && r.word < lines[0].shown.length));
  assert.deepStrictEqual(at(out.at(-1)), [0, 4]);
  assert.ok(out.some(r => r.moved));
});

t('re-reading moves back', () => {
  const lines = load('We read every line out loud.\nThen we move on.\n');
  const f = P.createFollower(lines);
  const { heard } = grow(f, 'we read every line out loud');
  assert.deepStrictEqual(f.position(), { line: 0, word: 5 });
  const { out } = grow(f, 'we read every line out', heard);
  assert.deepStrictEqual(out.slice(0, 4).map(at), [[0, 5], [0, 5], [0, 5], [0, 5]]);
  assert.deepStrictEqual(at(out[4]), [0, 4]); assert.strictEqual(out[4].moved, true);
});

t('jump goes to the first word of a line and sticks', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, 'every codebase is built on decisions some of them');
  assert.deepStrictEqual(f.position(), { line: 1, word: 2 });
  f.jump(0); assert.deepStrictEqual(f.position(), { line: 0, word: 0 });
  // The next word continues line 1, but one word after a jump is not enough to snap back.
  assert.deepStrictEqual(f.hear(heard + ' are'), { line: 0, word: 0, moved: false });
  f.jump(99); assert.strictEqual(f.position().line, story.length - 1);
});

t('fast enough: 2000-word script, 200-character transcripts', () => {
  const vocab = 'river stone light table green window paper music garden silver morning candle orange travel simple'.split(' ');
  let seed = 7; const rnd = () => (seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648;
  const words = Array.from({ length: 2000 }, () => vocab[Math.floor(rnd() * vocab.length)]);
  const big = load(Array.from({ length: 200 }, (_, i) => words.slice(i * 10, i * 10 + 10).join(' ') + '.').join('\n'));
  const f = P.createFollower(big);
  const calls = 2000; let heard = ''; const t0 = process.hrtime.bigint();
  for (let i = 0; i < calls; i++) {
    heard = (heard + ' ' + words[i % 2000]).slice(-200);
    f.hear(heard);
  }
  const ms = Number(process.hrtime.bigint() - t0) / 1e6 / calls;
  console.log(`  ${ms.toFixed(3)} ms per hear()`);
  assert.ok(ms < 1, `${ms} ms per call`);
  assert.ok(f.position().line > 100, 'reading the whole script moves through it');
});

// The controller's voice mode.
const mk = () => { const msgs = []; let html = ''; const c = P.createController({ render: h => (html = h), post: m => msgs.push(m), now: () => 0 }); return { c, msgs, html: () => html }; };
const abc = 'Hello there friends.\nOne two three four.\nFive six seven eight.\nNine ten eleven twelve.\n';

t('mode switch keeps the line', () => {
  const m = mk(); m.c.load('a.md', abc); m.c.forward(); m.c.forward();
  m.c.setMode('voice');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 2, factor: 1, playing: true, mode: 'voice' });
  m.c.speech('five six seven eight nine ten');
  assert.strictEqual(m.msgs.at(-1).line, 3);
  m.c.setMode('steady');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 3, factor: 1, playing: false, mode: 'steady' });
});

t('controller voice mode', () => {
  const m = mk(); m.c.load('a.md', abc);
  m.c.speech('one two three');   // steady mode ignores speech
  assert.strictEqual(m.msgs.at(-1).line, 0);
  m.c.setMode('voice');
  assert.match(m.html(), /class="w now">Hello</);
  m.c.speech('one two three');
  assert.deepStrictEqual(m.msgs.at(-1), { type: 'position', line: 1, factor: 1, playing: true, mode: 'voice' });
  assert.match(m.html(), /class="w now">three</);
  m.c.toggle();
  assert.strictEqual(m.msgs.at(-1).playing, false);
  const before = m.msgs.length, html = m.html();
  m.c.speech('one two three four five six seven');
  assert.strictEqual(m.msgs.length, before); assert.strictEqual(m.html(), html);
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, true);
  m.c.speech('one two three four five six seven eight');   // words said while paused do not count
  assert.strictEqual(m.msgs.at(-1).line, 1);
  m.c.forward(); assert.strictEqual(m.msgs.at(-1).line, 2); assert.match(m.html(), /class="w now">Five</);
  m.c.back(); m.c.back(); assert.strictEqual(m.msgs.at(-1).line, 0);
});

t('voice mode has no steady clock', () => {
  let now = 0; const msgs = [];
  const c = P.createController({ render() {}, post: x => msgs.push(x), now: () => now });
  c.load('a.md', abc); c.setMode('voice'); now = 60; c.tick();
  assert.strictEqual(msgs.at(-1).line, 0);
});

console.log(`${n} passed`);
