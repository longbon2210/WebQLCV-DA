// Service Worker cơ bản giúp TaskFlow cài được lên màn hình chính điện thoại (PWA)
// và lưu đệm các tài nguyên tĩnh để mở trang mượt mà hơn.
const CACHE_NAME = 'taskflow-static-v2';
const PRECACHE_URLS = [
    '/css/site.css',
    '/js/site.js',
    '/icons/icon.svg'
];

self.addEventListener('install', event => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(cache => cache.addAll(PRECACHE_URLS))
            .then(() => self.skipWaiting())
    );
});

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys().then(keys =>
            Promise.all(keys.filter(k => k !== CACHE_NAME).map(k => caches.delete(k)))
        ).then(() => self.clients.claim())
    );
});

self.addEventListener('fetch', event => {
    const req = event.request;
    if (req.method !== 'GET') return;

    const url = new URL(req.url);
    // Chỉ cache file tĩnh nội bộ (.css, .js, .svg, .woff2), không cache HTML có dữ liệu đăng nhập
    if (url.origin === self.location.origin && /\.(css|js|svg|png|ico|woff2)$/i.test(url.pathname)) {
        event.respondWith(
            caches.match(req).then(cached => {
                const fetched = fetch(req).then(networkRes => {
                    if (networkRes && networkRes.status === 200) {
                        const clone = networkRes.clone();
                        caches.open(CACHE_NAME).then(c => c.put(req, clone));
                    }
                    return networkRes;
                }).catch(() => cached);
                return cached || fetched;
            })
        );
    }
});
