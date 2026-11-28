// Offline support. The app's own files are fetched from the network first (so a new deploy shows
// up straight away) and kept in a cache that answers when there is no connection. Fonts and the
// libraries loaded on first use (JSZip, Mediabunny) are cached the first time they are fetched.
const CACHE = 'cueline-v2';
const SHELL = [
  './', 'index.html', 'manifest.webmanifest',
  'src/styles.css', 'src/welcome.css',
  'src/parse.js', 'src/recorder.js', 'src/store.js', 'src/merge.js', 'src/comp.js', 'src/timeline.js', 'src/pace.js', 'src/select.js',
  'src/prompt.js', 'src/example.js', 'src/app.js', 'src/profile.js', 'src/welcome.js', 'src/tour.js',
  'assets/naman-avatar.webp', 'assets/icon-192.png', 'assets/icon-512.png', 'assets/apple-touch-icon.png',
];
const CDN = ['fonts.googleapis.com', 'fonts.gstatic.com', 'cdn.jsdelivr.net', 'cdnjs.cloudflare.com'];

self.addEventListener('install', e => {
  e.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', e => {
  e.waitUntil(caches.keys()
    .then(keys => Promise.all(keys.filter(k => k.startsWith('cueline-') && k !== CACHE).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});

self.addEventListener('fetch', e => {
  const req = e.request;
  if (req.method !== 'GET' || req.headers.has('range')) return;
  const url = new URL(req.url);

  if (url.origin === location.origin) {
    // network first, cache as a fallback; a page load offline falls back to the app itself
    e.respondWith(fetch(req).then(res => {
      if (res.ok) { const copy = res.clone(); caches.open(CACHE).then(c => c.put(req, copy)); }
      return res;
    }).catch(async () => (await caches.match(req, { ignoreSearch: true }))
      || (req.mode === 'navigate' ? caches.match('index.html') : Response.error())));
    return;
  }

  if (CDN.includes(url.hostname)) {
    // versioned files that never change: cache first
    e.respondWith(caches.match(req).then(hit => hit || fetch(req).then(res => {
      if (res.ok || res.type === 'opaque') { const copy = res.clone(); caches.open(CACHE).then(c => c.put(req, copy)); }
      return res;
    })));
  }
});
