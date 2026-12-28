// Ephemeral, tab-local, read-only view. No storage, cookies, fetch caching or authorization tokens.
(() => {
    const dialog = document.getElementById('cg-offline-catalog-dialog');
    const message = document.getElementById('cg-offline-catalog-message');
    const rows = document.getElementById('cg-offline-catalog-rows');
    const retry = document.getElementById('cg-offline-catalog-retry');
    if (!dialog || !message || !rows || !retry) return;
    let snapshot = null, expiryTimer;
    const matches = key => location.pathname === '/catalog' &&
        document.querySelector('[data-cg-offline-catalog]')?.dataset.cgOfflineCatalog === key;
    const valid = () => snapshot && matches(snapshot.key) &&
        performance.now() < snapshot.monoEnd && Date.now() < snapshot.wallEnd &&
        document.visibilityState === 'visible';
    const clear = key => {
        if (key && snapshot?.key !== key) return;
        snapshot = null; clearTimeout(expiryTimer); rows.replaceChildren();
        if (dialog.open) message.textContent = 'La consulta temporal ya no está disponible. Conecta para verificar tu acceso.';
    };
    function show() {
        if (!matches(snapshot?.key) || navigator.onLine) return;
        rows.replaceChildren();
        if (valid()) {
            message.textContent = 'Última página de productos · solo lectura · los datos pueden haber cambiado. La consulta temporal caduca en unos minutos.';
            const table = document.createElement('table');
            const head = table.createTHead().insertRow();
            for (const title of ['Producto','SKU','Categoría','Unidad','Precio sin impuestos','Impuesto','Estado']) {
                const th = document.createElement('th'); th.textContent = title; head.append(th);
            }
            const body = table.createTBody();
            for (const product of snapshot.products) {
                const row = body.insertRow();
                for (const value of [product.name,product.sku,product.categoryName,product.unit,product.price,product.tax,product.isActive?'Activo':'Archivado'])
                    row.insertCell().textContent = value ?? '—';
            }
            rows.append(table);
        } else message.textContent = 'No hay una consulta temporal autorizada. Recupera la conexión.';
        if (!dialog.open) dialog.showModal();
    }
    globalThis.clickgestOfflineCatalog = {
        remember(key, milliseconds, products) {
            clear();
            if (!navigator.onLine || !Number.isFinite(milliseconds) || milliseconds <= 0 ||
                !Array.isArray(products) || products.length > 25) return;
            const duration = Math.min(milliseconds, 300000);
            snapshot = {key, products, seen:matches(key), monoEnd:performance.now()+duration, wallEnd:Date.now()+duration};
            expiryTimer = setTimeout(() => clear(), duration);
        },
        clear
    };
    addEventListener('offline', show);
    addEventListener('online', () => { const wasOpen=dialog.open; clear(); if (wasOpen) location.reload(); });
    addEventListener('pagehide', () => clear());
    addEventListener('popstate', () => clear());
    document.addEventListener('visibilitychange', () => { if (document.visibilityState !== 'visible') clear(); });
    dialog.addEventListener('cancel', event => event.preventDefault());
    retry.addEventListener('click', () => { if(navigator.onLine){clear();location.reload();} });
    // The marker disappears when Blazor navigates away or disposes the authorized component.
    new MutationObserver(() => {
        if (!snapshot) return;
        if (matches(snapshot.key)) snapshot.seen=true;
        else if(snapshot.seen || location.pathname !== '/catalog') clear();
    })
        .observe(document.body,{childList:true,subtree:true});
})();
