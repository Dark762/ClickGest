/* Durable ciphertext only. The v2 database prevents older tabs from writing
   legacy keys after upgrade. Migrate each legacy record in the same transaction. */
window.cgOperationJournal = (() => {
    const open = () => new Promise((resolve, reject) => {
        const request = indexedDB.open('clickgest-operation-journal', 2);
        let blocked = false;
        request.onupgradeneeded = () => {
            if (!request.result.objectStoreNames.contains('pending'))
                request.result.createObjectStore('pending');
        };
        request.onsuccess = () => {
            const db = request.result;
            db.onversionchange = () => db.close();
            if (blocked) db.close(); else resolve(db);
        };
        request.onerror = () => reject(request.error);
        request.onblocked = () => { blocked = true; reject(new Error('Cierra otras pestañas de ClickGest y vuelve a intentarlo.')); };
    });
    async function keyFor(scope) {
        const bytes = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(scope));
        return 'v2:' + Array.from(new Uint8Array(bytes), x => x.toString(16).padStart(2, '0')).join('');
    }
    async function run(scope, action) {
        const key = await keyFor(scope);
        const db = await open();
        try {
            return await new Promise((resolve, reject) => {
                const tx = db.transaction('pending', 'readwrite');
                const store = tx.objectStore('pending');
                let value;
                tx.oncomplete = () => resolve(value);
                tx.onabort = () => reject(tx.error || new Error('Operación local interrumpida'));
                tx.onerror = () => reject(tx.error);
                const request = store.get(key);
                request.onsuccess = () => {
                    const legacy = store.get(scope);
                    legacy.onsuccess = () => {
                        try {
                            const current = request.result, previous = legacy.result;
                            if (current && previous) throw new Error('Existen dos registros locales. No se puede confirmar la operación.');
                            if (previous) { store.add(previous, key); store.delete(scope); }
                            value = action(store, current || previous, key);
                        } catch (e) { tx.abort(); reject(e); }
                    };
                };
            });
        } finally { db.close(); }
    }
    return {
        read: scope => run(scope, (_, old) => old ? {id: old.id, length: old.ciphertext.length} : null),
        readChunk: (scope, id, offset) => run(scope, (_, old) => old?.id === id ? old.ciphertext.slice(offset, offset + 8192) : null),
        add: (scope, id, ciphertext) => run(scope, (store, old, key) => {
            if (old) return old.id === id;
            store.add({id, ciphertext}, key);
            return true;
        }),
        remove: (scope, id) => run(scope, (store, old, key) => {
            if (old?.id === id) store.delete(key);
            return true;
        })
    };
})();
