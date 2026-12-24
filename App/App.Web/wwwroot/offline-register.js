if ('serviceWorker' in navigator) {
    addEventListener('load', () => navigator.serviceWorker.register('/appearance-offline-sw.js').catch(() => {}));
}
