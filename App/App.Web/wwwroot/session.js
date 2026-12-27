// The browser receives a one-time grant, never access or refresh tokens.
window.clickgestSession = {
    async establish(grant) {
        const response = await fetch('/session/establish', {
            method: 'POST',
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { 'Content-Type': 'application/json', 'X-ClickGest-Session': '1' },
            body: JSON.stringify({ grant })
        });
        return response.status === 204;
    }
};
