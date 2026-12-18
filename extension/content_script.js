/**
 * Nexus Browser Bridge — script de contenu : réveil du service worker au chargement d'une page, et date du dernier
 * geste de l'utilisateur dans l'onglet.
 *
 * Il ne reçoit aucun message et n'ajoute rien au document : une page ne voit aucune trace de NexusBrowser (le point du
 * clic et le logo de travail ne sont plus dessinés dans les pages). Ses écouteurs de gestes (monde isolé, passifs,
 * invisibles de la page) n'envoient que « l'utilisateur vient de toucher cet onglet », au plus toutes les 5 s, sans
 * rien de la page : un agent ne reprend pas l'onglet dans lequel l'utilisateur travaille.
 */
try {
    if (typeof chrome !== "undefined" && chrome.runtime?.sendMessage) {
        if (window === window.top) {
            chrome.runtime.sendMessage({ target: "background", ping: true }, () => {
                void chrome.runtime.lastError; // lu exprès : service worker endormi ou rechargé, rien à signaler dans la page
            });
        }
        let lastInput = 0;
        const noteInput = (event) => {
            if (!event.isTrusted) return;
            const now = Date.now();
            if (now - lastInput < 5000) return;
            lastInput = now;
            try {
                chrome.runtime.sendMessage({ target: "background", userInput: true }, () => { void chrome.runtime.lastError; });
            } catch (_) { /* extension rechargée : script orphelin */ }
        };
        for (const type of ["pointerdown", "keydown", "wheel", "mousemove", "touchstart"]) {
            window.addEventListener(type, noteInput, { capture: true, passive: true });
        }
    }
} catch (_) {
    // Contexte de l'extension invalidé (extension rechargée ou mise à jour) : script orphelin, il n'a plus rien à réveiller.
    // Aucune trace dans la console de la page (voir ci-dessus).
}
