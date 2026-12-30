/* Durable ciphertext only. Transactions serialize competing browser tabs. */
window.cgOperationJournal = (() => {
    const open = () => new Promise((resolve, reject) => {
        const request = indexedDB.open('clickgest-operation-journal', 1);
        request.onupgradeneeded = () => request.result.createObjectStore('pending');
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
        request.onblocked = () => reject(new Error('Almacenamiento ocupado'));
    });
    async function run(scope, mode, action) {
        const db = await open();
        try {
            return await new Promise((resolve, reject) => {
                const tx = db.transaction('pending', mode);
                const store = tx.objectStore('pending');
                let value;
                tx.oncomplete = () => resolve(value);
                tx.onabort = () => reject(tx.error || new Error('Operación local interrumpida'));
                tx.onerror = () => reject(tx.error);
                const request = store.get(scope);
                request.onsuccess = () => {
                    try { value = action(store, request.result); }
                    catch (e) { tx.abort(); reject(e); }
                };
            });
        } finally { db.close(); }
    }
    return {
        read: scope => run(scope, 'readonly', (_, old) => old ? {id: old.id, length: old.ciphertext.length} : null),
        readChunk: (scope, id, offset) => run(scope, 'readonly', (_, old) => old?.id === id ? old.ciphertext.slice(offset, offset + 8192) : null),
        add: (scope, id, ciphertext) => run(scope, 'readwrite', (store, old) => {
            if (old) return old.id === id;
            store.add({id, ciphertext}, scope);
            return true;
        }),
        remove: (scope, id) => run(scope, 'readwrite', (store, old) => {
            if (old?.id === id) store.delete(scope);
            return true;
        })
    };
})();
