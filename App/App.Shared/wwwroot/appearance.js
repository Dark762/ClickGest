(() => {
    const media = matchMedia('(prefers-color-scheme: dark)');
    const valid = mode => ['light', 'dark', 'system'].includes(mode);
    const memory = new Map();
    let dbPromise, scope = 'web:guest', state = { mode: 'system', pending: false, stamp: '' };
    let chain = Promise.resolve();
    function queue(action) { const result = chain.then(action); chain = result.catch(() => {}); return result; }
    function db() {
        return dbPromise ??= new Promise((resolve, reject) => {
            if (!globalThis.indexedDB) { reject(new Error('IndexedDB unavailable')); return; }
            const request = indexedDB.open('clickgest-appearance-v1', 1);
            request.onupgradeneeded = () => request.result.createObjectStore('appearance');
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
            request.onblocked = () => reject(new Error('IndexedDB blocked'));
        });
    }
    async function read(key) {
        try {
            const database = await db();
            const value = await new Promise((resolve, reject) => {
                const request = database.transaction('appearance').objectStore('appearance').get(key);
                request.onsuccess = () => resolve(request.result);
                request.onerror = () => reject(request.error);
            });
            return value && valid(value.mode) ? value : memory.get(key);
        } catch { return memory.get(key); }
    }
    async function write(key, value) {
        memory.set(key, value);
        try {
            const database = await db();
            await new Promise((resolve, reject) => {
                const tx = database.transaction('appearance', 'readwrite');
                tx.objectStore('appearance').put(value, key);
                tx.oncomplete = resolve; tx.onerror = () => reject(tx.error); tx.onabort = () => reject(tx.error);
            });
        } catch { /* Memory-only fallback when device storage is disabled. */ }
    }
    function paint() {
        document.documentElement.dataset.cgTheme = state.mode === 'system' ? (media.matches ? 'dark' : 'light') : state.mode;
        document.querySelectorAll('[data-cg-mode]').forEach(el => { el.value = state.mode; });
        document.querySelectorAll('[data-cg-theme-option]').forEach(el => el.setAttribute('aria-pressed', String(el.dataset.cgThemeOption === state.mode)));
    }
    async function activate(key) {
        if (scope !== key || !memory.has(key)) {
            scope = key;
            const guest = key.split(':')[0] + ':guest';
            state = await read(key) || { mode: (await read(guest))?.mode || 'system', pending: false, stamp: '' };
            memory.set(key, state);
        }
        paint(); return { ...state };
    }
    globalThis.clickgestAppearance = {
        // Informational hints only; no raw UA, fingerprint or location is transmitted.
        device: () => {
            const ua = navigator.userAgent || '';
            const os = /Android/i.test(ua) ? 'Android' : /iPhone|iPad|iPod/i.test(ua) || (/Macintosh/i.test(ua) && navigator.maxTouchPoints > 1) ? 'iOS' :
                /Windows/i.test(ua) ? 'Windows' : /Macintosh|Mac OS/i.test(ua) ? 'macOS' : /Linux/i.test(ua) ? 'Linux' : null;
            const browser = /Edg(?:A|iOS)?\//i.test(ua) ? 'Edge' : /OPR\/|Opera/i.test(ua) ? 'Opera' :
                /Firefox\/|FxiOS\//i.test(ua) ? 'Firefox' : /Chrome\/|CriOS\//i.test(ua) ? 'Chrome' : /Safari\//i.test(ua) ? 'Safari' : null;
            return { os, browser };
        },
        activate: key => queue(() => activate(key)),
        snapshot: key => queue(async () => { if (scope !== key) await activate(key); paint(); return { ...state, dark: document.documentElement.dataset.cgTheme === 'dark' }; }),
        accept: (key, stamp, mode) => queue(async () => {
            if (scope !== key || state.stamp !== stamp || !valid(mode)) return;
            state = { mode, pending: false, stamp }; await write(key, state); await write(key.split(':')[0] + ':guest', {mode, pending:false, stamp:''}); paint();
        })
    };
    function choose(mode) {
        if (!valid(mode)) return;
        queue(async () => {
            state = { mode, pending: !scope.endsWith(':guest'), stamp: globalThis.crypto?.randomUUID?.() || String(Date.now()) + Math.random() };
            paint(); await write(scope, state);
            if (!scope.endsWith(':guest')) await write(scope.split(':')[0] + ':guest', {mode, pending:false, stamp:''});
        });
    }
    document.addEventListener('change', event => {
        if (event.target.matches('[data-cg-mode]')) choose(event.target.value);
    });
    document.addEventListener('click', event => {
        const option = event.target.closest('[data-cg-theme-option]');
        if (option) choose(option.dataset.cgThemeOption);
    });
    const connection = () => {
        document.documentElement.dataset.cgNetwork = navigator.onLine ? 'online' : 'offline';
    };
    addEventListener('online', connection); addEventListener('offline', connection);
    media.addEventListener('change', paint);
    connection(); paint();
    queue(() => activate('web:guest'));
})();
