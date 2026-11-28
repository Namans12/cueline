// Offline list check: every file the page loads must be in the service worker's cache list,
// or the app breaks offline. Run: node tests/shell.test.js
const fs = require('fs'), path = require('path'), assert = require('assert');
const root = path.join(__dirname, '..');
const html = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
const sw = fs.readFileSync(path.join(root, 'sw.js'), 'utf8');
const shell = JSON.parse(sw.match(/const SHELL = (\[[\s\S]*?\]);/)[1].replace(/'/g, '"').replace(/,\s*\]/, ']'));
const used = [...html.matchAll(/(?:src|href)="((?:src|assets)\/[^"]+|manifest\.webmanifest)"/g)].map(m => m[1]);
const missing = used.filter(u => !shell.includes(u));
assert.deepStrictEqual(missing, [], `add these to SHELL in sw.js: ${missing.join(', ')}`);
for (const f of shell.filter(f => f !== './')) assert.ok(fs.existsSync(path.join(root, f)), `sw.js lists a file that does not exist: ${f}`);
console.log(`ok all ${used.length} files the page loads are cached for offline use`);
