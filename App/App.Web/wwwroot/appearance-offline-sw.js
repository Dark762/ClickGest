// Cache only public appearance assets. Never cache API responses, credentials or private HTML.
const CACHE = 'clickgest-public-appearance-v2';
const ASSETS = ['/offline.html', '/_content/App.Shared/appearance.js', '/_content/App.Shared/app.css', '/_content/App.Shared/fonts/InterVariable.woff2'];
self.addEventListener('install', event => event.waitUntil(caches.open(CACHE).then(cache => cache.addAll(ASSETS)).then(() => self.skipWaiting())));
self.addEventListener('activate', event => event.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith('clickgest-public-appearance-') && k !== CACHE).map(k => caches.delete(k)))).then(() => self.clients.claim())));
self.addEventListener('fetch', event => {
    const { request } = event; const url = new URL(request.url);
    if (request.method !== 'GET' || url.origin !== self.location.origin) return;
    if (request.mode === 'navigate') {
        event.respondWith(fetch(request).catch(() => caches.open(CACHE).then(cache => cache.match('/offline.html'))));
    } else if (ASSETS.includes(url.pathname)) {
        event.respondWith(fetch(request).catch(() => caches.open(CACHE).then(cache => cache.match(url.pathname))));
    }
});
