// Every message the shared page posts to the Mac app is one AppDelegate.handle knows, and every Ask message
// AppDelegate.handle knows is one the page posts: a page message the app forgets would be dropped without a word, and a
// name only the app has is dead. Read from the sources, as presenter-ask-live.test.js reads AppDelegate.swift.
// Run: node tests/presenter-messages.test.js  (no dependencies)
const fs = require('fs');
const path = require('path');
const assert = require('assert');
let n = 0; const t = (name, fn) => { fn(); n++; console.log('ok', name); };

const web = path.join(__dirname, '../mac/web');
const posted = new Set();
for (const f of fs.readdirSync(web).filter(f => /\.(js|html)$/.test(f))) {
  const src = fs.readFileSync(path.join(web, f), 'utf8');
  // `type: 'name'`, and `type: a ? 'one' : 'two'`: every quoted name in the value.
  for (const m of src.matchAll(/\btype:\s*([^,}\n]+)/g)) for (const q of m[1].matchAll(/'(\w+)'/g)) posted.add(q[1]);
}
const app = fs.readFileSync(path.join(__dirname, '../mac/Sources/CuelinePresenter/AppDelegate.swift'), 'utf8');
const body = app.slice(app.indexOf('private func handle(_ m: [String: Any])'), app.indexOf('// MARK: page restarts'));
const handled = new Set();
// `case "a", "b",\n "c":` (a case may run over lines)
for (const c of body.matchAll(/\bcase\s+((?:"\w+"\s*,\s*)*"\w+")\s*:/g)) for (const q of c[1].matchAll(/"(\w+)"/g)) handled.add(q[1]);

t('the sources were found', () => {
  assert.ok(posted.size >= 15 && handled.size >= 15, `${posted.size} posted, ${handled.size} handled`);
  assert.ok(posted.has('askContext') && posted.has('askOlder') && posted.has('log'), 'a computed type and the html file are read');
});
t('every message the page posts is handled by the app', () => {
  const missing = [...posted].filter(x => !handled.has(x));
  assert.deepStrictEqual(missing, []);
});
t('every Ask message the app handles is one the page posts', () => {
  const dead = [...handled].filter(x => /^(ask|hear)/.test(x) && !posted.has(x));
  assert.deepStrictEqual(dead, []);
});
console.log(`${n} tests passed`);
