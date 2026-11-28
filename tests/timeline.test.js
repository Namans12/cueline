// Timeline drag tests. Run: node tests/timeline.test.js
global.window = {};
require('../src/timeline.js');
const { dragTimes } = window.Cueline.timeline;
const assert = require('assert');
const t = (name, fn) => { fn(); console.log('ok', name); };
const cues = [{ start: 1, end: 2 }, { start: 3, end: 4 }, { start: 5, end: 6 }];

t('move keeps the length', () => assert.deepStrictEqual(dragTimes(cues, 1, 'move', 0.5, 10), { start: 3.5, end: 4.5 }));
t('move stops at the neighbours', () => {
  assert.deepStrictEqual(dragTimes(cues, 1, 'move', 5, 10), { start: 3.95, end: 4.95 });     // next starts at 5
  assert.deepStrictEqual(dragTimes(cues, 1, 'move', -5, 10), { start: 2.05, end: 3.05 });    // previous ends at 2
});
t('start and end edges', () => {
  assert.deepStrictEqual(dragTimes(cues, 1, 'start', -0.4, 10), { start: 2.6, end: 4 });
  assert.deepStrictEqual(dragTimes(cues, 1, 'start', 2, 10), { start: 3.7, end: 4 });        // never shorter than 0.3 s
  assert.deepStrictEqual(dragTimes(cues, 1, 'end', 3, 10), { start: 3, end: 4.95 });
});
t('first and last lines stop at 0 and the end', () => {
  assert.deepStrictEqual(dragTimes(cues, 0, 'move', -3, 10), { start: 0, end: 1 });
  assert.deepStrictEqual(dragTimes(cues, 2, 'end', 9, 7), { start: 5, end: 7 });
});
