// The token lives in the URL fragment (not the HTTP request) and is kept only in memory.
(() => {
    function readFragment() {
        if (!location.pathname.replace(/\/$/, "").endsWith("/account/reset")) return null;
        const hash = location.hash;
        if (!hash) return null;
        const value = new URLSearchParams(hash.slice(1)).get("token");
        history.replaceState(history.state, "", location.pathname + location.search);
        return value && /^[a-fA-F0-9]{64}$/.test(value) ? value : null;
    }

    let initialToken = readFragment();
    window.clickgestReset = {
        takeToken() {
            const token = readFragment() || initialToken;
            initialToken = null;
            return token;
        }
    };
})();
