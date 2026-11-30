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
  assert.deepStrictEqual(out.slice(0, 3).map(r => r.line), [0, 0, 0]);   // one line skipped: 4 words, not 3
  assert.deepStrictEqual(at(out.at(-1)), [2, 3]);
});

t('the further ahead, the more words must agree: one more per line skipped', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, 'every codebase is built on decisions');
  const { out } = grow(f, 'then a bug comes back', heard);   // line 3: two lines skipped, 5 words
  assert.deepStrictEqual(out.slice(0, 4).map(r => r.line), [0, 0, 0, 0]);
  assert.deepStrictEqual(at(out[4]), [3, 4]);
});

t('ad-libs that echo a later line do not jump ahead', () => {
  const talk = load(['Today I want to talk about testing.', 'It is one of the most important parts of the job.', 'Most teams skip it.', 'That is a mistake.'].join('\n'));
  let f = P.createFollower(talk);
  const { heard } = grow(f, 'today i want to');
  assert.ok(grow(f, 'uh it is a mistake to skip', heard).out.every(r => r.line === 0 && !r.moved));
  // Line 6 ends with "the decision behind it", three lines ahead: never reached. (Line 2, just behind, ends with
  // "remembers the decision behind it": 5 in a row, so stepping back there is the re-reading rule.)
  f = P.createFollower(story); f.jump(3);
  assert.ok(grow(f, 'so remember the decision behind it').out.every(r => r.line <= 3));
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

// A transcript the recogniser revises, after a jump or a pause, must not undo it.
const toLine2 = 'every codebase is built on decisions some of them are written down nobody remembers the decision behind';
t('a revised word after a jump back does not move', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, toLine2);
  assert.deepStrictEqual(f.position(), { line: 2, word: 4 });
  f.jump(1);
  for (const rev of [heard.replace('the decision', 'the decisions'), heard.replace('remembers', 'remember'), heard.replace('behind', 'behinds')]) {
    assert.deepStrictEqual(f.hear(rev), { line: 1, word: 0, moved: false }, rev);
  }
});
t('a revised word after a jump forward does not move', () => {
  const f = P.createFollower(story);
  const { heard } = grow(f, 'every codebase is built on decisions some of them are written down nobody remembers the decision');
  f.jump(3);
  assert.deepStrictEqual(f.hear(heard.replace('nobody', 'no body')), { line: 3, word: 0, moved: false });
  assert.deepStrictEqual(f.hear(heard.replace('decision', 'decisions')), { line: 3, word: 0, moved: false });
  // New words still count: reading line 3 moves on.
  assert.deepStrictEqual(at(grow(f, 'then a bug', heard.replace('decision', 'decisions')).out.at(-1)), [3, 2]);
});
t('a restarted transcript is followed in full', () => {
  for (const restart of [['', 'every codebase is'], ['every codebase is']]) {
    const f = P.createFollower(story);
    grow(f, 'every codebase is built on decisions some of them');
    f.jump(0);
    let r; for (const text of restart) r = f.hear(text);
    assert.deepStrictEqual(at(r), [0, 2], JSON.stringify(restart));
  }
});
t('mark ignores the transcript so far; reset forgets it', () => {
  const f = P.createFollower(story);
  f.hear('every codebase'); f.mark();
  assert.strictEqual(f.hear('every codebase is').moved, false);   // only "is" is new
  assert.strictEqual(f.hear('every code base is').moved, false);  // a revision of marked words
  assert.deepStrictEqual(at(f.hear('every code base is built on')), [0, 4]);
  const g = P.createFollower(story);
  g.hear('every codebase'); g.mark(); g.reset();
  assert.deepStrictEqual(at(g.hear('every codebase is')), [0, 2]);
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

// The end of a line: the follower keeps its true position and says when the line's last spoken token was heard.
t('lineDone: only the last spoken token of a line, heard under the normal rules', () => {
  const f = P.createFollower(story);
  assert.strictEqual(f.lineDone(), false);
  const mid = grow(f, 'every codebase is built on');
  assert.deepStrictEqual(f.position(), { line: 0, word: 4 }); assert.strictEqual(f.lineDone(), false);
  const end = grow(f, 'decisions', mid.heard);
  assert.deepStrictEqual(f.position(), { line: 0, word: 5 }); assert.strictEqual(f.lineDone(), true);
  grow(f, 'some of', end.heard);
  assert.deepStrictEqual(f.position(), { line: 1, word: 1 }); assert.strictEqual(f.lineDone(), false);
  f.jump(2); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: one heard word that only echoes the end of a line does not count', () => {
  const f = P.createFollower(story);
  f.hear('decisions'); assert.strictEqual(f.lineDone(), false); assert.deepStrictEqual(f.position(), { line: 0, word: 0 });
});
t('lineDone: a say line ends on its last spoken token, not its last shown word', () => {
  const lines = load('Check out PR 64 now. {say: check out pull request sixty four now}\nNext line here.\n');
  const f = P.createFollower(lines);
  grow(f, 'check out pull request sixty four');
  assert.strictEqual(f.lineDone(), false);
  f.hear('check out pull request sixty four now'); assert.strictEqual(f.lineDone(), true);
});

// A line whose last word is hard to match (a symbol, said differently, misheard) still finishes at its end.
t('lineDone: 20% at a line end finishes the line when the word before it is heard', () => {
  const lines = load('Our sales grew by 20%.\nNext we hire.\n');
  const f = P.createFollower(lines);
  grow(f, 'our sales grew');
  assert.strictEqual(f.lineDone(), false);
  const r = grow(f, 'by', 'our sales grew');
  assert.deepStrictEqual(f.position(), { line: 0, word: 3 }); assert.strictEqual(f.lineDone(), true);
  grow(f, 'twenty percent', r.heard);   // said in full: still finished, still on line 0
  assert.deepStrictEqual(f.position(), { line: 0, word: 4 }); assert.strictEqual(f.lineDone(), true);
  f.hear('our sales grew by twenty percent next we');
  assert.deepStrictEqual(f.position(), { line: 1, word: 1 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: v2 at a line end finishes after "as", whether said as v2, "version two" or not at all', () => {
  const lines = load('We shipped it as v2.\nOur users love it.\n');
  for (const said of ['we shipped it as', 'we shipped it as version two', 'we shipped it as v2']) {
    const f = P.createFollower(lines);
    grow(f, said);   // a transcript grows a word at a time
    const word = said.endsWith('v2') ? 4 : 3;   // said as written, it is matched
    assert.deepStrictEqual(f.position(), { line: 0, word }, said); assert.strictEqual(f.lineDone(), true, said);
    f.hear(said + ' our users love');   // the next line goes on from its first word
    assert.deepStrictEqual(f.position(), { line: 1, word: 2 }, said); assert.strictEqual(f.lineDone(), false, said);
  }
});
t('lineDone: a misheard last word finishes the line; the next line goes on from its first word', () => {
  const lines = load('We deploy to Kubernetes.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to cubanetes');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), true);
  f.hear('we deploy to cubanetes then');   // the next line's first word, as before
  assert.deepStrictEqual(f.position(), { line: 1, word: 0 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to cubanetes then we test');
  assert.deepStrictEqual(f.position(), { line: 1, word: 2 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: an unmatched word in the middle of a line does not finish it', () => {
  const lines = load('We deploy to Kubernetes today.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to'); f.hear('we deploy to cubanetes');
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
});
t('lineDone: after the second-to-last word, a word that matches something else follows the normal rules', () => {
  const lines = load('We deploy to Kubernetes.\nThen we test it.\n');
  const f = P.createFollower(lines);
  f.hear('we deploy to'); f.hear('we deploy to then');   // the next line's first word: not a guess at the last word
  assert.deepStrictEqual(f.position(), { line: 0, word: 2 }); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to then we'); assert.strictEqual(f.lineDone(), false);
  f.hear('we deploy to then we test');   // the normal rules move on, as before
  assert.deepStrictEqual(f.position(), { line: 1, word: 2 });
});
t('lineDone: a line of one spoken token needs that token heard', () => {
  const f = P.createFollower(load('Hello everyone.\nv2.\nThen we start.\n'));
  f.jump(1); assert.strictEqual(f.lineDone(), false);
  f.hear('um'); assert.strictEqual(f.lineDone(), false);
  const g = P.createFollower(load('Hello.\nWorld peace.\n'));
  g.hear('hullo there'); assert.strictEqual(g.lineDone(), false);
});
t('lineDone: on a line reached by a jump, hearing the word before a symbol end finishes it', () => {
  const f = P.createFollower(load('Hello everyone.\nShip v2.\nThen we start.\n'));
  f.jump(1); f.hear('ship');
  assert.deepStrictEqual(f.position(), { line: 1, word: 0 }); assert.strictEqual(f.lineDone(), true);
});
t('"twenty percent" (or "per cent", or 20%) matches 20% in the middle of a line', () => {
  const lines = load('Sales grew 20% this year.\n');
  for (const said of ['sales grew twenty percent this', 'sales grew twenty per cent this', 'sales grew 20% this']) {
    const f = P.createFollower(lines);
    assert.deepStrictEqual(at(f.hear(said)), [0, 3], said);
  }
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
  m.c.speech('one two three four');   // the last word finishes the line: the next one is ready, nothing lit yet
  assert.strictEqual(m.msgs.at(-1).line, 2);
  assert.strictEqual(Number((m.html().match(/class="prog"><i style="width:([\d.]+)%/) || [])[1]), 50);
  assert.match(m.html(), /class="l cur"><span class="t"><span class="w">Five</); assert.doesNotMatch(m.html(), /w now|w said/);
  m.c.toggle();
  assert.strictEqual(m.msgs.at(-1).playing, false);
  const before = m.msgs.length, html = m.html();
  m.c.speech('one two three four five six seven');
  assert.strictEqual(m.msgs.length, before); assert.strictEqual(m.html(), html);
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).playing, true);
  m.c.speech('one two three four five six seven eight');   // words said while paused do not count
  assert.strictEqual(m.msgs.at(-1).line, 2); assert.doesNotMatch(m.html(), /w now|w said/);
  m.c.forward(); assert.strictEqual(m.msgs.at(-1).line, 3); assert.match(m.html(), /class="w now">Nine</);
  m.c.back(); m.c.back(); m.c.back(); assert.strictEqual(m.msgs.at(-1).line, 0);
});

const lit = h => ({ said: (h.match(/class="w said"/g) || []).length, now: ((h.match(/class="w now">([^<]*)</) || [])[1]) || null,
  cur: (h.match(/class="l cur">([\s\S]*?)<\/div>/) || [])[1].replace(/<[^>]+>/g, '') });
t('voice: the last word of a line shows the next line at once; a middle word does not', () => {
  const m = mk(); m.c.load('a.md', abc); m.c.setMode('voice');
  m.c.speech('one two three');
  assert.strictEqual(m.msgs.at(-1).line, 1); assert.deepStrictEqual(lit(m.html()), { said: 2, now: 'three', cur: 'One two three four.' });
  m.c.speech('one two three four');
  assert.strictEqual(m.msgs.at(-1).line, 2); assert.deepStrictEqual(lit(m.html()), { said: 0, now: null, cur: 'Five six seven eight.' });
  assert.match(m.html(), /class="pill count">3 \/ 4</);
});
t('voice: reading the next line after a finished one goes on word by word', () => {
  const m = mk(); m.c.load('a.md', abc); m.c.setMode('voice');
  m.c.speech('one two three four');
  assert.strictEqual(m.msgs.at(-1).line, 2);
  m.c.speech('one two three four five');
  assert.strictEqual(m.msgs.at(-1).line, 2); assert.deepStrictEqual(lit(m.html()), { said: 0, now: 'Five', cur: 'Five six seven eight.' });
  m.c.speech('one two three four five six seven');
  assert.deepStrictEqual(lit(m.html()), { said: 2, now: 'seven', cur: 'Five six seven eight.' });
  m.c.speech('one two three four five six seven eight');
  assert.strictEqual(m.msgs.at(-1).line, 3); assert.deepStrictEqual(lit(m.html()), { said: 0, now: null, cur: 'Nine ten eleven twelve.' });
});
t('voice: the last line finished stays, fully lit', () => {
  const m = mk(); m.c.load('a.md', abc); m.c.setMode('voice'); m.c.forward(); m.c.forward(); m.c.forward();
  m.c.speech('nine ten eleven');
  assert.deepStrictEqual(lit(m.html()), { said: 2, now: 'eleven', cur: 'Nine ten eleven twelve.' });
  m.c.speech('nine ten eleven twelve');
  assert.strictEqual(m.msgs.at(-1).line, 3); assert.deepStrictEqual(lit(m.html()), { said: 4, now: null, cur: 'Nine ten eleven twelve.' });
  assert.strictEqual(Number((m.html().match(/class="prog"><i style="width:([\d.]+)%/) || [])[1]), 100);
});
t('voice: back after a finished line goes to that line, and an echo of a line end does not finish it', () => {
  const m = mk(); m.c.load('a.md', abc); m.c.setMode('voice');
  m.c.speech('hello there friends');
  assert.strictEqual(m.msgs.at(-1).line, 1);
  m.c.back(); assert.strictEqual(m.msgs.at(-1).line, 0); assert.deepStrictEqual(lit(m.html()).now, 'Hello');
  m.c.speechReset(); m.c.speech('friends');   // one word is not enough agreement
  assert.strictEqual(m.msgs.at(-1).line, 0);
});

t('a revised word heard while paused does not move after resume', () => {
  const m = mk();
  m.c.load('a.md', 'Every codebase is built on decisions.\nSome of them are written down.\nNobody remembers the decision behind it.\nThen a bug comes back.\n');
  m.c.setMode('voice'); m.c.speech('every codebase is built'); m.c.toggle();
  m.c.speech('every codebase is built so as i said nobody remembers the decision behind');
  m.c.toggle(); assert.strictEqual(m.msgs.at(-1).line, 0);
  m.c.speech('every codebase is built so as i said nobody remembers the decisions behind');
  assert.strictEqual(m.msgs.at(-1).line, 0);
  m.c.speechReset(); m.c.speech('some of them');   // a new utterance counts in full
  assert.strictEqual(m.msgs.at(-1).line, 1);
});

t('voice mode has no steady clock', () => {
  let now = 0; const msgs = [];
  const c = P.createController({ render() {}, post: x => msgs.push(x), now: () => now });
  c.load('a.md', abc); c.setMode('voice'); now = 60; c.tick();
  assert.strictEqual(msgs.at(-1).line, 0);
});

t('voice: the strip shows the next line when a hard last word finishes the line without a move', () => {
  const m = mk(); m.c.load('a.md', 'We deploy to Kubernetes.\nThen we test it.\n'); m.c.setMode('voice');
  m.c.speech('we deploy to');
  assert.strictEqual(m.msgs.at(-1).line, 0);
  m.c.speech('we deploy to cubanetes');
  assert.strictEqual(m.msgs.at(-1).line, 1); assert.doesNotMatch(m.html(), /w now|w said/);
});

console.log(`${n} passed`);
