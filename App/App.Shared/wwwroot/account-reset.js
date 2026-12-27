// Tokens are in fragments, never in HTTP requests or browser storage.
(() => {
    const currentPath = () => location.pathname.replace(/\/$/, "");
    const readFragment = path => {
        if (!currentPath().endsWith(path)) return null;
        if (!location.hash) return null;
        const value = new URLSearchParams(location.hash.slice(1)).get("token");
        history.replaceState(history.state, "", location.pathname + location.search);
        return value && /^[a-fA-F0-9]{64}$/.test(value) ? value : null;
    };
    function createReader(path) {
        let initialToken = readFragment(path);
        return { takeToken() {
            const token = readFragment(path) || initialToken;
            initialToken = null;
            return token;
        } };
    }
    window.clickgestReset = createReader("/account/reset");
    window.clickgestInvitation = createReader("/invitations/accept");
})();
