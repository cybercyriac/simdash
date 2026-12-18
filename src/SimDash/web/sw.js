// Service worker mínimo: hace la web instalable y deja abrir la app aunque el PC esté apagado
// (enseñará «Sin conexión con el PC»). Siempre intenta la red primero para coger versiones nuevas.
const CACHE = 'simdash-v4';
const SHELL = ['./', 'index.html', 'app.css', 'app.js', 'i18n.js', 'botonera.js', 'drift.js', 'manifest.webmanifest', 'icons/icon.svg', 'icons/icon-192.png',
  'lang/en.json', 'lang/es.json', 'lang/de.json', 'lang/fr.json',
  'fonts/sofia-sans-extra-condensed.woff2', 'fonts/barlow-condensed-500.woff2', 'fonts/barlow-condensed-600.woff2', 'fonts/barlow-condensed-700.woff2'];

self.addEventListener('install', (e) => {
  e.waitUntil(caches.open(CACHE).then((c) => c.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (e) => {
  e.waitUntil(caches.keys().then((keys) => Promise.all(keys.filter((k) => k !== CACHE).map((k) => caches.delete(k))))
    .then(() => self.clients.claim()));
});

self.addEventListener('fetch', (e) => {
  const url = new URL(e.request.url);
  if (e.request.method !== 'GET' || url.origin !== location.origin || url.pathname.startsWith('/api/') || url.pathname === '/ws') return;
  e.respondWith(
    fetch(e.request)
      .then((res) => {
        if (res.ok) { const copy = res.clone(); caches.open(CACHE).then((c) => c.put(e.request, copy)); }
        return res;
      })
      .catch(() => caches.match(e.request).then((r) => r || caches.match('index.html'))),
  );
});
