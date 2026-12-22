// The local server (tools/serve.js): pages, byte ranges for video, and requests that must not stop it.
const assert = require('assert'), fs = require('fs'), http = require('http'), path = require('path');
const { spawn } = require('child_process');
const root = path.resolve(__dirname, '..'), serve = path.join(root, 'tools/serve.js');
const port = 20000 + process.pid % 20000, size = fs.statSync(path.join(root, 'index.html')).size;

const get = (url, headers = {}) => new Promise((res, rej) => http.get({ host: '127.0.0.1', port, path: url, headers }, r => {
  let n = 0; r.on('data', d => { n += d.length; }).on('end', () => res({ code: r.statusCode, n, range: r.headers['content-range'] }));
}).on('error', rej));
const start = () => { const p = spawn(process.execPath, [serve, String(port)]); p.out = ''; p.stdout.on('data', d => { p.out += d; }); p.stderr.on('data', d => { p.out += d; }); return p; };

(async () => {
  const srv = start();
  try {
    await new Promise((res, rej) => { srv.stdout.once('data', res); srv.once('exit', () => rej(new Error(srv.out))); });
    assert.deepStrictEqual(await get('/'), { code: 200, n: size, range: undefined });
    assert.strictEqual((await get('/src/app.js')).code, 200);
    assert.strictEqual((await get('/nothing-here')).code, 404);
    assert.strictEqual((await get('/..%2f..%2fetc%2fpasswd')).code, 404);
    assert.deepStrictEqual(await get('/', { range: 'bytes=0-9' }), { code: 206, n: 10, range: `bytes 0-9/${size}` });
    assert.deepStrictEqual(await get('/', { range: 'bytes=-5' }), { code: 206, n: 5, range: `bytes ${size - 5}-${size - 1}/${size}` });
    assert.strictEqual((await get('/', { range: `bytes=0-${size * 2}` })).n, size);          // past the end: up to the end
    assert.deepStrictEqual(await get('/', { range: `bytes=${size}-` }), { code: 416, n: 0, range: `bytes */${size}` });
    assert.strictEqual((await get('/%')).code, 400);
    assert.strictEqual((await get('/')).code, 200);                                          // still running after all of that
    const second = start();
    assert.strictEqual(await new Promise(res => second.once('close', res)), 1);
    assert.match(second.out, /is in use/);
    console.log('ok  the local server');
  } finally { srv.kill(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
