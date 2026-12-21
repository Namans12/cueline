// Presenter number-reading tests. Run: node tests/presenter-numbers.test.js  (no dependencies)
global.window = {};
require('../mac/web/numbers.js');
const N = window.Presenter.numbers;
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

t('64', () => assert.deepStrictEqual(N.toWords(64), ['sixty', 'four']));
t('2026', () => assert.deepStrictEqual(N.toWords(2026), ['two', 'thousand', 'twenty', 'six']));
t('105', () => assert.deepStrictEqual(N.toWords(105), ['one', 'hundred', 'five']));
t('0', () => assert.deepStrictEqual(N.toWords(0), ['zero']));
t('13', () => assert.deepStrictEqual(N.toWords(13), ['thirteen']));
t('40', () => assert.deepStrictEqual(N.toWords(40), ['forty']));
t('1000', () => assert.deepStrictEqual(N.toWords(1000), ['one', 'thousand']));
t('999999', () => assert.deepStrictEqual(N.toWords(999999),
  ['nine', 'hundred', 'ninety', 'nine', 'thousand', 'nine', 'hundred', 'ninety', 'nine']));
t('expand #64', () => assert.deepStrictEqual(N.expand(['#64']), [[['64'], ['sixty', 'four']]]));
t('expand 64', () => assert.deepStrictEqual(N.expand(['64']), [[['64'], ['sixty', 'four']]]));
t('expand v2', () => assert.deepStrictEqual(N.expand(['v2']), [[['v2']]]));
t('expand word', () => assert.deepStrictEqual(N.expand(['hello', '7']), [[['hello']], [['7'], ['seven']]]));
t('over 999999 digits only', () => assert.deepStrictEqual(N.expand(['1000000']), [[['1000000']]]));
t('leading zeros digits only', () => assert.deepStrictEqual(N.expand(['007']), [[['007']]]));
t('expand 20%', () => assert.deepStrictEqual(N.expand(['20%']), [[['20%'], ['twenty', 'percent']]]));
t('expand 007% digits only', () => assert.deepStrictEqual(N.expand(['007%']), [[['007%']]]));
t('zero alone', () => assert.deepStrictEqual(N.expand(['0']), [[['0'], ['zero']]]));
console.log(`${n} passed`);
