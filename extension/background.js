/**
 * Nexus Browser Bridge - Background Service Worker (Manifest V3)
 * Full automation engine with Chrome DevTools Protocol, AXTree, DOM, PDF Export & visual feedback.
 */

// Moteur de localisation par rôle et libellé (agyLocatorKit), partagé avec les scripts de page.
if (typeof importScripts === "function") importScripts("locator_kit.js");
// Exports de contenu (agyExportKit) : Markdown de la page, Google Docs/Sheets/Slides, transcriptions YouTube.
if (typeof importScripts === "function") importScripts("export_kit.js");

/**
 * Expected failure set aside by the service worker (tab closed meanwhile, debugger detached, optional Chrome API
 * absent, page gone): the command goes on without it. Traced at debug level (DevTools, "Verbose" level) so a real
 * problem stays visible when looking for it, never shown to the agent. Code serialized into pages cannot call it:
 * its catch blocks say why the failure is harmless instead.
 * Also kept in a bounded ring (the last SWALLOWED_KEPT, a repeat counted on the previous entry) that the next
 * keepalive brings to the engine, which writes it to bridge.log: where, error type and a cleaned message only.
 */
const SWALLOWED_KEPT = 200;
let swallowedRing = [];
let swallowedSeq = 0;
let swallowedSentSeq = 0;

/** Error text safe for a log: first line, no address, path, e-mail, quoted text (page text, a value) or long token. */
function cleanLogText(text, max) {
    let t = String(text ?? "").trim().split(/\r?\n/)[0];
    // Erreur brute du protocole de Chrome ({"code":-32000,"message":"…"}) : ses guillemets de JSON effaçaient tout
    // (« {…:-32000,…:… } », 300 lignes illisibles) ; lue comme « CDP -32000: message », message nettoyé comme le reste.
    const cdp = /^\{"code":(-?\d+),"message":"((?:[^"\\]|\\.)*)"(?:,"data":"(?:[^"\\]|\\.)*")?\}$/.exec(t);
    if (cdp) {
        let message = cdp[2];
        try { message = JSON.parse(`"${cdp[2]}"`); } catch (_) { /* échappement invalide : texte brut gardé, nettoyé ci-dessous */ }
        t = `CDP ${cdp[1]}: ${message}`;
    }
    t = t.replace(/\b[a-z][a-z0-9+.\-]{1,15}:\/\/[^\s"'<>]*|\bwww\.[^\s"'<>]+/gi, "<url>")
        .replace(/\b[a-z]:[\\/][^\s"'<>]*|\\\\[^\s"'<>]+/gi, "<path>")
        .replace(/[^\s@'"]+@[^\s@'"]+\.[a-z]{2,}/gi, "<email>")
        .replace(/"[^"]*"|(?<![\p{L}\p{N}])'[^']*'(?![\p{L}\p{N}])|`[^`]*`|“[^”]*”|‘[^’]*’|«[^»]*»/gu, "…")
        .replace(/(?:["`“‘«]|(?<![\p{L}\p{N}])').*$/u, "…")
        .replace(/[A-Za-z0-9_\-+/=]{24,}/g, "…")
        .replace(/\s+/g, " ").trim();
    return t.length > max ? t.slice(0, max) + "…" : t;
}

function swallowed(where, error) {
    console.debug(`[NexusBrowser] ${where}: ${error?.message || error}`);
    try {
        const type = typeof error?.name === "string" && /^[A-Za-z][A-Za-z0-9_]{0,39}$/.test(error.name) ? error.name : null;
        const entry = { where: cleanLogText(where, 80), type, error: cleanLogText(error?.message ?? error, 160) };
        const last = swallowedRing[swallowedRing.length - 1];
        if (last && last.seq > swallowedSentSeq && last.where === entry.where && last.type === entry.type && last.error === entry.error) {
            last.count++;
            last.at = Date.now();
            return;
        }
        swallowedRing.push({ seq: ++swallowedSeq, at: Date.now(), count: 1, ...entry });
        if (swallowedRing.length > SWALLOWED_KEPT) swallowedRing.splice(0, swallowedRing.length - SWALLOWED_KEPT);
    } catch (_) { /* the trace itself must never throw from a catch block */ }
}

/** The keepalive sent to the bridge, with the failures set aside since the last one (then counted as sent). */
function keepaliveMessage() {
    const message = { event: "keepalive", timestamp: Date.now(), version: chrome.runtime?.getManifest?.()?.version || null };
    const fresh = swallowedRing.filter((e) => e.seq > swallowedSentSeq);
    if (fresh.length) {
        message.swallowed = fresh.map(({ at, where, type, error, count }) => ({ at, where, type, error, count }));
        swallowedSentSeq = fresh[fresh.length - 1].seq;
    }
    return message;
}

// Fonctions du code RÉELLEMENT chargé, annoncées par ping : la validation réelle les compare à cette même liste lue
// dans le fichier du dépôt (mesuré le 15/10 : un rechargement peut garder l'ancien service worker avec le nouveau
// numéro de version). Ajouter ici chaque nouvelle capacité visible.
const AGY_FEATURES = [
    "cdp-mouse", "focus-emulation", "focus-emulation-child-settle", "locator", "trusted-typing", "oopif",
    "network-log", "wait-download", "dialogs", "bridge-auth",
    "content-export", "gsuite-export", "youtube-transcript", "explicit-tab-id", "url-masking",
    "tab-ownership", "cdp-allowlist", "isolated-world", "body-masking", "cookie-names-only", "stop-cancel",
    "network-record", "page-coordinates-capture", "busy-indicator",
    "orphan-tabs", "cdp-page-world", "local-cookie-values", "body-masking-allowlist",
    "sensitive-field-masking", "cdp-reload-no-script", "ax-value-masking", "capture-screencast",
    "capture-field-masking", "console-masking", "capture-screencast-ack", "cdp-mark-world", "ax-full-tree",
    "history-navigation-cdp", "full-page-capture", "opener-tabs-webnav",
    "installer-reload", "tab-list-redaction", "download-ownership", "gmail-counter", "wait-load-navigation",
    "map-field-labels", "bridge-pairing", "scroll-panel", "bridge-watch", "reload-drain",
    "page-errors", "set-aside-log", "eval-repl", "pending-dialog"
];

let attachedDebuggers = new Set();
let tabConsoleLogs = new Map();
// tabId -> Map(requestId -> { type, url, at, activity }) : requêtes réseau en cours depuis l'attachement CDP (remis à
// zéro à chaque navigation) ; activity : dernier signe reçu (envoi, réponse, données).
let tabInFlightRequests = new Map();
// Chrome has downloaded this update. Keep serving current sessions until the installer proves the bridge is idle.
let pendingExtensionUpdate = null;
chrome.runtime?.onUpdateAvailable?.addListener(details => { pendingExtensionUpdate = details.version || null; });
// Aucun « onglet courant » ici : trois agents (Antigravity, Claude, Codex) partagent ce Chrome. Chaque commande de page
// porte son tab_id, et l'extension vérifie que cet onglet appartient au client qui la demande (voir « Propriété »).
// Débogueur détaché après cette inactivité (bandeau « en cours de débogage » retiré, onglet rendu à Julien).
const DEBUGGER_IDLE_MS = 30000;
const NAVIGATION_SETTLE_MS = 15000;  // navigate et reload rendent la page chargée (délai du pont : 20 s)
const debuggerIdleTimers = new Map();
// tabId -> boîte de dialogue JavaScript ouverte ({type, message, ...}) : jamais acceptée d'office.
const pendingDialogs = new Map();
const dialogWaiters = new Map();
// windowId -> {current, previous, at} : onglet actif de chaque fenêtre et celui d'avant. Chrome active l'onglet d'une
// boîte beforeunload (mesuré le 26/10) : l'onglet de l'utilisateur d'avant lui est rendu, la boîte reste ouverte.
const activeTabs = new Map();
const DIALOG_ACTIVATION_MS = 3000;
// tabId -> commandes en cours sur CET onglet : seul ce compteur retient le détachement de son débogueur.
const tabCommandsInFlight = new Map();
// tabId -> échéance (ms) de l'enregistrement réseau demandé (browser_network_record) : débogueur gardé jusque-là.
const networkRecording = new Map();
const NETWORK_RECORD_MAX_S = 600;
// Rechargement demandé par l'installeur (fonction « reload-drain ») : l'admission des commandes est fermée, les
// commandes en cours finissent (délai borné), puis chrome.runtime.reload(). La propriété des onglets, gardée dans
// chrome.storage.local, survit au rechargement : les agents retrouvent leurs onglets. Une commande arrivée pendant ce
// temps est refusée tout de suite (« nothing was done » : retry_safe, outcome « not_done »), jamais laissée sans réponse.
let reloadDraining = false;
let commandsRunning = 0;  // commandes admises et pas encore terminées (le rechargement lui-même exclu)
const idleWaiters = new Set();
const RELOAD_DRAIN_DEFAULT_S = 20;
const RELOAD_DRAIN_MAX_S = 60;
// Admises pendant le rechargement : contrôle de vie, battements, liste des onglets, arrêt d'urgence (rien ne touche une page).
const RELOAD_ADMITTED_ACTIONS = new Set(["ping", "heartbeat", "list_tabs", "emergency_stop"]);
const RELOADING_MESSAGE = "The NexusBrowser extension is reloading for an update: nothing was done. Retry in a few " +
    "seconds; your tabs are kept.";

// -----------------------------------------------------------------------------
// Propriété des onglets : chaque client du pont (agent + identifiant de session, posés par le pont dans le canal
// signé) possède les onglets qu'il a ouverts. Toute commande de page sur un autre onglet (Julien, autre agent, autre
// session du même agent) est refusée. Gardée dans chrome.storage.local : elle survit au redémarrage du service
// worker ET au rechargement ou à la mise à jour de l'extension (chrome.storage.session est alors effacé : les onglets
// des agents redevenaient ceux de Julien). Au démarrage de Chrome (runtime.onStartup), les numéros d'onglets repartent
// de zéro : la table est vidée, jamais un onglet neuf de Julien attribué par erreur à un agent. Au chargement, les
// onglets qui n'existent plus sont oubliés.
//
// Arrêt d'urgence, dates de vie des sessions et téléchargements attribués suivent la même table : un rechargement ne
// lève jamais un arrêt demandé par Julien, et une session vivante reste protégée contre une autre session de son agent.
//
// Sessions vivantes : chaque commande (et le battement « heartbeat » des serveurs MCP) date le dernier signe de vie
// de son client. Une session MORTE (silence de plus de SESSION_DEAD_MS, ou processus disparu, signalé par le pont dans
// « gone ») laisse des onglets ORPHELINS : un client du MÊME agent peut les reprendre (adopt_tab sans userAsked),
// les fermer ou les rendre. Une session vivante reste protégée, même contre une autre session de son agent.
// -----------------------------------------------------------------------------
const OWNERS_KEY = "nexusBrowserTabOwners";
const STOP_KEY = "nexusBrowserStopUntil";
const SEEN_KEY = "nexusBrowserClientSeen";
const DOWNLOADS_KEY = "nexusBrowserDownloadOwners";
const QUIET_KEY = "nexusBrowserQuietTabs";  // chrome.storage.session
// Seul client admis à recharger l'extension : l'installeur (NexusBrowser.exe --refresh-extension, lancé par install.ps1).
const INSTALLER_AGENT = "Installer";
const DOWNLOAD_OWNERS_MAX = 200;  // téléchargements attribués gardés en mémoire (les plus anciens oubliés)
// Silence au-delà duquel une session est morte : 1,618 x 60 s (battement des serveurs MCP : 60 / 1,618 s).
const SESSION_DEAD_MS = Math.round(1.618 * 60000);
const SEEN_SAVE_MS = 15000;  // date de vie écrite au plus toutes les 15 s par session (pas une écriture par commande)
const tabOwners = new Map();  // tabId -> { agent, client, adopted, since, available?, ended?, edited? } (voir offerTabs)
const quietTabs = new Set();  // onglets chargés comme visibles, ni vus ni touchés depuis (applySound)
const clientSeen = new Map();  // clientKey -> dernier signe de vie (ms) ; 0 : session morte (processus disparu)
const seenSaved = new Map();  // clientKey -> date de vie déjà écrite dans chrome.storage.local
// downloadId -> { agent, client } : téléchargement attribué par wait_download à un onglet de ce client. Seul ce client
// peut en retirer l'entrée (download_erase) ; jamais un téléchargement de Julien ni d'un autre agent.
const downloadOwners = new Map();
let stoppedUntil = 0;  // échéance (ms) de l'arrêt d'urgence vu par l'extension
let stateChain = Promise.resolve();
let browserStarted = false;  // Chrome vient de démarrer (runtime.onStartup) : table des onglets d'avant à ne pas relire

function validClient(client) {
    return !!(client && typeof client === "object"
        && typeof client.agent === "string" && /^[A-Za-z0-9][A-Za-z0-9 _.-]{0,31}$/.test(client.agent)
        && typeof client.id === "string" && /^[A-Za-z0-9][A-Za-z0-9_.:-]{3,63}$/.test(client.id));
}

function clientKey(client) {
    return `${client.agent}\u0000${client.id}`;
}

function ownedBy(owner, client) {
    return !!(owner && validClient(client) && owner.client === client.id && owner.agent === client.agent);
}

/** Vrai tant que la session qui possède l'onglet donne signe de vie (commande ou battement récent). */
function sessionAlive(owner, now = Date.now()) {
    if (!owner) return false;
    const key = clientKey({ agent: owner.agent, id: owner.client });
    const seen = clientSeen.has(key) ? clientSeen.get(key) : (Number(owner.since) || 0);
    return now - seen <= SESSION_DEAD_MS;
}

/** Onglet orphelin repris par ce client : même agent, autre session, et cette session-là est morte. */
function orphanFor(owner, client) {
    return !!(owner && validClient(client) && owner.agent === client.agent && owner.client !== client.id && !sessionAlive(owner));
}

/** Signe de vie du client qui commande, et sessions de son agent que le pont a vues mourir (processus disparu). */
async function noteClientAlive(client, gone) {
    const now = Date.now();
    const key = clientKey(client);
    // A command or heartbeat already in flight when the daemon closed this session cannot bring it back to life.
    // Session identities are never reused; only a new session can reclaim the orphaned tabs.
    if (clientSeen.get(key) !== 0) clientSeen.set(key, now);
    let save = now - (seenSaved.get(key) || 0) >= SEEN_SAVE_MS;
    for (const id of Array.isArray(gone) ? gone : []) {
        const dead = { agent: client.agent, id };
        if (!validClient(dead) || id === client.id) continue;
        const deadKey = clientKey(dead);
        if (clientSeen.get(deadKey) !== 0) { clientSeen.set(deadKey, 0); save = true; }
    }
    if (save) await saveExtensionState();
}

async function loadExtensionState() {
    try {
        const stored = await chrome.storage.session.get(QUIET_KEY);
        for (const tabId of /** @type {number[]} */ (stored[QUIET_KEY] || [])) quietTabs.add(tabId);
    } catch (error) { swallowed("quiet tabs of the previous worker", error); }
    try {
        const stored = await chrome.storage.local.get([OWNERS_KEY, STOP_KEY, SEEN_KEY, DOWNLOADS_KEY]);
        const owners = stored?.[OWNERS_KEY];
        if (owners && typeof owners === "object" && !browserStarted) {
            for (const [id, owner] of Object.entries(owners)) {
                const tabId = Number(id);
                if (Number.isInteger(tabId) && owner && typeof owner.agent === "string" && typeof owner.client === "string") {
                    tabOwners.set(tabId, owner);
                }
            }
        }
        const storedStop = stored?.[STOP_KEY];
        if (typeof storedStop === "number" && Number.isFinite(storedStop)) stoppedUntil = Math.max(stoppedUntil, storedStop);
        const seen = stored?.[SEEN_KEY];
        if (seen && typeof seen === "object") {
            for (const [key, at] of Object.entries(seen)) {
                if (Number.isFinite(at) && !clientSeen.has(key)) { clientSeen.set(key, at); seenSaved.set(key, at); }
            }
        }
        const downloads = stored?.[DOWNLOADS_KEY];
        if (downloads && typeof downloads === "object") {
            for (const [id, owner] of Object.entries(downloads)) {
                const downloadId = Number(id);
                if (Number.isInteger(downloadId) && owner && typeof owner.agent === "string" && typeof owner.client === "string"
                    && !downloadOwners.has(downloadId)) {
                    downloadOwners.set(downloadId, { agent: owner.agent, client: owner.client });
                }
            }
        }
        // Onglets fermés pendant que le service worker dormait ou que l'extension se rechargeait : propriété oubliée.
        if (tabOwners.size && chrome.tabs?.query) {
            const alive = new Set((await chrome.tabs.query({})).map(t => t.id));
            let changed = false;
            for (const tabId of [...tabOwners.keys()]) {
                if (!alive.has(tabId)) { tabOwners.delete(tabId); changed = true; }
            }
            if (changed) await saveExtensionState();
        }
    } catch (error) {
        console.log("[NexusBrowser] État de session illisible :", error?.message || error);
    }
}

/** Démarrage de Chrome : les numéros d'onglets de la session précédente ne désignent plus les mêmes onglets. */
function forgetPreviousBrowserTabs() {
    // Vidée tout de suite (avant ou après la relecture de la table), puis écrite une fois l'état relu.
    browserStarted = true;
    tabOwners.clear();
    return extensionStateReady.then(() => saveExtensionState()).catch(() => {});
}

function saveExtensionState() {
    // Dates de vie gardées pour les sessions qui possèdent un onglet, ou vues dans l'heure.
    const now = Date.now();
    const owning = new Set([...tabOwners.values()].map(owner => clientKey({ agent: owner.agent, id: owner.client })));
    for (const [key, at] of [...clientSeen.entries()]) {
        if (!owning.has(key) && now - at > 3600000) { clientSeen.delete(key); seenSaved.delete(key); }
    }
    for (const [key, at] of clientSeen.entries()) seenSaved.set(key, at);
    const run = stateChain.then(() => chrome.storage.local.set({
        [OWNERS_KEY]: Object.fromEntries([...tabOwners.entries()].map(([id, owner]) => [String(id), owner])),
        [STOP_KEY]: stoppedUntil,
        [SEEN_KEY]: Object.fromEntries(clientSeen.entries()),
        [DOWNLOADS_KEY]: Object.fromEntries([...downloadOwners.entries()].map(([id, owner]) => [String(id), owner]))
    }));
    stateChain = run.catch(() => {});
    return run;
}

// Propriété relue avant la toute première commande (redémarrage du service worker et rechargement de l'extension compris).
const extensionStateReady = (typeof chrome !== "undefined" && chrome.storage?.local) ? loadExtensionState() : Promise.resolve();

/**
 * previous : propriétaire vu avant une attente (null : aucun). S'il a changé entre-temps, un autre client a pris
 * l'onglet : null, rien n'est écrit (vérification et écriture dans le même pas synchrone).
 */
async function rememberTabOwner(tabId, client, how = "created", extra = {}, previous = undefined) {
    if (!Number.isInteger(tabId) || !validClient(client)) return;
    if (previous !== undefined && (tabOwners.get(tabId) || null) !== previous) return null;
    const owner = { agent: client.agent, client: client.id, adopted: how === "adopted", since: Date.now(), ...(previous?.edited ? { edited: true } : {}), ...extra };
    tabOwners.set(tabId, owner);
    await saveExtensionState();
    return owner;  // l'objet écrit par CET appel, même si la Map a changé pendant la sauvegarde
}

async function forgetTabOwner(tabId) {
    letSound(tabId);
    if (!tabOwners.delete(tabId)) return false;
    await saveExtensionState();
    return true;
}

/** Téléchargement attribué au client (wait_download sur un de ses onglets) : lui seul pourra en retirer l'entrée. */
async function rememberDownloadOwner(downloadId, client) {
    // Déjà attribué (à ce client ou à un autre) : jamais réattribué.
    if (!Number.isInteger(downloadId) || !validClient(client) || downloadOwners.has(downloadId)) return;
    downloadOwners.set(downloadId, { agent: client.agent, client: client.id });
    while (downloadOwners.size > DOWNLOAD_OWNERS_MAX) downloadOwners.delete(downloadOwners.keys().next().value);
    await saveExtensionState();
}

// -----------------------------------------------------------------------------
// Fin de tour d'une conversation (crochets du plugin Claude, transmis par le service dans son battement) : ses onglets
// de Julien deviennent DISPONIBLES, sans lui être retirés. Une autre IA peut alors prendre l'onglet (browser_new_tab sur
// ce site, ou adoption demandée par Julien) ; encore libre, il revient tout seul à sa première commande : ni une tâche en
// plusieurs tours ni un sous-agent au travail ne le perdent. Session finie (ended) : remis aussi à sa place, mais toujours
// repris par sa première commande (l'appli Claude arrête le processus d'une conversation au repos, puis le relance).
// Une page où l'agent a agi (edited) peut porter un brouillon que Julien relit : prise seulement s'il le demande.
// Un onglet ouvert par l'agent n'est jamais concerné.
// -----------------------------------------------------------------------------

/** Onglet occupé : commande en cours (own : celles de l'appelant), envoi de fichier, boîte à laquelle répondre ou enregistrement réseau demandé. */
function tabInUse(tabId, own = 0) {
    return (tabCommandsInFlight.get(tabId) || 0) > own || activeUploads.has(tabId) || pendingDialogs.has(tabId)
        || (networkRecording.get(tabId) || 0) > Date.now();
}

/** Onglet de Julien qu'une AUTRE IA a fini d'utiliser, et que ce client peut prendre. */
function offeredTo(tabId, owner, client, own = 0) {
    // Jamais entre conversations de la même IA : elles ont la même identité, la première reprendrait l'onglet sous l'autre.
    return !!(owner?.available && validClient(client) && owner.agent !== client.agent && !tabInUse(tabId, own));
}

/** Le même, sans que Julien l'ait demandé (browser_new_tab, qui peut y naviguer) : jamais une page où l'agent a agi. */
function freelyOfferedTo(tabId, owner, client) {
    return offeredTo(tabId, owner, client) && !owner.edited;
}

/** Commande qui a pu changer la page d'un onglet de Julien : gardé avec son propriétaire (survit à un rechargement de l'extension). */
function noteEdited(tabId, action, client) {
    const owner = tabOwners.get(tabId);
    if (!owner?.adopted || owner.edited || !ownedBy(owner, client) || !(WRITE_GESTURES.has(action) || SCRIPT_ACTIONS.has(action))) return;
    owner.edited = true;
    saveExtensionState().catch(error => swallowed("edited tab", error));
}

/** Nouvelle page dans l'onglet : plus rien de ce que l'agent y avait saisi. */
function forgetEdited(tabId) {
    const owner = tabOwners.get(tabId);
    if (!owner?.edited) return;
    delete owner.edited;
    saveExtensionState().catch(error => swallowed("edited tab", error));
}

/** Tour (ou session, ended) fini : ses onglets de Julien sont proposés, et remis à leur place dès qu'ils ne sont plus occupés. */
async function offerTabs(client, idle, ended) {
    let changed = false;
    for (const [ids, over] of [[idle, false], [ended, true]]) {
        for (const tabId of Array.isArray(ids) ? ids : []) {
            const owner = tabOwners.get(tabId);
            if (!ownedBy(owner, client) || !owner.adopted || (over ? owner.ended : owner.available)) continue;
            tabOwners.set(tabId, { ...owner, available: true, ...(over ? { ended: true } : {}) });
            changed = true;
        }
    }
    if (changed) await saveExtensionState();
    for (const [tabId, owner] of [...tabOwners.entries()]) {
        if (!owner.ended || tabOwners.get(tabId) !== owner || !ownedBy(owner, client) || tabInUse(tabId)) continue;
        const moving = { ...withoutOffer(owner), ended: true };  // plus à prendre pendant qu'il est remis à sa place
        tabOwners.set(tabId, moving);
        await putBack(tabId, moving);
        if (tabOwners.get(tabId) !== moving) continue;  // repris par une commande entre-temps, ou fermé
        letSound(tabId);
        const { agentGroupId, ...restore } = moving.restore || {};  // remis : plus rien à remettre
        tabOwners.set(tabId, { ...withoutOffer(moving), available: true, ...(moving.restore ? { restore } : {}) });
        await saveExtensionState();
    }
}

function withoutOffer(owner) {
    const { available, ended, ...kept } = owner;
    return kept;
}

/** Commande de l'IA sur son onglet proposé : il n'est plus à prendre (nouvel objet : une prise en cours échoue). */
function keepOfferedTabs(params, client) {
    let changed = false;
    for (const id of [requestedTabId(params), ...(Array.isArray(params.tabIds) ? params.tabIds.map(Number) : [])]) {
        const owner = id === null ? null : tabOwners.get(id);
        if (!(owner?.available || owner?.ended) || !ownedBy(owner, client)) continue;
        tabOwners.set(id, withoutOffer(owner));
        changed = true;
    }
    if (changed) saveExtensionState().catch(error => swallowed("offered tab kept", error));
}

function ownerLabel(owner) {
    return owner ? `${owner.agent}${owner.adopted ? " (adopted)" : ""}` : "User";
}

// -----------------------------------------------------------------------------
// Arrêt d'urgence vu par l'extension (posé par le pont : Ctrl+Alt+Maj+Échap ou fichier ~/.nexus/stop) : toute action est
// refusée jusqu'à l'échéance, et les boucles en cours (frappe touche par touche, glisser, attentes) s'interrompent au
// prochain pas. Les lectures restent permises, comme au pont.
// -----------------------------------------------------------------------------
const STOP_HOLD_MS = 120000;
const stopWaiters = new Set();
// Lectures permises pendant l'arrêt : miroir de ReadOnlyActions (native/BridgeSecurity.cs), aux noms d'action
// reçus par l'extension (vérifié par tests/NexusBrowser.Tests). Un seul nom par action : celui du client, tirets
// remplacés par des soulignés (pont), sans alias à recopier dans chaque liste de garde-fous.
const STOP_ALLOWED_ACTIONS = new Set([
    "ping", "list_tabs", "active_tab", "content", "axtree", "logs", "screenshot", "pdf", "check_handoff",
    "download_status", "wait_load", "wait_network_idle", "interactive_map", "field_state", "vision_inspect", "find",
    "network_requests", "network_response", "wait_download", "export_content", "export_gsuite", "release_tab",
    "network_stop", "emergency_stop", "heartbeat"
]);

function stopActive() {
    return Date.now() < stoppedUntil;
}

function stopMessage() {
    const left = Math.max(0, Math.round((stoppedUntil - Date.now()) / 1000));
    return `Emergency stop requested by the user: no more actions for another ${left} s (running command interrupted). Wait for the user's instructions; do not work around it.`;
}

/** Point de contrôle des boucles et des envois d'entrées : lève une erreur pendant l'arrêt d'urgence. */
function assertNotStopped() {
    if (stopActive()) {
        throw Object.assign(new Error(stopMessage()), { emergencyStop: true });
    }
}

async function emergencyStop({ holdMs = STOP_HOLD_MS, source = "pont" } = {}) {
    stoppedUntil = Math.max(stoppedUntil, Date.now() + Math.max(0, Math.min(Number(holdMs) || STOP_HOLD_MS, STOP_HOLD_MS)));
    for (const wake of [...stopWaiters]) wake();
    // Débogueurs détachés : plus aucune entrée possible, bandeau retiré. Aussi ceux attachés avant un redémarrage du
    // service worker (onglets pilotés que Chrome dit débogués).
    const toDetach = new Set(attachedDebuggers);
    try {
        if (chrome.debugger?.getTargets) {
            for (const target of await chrome.debugger.getTargets()) {
                if (target.attached && Number.isInteger(target.tabId) && tabOwners.has(target.tabId)) toDetach.add(target.tabId);
            }
        }
    } catch (error) { swallowed("emergency stop: listing debugger targets", error); }
    for (const tabId of toDetach) await detachDebugger(tabId);
    for (const [tabId, pending] of [...pendingFileChoosers]) {
        pendingFileChoosers.delete(tabId);
        pending.reject(new Error(stopMessage()));
    }
    networkRecording.clear();
    await saveExtensionState();
    console.log(`[NexusBrowser] Arrêt d'urgence (${source}) jusqu'à ${new Date(stoppedUntil).toISOString()}`);
    return { stoppedUntil, source };
}

// Version lue d'une seule source : le manifeste chargé par Chrome.
async function extensionInstallationType() {
    try {
        const self = await chrome.management.getSelf();
        if (self.installType === "development") return "development";
        if (chrome.runtime.id === "fjapmaccbgdfneoccclmlpgknbbfkaco" && self.installType === "normal") return "store";
    } catch (error) { swallowed("installation type", error); }
    return "unknown";
}

function extensionVersion() {
    try {
        return chrome.runtime?.getManifest?.()?.version || null;
    } catch (_) {
        return null;
    }
}

console.log(`[NexusBrowser] Background Service Worker (v${extensionVersion() || "inconnue"}) active.`);

// -----------------------------------------------------------------------------
// Pont local authentifié (bridge_link.js) & keepalive Chrome 116+
// Deux liaisons : celle du service worker (ici, elle exécute les commandes elle-même) et celle du document
// offscreen (relais, garde une connexion quand le service worker est suspendu). Les deux prouvent le jeton par
// l'hôte natif com.nexus.browser_auth ; le pont choisit le service worker en priorité.
// -----------------------------------------------------------------------------
if (typeof importScripts === "function") importScripts("bridge_link.js");

const BRIDGE_WS_URL = "ws://127.0.0.1:9224";
const NATIVE_AUTH_HOST = "com.nexus.browser_auth";
let bridgeLink = null;
let offscreenLinkState = null;
let lastBridgeAuthError = null;
let reconnectTimer = null;
let keepaliveInterval = null;
let reconnectAttempts = 0;
let bridgeRefused = false;  // dernière liaison fermée sur un refus (authentification), pas sur un simple arrêt du pont

// Méthode d'authentification : l'hôte natif d'abord (installé par install.ps1) ; s'il manque à Chrome (application
// du Microsoft Store, qui ne peut pas le déclarer) et que l'extension a été appairée (pair.html), la clé d'appairage.
let nativeHostMissing = !chrome.runtime?.sendNativeMessage;

async function bridgeAuthMethod() {
    if (!nativeHostMissing) return "native";
    try {
        return (await globalThis.AgyPairing.load()) ? "paired" : "native";
    } catch (_) {
        return "native";
    }
}

/** Preuves de la poignée de main : par l'hôte natif (« native ») ou par la clé d'appairage non extractible. */
async function proveBridge(args) {
    if (args.auth !== "paired") return proveWithNativeHost(args);
    const key = await globalThis.AgyPairing.load().catch(() => null);
    if (!key) return { ok: false, error: chrome.i18n.getMessage("authNotPaired") };
    return globalThis.AgyPairing.prove(key, args);
}

/** Preuves de la poignée de main calculées par l'hôte natif (il lit le jeton ; l'extension ne le voit jamais). */
function proveWithNativeHost(args) {
    return new Promise((resolve) => {
        if (!chrome.runtime?.sendNativeMessage) {
            resolve({ ok: false, error: chrome.i18n.getMessage("authNoNativeMessaging") });
            return;
        }
        try {
            chrome.runtime.sendNativeMessage(NATIVE_AUTH_HOST, args, (reply) => {
                const error = chrome.runtime.lastError;
                if (error || !reply) {
                    // Hôte absent de Chrome : la prochaine connexion passe par la clé d'appairage, si elle existe.
                    if (/not found|introuvable/i.test(error?.message || "")) nativeHostMissing = true;
                    resolve({ ok: false, error: chrome.i18n.getMessage("authNativeHostUnreachable", [NATIVE_AUTH_HOST, error?.message || chrome.i18n.getMessage("authNoReply")]) });
                } else {
                    resolve(reply);
                }
            });
        } catch (error) {
            resolve({ ok: false, error: chrome.i18n.getMessage("authNativeHostUnreachable", [NATIVE_AUTH_HOST, String(error.message || error)]) });
        }
    });
}

// État de la liaison offscreen, rapporté par elle à chaque changement et toutes les 10 s : au-delà, inconnu.
const OFFSCREEN_STATE_TTL_MS = 25000;

function offscreenReady() {
    return !!(offscreenLinkState && offscreenLinkState.ready && Date.now() - offscreenLinkState.at < OFFSCREEN_STATE_TTL_MS);
}

function bridgeReady() {
    return !!(bridgeLink && bridgeLink.ready) || offscreenReady();
}

// Compteur pour le pad MX Keypad AI Agents (facultatif, coché dans la fenêtre de l'icône) : le nombre de mails non lus
// de Gmail, lu une fois par minute dans le flux officiel de Gmail avec la session de ce Chrome, comme une extension
// « Gmail Checker ». Seul ce nombre part au pont, en local : ni expéditeur, ni objet, ni contenu. Session fermée (Google
// redirige vers sa connexion, page sans <fullcount>) : nombre inconnu (null). Décoché : le pont efface le fichier du compteur.
// Chaque profil Chrome a sa propre source (identifiant aléatoire, sans rien de personnel) : le pont garde une entrée par
// profil et le pad en fait la somme. Une lecture lancée avant une décoche ne réécrit pas le nombre après elle : chaque
// envoi porte un numéro, et la case est relue après la lecture du flux.
const COMPTEUR_GMAIL = "compteurGmail";
// Faux dans la variante du Chrome Web Store sans compteur (scripts/store-package.ps1 -WithoutGmailCounter) : ni case,
// ni lecture de Gmail, ni mail.google.com dans la CSP.
const COMPTEUR_GMAIL_DISPONIBLE = true;
const SOURCE_COMPTEURS = "sourceCompteurs";
const FLUX_GMAIL = "https://mail.google.com/mail/feed/atom";
let generationCompteurs = 0;

async function sourceCompteurs() {
    const lu = (await chrome.storage.local.get(SOURCE_COMPTEURS))[SOURCE_COMPTEURS];
    if (typeof lu === "string" && /^[0-9a-f-]{36}$/.test(lu)) return lu;
    const source = crypto.randomUUID();
    await chrome.storage.local.set({ [SOURCE_COMPTEURS]: source });
    return source;
}

async function caseCompteur() {
    if (!COMPTEUR_GMAIL_DISPONIBLE) return false;
    try {
        return !!(await chrome.storage.local.get(COMPTEUR_GMAIL))[COMPTEUR_GMAIL];
    } catch (_) {
        return false;
    }
}

async function envoyerCompteurs() {
    if (!bridgeLink || !bridgeLink.ready) return;
    const generation = ++generationCompteurs;
    let source;
    try {
        source = await sourceCompteurs();
    } catch (_) {
        return;
    }
    let actif = await caseCompteur();
    let gmail = null;
    let raison = null; // nombre inconnu : pourquoi, en un mot d'une liste fixe (jamais de contenu)
    if (actif) {
        try {
            const reponse = await fetch(FLUX_GMAIL, { credentials: "include", cache: "no-store" });
            const nombre = reponse.ok ? (await reponse.text()).match(/<fullcount>(\d+)<\/fullcount>/i) : null;
            if (nombre) gmail = Number(nombre[1]);
            else raison = reponse.ok ? "deconnecte" : `http-${reponse.status}`;
        } catch (_) {
            raison = "reseau";
        }
    }
    if (generation !== generationCompteurs) return; // un envoi plus récent (case décochée entre-temps) fait foi
    if (actif && !(await caseCompteur())) {
        actif = false; // décochée pendant la lecture du flux : rien n'est écrit
        gmail = null;
        raison = null;
    }
    if (generation !== generationCompteurs) return;
    if (bridgeLink && bridgeLink.ready) bridgeLink.send({ event: "compteurs", source, actif, gmail, raison, timestamp: Date.now() });
}


// Guet du pont par l'hôte natif, sur un port permanent : il redit chaque seconde si le port 9224 écoute, et l'extension ne s'y
// connecte qu'alors (aucune connexion refusée notée dans Chrome tant que le pont dort). Sans guet (hôte absent ou
// ancien, qui répond « opération inconnue » et se ferme), les tentatives restent à l'aveugle comme avant.
let bridgeWatch = null;
let bridgeListening = null;
let bridgeWatchEnd = null;  // dernière fin du guet (raison donnée par Chrome), pour le diagnostic (ping)

function watchBridge() {
    if (bridgeWatch || nativeHostMissing || !chrome.runtime?.connectNative) return;
    let port;
    try {
        port = chrome.runtime.connectNative(NATIVE_AUTH_HOST);
    } catch (_) {
        return;
    }
    bridgeWatch = port;
    bridgeListening = null;
    port.onMessage.addListener((message) => {
        if (port !== bridgeWatch || message?.op !== "watch") return;
        bridgeListening = message.listening === true;
        // Pont à l'écoute mais dernière liaison REFUSÉE (jeton, identifiant, autre programme sur le port) : le guet
        // parle chaque seconde et annulait la pause, soit une tentative et un hôte natif par seconde sans fin. La
        // pause en cours est laissée ; un pont simplement relancé (fermeture sans refus) est rejoint aussitôt.
        if (bridgeListening && !(bridgeRefused && reconnectTimer)) {
            if (!bridgeRefused) reconnectAttempts = 0;
            connectBridgeWS();
        }
    });
    port.onDisconnect.addListener(() => {
        const error = chrome.runtime.lastError;
        bridgeWatchEnd = { at: Date.now(), error: error?.message || null };
        if (/not found|introuvable/i.test(error?.message || "")) nativeHostMissing = true;
        if (port !== bridgeWatch) return;
        bridgeWatch = null;
        bridgeListening = null;
        if (!(bridgeLink && bridgeLink.alive)) scheduleBridgeReconnect();
    });
    try {
        port.postMessage({ op: "watch" });
    } catch (error) { swallowed("bridge watch request", error); }
}

/** Vrai tant que le guet est en place et que le pont n'écoute pas (ou pas encore dit). */
function bridgeWaiting() {
    return !!bridgeWatch && bridgeListening !== true;
}

let connectingBridge = false;

function connectBridgeWS() {
    if (typeof WebSocket === "undefined" || typeof globalThis.AgyBridgeLink !== "function") return;
    if ((bridgeLink && bridgeLink.alive) || connectingBridge) return;
    if (reconnectTimer) {
        clearTimeout(reconnectTimer);
        reconnectTimer = null;
    }
    watchBridge();
    if (bridgeWaiting()) return;  // le guet rappelle dès que le pont écoute
    if (!nativeHostMissing) {
        openBridgeLink("native");
        return;
    }
    // Hôte natif absent : la clé d'appairage, si elle existe, est lue d'abord (IndexedDB, asynchrone).
    connectingBridge = true;
    bridgeAuthMethod().then((auth) => {
        connectingBridge = false;
        if (!(bridgeLink && bridgeLink.alive)) openBridgeLink(auth);
    });
}

function openBridgeLink(auth) {
    try {
        bridgeLink = new globalThis.AgyBridgeLink({
            url: BRIDGE_WS_URL,
            role: "service_worker",
            extensionId: chrome.runtime?.id,
            auth,
            prove: proveBridge,
            onRequest: (request) => handleCommand(request),
            onStateChange: (link) => {
                if (link.error) lastBridgeAuthError = link.error;
                if (link.state !== "ready") return;
                lastBridgeAuthError = null;
                bridgeRefused = false;
                reconnectAttempts = 0;
                console.log("[NexusBrowser] Service worker authentifié auprès du pont " + BRIDGE_WS_URL);
                link.send({ event: "bridge_connected", timestamp: Date.now() });
                envoyerCompteurs();
                if (keepaliveInterval) clearInterval(keepaliveInterval);
                let tours = 0;
                keepaliveInterval = setInterval(() => {
                    if (bridgeLink && bridgeLink.ready) bridgeLink.send(keepaliveMessage());
                    if (++tours % 3 === 0) envoyerCompteurs(); // une fois par minute
                }, 20000);
            },
            onClose: (link) => {
                if (link !== bridgeLink) return;
                if (link.error) lastBridgeAuthError = link.error;
                bridgeRefused = !!link.error;
                bridgeLink = null;
                if (keepaliveInterval) {
                    clearInterval(keepaliveInterval);
                    keepaliveInterval = null;
                }
                if (bridgeWatch) bridgeListening = null;  // pont peut-être arrêté : le prochain mot du guet tranche
                scheduleBridgeReconnect();
            }
        });
    } catch (e) {
        bridgeLink = null;
        scheduleBridgeReconnect();
    }
}

function scheduleBridgeReconnect() {
    if (reconnectTimer) clearTimeout(reconnectTimer);
    const delayMs = Math.min(30000, Math.round(1500 * Math.pow(1.618, Math.min(reconnectAttempts, 6))));
    reconnectAttempts++;
    reconnectTimer = setTimeout(connectBridgeWS, delayMs);
}

function bridgeStatus() {
    return {
        connected: bridgeReady(),
        wsUrl: BRIDGE_WS_URL,
        links: {
            service_worker: bridgeLink ? bridgeLink.describe() : { role: "service_worker", state: "closed", ready: false, error: lastBridgeAuthError },
            offscreen: offscreenLinkState
                ? { ...offscreenLinkState, ready: offscreenReady() }
                : { role: "offscreen", state: "unknown", ready: false, error: null }
        },
        authError: (bridgeReady() ? null : (lastBridgeAuthError || offscreenLinkState?.error || null)),
        activeDebuggers: attachedDebuggers.size
    };
}

let offscreenCreation = null;

/**
 * Une seule vérification-création en vol : l'alarme, le démarrage et l'installation l'appellent parfois ensemble, et
 * deux appels qui lisaient tous deux « aucun document » avant que l'un l'ait créé faisaient échouer l'autre (« Only a
 * single offscreen document may be created », 58 fois en une semaine dans bridge.log).
 */
function ensureOffscreenDocument() {
    offscreenCreation ||= createOffscreenDocumentIfMissing().finally(() => { offscreenCreation = null; });
    return offscreenCreation;
}

async function createOffscreenDocumentIfMissing() {
    if (!chrome.offscreen?.createDocument) return;
    try {
        if (chrome.runtime?.getContexts) {
            const contexts = await chrome.runtime.getContexts({ contextTypes: ["OFFSCREEN_DOCUMENT"] });
            if (contexts && contexts.length > 0) return;
        }
    } catch (error) { swallowed("offscreen contexts", error); }
    try {
        await chrome.offscreen.createDocument({
            url: "offscreen.html",
            reasons: ["BLOBS"],
            justification: "NexusBrowser persistent local WebSocket bridge connection"
        });
        console.log("[NexusBrowser] Offscreen keepalive document created.");
    } catch (error) { swallowed("offscreen keepalive document", error); }
}

/** Message venu d'une page de l'extension (fenêtre de la barre d'outils, offscreen), jamais d'un script de contenu ni d'une page web. */
function fromExtensionPage(sender) {
    if (!sender || sender.id !== chrome.runtime?.id || sender.tab) return false;
    return !sender.url || String(sender.url).startsWith(`chrome-extension://${chrome.runtime.id}/`);
}

if (typeof chrome !== "undefined") {
    ensureOffscreenDocument();
    // Fil de l'ancienne discussion du panneau (retirée le 20/10/2026) : effacé des installations existantes.
    chrome.storage?.local?.remove?.(["agyChat", "agyInstance"])?.catch?.(() => {});
    if (chrome.runtime?.onStartup) chrome.runtime.onStartup.addListener(() => {
        forgetPreviousBrowserTabs();
        ensureOffscreenDocument();
        setTimeout(connectBridgeWS, 300);
    });
    if (chrome.runtime?.onInstalled) chrome.runtime.onInstalled.addListener(() => {
        ensureOffscreenDocument();
        setTimeout(connectBridgeWS, 300);
    });
    // Coché ou décoché dans la fenêtre de l'icône : le pont l'apprend tout de suite.
    chrome.storage?.onChanged?.addListener?.((changes, zone) => {
        if (zone === "local" && changes[COMPTEUR_GMAIL]) envoyerCompteurs();
    });
    if (chrome.alarms?.create) {
        chrome.alarms.create("bridge_keepalive_alarm", { periodInMinutes: 1 });
        chrome.alarms.onAlarm.addListener(() => {
            ensureOffscreenDocument();
            if (!bridgeLink || !bridgeLink.alive) {
                connectBridgeWS();
            }
        });
    }
    if (chrome.runtime?.onMessage) {
        chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
            if (!message || message.target !== "background") return;
            if (message.ping) {
                // Seul message permis aux scripts de contenu : réveille le service worker et sa liaison.
                connectBridgeWS();
                sendResponse({ pong: true, connected: bridgeReady() });
                return true;
            }
            if (message.bridgePaired && sender?.id === chrome.runtime?.id
                && String(sender.url || "").startsWith(`chrome-extension://${chrome.runtime.id}/pair.html`)) {
                // pair.html (onglet de l'extension) vient d'enregistrer la clé : reconnexion immédiate, par elle si
                // l'hôte natif manque. Rien d'autre n'est accepté de cette page.
                reconnectAttempts = 0;
                if (bridgeLink && !bridgeLink.ready) bridgeLink.close();
                connectBridgeWS();
                sendResponse({ ok: true });
                return true;
            }
            if (!fromExtensionPage(sender)) return;
            if (message.getStatus) {
                sendResponse(bridgeStatus());
                return true;
            }
            if (message.bridgeProve) {
                // Poignée de main de la liaison offscreen (qui n'a pas accès à la messagerie native).
                proveBridge(message.bridgeProve).then(sendResponse);
                return true;
            }
            if (message.bridgeAuth) {
                bridgeAuthMethod().then(sendResponse);
                return true;
            }
            if (message.bridgeWait) {
                watchBridge();
                sendResponse({ wait: bridgeWaiting() });
                return true;
            }
            if (message.bridgeState) {
                offscreenLinkState = { ...message.bridgeState, at: Date.now() };
                if (offscreenLinkState.error) lastBridgeAuthError = offscreenLinkState.error;
                sendResponse({ ok: true });
                return true;
            }
            if (message.request) {
                // Commande reçue par la liaison offscreen, déjà authentifiée et vérifiée par elle.
                handleCommand(message.request).then(sendResponse);
                return true;
            }
        });
    }
}

setTimeout(connectBridgeWS, 300);

// -----------------------------------------------------------------------------
// CDP Event Monitor (Console logs, Dialogs, FileChooser & Network In-flight)
// -----------------------------------------------------------------------------
const pendingFileChoosers = new Map();
const activeUploads = new Set();
// Un flux CDP suspend sa production si ses images ne sont pas acquittées.
// Ne garder ni l'image ni ses métadonnées : seul l'identifiant sert à l'ACK.
// Page.startScreencast et Page.stopScreencast valent pour toute la session du débogueur : une capture et un
// défilement qui se chevauchent sur un onglet partagent un seul flux, compté par clé (cible), démarré au premier
// preneur et arrêté au dernier, seulement s'il a démarré. Clé -> { count, started: Promise<boolean> }.
const captureScreencasts = new Map();
// Arrêt en cours d'un flux, attendu par le preneur suivant (sinon l'arrêt tardif coupe son flux neuf).
const screencastStops = new Map();
const captureTargetKey = (target) => `${target.tabId}|${target.sessionId || ""}`;
const RENDERING_SCREENCAST = { format: "jpeg", quality: 1, maxWidth: 16, maxHeight: 16 };

/** Prend le flux d'images minuscule de target (démarré au passage 0 -> 1) ; rend true s'il tourne. */
async function acquireScreencast(target) {
    const key = captureTargetKey(target);
    const held = captureScreencasts.get(key);
    if (held) {
        held.count++;
        return held.started;
    }
    const entry = { count: 1, started: null };
    captureScreencasts.set(key, entry);
    entry.started = (async () => {
        await screencastStops.get(key);
        try {
            await chrome.debugger.sendCommand(target, "Page.startScreencast", RENDERING_SCREENCAST);
            return true;
        } catch (error) {
            // Flux indisponible : capture directe (onglet visible, ou Chrome qui refuse le flux).
            swallowed("screencast to keep rendering", error);
            return false;
        }
    })();
    return entry.started;
}

/** Rend le flux pris par acquireScreencast : arrêté au passage 1 -> 0, seulement s'il avait démarré. */
async function releaseScreencast(target) {
    const key = captureTargetKey(target);
    const entry = captureScreencasts.get(key);
    if (!entry || --entry.count > 0) return;
    captureScreencasts.delete(key);
    // L'arrêt est inscrit AVANT toute attente : un preneur arrivé pendant qu'on attend le démarrage l'attend, au lieu
    // de relancer un flux que cet arrêt tardif couperait.
    const stop = entry.started
        .then(started => started ? chrome.debugger.sendCommand(target, "Page.stopScreencast") : undefined)
        .catch(() => {})
        .finally(() => { if (screencastStops.get(key) === stop) screencastStops.delete(key); });
    screencastStops.set(key, stop);
    await stop;
}

// params: any, its shape depends on the CDP event named by method (checked field by field below).
chrome.debugger.onEvent.addListener(async (source, method, /** @type {any} */ params) => {
    if (!source.tabId) return;
    if (method === "Page.screencastFrame") {
        if (captureScreencasts.has(captureTargetKey(source)) && Number.isInteger(params?.sessionId)) {
            await chrome.debugger.sendCommand(source, "Page.screencastFrameAck", { sessionId: params.sessionId }).catch(() => {});
        }
        return;
    }
    // Runtime.exceptionThrown : erreur non interceptée de la page, gardée avec la console (browser_logs) et relue
    // à la fin d'un geste (pageErrorsSince).
    if (method === "Runtime.consoleAPICalled" || method === "Log.entryAdded" || method === "Runtime.exceptionThrown") {
        if (!tabConsoleLogs.has(source.tabId)) tabConsoleLogs.set(source.tabId, []);
        const logs = tabConsoleLogs.get(source.tabId);
        logs.push({ timestamp: Date.now(), method, params });
        if (logs.length > 100) logs.shift();
    } else if (method === "Network.requestWillBeSent") {
        // Un même requestId revient à chaque redirection : la table ne le compte qu'une fois.
        const at = Date.now();
        inFlightRequests(source.tabId).set(networkKey(source, params?.requestId ?? `anon-${at}-${Math.random()}`),
            { type: params?.type || null, method: params?.request?.method || "", url: params?.request?.url || "", at, activity: at });
        recordNetworkRequest(source, params);
    } else if (method === "Network.loadingFinished" || method === "Network.loadingFailed") {
        inFlightRequests(source.tabId).delete(networkKey(source, params?.requestId));
        recordNetworkEnd(source, method, params);
    } else if (method === "Network.responseReceived") {
        noteRequestActivity(source, params);
        recordNetworkResponse(source, params);
    } else if (method === "Network.dataReceived") {
        noteRequestActivity(source, params);
    } else if (method === "Network.requestServedFromCache") {
        const rec = networkLog(source.tabId).byKey.get(networkKey(source, params?.requestId));
        if (rec) rec.fromCache = true;
    } else if (method === "Target.attachedToTarget") {
        trackChildSession(source, params);
    } else if (method === "Target.detachedFromTarget") {
        if (params?.sessionId) forgetChildSession(source.tabId, params.sessionId);
    } else if (method === "Target.targetInfoChanged") {
        for (const info of (childSessions.get(source.tabId) || new Map()).values()) {
            if (info.targetId === params?.targetInfo?.targetId) info.url = params.targetInfo.url;
        }
    } else if (method === "Page.frameNavigated") {
        // Nouveau document principal : les requêtes de l'ancien ne finiront jamais, on repart de zéro.
        if (!params?.frame?.parentId && !source.sessionId) {
            resetNetworkTracking(source.tabId);
            writeGestures.delete(source.tabId);
            forgetEdited(source.tabId);
            unsavedGestures.delete(source.tabId);
            mainDocumentArrived(source.tabId);
        }
        // Cadre hors processus : Chrome n'y annonce pas la fin des mondes. Un numéro d'avant pourrait en désigner un autre.
        if (source.sessionId && params?.frame?.id) {
            const session = `${source.tabId}|${source.sessionId}|`;
            const world = isolatedWorlds.get(session + params.frame.id);
            isolatedWorlds.delete(session + params.frame.id);
            kitWorlds.delete(session + world);
        }
    } else if (method === "Runtime.executionContextCreated") {
        // Monde isolé « nexus-browser » d'un cadre, créé avant un rattachement du débogueur : repris tel quel (ses
        // marqueurs de interactive_map restent valables), jamais confondu avec un monde de la page.
        const context = params?.context;
        const frameId = context?.auxData?.frameId;
        if (context?.name === FRAME_WORLD_NAME && frameId && context.auxData?.type === "isolated") {
            isolatedWorlds.set(`${source.tabId}|${source.sessionId || ""}|${frameId}`, context.id);
        }
    } else if (method === "Runtime.executionContextDestroyed") {
        for (const [key, id] of [...isolatedWorlds]) {
            if (id === params?.executionContextId && key.startsWith(`${source.tabId}|${source.sessionId || ""}|`)) isolatedWorlds.delete(key);
        }
    } else if (method === "Runtime.executionContextsCleared") {
        const prefix = `${source.tabId}|${source.sessionId || ""}|`;
        for (const key of [...isolatedWorlds.keys()]) if (key.startsWith(prefix)) isolatedWorlds.delete(key);
    } else if (method === "Page.javascriptDialogOpening") {
        // Jamais d'acceptation automatique : la boîte est mémorisée, signalée dans les réponses, et l'agent
        // répond explicitement avec handle_dialog (browser_handle_dialog).
        const dialog = {
            tabId: source.tabId,
            type: params?.type || "alert",
            message: params?.message || "",
            defaultPrompt: params?.defaultPrompt || "",
            url: params?.url || "",
            sessionId: source.sessionId || null,
            openedAt: Date.now()
        };
        pendingDialogs.set(source.tabId, dialog);
        const waiters = dialogWaiters.get(source.tabId);
        if (waiters) for (const notify of [...waiters]) notify(dialog);
        keepDialogTabBehind(source.tabId).catch(() => {});
    } else if (method === "Page.javascriptDialogClosed") {
        pendingDialogs.delete(source.tabId);
    } else if (method === "Page.fileChooserOpened") {
        console.log("[CDP] File chooser opened event detected:", params);
        const pending = pendingFileChoosers.get(source.tabId);
        if (pending) {
            pendingFileChoosers.delete(source.tabId);
            try {
                const watchId = await watchUploadInput(source, { backendNodeId: params.backendNodeId }, pending.sizes);
                await chrome.debugger.sendCommand(source, "DOM.setFileInputFiles", {
                    files: pending.files,
                    backendNodeId: params.backendNodeId
                });
                const noted = pending.note();
                const placed = await checkUploadedSizes(source, watchId, pending.files, pending.sizes);
                pending.resolve({ success: true, files: pending.files, ...uploadReport(placed, noted) });
            } catch (err) {
                pending.reject(err);
            }
        }
    }
});

chrome.debugger.onDetach.addListener((source) => {
    if (source.tabId) {
        attachedDebuggers.delete(source.tabId);
        forgetFocusEmulation(source.tabId);
        tabInFlightRequests.delete(source.tabId);
        clearDebuggerIdleTimer(source.tabId);
        pendingDialogs.delete(source.tabId);
        forgetTabFrames(source.tabId);
        const pending = pendingFileChoosers.get(source.tabId);
        if (pending) {
            pendingFileChoosers.delete(source.tabId);
            pending.reject(new Error("Debugger detached during upload"));
        }
        activeUploads.delete(source.tabId);
    }
});

/**
 * Onglet d'agent passé au premier plan par Chrome pour sa boîte de dialogue (beforeunload) : l'onglet que
 * l'utilisateur regardait juste avant redevient actif. La boîte reste ouverte dans l'onglet de fond et se règle par
 * handle_dialog comme les autres (vérifié dans Chrome le 26/10). Rien si l'onglet était déjà au premier plan.
 */
async function keepDialogTabBehind(tabId) {
    const dialog = pendingDialogs.get(tabId);
    if (!dialog || dialog.keptBehind || !tabOwners.has(tabId)) return;
    let tab = null;
    try { tab = await chrome.tabs.get(tabId); } catch (_) { return; }
    const seen = tab?.active ? activeTabs.get(tab.windowId) : null;
    if (!seen || seen.current !== tabId || !seen.previous || Date.now() - seen.at > DIALOG_ACTIVATION_MS) return;
    if (Math.abs(seen.at - dialog.openedAt) > DIALOG_ACTIVATION_MS) return;
    dialog.keptBehind = true;
    try { await chrome.tabs.update(seen.previous, { active: true }); } catch (_) { dialog.keptBehind = false; }
}

if (chrome.tabs?.onActivated?.addListener) {
    chrome.tabs.onActivated.addListener(({ tabId, windowId }) => {
        const seen = activeTabs.get(windowId);
        if (seen?.current === tabId) return;
        activeTabs.set(windowId, { current: tabId, previous: seen ? seen.current : null, at: Date.now() });
        // Activation annoncée après la boîte : même règle.
        const behind = [pendingDialogs.has(tabId) && keepDialogTabBehind(tabId).catch(() => {}),
            openedTabs.has(tabId) && keepOpenedTabBehind(tabId).catch(() => {})];
        // Regardé après coup : l'onglet que Chrome vient de mettre devant tout seul est déjà rendu à l'arrière.
        Promise.all([extensionStateReady, ...behind]).then(() => tabShown(tabId));
    });
    // Service worker (re)lancé : onglets actifs du moment, pour connaître celui d'avant à la prochaine activation.
    Promise.resolve(chrome.tabs.query?.({ active: true })).then((tabs) => {
        for (const t of tabs || []) {
            if (t && t.windowId !== undefined && !activeTabs.has(t.windowId)) activeTabs.set(t.windowId, { current: t.id, previous: null, at: 0 });
        }
    }).catch(() => {});
}

// Fenêtre restaurée ou revenue devant : son onglet actif est vu.
chrome.windows?.onFocusChanged?.addListener((windowId) => {
    if (windowId < 0) return;
    Promise.all([chrome.tabs.query({ active: true, windowId }), extensionStateReady])
        .then(([[tab]]) => tab && tabShown(tab.id)).catch(error => swallowed("tab of the focused window", error));
});
// Son qui commence après le chargement.
chrome.tabs?.onUpdated?.addListener((tabId, change) => {
    if (change.audible) extensionStateReady.then(() => { if (quietTabs.has(tabId)) applySound(tabId); });
});

if (chrome.tabs?.onRemoved?.addListener) {
    chrome.tabs.onRemoved.addListener((tabId) => {
        if (attachedDebuggers.has(tabId)) detachDebugger(tabId);
        clearDebuggerIdleTimer(tabId);
        pendingDialogs.delete(tabId);
        openedTabs.delete(tabId);
        attachedDebuggers.delete(tabId);
        tabConsoleLogs.delete(tabId);
        recentUploads.delete(tabId);
        snapshotStates.delete(tabId);
        tabInFlightRequests.delete(tabId);
        tabNetwork.delete(tabId);
        unsavedGestures.delete(tabId);
        writeGestures.delete(tabId);
        lastActionAt.delete(tabId);
        navigationDownloads.delete(tabId);
        networkRecording.delete(tabId);
        forgetTabFrames(tabId);
        const pending = pendingFileChoosers.get(tabId);
        if (pending) {
            pendingFileChoosers.delete(tabId);
            pending.reject(new Error("Tab closed during file upload"));
        }
        activeUploads.delete(tabId);
        awaitedLoads.delete(tabId);
        extensionStateReady.then(() => forgetTabOwner(tabId)).catch(() => {});
    });
}
// Onglet ouvert PAR un onglet d'agent (lien target=_blank, window.open, fenêtre de connexion OAuth) : il revient au
// même client, sinon l'agent perdait la main sur la suite de sa tâche. Seulement depuis un onglet qu'il a créé lui-même
// (pas adopté chez l'utilisateur) et jamais un onglet qui a déjà un propriétaire.
// Un seul signal : webNavigation.onCreatedNavigationTarget, émis quand une page ouvre un onglet pour une navigation
// (lien target=_blank, window.open). Jamais openerTabId de tabs.onCreated : Chrome le renseigne aussi pour un onglet
// que l'utilisateur ouvre lui-même (Ctrl+T, bouton +, Alt+Entrée dans la barre d'adresse) pendant que l'onglet de
// l'agent est devant, et cet onglet de l'utilisateur passait à l'agent, qui pouvait le piloter ou le fermer.
function inheritOpenerOwner(tabId, openerTabId, url) {
    extensionStateReady.then(async () => {
        const opener = Number.isInteger(openerTabId) ? tabOwners.get(openerTabId) : null;
        if (!Number.isInteger(tabId) || !opener || opener.adopted || tabOwners.has(tabId)) return;
        tabOwners.set(tabId, {
            agent: opener.agent, client: opener.client, adopted: false, since: Date.now(), openedBy: openerTabId
        });
        openedTabs.set(tabId, { opener: openerTabId, since: Date.now() });
        const behind = keepOpenedTabBehind(tabId).catch(() => {});
        await saveExtensionState();
        await behind;
        // Ouvert par un geste de l'agent (pas par la page seule) : chargé à pleine vitesse, comme un onglet qu'il ouvre.
        if (Date.now() - (lastActionAt.get(openerTabId) || 0) < DIALOG_ACTIVATION_MS) await renderOpenedTab(tabId, url);
    }).catch(() => {});
}

// Onglets tout juste ouverts par un onglet d'agent, à garder derrière : numéro → { opener, since }.
const openedTabs = new Map();

/**
 * Onglet ouvert par l'onglet de fond d'un agent (lien target=_blank, window.open) : Chrome l'ouvre au premier plan, à
 * la place de l'onglet que l'utilisateur regardait (mesuré le 28/11 dans Chrome 151 : 4 cas sur 4). Cet onglet lui est
 * rendu aussitôt ; l'onglet ouvert reste à l'agent, en arrière-plan. Une fenêtre ouverte pour lui (window.open avec
 * dimensions : connexion OAuth) est réduite, comme la fenêtre de repli de new_tab. Rien si l'onglet de l'agent était
 * lui-même devant (l'utilisateur le regarde, ou y a cliqué lui-même), ni passé DIALOG_ACTIVATION_MS.
 */
async function keepOpenedTabBehind(tabId) {
    const opened = openedTabs.get(tabId);
    if (!opened) return;
    if (Date.now() - opened.since > DIALOG_ACTIVATION_MS) { openedTabs.delete(tabId); return; }
    let tab = null;
    try { tab = await chrome.tabs.get(tabId); } catch (_) { openedTabs.delete(tabId); return; }
    if (!tab?.active) return;  // pas devant (ou pas encore : onActivated rappelle)
    if (!openedTabs.delete(tabId)) return;  // une seule fois, quel que soit le signal arrivé le premier
    const seen = activeTabs.get(tab.windowId);
    const previous = seen ? (seen.current === tabId ? seen.previous : seen.current) : null;
    try {
        if (Number.isInteger(previous) && previous !== tabId) {
            if (previous !== opened.opener) await chrome.tabs.update(previous, { active: true });
            return;
        }
        if (!chrome.windows?.update || !chrome.tabs.query) return;
        const opener = await chrome.tabs.get(opened.opener);
        if (opener?.active || opener?.windowId === undefined || opener.windowId === tab.windowId) return;
        if ((await chrome.tabs.query({ windowId: tab.windowId })).length !== 1) return;
        await chrome.windows.update(tab.windowId, { state: "minimized" });
    } catch (error) { swallowed("opened tab kept behind", error); }
}
if (chrome.webNavigation?.onCreatedNavigationTarget?.addListener) {
    chrome.webNavigation.onCreatedNavigationTarget.addListener((details) => inheritOpenerOwner(details?.tabId, details?.sourceTabId, details?.url));
}
// Onglet remplacé par Chrome (prérendu, navigation instantanée) : la propriété suit le nouvel identifiant.
if (chrome.tabs?.onReplaced?.addListener) {
    chrome.tabs.onReplaced.addListener((addedTabId, removedTabId) => {
        extensionStateReady.then(async () => {
            const owner = tabOwners.get(removedTabId);
            if (!owner) return;
            tabOwners.delete(removedTabId);
            tabOwners.set(addedTabId, owner);
            await saveExtensionState();
        }).catch(() => {});
    });
}

// -----------------------------------------------------------------------------
// Command Router
// -----------------------------------------------------------------------------
// Commandes sans onglet visé (ou qui en créent un). Toutes les autres exigent un onglet du client qui les demande.
const TAB_FREE_ACTIONS = new Set([
    "ping", "list_tabs", "active_tab", "create_tab", "download_status", "download_erase",
    "reload_extension", "update_extension", "adopt_tab", "heartbeat"
]);
// Commandes permises sur un onglet ORPHELIN du même agent (session morte), sans le reprendre d'abord.
const ORPHAN_ACTIONS = new Set(["close_tab", "release_tab"]);
// Commandes du pont lui-même (canal signé), sans client : contrôle de vie et arrêt d'urgence.
const BRIDGE_ACTIONS = new Set(["ping", "emergency_stop"]);

function normalizedAction(req) {
    return String(req.action || req.command || "").toLowerCase().replace(/-/g, "_");
}

function foreignTabMessage(tabId, owner, client) {
    if (orphanFor(owner, client)) {
        return `Tab ${tabId} is orphaned: its ${owner.agent} session has ended (server restarted or stopped). ` +
            "Take it back with browser_adopt_tab(tab_id) (without user_asked), close it (browser_close_tab) or hand it back to the user (browser_release_tab).";
    }
    if (!owner) {
        return `Tab ${tabId} is not driven by any agent (user's tab): refused. Open your own with browser_new_tab; ` +
            "browser_adopt_tab(tab_id, user_asked=True) only if the user explicitly asked for it.";
    }
    const sameAgent = client && owner.agent === client.agent;
    return `Tab ${tabId} is driven by ${owner.agent}${sameAgent ? " in another session" : ""}: refused. ` +
        "Each agent acts only in the tabs it opened (browser_new_tab).";
}

/**
 * Rechargement et mise à jour de l'extension : réservés à l'installeur (identité « Installer », NexusBrowser.exe
 * --refresh-extension). Les onglets des agents survivent au rechargement (propriété dans chrome.storage.local) : un agent
 * qui pilote des onglets ne bloque plus la mise à jour. Seules les commandes en cours comptent : le rechargement les
 * attend (reloadWhenIdle), la recherche d'une mise à jour du Store est remise à plus tard tant qu'il y en a.
 */
function reloadRefusal(client, action) {
    if (client.agent !== INSTALLER_AGENT) {
        return `${action} is reserved to the installer (install.ps1): refused. Reloading the extension would cut ` +
            "every agent's running commands.";
    }
    if (action === "update_extension" && extensionBusy()) {
        return "update_extension deferred: agent commands are still running. Nothing was checked; run install.ps1 again.";
    }
    return null;
}

/** Travail en cours que le rechargement couperait : commandes, envois de fichiers, enregistrements réseau. */
function extensionBusy() {
    const now = Date.now();
    return commandsRunning > 0 || activeUploads.size > 0 || [...networkRecording.values()].some(until => until > now);
}

function runningWorkLabel() {
    const parts = [];
    if (commandsRunning) parts.push(`${commandsRunning} command(s)`);
    if (activeUploads.size) parts.push(`${activeUploads.size} upload(s)`);
    const now = Date.now();
    const recordings = [...networkRecording.values()].filter(until => until > now).length;
    if (recordings) parts.push(`${recordings} network recording(s)`);
    return parts.join(", ") || "agent work";
}

/** Fin d'attente : vrai dès que plus rien ne tourne, faux à l'échéance. */
function waitExtensionIdle(ms) {
    if (!extensionBusy()) return Promise.resolve(true);
    return new Promise(resolve => {
        const deadline = Date.now() + ms;
        let timer = null;
        const check = () => {
            if (!extensionBusy() || Date.now() >= deadline) {
                idleWaiters.delete(check);
                if (timer) clearTimeout(timer);
                resolve(!extensionBusy());
                return;
            }
            if (timer) clearTimeout(timer);
            timer = setTimeout(check, Math.min(250, Math.max(0, deadline - Date.now())));
        };
        idleWaiters.add(check);
        check();
    });
}

/**
 * Rechargement sans perte : admission fermée, attente des commandes en cours (drain_s, borné), état écrit, puis
 * chrome.runtime.reload(). Délai dépassé : admission rouverte, rien n'est rechargé, l'installeur réessaiera.
 */
async function reloadWhenIdle(params = {}) {
    if (reloadDraining) return { error: "reload_extension is already in progress: nothing was done." };
    const asked = Number(params.drain_s ?? RELOAD_DRAIN_DEFAULT_S);
    const drainS = Number.isFinite(asked) ? Math.min(Math.max(asked, 0), RELOAD_DRAIN_MAX_S) : RELOAD_DRAIN_DEFAULT_S;
    reloadDraining = true;
    const started = Date.now();
    if (!await waitExtensionIdle(drainS * 1000)) {
        const running = runningWorkLabel();
        reloadDraining = false;
        return { error: `reload_extension deferred: ${running} still running after ${drainS} s. Nothing was reloaded; ` +
            "agents keep working." };
    }
    // Table des onglets écrite avant le rechargement : les agents la retrouvent telle quelle.
    try { await saveExtensionState(); } catch (error) { swallowed("state saved before reload", error); }
    setTimeout(() => { try { chrome.runtime.reload(); } catch (error) { swallowed("extension reload", error); } }, 100);
    return { data: { reloading: true, version: extensionVersion(), drained_ms: Date.now() - started } };
}

/** Refus (message) d'une commande, ou null : identité, arrêt d'urgence, propriété de l'onglet visé. */
function authorizeCommand(action, params, client) {
    if (BRIDGE_ACTIONS.has(action)) return null;
    if (!client) return "Command without client identity (agent and session set by the bridge): refused. Run install.ps1 again (up-to-date bridge).";
    if (stopActive() && !STOP_ALLOWED_ACTIONS.has(action)) return stopMessage();
    if (action === "reload_extension" || action === "update_extension") return reloadRefusal(client, action);
    if (TAB_FREE_ACTIONS.has(action)) return null;
    // Toute commande qui vise plusieurs onglets (tabIds), quel que soit son nom : chacun doit être au client. Le contrôle
    // ne dépend plus du nom d'action (l'alias tabs_group le contournait, relevé par Codex le 24/10).
    if (Array.isArray(params.tabIds) && params.tabIds.length) {
        for (const raw of params.tabIds) {
            const tabId = Number(raw);
            if (!Number.isInteger(tabId)) return `Invalid tab_id: ${raw}`;
            if (!ownedBy(tabOwners.get(tabId), client)) return foreignTabMessage(tabId, tabOwners.get(tabId), client);
        }
        // Les onglets de tabIds ne dispensent jamais du contrôle de l'onglet visé par tab_id (un tabIds à soi servait
        // de leurre pour agir sur un onglet étranger, relevé par Codex le 24/10).
        if (requestedTabId(params) === null) return null;
    }
    const tabId = requestedTabId(params);
    if (tabId === null) {
        const given = params.tabId ?? params.tab_id;
        if (given !== undefined && given !== null && given !== "") return `Invalid tab_id: ${given}`;
        return MISSING_TAB_MESSAGE;
    }
    const owner = tabOwners.get(tabId);
    if (ownedBy(owner, client)) return null;
    if (ORPHAN_ACTIONS.has(action) && orphanFor(owner, client)) return null;
    return foreignTabMessage(tabId, owner, client);
}

/**
 * Onglet sans agent qui n'existe plus (fermé, sa propriété oubliée avec lui) : « tab no longer exists », pas « user's
 * tab: refused », qui faisait croire à un onglet de l'utilisateur et chercher une adoption (relevé du 27/11 au 03/12).
 */
async function refusalOfGoneTab(refusal) {
    const unowned = /^Tab (\d+) is not driven by any agent/.exec(refusal);
    if (!unowned) return refusal;
    const tabId = Number(unowned[1]);
    try {
        await chrome.tabs.get(tabId);
        return refusal;
    } catch (error) {
        if (!/No tab with (given )?id/i.test(String(error?.message || error))) return refusal;
        return `Tab ${tabId} no longer exists (closed): nothing was done. browser_list_tabs lists the open tabs; ` +
            "browser_new_tab opens a new one.";
    }
}

async function handleCommand(req) {
    await extensionStateReady;
    const action = normalizedAction(req);
    const canonical = canonicalTabParams(req.params || req.payload || {});
    if (canonical.error) return { error: canonical.error };
    const params = canonical.params;
    // Identité posée par le pont à côté des paramètres (jamais lue dans les paramètres eux-mêmes).
    const client = validClient(req.client) ? { agent: req.client.agent, id: req.client.id } : null;
    // Signe de vie noté AVANT l'autorisation (une commande refusée prouve aussi que la session vit) ; « gone » : posé
    // par le pont dans le canal signé, jamais lu dans les paramètres.
    if (client) await noteClientAlive(client, req.gone);
    const refusal = authorizeCommand(action, params, client);
    if (refusal) return { error: await refusalOfGoneTab(refusal) };
    // Rechargement en cours : refus immédiat (rien n'a été fait), sans attente entre ce contrôle et le compte ci-dessous.
    if (reloadDraining && !RELOAD_ADMITTED_ACTIONS.has(action)) return { error: RELOADING_MESSAGE };
    keepOfferedTabs(params, client);
    const counted = action !== "reload_extension";
    if (counted) commandsRunning++;
    try {
        return await runAdmittedCommand(action, params, client);
    } finally {
        // Après les relevés qui suivent le geste : un rechargement parti avant eux couperait sa réponse.
        if (counted && --commandsRunning === 0) for (const wake of [...idleWaiters]) wake();
    }
}

/** Commande admise (handleCommand) : son exécution, puis les relevés ajoutés à sa réponse. */
async function runAdmittedCommand(action, params, client) {
    const tabId = requestedTabId(params);
    if (tabId !== null) tabCommandsInFlight.set(tabId, (tabCommandsInFlight.get(tabId) || 0) + 1);
    // Travail d'agent visible pour l'utilisateur (logo qui tourne) : commandes de page et ouverture d'onglet, jamais
    // les battements ni les listes, qui tournent en continu.
    const busyAgent = client && (tabId !== null || action === "create_tab") ? client.agent : null;
    if (busyAgent) busyStart(busyAgent);
    const errorMark = tabId !== null && GESTURE_ACTIONS.has(action) ? pageErrorMark(tabId) : null;
    // Changement que la page n'a pas encore enregistré sur son serveur : relevé seulement s'il naît de ce geste (une
    // page déjà « non enregistrée » avant lui, un formulaire en cours, ne dit rien de plus).
    const saveWatch = tabId !== null && SAVE_WATCHED_ACTIONS.has(action);
    const unsavedBefore = saveWatch ? await gestureUnsaved(tabId) : null;
    const gestureAt = Date.now();
    // Avant le geste : une navigation qu'il déclenche efface la trace (page neuve).
    if (tabId !== null && WRITE_GESTURES.has(action)) writeGestures.set(tabId, gestureAt);
    if (tabId !== null) noteEdited(tabId, action, client);
    if (tabId !== null && GESTURE_ACTIONS.has(action) && !SILENT_GESTURES.has(action)) letSound(tabId);
    let result;
    try {
        result = await routeCommand({ action, params }, client);
    } finally {
        if (tabId !== null) {
            const left = (tabCommandsInFlight.get(tabId) || 1) - 1;
            if (left > 0) tabCommandsInFlight.set(tabId, left);
            else tabCommandsInFlight.delete(tabId);
        }
        if (busyAgent) busyEnd(busyAgent);
    }
    const visible = tabId !== null && ownedBy(tabOwners.get(tabId), client) ? tabId : null;
    // Evaluation may legitimately return an object containing an error field.
    if (action !== "eval" && result?.data?.error) result = { error: result.data.error };
    // Erreur brute de Chrome sur une page qu'il protège : message clair, quelle que soit la commande.
    if (typeof result?.error === "string" && CHROME_PROTECTED_RAW.test(result.error)) {
        let url = null;
        if (tabId !== null) try { url = (await chrome.tabs.get(tabId))?.url || null; } catch (error) { swallowed("tab address for the journal", error); }
        result = { error: clearProtectedError(result.error, url) };
    }
    // Onglet ouvert ou mené sur une page protégée : dit dès la réponse, avant toute attente ou lecture vouée à l'échec.
    if ((action === "create_tab" || action === "navigate") && result?.data && isChromeProtectedPage(params.url)) {
        result = { ...result, data: { ...result.data, protected_page: true, warning: chromeProtectedMessage(params.url) } };
    }
    if (errorMark && visible !== null) {
        await flushPageEvents(visible);
        result = annotatePageErrors(result, pageErrorsSince(visible, errorMark));
    }
    if (saveWatch && visible !== null && !unsavedBefore) result = await annotateUnsaved(result, visible, gestureAt);
    return annotatePendingDialogs(result, visible);
}

// Gestes après lesquels la page peut garder un changement à envoyer à son serveur (Gmail : étoile, corbeille,
// archivage). Les saisies de champ en sont exclues : un formulaire rempli n'est « enregistré » qu'à son envoi.
const SAVE_WATCHED_ACTIONS = new Set(["click", "press_key", "drag_and_drop"]);
const UNSAVED_PROBE_MS = 1000;
const UNSAVED_MESSAGE_CHARS = 200;
const SAVED_POLL_MS = 250;
/**
 * La page a-t-elle des changements pas encore enregistrés ? Même question que Chrome à la fermeture : un
 * BeforeUnloadEvent envoyé à ses écouteurs, sans quitter la page. Gmail y répond tant qu'une requête au serveur attend
 * (mesuré le 17/12/2026 : « Des demandes au serveur sont en instance de traitement… », puis rien une fois envoyée).
 * Sans ce relevé, un clic disait « réussi » alors que Gmail retenait la suppression de 3 s à plus d'une minute dans un
 * onglet de fond, et un rechargement ou une fermeture la perdait (cinq comptes Gmail, AGY, 17/12/2026).
 */
const UNSAVED_PROBE = "(() => { try { const e = document.createEvent('BeforeUnloadEvent'); e.initEvent('beforeunload', false, true); " +
    "window.dispatchEvent(e); const v = e.returnValue; if (typeof v === 'string' && v) return v; " +
    "return e.defaultPrevented || v === false ? '' : null; } catch (_) { return null; } })()";

/** Texte que la page donne pour ses changements non enregistrés ("" sans texte), null s'il n'y en a aucun. */
async function unsavedChanges(tabId) {
    if (!attachedDebuggers.has(tabId) || pendingDialogs.has(tabId)) return null;
    try {
        // Monde isolé, comme toute lecture : l'événement atteint quand même les écouteurs de la page (DOM partagé) et
        // returnValue est un attribut de l'événement, lu tel que la page l'a posé (vérifié sur Gmail le 17/12/2026).
        const target = { tabId };
        const contextId = await rootContextId(rootOf(target));
        const call = chrome.debugger.sendCommand(target, "Runtime.evaluate", { expression: UNSAVED_PROBE, returnByValue: true, contextId });
        call.catch(() => {});
        const value = (await withTimeout(call, UNSAVED_PROBE_MS, "unsaved changes not read"))?.result?.value;
        if (typeof value !== "string") return null;
        const text = maskLogText(value.trim());
        return text.length > UNSAVED_MESSAGE_CHARS ? `${headOf(text, UNSAVED_MESSAGE_CHARS)}…` : text;
    } catch (error) {
        swallowed("unsaved changes probe", error);
        return null;
    }
}

/**
 * Relevé fait autour d'un geste : seulement sur Gmail, où le besoin est mesuré. L'événement atteint tous les écouteurs
 * beforeunload de la page, et certains la croient quittée : engine.io-client (Socket.IO, avant 6.5.2) y ferme sa
 * connexion. Ailleurs, la question n'est posée qu'à la demande (wait_saved).
 */
async function gestureUnsaved(tabId) {
    try {
        if (new URL((await chrome.tabs.get(tabId))?.url || "").hostname !== "mail.google.com") return null;
    } catch (_) { return null; }
    return unsavedChanges(tabId);
}

/** Réponse d'un geste après lequel la page dit avoir des changements non enregistrés : champ unsaved et la conduite à tenir. */
/**
 * Geste après lequel la page a dit garder un changement : son heure, pour que wait_saved exige aussi que la page ait
 * écrit à son serveur depuis. Gmail (compte personnel, 18/12/2026) cesse de signaler la modification au bout de
 * quelques secondes sans rien avoir envoyé : il la garde jusqu'au geste suivant (2 min 30 mesurées).
 */
const unsavedGestures = new Map();
// tabId -> heure du dernier geste qui a pu changer la page depuis son chargement, qu'elle ait averti ou non : sans elle,
// wait_saved répondait « enregistré » à une page muette, sans avoir rien vu partir (webmail du banc, 18/12/2026).
const writeGestures = new Map();
const WRITE_GESTURES = new Set([...SAVE_WATCHED_ACTIONS, "fill", "type_keys", "check", "select_option", "upload"]);
// Code libre : rien ne dit s'il a changé la page (noteEdited le suppose).
const SCRIPT_ACTIONS = new Set(["eval", "cdp_send"]);
// Page qui n'a jamais averti : temps laissé à une écriture pour partir avant de dire qu'on n'en a vu aucune.
const SAVED_QUIET_MS = 3000;

async function annotateUnsaved(result, tabId, gestureAt = Date.now()) {
    if (!result?.data || typeof result.data !== "object" || Array.isArray(result.data) || result.data.dialogOpened) return result;
    const pending = await gestureUnsaved(tabId);
    if (pending === null) return result;
    unsavedGestures.set(tabId, gestureAt);
    return { ...result, data: { ...result.data, unsaved: pending || true, unsaved_note:
        "The page reports a change not saved on its server yet: it may exist only on screen. Before saying it is done, " +
        "closing or reloading the tab, wait for it with browser_wait_for(saved=True)." } };
}

/**
 * Ce que la page a écrit à son serveur depuis le geste : requêtes de même origine qui ne sont pas une lecture (POST,
 * PUT, PATCH, DELETE...), ni une balise de statistiques, ni un échec.
 */
async function pageWritesSince(tabId, since) {
    let origin = null;
    try { origin = new URL((await chrome.tabs.get(tabId))?.url || "").origin; } catch (_) { origin = null; }
    return networkLog(tabId).records.filter(rec => {
        if (rec.startedAt < since - 50 || rec.failed || rec.type === "Ping" || rec.type === "Preflight") return false;
        if (/^(GET|HEAD|OPTIONS)$/i.test(rec.method || "GET")) return false;
        try { return !origin || origin === "null" || new URL(rec.url).origin === origin; } catch (_) { return false; }
    });
}

/** Attend que la page n'ait plus de changement non enregistré (browser_wait_for saved=True). */
async function waitSaved(params = {}) {
    const tabId = await resolveTargetTab(params);
    const target = await ensureDebugger(tabId);
    // La page rend et s'exécute comme un onglet visible pendant l'attente.
    await ensureFocusEmulation(target);
    const timeoutMs = Math.max(0, Math.min(50000, parseInt(params.timeoutMs, 10) || 10000));
    const start = Date.now();
    const flagged = unsavedGestures.get(tabId);
    const since = flagged ?? writeGestures.get(tabId);
    // Enregistré : la page ne signale plus rien ET elle a écrit à son serveur depuis le geste (sinon la modification peut
    // être gardée en silence, comme Gmail le fait). Une page qui n'a jamais averti ne dit rien d'une écriture encore en
    // route : là, il faut la réponse du serveur.
    let pending = null;
    let sending = false;
    let quietAt = null;
    const done = async () => {
        pending = await unsavedChanges(tabId);
        if (pending !== null) { quietAt = null; return false; }
        quietAt ??= Date.now();
        if (since === undefined) return false;
        const writes = await pageWritesSince(tabId, since);
        if (flagged !== undefined) return writes.length > 0;
        sending = writes.some(rec => rec.state === "pending");
        return writes.some(rec => rec.state !== "pending" && !(rec.status >= 400));
    };
    // Rien de signalé, rien en route : inutile d'attendre toute l'échéance (bien des clics n'écrivent rien).
    const nothingToAwait = () => flagged === undefined && pending === null && !sending
        && (since === undefined || Date.now() - quietAt >= SAVED_QUIET_MS);
    let saved = await done();
    while (!saved && !nothingToAwait() && Date.now() - start + SAVED_POLL_MS <= timeoutMs) {
        if (pendingDialogs.has(tabId)) break;
        await sleepMs(SAVED_POLL_MS);
        saved = await done();
    }
    const elapsedMs = Date.now() - start;
    if (saved) {
        unsavedGestures.delete(tabId);
        return { data: { saved: true, elapsed_ms: elapsedMs } };
    }
    if (pending === null && flagged === undefined) {
        const seen = since === undefined ? "No gesture of yours is recorded on this page since it loaded"
            : (sending ? "The page is still sending a write to its server (no answer yet)"
                : "The page reports nothing unsaved, but no write to its server was seen since the gesture");
        return { data: { saved: null, elapsed_ms: elapsedMs, note: `${seen}: not proven saved. If the change matters, check it ` +
            "on the server (the site's API or connector, or another tab) before reloading or closing this one." } };
    }
    if (pending === null) {
        return { error: `Timeout after ${timeoutMs} ms: the page no longer reports a pending change, but it has sent ` +
            "nothing to its server since the gesture: the change may be held on screen only (Gmail does this). Do not " +
            "reload or close the tab. Another action in the page often sends it (its refresh button, for example); then " +
            "check the result on the server (the site's API or connector, or the page reloaded after browser_wait_for(saved=True))." };
    }
    return { error: `Timeout after ${timeoutMs} ms: the page still reports changes not saved on its server` +
        `${pending ? ` ("${pending}")` : ""}. Do not reload or close the tab: they would be lost.` };
}

// Gestes : commandes qui agissent sur la page. Les erreurs non interceptées qu'elle lève pendant l'une d'elles sont
// jointes à sa réponse ; les lectures n'en déclenchent pas.
const GESTURE_ACTIONS = new Set(["click", "fill", "check", "type_keys", "press_key", "select_option", "hover", "scroll",
    "drag_and_drop", "upload", "handle_dialog", "navigate", "reload"]);
const SILENT_GESTURES = new Set(["handle_dialog", "navigate", "reload"]);  // ne disent pas que l'agent veut entendre la page
const PAGE_ERRORS_LISTED = 3;
const PAGE_ERROR_MESSAGE_CHARS = 200;
const PAGE_ERROR_FILE_CHARS = 60;

const PAGE_EVENTS_FLUSH_MS = 300;
const PAGE_EVENTS_FLUSH_GROUP = "nexus-page-events-flush";  // aucun objet n'y est jamais rangé

/**
 * Aller-retour avec le moteur de rendu à la fin d'un geste : Chrome répond à un événement de souris par un autre canal
 * que celui des événements de la page, et l'erreur levée par le clic arrivait parfois après sa réponse (11 clics sur
 * 60 mesurés le 28/11 dans un Chrome sans tête) ; les événements émis avant cette réponse-ci sont, eux, déjà reçus.
 * Sans débogueur attaché (rien n'est écouté) ou boîte de dialogue ouverte (page bloquée) : rien à attendre.
 */
async function flushPageEvents(tabId) {
    if (!attachedDebuggers.has(tabId) || pendingDialogs.has(tabId)) return;
    try {
        // Runtime.releaseObjectGroup d'un groupe jamais rempli : répondu par le moteur de rendu (même session V8 que les
        // erreurs de page) sans rien exécuter dans la page. Runtime.getHeapUsage, utilisé jusqu'en 2.40.7, est refusé
        // aux extensions depuis Chrome 159 (« not allowed for untrusted clients ») : la purge ne faisait plus rien.
        const call = chrome.debugger.sendCommand({ tabId }, "Runtime.releaseObjectGroup", { objectGroup: PAGE_EVENTS_FLUSH_GROUP });
        call.catch(() => {});
        await withTimeout(call, PAGE_EVENTS_FLUSH_MS, "page events not flushed");
    } catch (error) { swallowed("page events flush", error); }
}

/** Repère pris au début d'un geste : dernière entrée déjà dans le journal de console de l'onglet, et l'heure. */
function pageErrorMark(tabId) {
    return { last: (tabConsoleLogs.get(tabId) || []).at(-1) || null, at: Date.now() };
}

/**
 * Erreurs non interceptées (Runtime.exceptionThrown) entrées dans le journal après le repère. Une erreur plus ancienne
 * que le geste n'est jamais comptée : ni celle déjà au journal, ni celle que Chrome rejoue en activant Runtime sur un
 * onglet tout juste rattaché (elle porte son heure d'origine). null s'il n'y en a aucune.
 */
function pageErrorsSince(tabId, mark) {
    const logs = tabConsoleLogs.get(tabId) || [];
    // Repère sorti du journal (plus de 100 entrées pendant le geste) : tout ce qui reste est plus récent.
    const thrown = logs.slice(mark.last ? logs.indexOf(mark.last) + 1 : 0).filter(entry => {
        if (entry.method !== "Runtime.exceptionThrown") return false;
        const at = entry.params?.timestamp;
        return typeof at !== "number" || at >= mark.at;
    });
    if (thrown.length === 0) return null;
    return { count: thrown.length, errors: thrown.slice(0, PAGE_ERRORS_LISTED).map(entry => publicPageError(entry.params?.exceptionDetails)) };
}

/** { message, at } : première ligne du message, masquée et bornée ; at = fichier:ligne quand Chrome les donne. */
function publicPageError(details) {
    const exception = details?.exception || {};
    const raw = exception.description || (exception.value !== undefined ? `${details?.text || "Uncaught"} ${String(exception.value)}` : details?.text) || "Uncaught error";
    const line = maskLogText(String(raw).split("\n")[0].trim());
    const error = { message: line.length > PAGE_ERROR_MESSAGE_CHARS ? `${line.slice(0, PAGE_ERROR_MESSAGE_CHARS).replace(/[\uD800-\uDBFF]$/, "")}…` : line };
    const frame = details?.stackTrace?.callFrames?.[0];
    const url = details?.url || frame?.url;
    const lineNumber = details?.url || !frame ? details?.lineNumber : frame.lineNumber;
    if (url) {
        // Nom du fichier seul (ni requête ni fragment : aucun secret d'URL), sinon l'hôte.
        let file = String(url);
        try {
            const parsed = new URL(file);
            file = parsed.pathname.split("/").filter(Boolean).pop() || parsed.host || file;
        } catch (_) { file = file.split(/[?#]/)[0]; }
        file = file.slice(-PAGE_ERROR_FILE_CHARS).replace(/^[\uDC00-\uDFFF]/, "");
        error.at = Number.isInteger(lineNumber) ? `${file}:${lineNumber + 1}` : file;
    }
    return error;
}

function describePageErrors(found) {
    const listed = found.errors.map(e => e.at ? `${e.message} (${e.at})` : e.message).join("; ");
    const more = found.count > found.errors.length ? `; and ${found.count - found.errors.length} more` : "";
    return `${found.count} uncaught page error${found.count > 1 ? "s" : ""} during this gesture (page text, data): ${listed}${more}`;
}

/** Erreurs de page levées pendant le geste, dans sa réponse : champ pageErrors, ou à la suite de son message d'échec. */
function annotatePageErrors(result, found) {
    if (!result || !found) return result;
    if (result.error) return { ...result, error: `${result.error} [${describePageErrors(found)}]` };
    if (result.data && typeof result.data === "object" && !Array.isArray(result.data)) {
        return { ...result, data: { ...result.data, pageErrors: found } };
    }
    return result;
}

/**
 * Numéros d'onglet lus UNE fois, strictement, avant l'autorisation : entier, ou chaîne de chiffres seuls. Le contrôle
 * de propriété et l'exécution voient donc le même onglet (« 1e2 » valait 100 au contrôle et 1 à l'exécution, relevé
 * par Codex le 24/10). tab_id et tabId différents, ou un tabIds mal formé : refusé.
 */
function strictTabId(value) {
    if (typeof value === "number") return Number.isSafeInteger(value) && value >= 0 ? value : null;
    if (typeof value === "string" && /^\s*\d{1,15}\s*$/.test(value)) return Number(value.trim());
    return null;
}

function canonicalTabParams(raw) {
    const params = raw && typeof raw === "object" && !Array.isArray(raw) ? { ...raw } : {};
    const given = ["tabId", "tab_id"].filter(key => params[key] !== undefined && params[key] !== null && params[key] !== "");
    const ids = given.map(key => strictTabId(params[key]));
    if (ids.some(id => id === null)) return { error: `Invalid tab_id: ${params[given[ids.indexOf(null)]]}` };
    if (ids.length === 2 && ids[0] !== ids[1]) return { error: `Conflicting tab_id: ${params.tabId} and ${params.tab_id}` };
    if (ids.length) {
        params.tabId = ids[0];
        delete params.tab_id;
    }
    if (params.tabIds !== undefined) {
        if (!Array.isArray(params.tabIds)) return { error: `Invalid tab_ids: ${params.tabIds}` };
        const list = params.tabIds.map(strictTabId);
        const bad = list.indexOf(null);
        if (bad !== -1) return { error: `Invalid tab_id: ${params.tabIds[bad]}` };
        params.tabIds = list;
    }
    return { params };
}

/** Onglet explicitement visé par une commande (tab_id ou tabId), sinon null. */
function requestedTabId(params) {
    if (!params || typeof params !== "object") return null;
    for (const key of ["tabId", "tab_id"]) {
        const value = params[key];
        if (value === undefined || value === null || value === "") continue;
        const id = typeof value === "number" ? value : Number(String(value).trim());
        return Number.isInteger(id) ? id : null;
    }
    return null;
}

function publicDialog(dialog) {
    const out = { tabId: dialog.tabId, type: dialog.type, message: dialog.message };
    // Texte proposé : seulement pour une invite (prompt) ou quand la page en donne un.
    if (dialog.type === "prompt" || dialog.defaultPrompt) out.defaultPrompt = dialog.defaultPrompt;
    out.url = dialog.url;
    return out;
}

function describeDialog(dialog) {
    return `JavaScript ${dialog.type} dialog open in tab ${dialog.tabId}: "${headOf(String(dialog.message), 300)}"`;
}

/**
 * Signale dans la réponse d'une commande la boîte de dialogue encore ouverte dans l'onglet qu'ELLE vise (aucune
 * n'est acceptée d'office). Jamais celles des autres onglets : elles appartiennent peut-être à un autre agent.
 */
function annotatePendingDialogs(result, tabId = null) {
    if (!result || tabId === null || !pendingDialogs.has(tabId)) return result;
    const dialogs = [publicDialog(pendingDialogs.get(tabId))];
    if (result.error) {
        if (String(result.error).includes(describeDialog(pendingDialogs.get(tabId)))) return result;
        return { ...result, error: `${result.error} [${dialogs.map(d => describeDialog(d)).join("; ")}: answer with handle_dialog]` };
    }
    if (result.data && typeof result.data === "object" && !Array.isArray(result.data)) {
        // La réponse dit déjà cette boîte (dialogOpened) : pas une seconde fois (banc du 13/12 : la boîte venait trois
        // fois dans la réponse d'un clic).
        const shown = result.data.dialogOpened && result.data.dialog;
        if (shown && shown.tabId === dialogs[0].tabId && shown.type === dialogs[0].type && shown.message === dialogs[0].message) return result;
        return { ...result, data: { ...result.data, pendingDialogs: dialogs } };
    }
    return result;
}

function waitForDialog(tabId) {
    let notify;
    const promise = new Promise(resolve => { notify = resolve; });
    if (!dialogWaiters.has(tabId)) dialogWaiters.set(tabId, new Set());
    dialogWaiters.get(tabId).add(notify);
    return {
        promise,
        cancel() {
            const set = dialogWaiters.get(tabId);
            if (!set) return;
            set.delete(notify);
            if (set.size === 0) dialogWaiters.delete(tabId);
        }
    };
}

/**
 * Commande CDP qui peut ouvrir une boîte de dialogue (évaluation, frappe, souris). Tant qu'une boîte est ouverte,
 * Chrome bloque la page : la commande est refusée avant, ou rendue dès que la boîte s'ouvre (sans l'accepter).
 */
async function sendCommandWatchingDialogs(target, method, commandParams) {
    const open = pendingDialogs.get(target.tabId);
    if (open) {
        throw new Error(`${describeDialog(open)}. The page is blocked: answer it first with handle_dialog (browser_handle_dialog).`);
    }
    const watch = waitForDialog(target.tabId);
    const call = chrome.debugger.sendCommand(target, method, commandParams);
    try {
        /** @type {{ value?: any, dialog?: any }} */
        const outcome = await Promise.race([
            call.then(value => ({ value })),
            watch.promise.then(dialog => ({ dialog }))
        ]);
        if (outcome.dialog) {
            call.catch(() => {});
            return { __dialog: outcome.dialog };
        }
        return outcome.value;
    } finally {
        watch.cancel();
    }
}

function dialogInterruption(dialog) {
    return {
        dialogOpened: true,
        dialog: publicDialog(dialog),
        message: `The command opened a ${describeDialog(dialog)}. Nothing was accepted: read the message, then answer with browser_handle_dialog(accept, prompt_text, tab_id).`
    };
}

function dialogAlreadyOpen(dialog) {
    return {
        ...dialogInterruption(dialog),
        message: `A ${describeDialog(dialog)} is already open: the page answers nothing until it is closed. Read the message, then answer with browser_handle_dialog(accept, prompt_text, tab_id).`
    };
}

// Commands Chrome leaves without any answer while a dialog blocks the page: they waited for the bridge's limit (20 s), and a gesture
// then came back with an unknown outcome. The other page commands already say the dialog themselves.
const DIALOG_BLOCKED_ACTIONS = new Set(["axtree", "screenshot", "pdf", "vision_inspect", "fill", "check", "select_option", "hover", "navigate", "reload", "upload"]);

async function routeCommand(req, client = null) {
    const action = normalizedAction(req);
    const rawParams = req.params || req.payload || {};
    const params = { ...rawParams };
    if (params.tab_id !== undefined && params.tabId === undefined) {
        params.tabId = params.tab_id;
    }
    if (params.tabId !== undefined && params.tabId !== null) {
        const parsed = parseInt(params.tabId, 10);
        if (!isNaN(parsed)) params.tabId = parsed;
    }

    try {
        const blocking = DIALOG_BLOCKED_ACTIONS.has(action) ? pendingDialogs.get(params.tabId) : null;
        if (blocking) return { error: `${describeDialog(blocking)}. The page is blocked: answer it first with browser_handle_dialog. Nothing was done.` };
        switch (action) {
            case "ping":
                return {
                    data: {
                        status: "pong",
                        version: extensionVersion(),
                        extension_id: chrome.runtime?.id || null,
                        installation_type: await extensionInstallationType(),
                        update_check: typeof chrome.runtime?.requestUpdateCheck === "function",
                        features: AGY_FEATURES,
                        bridge_watch: { active: !!bridgeWatch, listening: bridgeListening, native_host_missing: nativeHostMissing, last_end: bridgeWatchEnd },
                        timestamp: Date.now(),
                    },
                };

            case "list_tabs":
                return await listTabs(params, client);

            case "active_tab":
                return await getActiveTab(client);

            case "select_tab":
                return await selectTab(params);

            case "create_tab":
                return await createTab(params, client);

            case "adopt_tab":
                return await adoptTab(params, client);

            case "heartbeat":
                return await heartbeat(params, client);

            case "release_tab":
                return await releaseTab(params);

            case "emergency_stop":
                return { data: await emergencyStop({ holdMs: Number(params.hold_s) * 1000, source: "pont" }) };

            case "network_record":
                return await recordNetwork(params);

            case "network_stop":
                return await stopNetworkRecording(params);

            case "group_tabs":
                return await groupTabs(params);

            case "close_tab":
                return await closeTab(params);

            case "navigate":
                return await navigateTab(params);

            case "reload":
                return await reloadTab(params);

            case "hover":
                return await hoverElement(params);

            case "eval":
                return await evaluateScript(params, true);

            case "content":
                return await getPageContent(params);

            case "axtree":
                return await getAccessibilityTree(params);

            case "logs":
                return await getConsoleLogs(params);

            case "click":
                return await clickElement(params);

            case "fill":
                return await fillElement(params);

            case "check":
                return await setChecked({ ...params, checked: params.checked === undefined ? true : params.checked });

            case "find":
                return await findElements(params);

            case "wait_saved":
                return await waitSaved(params);

            case "network_requests":
                return await getNetworkRequests(params);

            case "network_response":
                return await getNetworkResponse(params);

            case "wait_download":
                return await waitForDownload(params, client);

            case "download_erase":
                return await eraseDownload(params, client);

            case "type_keys":
                return await typeKeys(params);

            case "scroll":
                return await scrollPage(params);

            case "screenshot":
                return await takeScreenshot(params);

            case "pdf":
                return await printToPdf(params);

            case "handle_dialog":
                return await handleJsDialog(params);

            case "pending_dialog":
                return await pendingDialog(params);

            case "upload":
                return await uploadFiles(params);

            case "vision_inspect":
                return await visionInspect(params);

            case "check_handoff":
                return await checkHandoff(params);

            case "download_status":
                return await getDownloadStatus(params);

            case "press_key":
                return await pressKey(params);

            case "select_option":
                return await selectOption(params);

            case "field_state":
                return await fieldState(params);

            case "wait_load":
                return await waitForLoad(params);

            case "wait_network_idle":
                return await waitForNetworkIdle(params);

            case "get_cookies":
                return await getCookies(params);

            case "cdp_send":
                return await sendCdpCommand(params);

            case "interactive_map":
                return await getInteractiveMap(params);

            case "drag_and_drop":
                return await dragAndDrop(params);

            case "export_content":
                return await exportContent(params);

            case "export_gsuite":
                return await exportGsuite(params);

            case "export_youtube_transcript":
                return await exportYoutubeTranscript(params);

            case "update_extension": {
                if (await extensionInstallationType() !== "store") return { data: { status: "development", downloaded: false } };
                if (pendingExtensionUpdate) return { data: { status: "update_available", version: pendingExtensionUpdate, downloaded: true } };
                if (typeof chrome.runtime.requestUpdateCheck !== "function") return { data: { status: "unsupported", downloaded: false } };
                const result = await chrome.runtime.requestUpdateCheck();
                if (result.status === "update_available") pendingExtensionUpdate = result.version || null;
                return { data: { status: result.status, version: result.version || null, downloaded: result.status === "update_available" } };
            }

            case "reload_extension":
                return await reloadWhenIdle(params);

            default:
                return { error: `Unknown action '${action}'` };
        }
    } catch (error) {
        console.log(`[NexusBrowser] Notice for '${action}':`, error.message);
        return { error: error.message || String(error) };
    }
}

// -----------------------------------------------------------------------------
// Recherche d'élément par texte (injectée dans les scripts de page)
// Jamais <html>/<body> : on prend l'élément le plus spécifique dont le texte correspond — correspondance exacte
// d'abord, puis inclusion ; visible, interactif, texte le plus court, le plus profond — puis son ancêtre interactif
// le plus proche (le <button> d'un <span>), pour que focus() et le compte rendu visent le vrai contrôle.
// -----------------------------------------------------------------------------
// Vraie fonction (et non gabarit texte) : sérialisée pour Runtime.evaluate et injectable telle quelle par
// chrome.scripting.executeScript (repli sans débogueur). install=true la range dans la page et renvoie true.
function agyTextKit(install) {
        const __AGY_SKIP_TAGS = new Set(["HTML", "HEAD", "BODY", "SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "META", "LINK", "TITLE"]);
        const __AGY_INTERACTIVE_TAGS = new Set(["BUTTON", "A", "INPUT", "SELECT", "TEXTAREA", "SUMMARY", "LABEL", "OPTION", "OSDS-BUTTON"]);
        const __AGY_INTERACTIVE_ROLES = new Set(["button", "link", "tab", "menuitem", "menuitemcheckbox", "menuitemradio", "option", "checkbox", "radio", "switch", "treeitem", "gridcell", "row"]);
        function __agyNorm(value) { return String(value === undefined || value === null ? "" : value).replace(/\s+/g, " ").trim().toLowerCase(); }
        function __agyAttr(el, name) { try { return el && el.getAttribute ? el.getAttribute(name) : null; } catch (_) { return null; } }
        function __agyTag(el) { return String((el && el.tagName) || "").toUpperCase(); }
        function __agySkipped(el) { return __AGY_SKIP_TAGS.has(__agyTag(el)); }
        function __agyLabels(el, withName) {
            const out = [];
            const push = (v) => { const n = __agyNorm(v); if (n) out.push(n); };
            push(el.innerText !== undefined && el.innerText !== null ? el.innerText : el.textContent);
            if (typeof el.value === "string") push(el.value);
            push(__agyAttr(el, "aria-label"));
            push(__agyAttr(el, "title"));
            push(__agyAttr(el, "placeholder"));
            push(__agyAttr(el, "alt"));
            if (withName) push(__agyAttr(el, "name"));
            return out;
        }
        function __agyAllElements(root, out) {
            out = out || [];
            if (!root || !root.querySelectorAll) return out;
            let list = [];
            try { list = Array.from(root.querySelectorAll("*")); } catch (_) { /* root not queryable (detached or foreign document): no element from it */ }
            for (const el of list) {
                out.push(el);
                if (el.shadowRoot) __agyAllElements(el.shadowRoot, out);
                if (__agyTag(el) === "IFRAME") {
                    try { if (el.contentDocument) __agyAllElements(el.contentDocument, out); } catch (_) { /* cross-origin frame: its document is not readable, skipped */ }
                }
            }
            return out;
        }
        function __agyIsInteractive(el) {
            if (__AGY_INTERACTIVE_TAGS.has(__agyTag(el))) return true;
            const role = __agyNorm(__agyAttr(el, "role"));
            if (__AGY_INTERACTIVE_ROLES.has(role)) return true;
            const onclick = __agyAttr(el, "onclick");
            if (onclick !== null && onclick !== undefined) return true;
            const tabindex = __agyAttr(el, "tabindex");
            if (tabindex !== null && tabindex !== undefined && String(tabindex).trim() !== "-1") return true;
            return __agyAttr(el, "contenteditable") === "true";
        }
        function __agyIsVisible(el) {
            try {
                const r = el.getBoundingClientRect ? el.getBoundingClientRect() : null;
                if (!r || !(r.width > 0) || !(r.height > 0)) return false;
                const view = (el.ownerDocument && el.ownerDocument.defaultView) || (typeof window !== "undefined" ? window : null);
                if (view && typeof view.getComputedStyle === "function") {
                    const st = view.getComputedStyle(el);
                    if (st && (st.display === "none" || st.visibility === "hidden" || st.opacity === "0")) return false;
                }
                return true;
            } catch (_) { return false; }
        }
        function __agyDepth(el) {
            let depth = 0;
            let node = el;
            while (node && depth < 1000) {
                node = node.parentElement || (node.parentNode && node.parentNode.host) || null;
                depth++;
            }
            return depth;
        }
        function __agyKey(el, search, order) {
            if (!search) return [__agyIsVisible(el) ? 0 : 1, order];
            let exact = false;
            let length = Infinity;
            for (const label of __agyLabels(el, true)) {
                if (label === search) exact = true;
                if (label.includes(search)) length = Math.min(length, label.length);
            }
            return [__agyIsVisible(el) ? 0 : 1, exact ? 0 : 1, __agyIsInteractive(el) ? 0 : 1, length, -__agyDepth(el), order];
        }
        function __agyLess(a, b) {
            for (let i = 0; i < a.length; i++) {
                if (a[i] !== b[i]) return a[i] < b[i];
            }
            return false;
        }
        function __agyPick(candidates, search) {
            let best = null;
            let bestKey = null;
            candidates.forEach((el, order) => {
                const key = __agyKey(el, search, order);
                if (best === null || __agyLess(key, bestKey)) { best = el; bestKey = key; }
            });
            return best;
        }
        // Bouton d'un composant web : premier contrôle de sa shadow root (le texte affiché vient souvent d'un <slot>).
        function __agyShadowControl(el) {
            if (!el || !el.shadowRoot || !String(__agyTag(el)).includes("-")) return null;
            let inner = [];
            try { inner = Array.from(el.shadowRoot.querySelectorAll("button, a[href], [role='button'], [role='link']")); } catch (_) { /* shadow root not queryable: its controls are skipped */ }
            return inner[0] || null;
        }
        // Contrôle le plus proche dans l'arbre RENDU : un texte placé dans un <slot> remonte par ce slot jusqu'au
        // bouton du composant qui l'affiche, jamais jusqu'à la carte qui contient le composant.
        function __agyInteractiveTarget(el) {
            let node = el;
            for (let hops = 0; node && hops < 12; hops++) {
                if (node.nodeType === 11) { node = node.host || null; continue; }
                if (__agySkipped(node)) break;
                if (__agyIsInteractive(node)) return node;
                const inner = __agyShadowControl(node);
                if (inner) return inner;
                node = node.assignedSlot || node.parentElement || (node.parentNode && node.parentNode.host) || null;
            }
            return el;
        }
        function __agyFindByText(text) {
            const search = __agyNorm(text);
            if (!search) return null;
            const matches = __agyAllElements(document).filter(el => {
                if (__agySkipped(el)) return false;
                const raw = el.textContent !== undefined && el.textContent !== null ? el.textContent : el.innerText;
                if (__agyNorm(raw).includes(search)) return __agyLabels(el, false).some(l => l.includes(search));
                return [__agyAttr(el, "aria-label"), __agyAttr(el, "title"), __agyAttr(el, "placeholder"), __agyAttr(el, "alt"), typeof el.value === "string" ? el.value : ""]
                    .some(v => __agyNorm(v).includes(search));
            });
            const best = __agyPick(matches, search);
            return best ? __agyInteractiveTarget(best) : null;
        }
        const kit = { __agyNorm, __agyAttr, __agyTag, __agySkipped, __agyLabels, __agyAllElements, __agyIsInteractive,
            __agyIsVisible, __agyDepth, __agyKey, __agyLess, __agyPick, __agyInteractiveTarget, __agyFindByText };
        if (!install) return kit;
        try { (typeof window !== "undefined" ? window : globalThis).__nexusBrowserTextKit = kit; } catch (_) { /* the page forbids the global: the kit is still returned for this call */ }
        return true;
}

// -----------------------------------------------------------------------------
// Souris réelle, côté page : localisation, point visé (défilement, iframes same-origin), test d'atteinte
// (elementFromPoint à travers les shadow roots) et sonde isTrusted posée sur le document de l'élément.
// Vraie fonction autonome : sérialisée pour Runtime.evaluate, ou injectée par chrome.scripting (repli JavaScript).
// -----------------------------------------------------------------------------
function agyMouseKit(spec, textKit, locatorKit) {
    const win0 = typeof window !== "undefined" ? window : globalThis;
    const doc0 = typeof document !== "undefined" ? document : null;
    const kit = textKit || win0.__nexusBrowserTextKit || null;
    const lk = locatorKit || win0.__nexusBrowserLocatorKit || null;
    // Échec détaillé du dernier locate() (localisateur ambigu, aucun élément...).
    let locateFailure = null;
    // Mark périmée retrouvée par son rôle et son nom (dit dans la réponse du geste).
    let recoveredMark = null;
    let pickNote;  // what the agent must know of the element fieldOf chose
    let store = win0.__nexusBrowserMouse;
    if (!store || !store.probes || typeof store.probes.get !== "function") {
        store = { probes: new Map(), seq: 0 };
        try { win0.__nexusBrowserMouse = store; } catch (_) { /* the page forbids the global: the store lives for this call only */ }
    }
    if (!store.layers || typeof store.layers.get !== "function") store.layers = new Map();

    // Arbre aplati (rendu) : un nœud placé dans un <slot> remonte par ce slot, donc par le bouton du composant web
    // qui l'affiche ; sinon parent, puis hôte d'une shadow root.
    function up(node) { return node ? (node.assignedSlot || node.parentNode || node.parentElement || node.host || null) : null; }
    function within(node, el) {
        for (let n = node, i = 0; n && i < 5000; n = up(n), i++) if (n === el) return true;
        return false;
    }
    function reaches(node, el) {
        if (within(node, el)) return true;
        try {
            const label = node && typeof node.closest === "function" ? node.closest("label") : null;
            return !!(label && label.control && label.control === el);
        } catch (_) { return false; }
    }
    function describe(node) {
        if (!node || !node.tagName) return null;
        let out = String(node.tagName).toLowerCase();
        const id = node.id || (typeof node.getAttribute === "function" ? node.getAttribute("id") : null);
        if (id) out += "#" + id;
        const cls = typeof node.className === "string" ? node.className.trim().split(/\s+/).filter(Boolean).slice(0, 2) : [];
        if (cls.length) out += "." + cls.join(".");
        return out;
    }
    // What covers an element: a cookie or consent banner, a modal window or its backdrop (the element or one of its
    // ancestors up to <body>), else null. Read by its role, aria-modal, <dialog>, and its id and classes, the way
    // consent tools (OneTrust, Didomi, Fides, tarteaucitron...) and dialog libraries (Angular CDK, Bootstrap, MUI...)
    // name them.
    const CONSENT_NAMES = /cookie|consent|gdpr|rgpd|privacy|fides|onetrust|didomi|cookiebot|truste|tarteaucitron|usercentrics|axeptio|qc-cmp|sp_message|(^|[-_\s])cmp([-_\s]|$)/i;
    const MODAL_NAMES = /backdrop|overlay|modal|dialog|scrim|lightbox/i;
    const CONSENT_TEXT = /\bcookies?\b|\bconsent\b|\btraceurs\b|\bconsentement\b/i;
    function fixedLayer(n) {
        try {
            const view = (n.ownerDocument && n.ownerDocument.defaultView) || win0;
            const pos = view && typeof view.getComputedStyle === "function" ? view.getComputedStyle(n).position : "";
            return pos === "fixed" || pos === "sticky";
        } catch (_) { return false; }
    }
    function coverKind(node) {
        let kind = null;
        for (let n = node, i = 0; n && i < 24; n = up(n), i++) {
            if (!n.tagName) continue;  // shadow root: its host is next
            const tag = String(n.tagName).toUpperCase();
            if (tag === "BODY" || tag === "HTML") break;
            const get = (a) => (typeof n.getAttribute === "function" ? n.getAttribute(a) : null) || "";
            const names = (n.id || get("id")) + " " + (typeof n.className === "string" ? n.className : get("class"));
            if (CONSENT_NAMES.test(names) || CONSENT_NAMES.test(get("aria-label"))) return "cookie_banner";
            // Bandeau aux noms génériques (#banner, .bar) : une couche fixe dont le texte parle de cookies.
            if (fixedLayer(n) && CONSENT_TEXT.test(String(n.innerText || n.textContent || "").slice(0, 600))) return "cookie_banner";
            const role = get("role").toLowerCase();
            if (!kind && (role === "dialog" || role === "alertdialog" || get("aria-modal") === "true" || tag === "DIALOG" || MODAL_NAMES.test(names))) kind = "modal";
        }
        return kind;
    }
    function coverAdvice(kind, by) {
        if (kind === "cookie_banner") return " <" + by + "> looks like a cookie or consent banner: answer it first (its own reject or close button; browser_press_key Escape may close it), then retry. Never click the overlay itself.";
        if (kind === "modal") return " <" + by + "> looks like a modal window or its backdrop: close it first (browser_press_key Escape, or its own close or cancel button), then retry. Never click the overlay itself.";
        return "";
    }
    // Couche ni modale ni bandeau (valeur affichée d'une liste, lien étiré d'une carte) : le clic reste refusé, mais le
    // contrôle sous le point est nommé avec un localisateur. Sans contrôle dans la couche, le seul contrôle de la plus
    // petite boîte qui contient la couche et l'élément.
    function controlHint(blocker, el) {
        try {
            let control = controlOf(blocker);
            for (let n = up(blocker), i = 0; !control && n && i < 4; n = up(n), i++) {
                if (tagUp(n) === "BODY" || tagUp(n) === "HTML") break;
                if (!within(el, n) || typeof n.querySelectorAll !== "function") continue;
                const inside = Array.from(n.querySelectorAll("*")).filter(c => controlOf(c) === c);
                if (inside.length === 1) control = inside[0];
                break;
            }
            if (!control || control === el || !lk) return "";
            const role = lk.roleOf(control);
            const name = lk.norm(lk.accessibleName(control));
            const id = String(attrOf(control, "id") || "");
            const where = role && name && name.length <= 120 ? "locator " + JSON.stringify({ role, name, exact: true })
                : (/^[A-Za-z][\w-]*$/.test(id) ? "selector #" + id : "");
            return " Under the point is <" + describe(control) + ">" + (where ? ", " + where : "") +
                ": target it only if it is what you mean, it may lead elsewhere.";
        } catch (_) { return ""; }  // control unreadable: the refusal keeps its plain message
    }
    // Mot de passe, code à usage unique, carte bancaire : sa valeur ne sort jamais de la page (kit de localisation).
    function sensitive(el) {
        if (lk && typeof lk.sensitiveField === "function") return lk.sensitiveField(el);
        return String((el && el.type) || "").toLowerCase() === "password";
    }
    // Glisser natif (HTML5) possible depuis cet élément : lui ou un ancêtre draggable, un lien, une image, du texte
    // sélectionné. Faux seulement quand rien ne l'est (aucun drop natif à attendre).
    function dragCapableOf(el) {
        for (let n = el, i = 0; n && n.nodeType === 1 && i < 50; n = n.parentNode, i++) {
            const tag = String(n.tagName).toUpperCase();
            const attr = typeof n.getAttribute === "function" ? n.getAttribute("draggable") : null;
            if (attr === "false") return false;
            if (n.draggable === true || attr === "true" || tag === "IMG" || (tag === "A" && typeof n.getAttribute === "function" && n.getAttribute("href") !== null)) return true;
        }
        try {
            const sel = ((el.ownerDocument && el.ownerDocument.defaultView) || win0).getSelection();
            if (sel && String(sel).length) return true;
        } catch (_) { return true; }  // no selection API here: treated as draggable text, waited for as before
        return false;
    }
    // Lien qui ouvre un nouvel onglet (target=_blank) : voir performMouseAction.
    function blankLinkOf(el) {
        for (let n = el, i = 0; n && n.nodeType === 1 && i < 50; n = n.parentNode, i++) {
            if (String(n.tagName).toUpperCase() !== "A" || typeof n.getAttribute !== "function" || n.getAttribute("href") === null) continue;
            return String(n.getAttribute("target") || "").trim().toLowerCase() === "_blank";
        }
        return false;
    }
    function info(el) {
        const raw = el.innerText !== undefined && el.innerText !== null ? el.innerText : (typeof el.value === "string" && !sensitive(el) ? el.value : "");
        return {
            tagName: el.tagName || null,
            id: el.id || (typeof el.getAttribute === "function" ? el.getAttribute("id") : null) || null,
            text: raw ? String(raw).slice(0, 50) : null
        };
    }
    // out: every match is added to it, in the order findDeep looks for them.
    function findDeep(root, selector, index, out) {
        if (!root || !root.querySelectorAll) return null;
        try {
            const els = root.querySelectorAll(selector);
            if (out) out.push(...els);
            else if (els && els[index]) return els[index];
        } catch (_) { /* invalid selector for this document: not found here */ }
        let all = [];
        try { all = root.querySelectorAll("*"); } catch (_) { /* root not queryable: no element from it */ }
        for (const child of all) {
            if (child.shadowRoot) {
                const res = findDeep(child.shadowRoot, selector, index, out);
                if (res) return res;
            }
        }
        let frames = [];
        try { frames = root.querySelectorAll("iframe"); } catch (_) { /* root not queryable: no frame from it */ }
        for (const frame of frames) {
            try {
                if (frame.contentDocument) {
                    const res = findDeep(frame.contentDocument, selector, index, out);
                    if (res) return res;
                }
            } catch (_) { /* cross-origin frame: its document is not readable, skipped */ }
        }
        return null;
    }
    // Selector of a field to fill in (onlyVisible): the only field it leads to (a wrapper leads to the field inside it), or the only
    // visible one among several, said when it was not the first or is hidden; otherwise the candidates, each with what designates
    // it alone. trigger_probe.js (typed) follows the same rule.
    function fieldOf(sel) {
        const all = [];
        findDeep(doc0, sel, 0, all);
        const visible = all.filter(lk.isVisible);
        const pool = [...new Set((visible.length ? visible : all).map(editTargetOf))];
        if (pool.length === 1) {
            const el = pool[0];
            if (!visible.length) pickNote = "This element is not visible: if the page shows a control of its own instead, check that it follows.";
            else if (el !== editTargetOf(all[0])) pickNote = all.length + " elements match this selector: the only visible one was used.";
            return el;
        }
        if (!all.length) return null;
        const list = pool.slice(0, 10).map((n, i) => {
            const c = lk.describe({ el: n });
            return "[" + i + "] " + (c.role || c.tag) + " " + JSON.stringify(c.name.slice(0, 60)) + " <" + describe(n) + "> -> " + ownTarget(n, c.role, sel, !visible.length);
        }).join("; ");
        locateFailure = {
            ambiguous: true,
            error: "Ambiguous selector " + JSON.stringify(sel) + ": " + all.length + " elements match, " + (visible.length || "none") +
                " visible. Nothing was done. Resend with the selector, locator or mark given after \"->\" for the element you mean: " +
                list + (pool.length > 10 ? "; " + (pool.length - 10) + " more" : "")
        };
        return null;
    }
    // What to resend for this match of sel alone: a selector, else (twins in shadow roots or same-origin frames, that no selector
    // tells apart) its role and rank. The page above is searched before a frame of another origin: there the selector keeps
    // sel, which matched nothing above, and a rank would count the matches above.
    function ownTarget(el, role, sel, includeHidden) {
        const framed = !!win0.parent && win0.parent !== win0.self;
        const own = ownSelector(el);
        if (own) return JSON.stringify(framed ? own + ":is(" + sel + ")" : own);
        const locator = { role, engine: "dom", ...(includeHidden ? { includeHidden } : {}) };
        const nth = framed || !role ? -1 : lk.query(doc0, locator).matches.findIndex(m => m.el === el);
        return nth < 0 ? "its mark in browser_interactive_map" : "locator " + JSON.stringify({ ...locator, nth });
    }
    // A selector that matches this element alone: its id, else its place under the nearest ancestor that has one. null: none does.
    function ownSelector(el) {
        let path = "";
        for (let n = el; n && n.nodeType === 1; n = n.parentElement) {
            const tag = String(n.tagName).toLowerCase();
            const id = typeof n.getAttribute === "function" ? n.getAttribute("id") : null;
            const alone = (part) => {
                const found = [];
                findDeep(doc0, part + path, 0, found);
                return found.length === 1 && found[0] === el;
            };
            const byId = id ? (/^[A-Za-z_][\w-]*$/.test(id) ? "#" + id : "[id=" + cssString(id) + "]") : "";
            if (byId && alone(byId)) return byId + path;
            const twins = n.parentNode && n.parentNode.children ? Array.from(n.parentNode.children).filter(c => c.tagName === n.tagName) : [];
            const place = tag + (twins.length ? ":nth-of-type(" + (twins.indexOf(n) + 1) + ")" : "");
            if (alone(place)) return place + path;
            path = " > " + place + path;
        }
        return null;
    }
    function axPool(token) {
        const reg = win0.__nexusBrowserAx;
        const list = reg && token ? reg[token] : null;
        return Array.isArray(list) ? list.filter(x => x && x.el && x.el.isConnected !== false).map(x => ({ el: x.el, role: x.role, name: x.name })) : null;
    }
    // Correspondances d'un localisateur dans ce contexte (ce cadre et ses cadres same-origin).
    function locatorMatches(loc) {
        if (!lk) throw new Error("Locator engine unavailable in this context");
        return lk.query(doc0, loc.locator, loc.axToken ? axPool(loc.axToken) : null);
    }
    // Élément d'une mark remplacé par la page (rendu React, Vue...) : l'unique élément qui porte encore le rôle et le
    // nom relevés à la pose de la mark le remplace ; aucun ou plusieurs : échec sans geste.
    function recoverMark(mark) {
        const meta = win0.__nexus_som_meta;
        const m = meta && typeof meta.get === "function" ? meta.get(mark) : null;
        const stale = "Mark #" + mark + " is stale: the page replaced its element";
        const again = ": run browser_interactive_map or browser_axtree again.";
        if (!lk || !m || !m.role || !m.name) {
            locateFailure = { notFound: true, stale: true, error: stale + again };
            return null;
        }
        let list = [];
        try { list = lk.query(doc0, { role: m.role, name: m.name, exact: true }).matches; } catch (_) { /* kit query failed on this document: no match, the mark is not recovered */ }
        if (list.length !== 1) {
            const what = m.role + " " + JSON.stringify(m.name);
            locateFailure = {
                notFound: true, stale: true,
                error: stale + (list.length ? " and " + list.length + " elements are now " + what : " and no " + what + " is left") + again
            };
            return null;
        }
        win0.__nexus_som_elements.set(mark, list[0].el);
        m.recovered = true;
        recoveredMark = { mark, role: m.role, name: m.name };
        return list[0].el;
    }
    // Élément d'une mark. Déjà retrouvé par une lecture (contrôle du geste par le moteur) : dit aussi dans la réponse du geste.
    function markedElement(mark, el) {
        if (el && el.isConnected === false) return recoverMark(mark);
        const m = win0.__nexus_som_meta && typeof win0.__nexus_som_meta.get === "function" ? win0.__nexus_som_meta.get(mark) : null;
        if (el && m && m.recovered) recoveredMark = { mark, role: m.role, name: m.name };
        return el;
    }
    function locate(loc) {
        if (!loc) return null;
        locateFailure = null;
        pickNote = undefined;
        if (loc.locator) {
            let res;
            try { res = locatorMatches(loc); } catch (error) {
                locateFailure = { invalid: true, error: String(error && error.message || error) };
                return null;
            }
            const list = res.matches;
            let index = loc.pick;
            if (index === undefined || index === null) {
                if (list.length > 1) {
                    locateFailure = { ambiguous: true, count: list.length, candidates: list.slice(0, 10).map(m => lk.describe(m)) };
                    return null;
                }
                index = 0;
            }
            if (index < 0) index = list.length + index;
            const hit = list[index];
            if (!hit) {
                locateFailure = { notFound: true, hidden: res.hidden, error: "No element matches the locator " + JSON.stringify(loc.locator) };
                return null;
            }
            return hit.el;
        }
        if (loc.probeRef) {
            const probe = store.probes.get(loc.probeRef);
            return probe && probe.el && probe.el.isConnected !== false ? probe.el : null;
        }
        if (loc.active) {
            let a = doc0 ? doc0.activeElement : null;
            for (let i = 0; a && i < 64; i++) {
                let inner = null;
                if (a.shadowRoot && a.shadowRoot.activeElement) inner = a.shadowRoot.activeElement;
                else if (String(a.tagName || "").toUpperCase() === "IFRAME") { try { const frameDoc = /** @type {HTMLIFrameElement} */ (a).contentDocument; inner = frameDoc && frameDoc.activeElement; } catch (_) { /* cross-origin frame: the focus stays on the frame element */ } }
                if (!inner || inner === a) break;
                a = inner;
            }
            const tag = String((a && a.tagName) || "").toUpperCase();
            return a && tag !== "BODY" && tag !== "HTML" ? a : null;
        }
        const som = win0.__nexus_som_elements;
        if (loc.mark !== undefined && loc.mark !== null) {
            const el = som && typeof som.get === "function" ? (som.get(Number(loc.mark)) || null) : null;
            return markedElement(Number(loc.mark), el);
        }
        if (loc.selector) {
            const sel = String(loc.selector);
            if (/^#[0-9]+$/.test(sel) && som && typeof som.has === "function" && som.has(Number(sel.slice(1)))) {
                return markedElement(Number(sel.slice(1)), som.get(Number(sel.slice(1))));
            }
            return loc.onlyVisible && lk ? fieldOf(sel) : findDeep(doc0, sel, loc.index || 0);
        }
        if (loc.text) return kit ? kit.__agyFindByText(loc.text) : null;
        if (loc.point) {
            const hit = deepHit(doc0, Number(loc.point.x), Number(loc.point.y));
            return hit || null;
        }
        return null;
    }
    function notFound(loc) {
        if (locateFailure) {
            if (locateFailure.ambiguous) return Object.assign({ notFound: false, error: "Ambiguous locator" }, locateFailure);
            if (locateFailure.invalid) return Object.assign({ notFound: false }, locateFailure);
            return locateFailure;
        }
        if (loc && loc.active) return { notFound: true, error: "No field has focus (give selector, mark or locator)" };
        if (loc && loc.mark !== undefined && loc.mark !== null) {
            return { notFound: true, error: "No element registered for mark #" + loc.mark + ". Take a browser_axtree snapshot or a browser_interactive_map first." };
        }
        const didYouMean = loc && loc.selector ? selectorSuggestions(String(loc.selector)) : [];
        const hint = didYouMean.length ? " Did you mean: " + JSON.stringify(didYouMean) + "?"
            : " browser_find with a locator (role and name) or browser_interactive_map lists what the page offers.";
        return { notFound: true, error: "Element not found for " + JSON.stringify(loc) + "." + hint, didYouMean };
    }
    // CSS selector that found nothing: visible elements of this document whose id, name, aria-label, formcontrolname,
    // placeholder, data-testid or label carries one of its values (textarea[name=releaseNotes] -> textarea#releaseNotes
    // when the page leaves name empty), each given as a selector that matches it alone. Same tag first, 3 at most.
    const HINT_ATTRS = ["name", "aria-label", "formcontrolname", "placeholder", "data-testid"];
    function hintKey(v) { return String(v || "").toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ""); }
    function cssString(v) { return "\"" + String(v).replace(/\\/g, "\\\\").replace(/"/g, "\\\"").replace(/\n/g, "\\a ") + "\""; }
    function attrOf(el, name) { return typeof el.getAttribute === "function" ? el.getAttribute(name) : null; }
    function hintVisible(el) {
        try {
            const r = el.getBoundingClientRect();
            if (!r || !(r.width > 0) || !(r.height > 0)) return false;
            const st = typeof win0.getComputedStyle === "function" ? win0.getComputedStyle(el) : null;
            return !(st && (st.display === "none" || st.visibility === "hidden"));
        } catch (_) { return false; }
    }
    function selectorSuggestions(selector) {
        if (!doc0 || typeof doc0.querySelectorAll !== "function") return [];
        const keys = new Set();
        const attrRe = /\[\s*[\w:-]+\s*[~|^$*]?=\s*(?:"((?:[^"\\]|\\.)*)"|'((?:[^'\\]|\\.)*)'|([^\]\s]+))\s*[is]?\s*\]/g;
        for (let m; (m = attrRe.exec(selector));) keys.add(hintKey(m[1] !== undefined ? m[1] : m[2] !== undefined ? m[2] : m[3]));
        for (const m of selector.replace(/\[[^\]]*\]/g, "").matchAll(/#((?:[\w-]|\\.)+)/g)) keys.add(hintKey(m[1].replace(/\\/g, "")));
        keys.delete("");
        if (!keys.size) return [];
        const last = selector.trim().split(/[\s>+~]+/).pop() || "";
        const tagM = /^([a-zA-Z][\w-]*)/.exec(last);
        const wantedTag = tagM ? tagM[1].toUpperCase() : null;
        let all = [];
        try { all = Array.from(doc0.querySelectorAll("*")).slice(0, 20000); } catch (_) { return []; }
        const found = [];
        for (const el of all) {
            const tag = tagUp(el);
            if (!tag || tag === "HTML" || tag === "BODY" || tag === "HEAD") continue;
            const values = [el.id || attrOf(el, "id"), ...HINT_ATTRS.map(a => attrOf(el, a))];
            try { for (const l of Array.from(el.labels || [])) values.push(l.textContent); } catch (_) { /* no labels on this element */ }
            if (!values.some(v => keys.has(hintKey(v))) || !hintVisible(el)) continue;
            const lower = tag.toLowerCase();
            const unique = (name, value) => all.filter(o => tagUp(o) === tag && (name === "id" ? (o.id || attrOf(o, "id")) : attrOf(o, name)) === value).length === 1
                && (name !== "id" || all.filter(o => (o.id || attrOf(o, "id")) === value).length === 1);
            let sel = null;
            const id = el.id || attrOf(el, "id");
            if (id && unique("id", id)) {
                sel = /^[A-Za-z_][\w-]*$/.test(id) ? lower + "#" + id : lower + "[id=" + cssString(id) + "]";
            } else {
                // The attribute that carried the value first, then the others.
                const order = HINT_ATTRS.filter(a => keys.has(hintKey(attrOf(el, a)))).concat(HINT_ATTRS.filter(a => !keys.has(hintKey(attrOf(el, a)))));
                for (const name of order) {
                    const v = attrOf(el, name);
                    if (v && unique(name, v)) { sel = lower + "[" + name + "=" + cssString(v) + "]"; break; }
                }
            }
            if (sel && sel !== selector.trim() && !found.some(f => f.sel === sel)) found.push({ sel, same: tag === wantedTag });
        }
        found.sort((a, b) => Number(b.same) - Number(a.same));
        return found.slice(0, 3).map(f => f.sel);
    }
    // Champ réellement éditable visé : contrôle d'un <label>, ou unique champ éditable contenu dans l'élément.
    function tagUp(n) { return String((n && n.tagName) || "").toUpperCase(); }
    // État du type d'un <input> selon HTML : valeur absente, vide ou inconnue (type="short_text" de Typeform) = texte.
    // Lu sur l'attribut puis normalisé (jamais une propriété que la page pourrait masquer).
    const INPUT_TYPES = new Set(["hidden", "text", "search", "tel", "url", "email", "password", "date", "month", "week",
        "time", "datetime-local", "number", "range", "color", "checkbox", "radio", "file", "submit", "image", "reset", "button"]);
    const TEXT_TYPES = new Set(["text", "search", "email", "url", "tel", "password", "number"]);
    // Champs à sélecteur (date, heure, couleur, curseur) : pas de frappe caractère par caractère fiable ; valeur posée
    // par le setter natif puis input/change, comme Playwright, et relue.
    const PICKER_TYPES = new Set(["date", "time", "datetime-local", "month", "week", "color", "range"]);
    function inputTypeOf(n) {
        const raw = typeof n.getAttribute === "function" ? n.getAttribute("type") : n.type;
        const t = String(raw || "").trim().toLowerCase();
        return INPUT_TYPES.has(t) ? t : "text";
    }
    function isTextInput(n) {
        return tagUp(n) === "INPUT" && TEXT_TYPES.has(inputTypeOf(n));
    }
    function editableOf(n) { return isTextInput(n) || tagUp(n) === "TEXTAREA" || tagUp(n) === "SELECT" || !!(n && n.isContentEditable); }
    function editTargetOf(el) {
        if (!el) return el;
        if (tagUp(el) === "LABEL" && el.control) return el.control;
        if (!editableOf(el) && typeof el.querySelectorAll === "function") {
            let inner = [];
            try { inner = Array.from(el.querySelectorAll("input, textarea, select, [contenteditable='true'], [contenteditable='']")).filter(editableOf); } catch (_) { /* element not queryable: no editable descendant */ }
            if (inner.length === 1) return inner[0];
        }
        return el;
    }
    function rectOf(el) {
        const r = el.getBoundingClientRect();
        return {
            left: r.left !== undefined ? r.left : r.x,
            top: r.top !== undefined ? r.top : r.y,
            width: r.width,
            height: r.height
        };
    }
    function viewOf(node) {
        const d = (node && node.ownerDocument) || doc0;
        return { doc: d, win: (d && d.defaultView) || win0 };
    }
    function deepHit(d, x, y) {
        if (!d || typeof d.elementFromPoint !== "function") return undefined;
        let hit = d.elementFromPoint(x, y);
        for (let i = 0; hit && hit.shadowRoot && i < 64; i++) {
            const root = hit.shadowRoot;
            const inner = typeof root.elementFromPoint === "function" ? root.elementFromPoint(x, y) : null;
            if (!inner || inner === hit) break;
            hit = inner;
        }
        return hit;
    }
    function frameOf(w) {
        try { return (w && w.frameElement) || null; } catch (_) { return null; }
    }
    // Point local (repère du document de l'élément) -> viewport principal ; chaque cadre parent doit aussi être atteint.
    function project(el, lx, ly) {
        const own = viewOf(el);
        const hit = deepHit(own.doc, lx, ly);
        if (hit === null) return { ok: false, blocker: null, reason: "outside the viewport" };
        if (hit !== undefined && !reaches(hit, el)) return { ok: false, blocker: hit };
        const up2 = climb(own.win, lx, ly, true);
        return up2.ok ? Object.assign(up2, { hit }) : up2;
    }
    // Remonte les cadres same-origin depuis la fenêtre w : chaque <iframe> parent doit être atteint au point.
    function climb(w, lx, ly, check) {
        let x = lx;
        let y = ly;
        let depth = 0;
        let fe = frameOf(w);
        while (fe && depth < 32) {
            const off = lk.frameOffset(fe);
            x = off.x + x * off.sx;
            y = off.y + y * off.sy;
            depth++;
            const parent = viewOf(fe);
            if (check) {
                const outer = deepHit(parent.doc, x, y);
                if (outer === null) return { ok: false, blocker: null, reason: "frame outside the viewport" };
                if (outer !== undefined && !within(outer, fe)) return { ok: false, blocker: outer };
            }
            fe = frameOf(parent.win);
        }
        return { ok: true, x, y, depth };
    }
    // Centre de la partie visible, puis points intérieurs (quarts, puis coins rentrés de 2 px).
    function candidates(el) {
        const w = viewOf(el).win;
        const r = rectOf(el);
        const vw = w && typeof w.innerWidth === "number" && w.innerWidth > 0 ? w.innerWidth : Infinity;
        const vh = w && typeof w.innerHeight === "number" && w.innerHeight > 0 ? w.innerHeight : Infinity;
        const l = Math.max(r.left, 0);
        const t = Math.max(r.top, 0);
        const rr = Math.min(r.left + r.width, vw);
        const bb = Math.min(r.top + r.height, vh);
        if (!(rr - l >= 1) || !(bb - t >= 1)) return [];
        const W = rr - l;
        const H = bb - t;
        const pts = [[l + W / 2, t + H / 2]];
        for (const [fx, fy] of [[0.25, 0.25], [0.75, 0.25], [0.25, 0.75], [0.75, 0.75]]) pts.push([l + W * fx, t + H * fy]);
        const inset = Math.min(2, W / 4, H / 4);
        pts.push([l + inset, t + inset], [rr - inset, t + inset], [l + inset, bb - inset], [rr - inset, bb - inset]);
        const seen = new Set();
        return pts.filter(([x, y]) => {
            const key = Math.round(x * 4) + ":" + Math.round(y * 4);
            if (seen.has(key)) return false;
            seen.add(key);
            return true;
        });
    }
    // Chrome a-t-il déjà compté un appui de confiance dans la page (ou ses cadres) depuis son chargement ? null : non lisible.
    // Jamais isActive : un window.open ou un plein écran le consomme, le clic qui l'a ouvert passait pour perdu.
    function everActivated(el) {
        try {
            const value = viewOf(el).win.navigator.userActivation.hasBeenActive;
            return typeof value === "boolean" ? value : null;
        } catch (_) { return null; /* API absent: no proof either way */ }
    }
    function addProbe(el, types) {
        const d = viewOf(el).doc;
        const id = ++store.seq;
        const probe = { el, doc: d, activatedBefore: everActivated(el), types: types.slice(), any: 0, trusted: 0, untrusted: 0, seen: [], created: Date.now(), attached: false };
        probe.listener = (ev) => {
            let origin = ev.target;
            try {
                const path = typeof ev.composedPath === "function" ? ev.composedPath() : null;
                if (path && path.length) origin = path[0];
            } catch (_) { /* composedPath unavailable: the event target is the origin */ }
            if (ev.isTrusted) probe.any++;
            if (!reaches(origin, el)) return;
            if (ev.isTrusted) {
                probe.trusted++;
                if (probe.seen.length < 64) probe.seen.push(ev.type);
            } else {
                probe.untrusted++;
            }
        };
        if (d && typeof d.addEventListener === "function") {
            for (const type of probe.types) d.addEventListener(type, probe.listener, true);
            probe.attached = true;
        }
        store.probes.set(id, probe);
        return id;
    }
    function dropProbe(id) {
        const probe = store.probes.get(id);
        if (!probe) return null;
        store.probes.delete(id);
        if (probe.attached) {
            for (const type of probe.types) {
                try { probe.doc.removeEventListener(type, probe.listener, true); } catch (_) { /* document already gone: nothing left to unhook */ }
            }
        }
        return probe;
    }
    function probeReport(probe) {
        // any : événements de confiance vus par le document, quel que soit leur élément ; untouched : preuve qu'aucun appui
        // n'est jamais arrivé dans la page, même arrêté avant la sonde ou reçu par un cadre.
        return {
            any: probe.any,
            untouched: probe.activatedBefore === false && everActivated(probe.el) === false,
            trusted: probe.trusted,
            untrusted: probe.untrusted,
            seen: probe.seen.slice(),
            drops: probe.seen.filter(t => t === "drop").length,
            attached: probe.attached
        };
    }
    function round2(v) { return Math.round(v * 100) / 100; }

    // --- Élément couvert : couche vide traversée, barre collante évitée, jamais un clic sur la couche elle-même.
    const CONTROL_ROLES = new Set(["button", "link", "menuitem", "menuitemcheckbox", "menuitemradio", "tab", "option",
        "switch", "checkbox", "radio", "treeitem", "textbox", "searchbox", "combobox", "slider", "spinbutton"]);
    // Contenu qui se voit ou qui réagit : une couche qui en porte n'est jamais traversée.
    const CONTENT_SELECTOR = "img, svg, video, canvas, iframe, embed, object, picture, button, a, input, select, " +
        "textarea, label, summary, [role], [tabindex], [onclick], [contenteditable]";
    function attrOf(n, a) { try { return n && typeof n.getAttribute === "function" ? n.getAttribute(a) : null; } catch (_) { return null; } }
    function styleOf(n) {
        try {
            const w = viewOf(n).win;
            return w && typeof w.getComputedStyle === "function" ? w.getComputedStyle(n) : null;
        } catch (_) { return null; }
    }
    // Contrôle (bouton, lien, rôle actif) qui contient le nœud, lui compris, dans l'arbre aplati.
    function controlOf(node) {
        for (let n = node, i = 0; n && i < 64; n = up(n), i++) {
            if (n.nodeType !== undefined && n.nodeType !== 1) continue;
            const t = tagUp(n);
            if (t === "BODY" || t === "HTML") return null;
            if (t === "BUTTON" || t === "SUMMARY" || t === "SELECT" || t === "TEXTAREA" || (t === "A" && attrOf(n, "href") !== null)) return n;
            if (t === "INPUT" && inputTypeOf(n) !== "hidden") return n;
            if (CONTROL_ROLES.has(String(attrOf(n, "role") || "").toLowerCase())) return n;
        }
        return null;
    }
    function transparent(color) {
        const c = String(color || "").replace(/\s+/g, "").toLowerCase();
        if (!c || c === "transparent") return true;
        const m = /^rgba\([^,]+,[^,]+,[^,]+,([0-9.]+)\)$/.exec(c);
        return !!m && Number(m[1]) < 0.05;
    }
    // Case ou bouton radio stylé : l'<input> n'a pas de surface à lui (taille nulle, 1 px rogné, opacité 0), c'est son
    // <label> que la page montre.
    function hiddenToggle(el) {
        if (tagUp(el) !== "INPUT" || !["checkbox", "radio"].includes(inputTypeOf(el))) return false;
        const r = rectOf(el);
        const st = styleOf(el);
        return !(r.width > 1) || !(r.height > 1) || !!(st && st.opacity !== undefined && Number(st.opacity) === 0);
    }
    // Points d'un <label> réellement associé à l'<input> (el.labels et label.control) : Chrome transmet son clic à
    // l'<input>. Jamais sur un lien ou un bouton posé dans le label, qui garderait le clic pour lui.
    function labelPoints(el, scroll, all) {
        let labels = [];
        try { labels = Array.from(el.labels || []).filter(l => l && l.control === el); } catch (_) { /* labels unreadable: none */ }
        for (const label of labels) {
            if (scroll !== "none" && typeof label.scrollIntoView === "function") {
                try { label.scrollIntoView({ behavior: "instant", block: scroll, inline: scroll }); } catch (_) { /* detached label: no point below */ }
            }
            const points = [];
            for (const [lx, ly] of candidates(label)) {
                const p = project(label, lx, ly);
                const inner = p.ok ? controlOf(p.hit) : null;
                if (!p.ok || (inner && inner !== el && within(inner, label))) continue;
                points.push(p);
                if (!all) break;
            }
            if (points.length) return { label, points };
        }
        return null;
    }
    // Boîte de dialogue modale ouverte qui ne contient pas l'élément : la couche qui couvre est son fond, refus.
    function blockedByModal(el) {
        const d = viewOf(el).doc;
        let modals = [];
        try { modals = Array.from(d.querySelectorAll("[aria-modal='true'], dialog[open]")); } catch (_) { return true; }
        return modals.some(m => !within(el, m));
    }
    // Couche sans contenu ni rôle (calque transparent d'une application, X par exemple) : traversable. Tout ce qui ne
    // se lit pas avec certitude (style, descendants) reste un vrai obstacle.
    function emptyLayer(n, el) {
        if (!n || (n.nodeType !== undefined && n.nodeType !== 1) || typeof n.querySelector !== "function") return false;
        const t = tagUp(n);
        if (t === "BODY" || t === "HTML" || t === "DIALOG" || t === "IFRAME") return false;
        if (controlOf(n) || n.isContentEditable) return false;
        const role = String(attrOf(n, "role") || "").toLowerCase();
        if (role && role !== "presentation" && role !== "none") return false;
        if (attrOf(n, "tabindex") !== null || attrOf(n, "onclick") !== null || attrOf(n, "aria-modal") !== null) return false;
        if (n.shadowRoot) return false;
        const raw = n.textContent !== undefined && n.textContent !== null ? n.textContent : n.innerText;
        if (String(raw || "").trim()) return false;
        try { if (n.querySelector(CONTENT_SELECTOR)) return false; } catch (_) { return false; }
        const st = styleOf(n);
        if (!st || !transparent(st.backgroundColor)) return false;
        if (st.backgroundImage && st.backgroundImage !== "none") return false;
        if (!n.style || typeof n.style.setProperty !== "function") return false;
        return !blockedByModal(el);
    }
    // Couche traversée le temps du geste (pointer-events: none, valeur d'origine rendue à la libération).
    function passLayer(n) {
        const id = ++store.seq;
        store.layers.set(id, {
            el: n, value: n.style.getPropertyValue("pointer-events"), priority: n.style.getPropertyPriority("pointer-events"),
            created: Date.now()
        });
        n.style.setProperty("pointer-events", "none", "important");
        return id;
    }
    function restoreLayer(id) {
        const layer = store.layers.get(id);
        if (!layer) return;
        store.layers.delete(id);
        try {
            if (layer.value) layer.el.style.setProperty("pointer-events", layer.value, layer.priority);
            else layer.el.style.removeProperty("pointer-events");
        } catch (_) { /* element gone or style locked: nothing left to restore */ }
    }
    // Barre fixe ou collante (en-tête, barre du bas) : l'élément défile hors d'elle, une fois.
    function stickyBar(n) {
        for (let b = n, i = 0; b && i < 32; b = up(b), i++) {
            if (b.nodeType !== undefined && b.nodeType !== 1) continue;
            const t = tagUp(b);
            if (t === "BODY" || t === "HTML") return null;
            const st = styleOf(b);
            if (st && (st.position === "fixed" || st.position === "sticky")) return b;
        }
        return null;
    }
    function scrollerOf(el) {
        for (let n = up(el), i = 0; n && i < 64; n = up(n), i++) {
            if (n.nodeType !== undefined && n.nodeType !== 1) continue;
            const t = tagUp(n);
            if (t === "BODY" || t === "HTML") break;
            const st = styleOf(n);
            if (st && /(auto|scroll|overlay)/.test(String(st.overflowY || "")) && n.scrollHeight > n.clientHeight) return n;
        }
        return null;
    }
    function clearBar(el, blocker) {
        const bar = stickyBar(blocker);
        if (!bar || within(el, bar)) return false;
        const w = viewOf(el).win;
        const vh = w && w.innerHeight > 0 ? w.innerHeight : 0;
        const b = rectOf(bar);
        const r = rectOf(el);
        if (!vh || !(b.height > 0) || b.height > vh / 2) return false;
        const delta = b.top + b.height / 2 > vh / 2 ? (r.top + r.height) - b.top + 8 : r.top - (b.top + b.height) - 8;
        if (!delta) return false;
        const box = scrollerOf(el);
        try {
            if (box && typeof box.scrollBy === "function") box.scrollBy({ top: delta, behavior: "instant" });
            else if (box) box.scrollTop += delta;
            else if (w && typeof w.scrollBy === "function") w.scrollBy({ top: delta, behavior: "instant" });
            else return false;
        } catch (_) { return false; }
        return true;
    }

    // Sondes oubliées (page bloquée, navigation) : retirées après une minute ; couche traversée rendue après 3 s
    // (geste interrompu par une boîte de dialogue : la libération n'a pas pu passer).
    for (const [id, probe] of store.probes) if (Date.now() - probe.created > 60000) dropProbe(id);
    for (const [id, layer] of store.layers) if (Date.now() - layer.created > 3000) restoreLayer(id);

    if (spec.phase === "prepare") {
        const found = locate(spec.locate);
        if (!found) return notFound(spec.locate);
        const el = spec.forEdit ? editTargetOf(found) : found;
        // Clic sur un contrôle désactivé : aucun événement n'atteindrait la page (le clic « réussissait » sans effet,
        // banc du 13/12). On attend qu'il s'active, comme Playwright ; à l'échéance, rien n'est envoyé.
        if (spec.requireEnabled && lk && typeof lk.disabledOf === "function" && lk.disabledOf(el)) {
            return { notReachable: true, disabled: true, ...info(el), error: "<" + (describe(el) || "element") + "> is disabled: no mouse action sent." };
        }
        const scroll = spec.scroll || "center";
        if (scroll !== "none" && typeof el.scrollIntoView === "function") {
            try { el.scrollIntoView({ behavior: "instant", block: scroll, inline: scroll }); } catch (_) { /* element cannot scroll into view (detached): the click reports where it landed */ }
        }
        // Clic et survol : un calque intérieur du même contrôle (fond de survol d'un bouton) reçoit le geste pour lui.
        const ctl = spec.passThrough && !spec.forEdit ? controlOf(el) : null;
        let pts, blocker, reason, chosen, alternatives;
        const scan = () => {
            pts = candidates(el);
            blocker = null;
            reason = pts.length ? null : "no visible area in the viewport";
            chosen = null;
            alternatives = [];
            for (const [lx, ly] of pts) {
                let p = project(el, lx, ly);
                if (!p.ok && ctl && ctl !== el && p.blocker && within(p.blocker, ctl)) {
                    const outer = climb(viewOf(el).win, lx, ly, true);
                    p = outer.ok ? Object.assign(outer, { hit: p.blocker }) : outer;
                }
                if (p.ok) {
                    if (!chosen) chosen = p;
                    alternatives.push({ x: round2(p.x), y: round2(p.y) });
                    if (!spec.allPoints) break;
                    continue;
                }
                if (!blocker && p.blocker) blocker = p.blocker;
                if (!reason && p.reason) reason = p.reason;
            }
        };
        scan();
        const layers = [];
        let barCleared = false;
        while (!chosen && blocker && spec.passThrough && layers.length < 4) {
            if (emptyLayer(blocker, el)) layers.push(passLayer(blocker));
            else if (!barCleared && clearBar(el, blocker)) barCleared = true;
            else break;
            scan();
        }
        if (!chosen) for (const id of layers.splice(0)) restoreLayer(id);
        const toggle = !chosen && !!spec.viaLabel && hiddenToggle(el);
        const labelled = toggle ? labelPoints(el, scroll, !!spec.allPoints) : null;
        if (labelled) {
            chosen = labelled.points[0];
            alternatives = labelled.points.map(p => ({ x: round2(p.x), y: round2(p.y) }));
        }
        const base = info(el);
        const label = describe(el) || "element";
        if (!chosen) {
            const coveredBy = describe(blocker);
            const cover = coveredBy ? coverKind(blocker) : null;
            const host = toggle ? controlOf(up(el)) : null;
            const hidden = toggle ? " This input is hidden and has no label that can be clicked" +
                (host ? "; its nearest clickable ancestor is <" + describe(host) + ">" : "") + "." : "";
            const failure = {
                notReachable: true,
                ...base,
                coveredBy,
                cover: cover || undefined,
                error: coveredBy
                    ? "<" + label + "> is covered by <" + coveredBy + ">: no point of the element is reachable, no mouse action sent." + (cover ? coverAdvice(cover, coveredBy) : controlHint(blocker, el)) + hidden
                    : "<" + label + "> is not reachable (" + (reason || "outside the viewport") + "): no mouse action sent." + hidden
            };
            if (!spec.allowUnreachable) return failure;
            // Saisie : le champ peut encore recevoir le focus sans clic (DOM focus).
            const probeId = Array.isArray(spec.probe) && spec.probe.length ? addProbe(el, spec.probe) : null;
            return { success: true, ...base, probeId, point: null, unreachable: failure.error, frameDepth: 0, note: pickNote };
        }
        // Point tenu par le calque intérieur du contrôle : la sonde écoute le contrôle, qui reçoit le geste.
        const heard = ctl && chosen.hit && !reaches(chosen.hit, el) ? ctl : el;
        const probeId = Array.isArray(spec.probe) && spec.probe.length ? addProbe(heard, spec.probe) : null;
        const x = round2(chosen.x);
        const y = round2(chosen.y);
        return {
            success: true,
            ...base,
            probeId,
            layers: layers.length ? layers : undefined,
            point: { x, y },
            points: spec.allPoints ? alternatives : undefined,
            hit: describe(chosen.hit),
            // Document intégré sous le point : ses événements ne remontent jamais jusqu'à la sonde de cette page.
            embeds: [el, chosen.hit].some(n => ["IFRAME", "FRAME", "OBJECT", "EMBED"].includes(tagUp(n))) || undefined,
            viaLabel: labelled ? describe(labelled.label) : undefined,
            frameDepth: chosen.depth,
            draggable: !!(el.draggable === true || (typeof el.getAttribute === "function" && el.getAttribute("draggable") === "true")),
            dragCapable: dragCapableOf(el),
            blankLink: blankLinkOf(el),
            devicePixelRatio: win0.devicePixelRatio || 1,
            recoveredMark: recoveredMark || undefined,
            note: pickNote
        };
    }

    if (spec.phase === "probe") {
        const probe = spec.remove ? dropProbe(spec.probeId) : store.probes.get(spec.probeId);
        return probe ? probeReport(probe) : { missing: true };
    }

    if (spec.phase === "release") {
        for (const id of spec.probeIds || []) dropProbe(id);
        for (const id of spec.layerIds || []) restoreLayer(id);
        return { released: true };
    }

    if (spec.phase === "find") {
        // Candidats d'un localisateur dans ce contexte (sans action) : rôle, nom, état, boîte (repère de ce cadre).
        if (!lk) return { error: "Locator engine unavailable in this context" };
        let res;
        try { res = locatorMatches({ locator: spec.locator, axToken: spec.axToken }); } catch (error) {
            return { invalid: true, error: String(error && error.message || error) };
        }
        const limit = spec.limit || 20;
        let nearest;
        if (!res.matches.length && typeof lk.nearest === "function") {
            try { nearest = lk.nearest(doc0, spec.locator, spec.axToken ? axPool(spec.axToken) : null); } catch (_) { /* no suggestion: the failure keeps its plain message */ }
        }
        return {
            count: res.matches.length,
            hidden: res.hidden,
            nearest,
            candidates: res.matches.slice(0, limit).map(m => lk.describe(m, spec.around === true)),
            viewport: { width: win0.innerWidth || 0, height: win0.innerHeight || 0 }
        };
    }

    if (spec.phase === "reveal" || spec.phase === "hop") {
        // Exécutée sur l'élément <iframe> propriétaire d'un cadre d'une autre origine (Runtime.callFunctionOn).
        const owner = spec.__owner;
        if (!owner) return { ok: false, reason: "owner frame not found" };
        if (spec.phase === "reveal") {
            try { owner.scrollIntoView({ behavior: "instant", block: "center", inline: "center" }); } catch (_) { /* frame owner cannot scroll into view: the caller measures where it is */ }
            return { ok: true };
        }
        // Point local au cadre enfant -> repère du cadre racine de ce contexte (cadres same-origin remontés).
        const off = lk.frameOffset(owner);
        const own = viewOf(owner);
        const mapped = [];
        let blocker = null;
        let reason = null;
        let depth = 0;
        for (const p of spec.points || []) {
            const x = off.x + Number(p.x) * off.sx;
            const y = off.y + Number(p.y) * off.sy;
            if (spec.check !== false) {
                const hit = deepHit(own.doc, x, y);
                if (hit === null) { reason = reason || "frame outside the viewport"; continue; }
                if (hit !== undefined && !within(hit, owner)) { blocker = blocker || hit; continue; }
            }
            const c = climb(own.win, x, y, spec.check !== false);
            if (!c.ok) { blocker = blocker || c.blocker; reason = reason || c.reason; continue; }
            depth = c.depth;
            mapped.push({ x: round2(c.x), y: round2(c.y) });
        }
        if (!mapped.length) {
            const coveredBy = describe(blocker);
            return { ok: false, coveredBy, coverAdvice: coveredBy ? coverAdvice(coverKind(blocker), coveredBy) : "", reason: reason || (coveredBy ? null : "outside the viewport") };
        }
        return { ok: true, points: mapped, depth, owner: describe(owner) };
    }

    if (spec.phase === "scroll") {
        // Défilement : l'élément visé ou son premier ancêtre défilable ; sans cible, la page, sinon son plus grand
        // panneau défilable visible (Gmail, Slack, Sheets : la page elle-même ne défile pas).
        const horizontal = !!spec.horizontal;
        const scrolls = (n) => {
            if (!n || (n.nodeType !== undefined && n.nodeType !== 1)) return false;
            const st = styleOf(n);
            const over = String((st && (horizontal ? st.overflowX : st.overflowY)) || "");
            return /(auto|scroll|overlay)/.test(over) &&
                (horizontal ? n.scrollWidth > n.clientWidth + 1 : n.scrollHeight > n.clientHeight + 1);
        };
        const page = doc0 && (doc0.scrollingElement || doc0.documentElement);
        // overflow: hidden sur <html> ou <body> (Gmail) : la page ne défile pas, même plus haute que la vue.
        const pageLocked = [doc0 && doc0.documentElement, doc0 && doc0.body].some(n => {
            const st = n ? styleOf(n) : null;
            return !!st && /(hidden|clip)/.test(String((horizontal ? st.overflowX : st.overflowY) || ""));
        });
        const pageScrolls = !!page && !pageLocked && (horizontal
            ? page.scrollWidth > (win0.innerWidth || page.clientWidth) + 1
            : page.scrollHeight > (win0.innerHeight || page.clientHeight) + 1);
        let box = null;
        if (spec.locate) {
            const el = locate(spec.locate);
            if (!el) return notFound(spec.locate);
            for (let n = el, i = 0; n && i < 64; n = up(n), i++) {
                const t = tagUp(n);
                if (t === "BODY" || t === "HTML") break;
                if (scrolls(n)) { box = n; break; }
            }
        } else if (!pageScrolls && doc0 && typeof doc0.querySelectorAll === "function") {
            let best = 0;
            const vw = win0.innerWidth || 0, vh = win0.innerHeight || 0;
            for (const n of doc0.querySelectorAll("*")) {
                if (!(horizontal ? n.scrollWidth > n.clientWidth + 1 : n.scrollHeight > n.clientHeight + 1) || !scrolls(n)) continue;
                const r = rectOf(n);
                const w = Math.max(0, Math.min(r.left + r.width, vw || r.left + r.width) - Math.max(r.left, 0));
                const h = Math.max(0, Math.min(r.top + r.height, vh || r.top + r.height) - Math.max(r.top, 0));
                if (w * h > best) { best = w * h; box = n; }
            }
        }
        const pos = () => box
            ? (horizontal ? { at: box.scrollLeft, max: box.scrollWidth - box.clientWidth } : { at: box.scrollTop, max: box.scrollHeight - box.clientHeight })
            : (horizontal ? { at: win0.scrollX || 0, max: page ? page.scrollWidth - (win0.innerWidth || page.clientWidth) : 0 }
                : { at: win0.scrollY || 0, max: page ? page.scrollHeight - (win0.innerHeight || page.clientHeight) : 0 });
        const before = pos().at;
        const delta = Number(spec.delta) || 0;
        const move = horizontal ? { left: delta, top: 0 } : { left: 0, top: delta };
        try {
            const where = box || win0;
            if (typeof where.scrollBy === "function") where.scrollBy({ ...move, behavior: spec.behavior || "instant" });
            else if (box) { if (horizontal) box.scrollLeft += delta; else box.scrollTop += delta; }
        } catch (_) { /* scroll refused by the page: the caller reads the new position and reports no movement */ }
        const after = pos();
        return {
            success: true,
            target: box ? describe(box) : "page",
            scrolled: Math.round(after.at - before),
            position: Math.round(after.at),
            max: Math.max(0, Math.round(after.max)),
            at_end: delta < 0 ? after.at <= 1 : after.at >= after.max - 1,
            scrollX: win0.scrollX || 0,
            scrollY: win0.scrollY || 0
        };
    }

    if (spec.phase === "edit") {
        // Champ de saisie : état, focus, caret, sélection, repli setter natif, <select>, cases à cocher.
        const raw = locate(spec.locate);
        let el = raw;
        if (!el) return notFound(spec.locate);
        const boxOp = spec.op === "check" || (spec.op === "verify" && spec.expect && spec.expect.checked !== undefined);
        if (!boxOp) el = editTargetOf(el);
        else if (tagUp(el) === "LABEL" && el.control) el = el.control;
        // Relecture (browser_fill_form) : le mark doit désigner le champ lui-même. Un libellé ou un conteneur serait
        // redirigé à chaque lecture vers son champ du moment, qui peut avoir changé (relecture de Codex, 19/10).
        if (spec.op === "verify" && el !== raw) {
            return { error: "The mark points to a label or a container, not the field: target the mark of the field itself (browser_interactive_map)." };
        }
        const kind = tagUp(el) === "TEXTAREA" ? "textarea" : (isTextInput(el) ? "input" : (tagUp(el) === "SELECT" ? "select"
            : (el.isContentEditable ? "contenteditable"
            : (tagUp(el) === "INPUT" && PICKER_TYPES.has(inputTypeOf(el)) ? "picker" : "other"))));
        const own = viewOf(el);
        const readValue = () => {
            if (kind === "contenteditable") {
                const raw = el.innerText !== undefined && el.innerText !== null ? el.innerText : el.textContent;
                return String(raw || "").replace(/ /g, " ").replace(/\n+$/, "");
            }
            return typeof el.value === "string" ? el.value : (el.value === undefined || el.value === null ? "" : String(el.value));
        };
        const deepActive = () => {
            let a = own.doc ? own.doc.activeElement : null;
            for (let i = 0; a && a.shadowRoot && a.shadowRoot.activeElement && i < 32; i++) a = a.shadowRoot.activeElement;
            return a;
        };
        const focused = () => {
            const a = deepActive();
            if (!a) return false;
            if (a === el) return true;
            try { if (typeof el.contains === "function" && el.contains(a)) return true; } catch (_) { /* foreign node: not contained */ }
            try { return kind === "contenteditable" && typeof a.contains === "function" && a.isContentEditable && a.contains(el); } catch (_) { return false; }
        };
        const state = (extra) => Object.assign({
            success: true,
            kind,
            ...info(el),
            type: el.type || null,
            // Valeur réelle gardée pour la relecture (verified) côté extension, masquée avant de sortir (shownValue).
            value: readValue(),
            sensitive: sensitive(el),
            editable: kind !== "other" && kind !== "select" && !el.disabled && !el.readOnly,
            disabled: !!el.disabled,
            readOnly: !!el.readOnly,
            focused: focused(),
            isContentEditable: !!el.isContentEditable
        }, pickNote ? { note: pickNote } : {}, extra || {});
        const op = spec.op || "state";
        if (op === "state") return state();
        if (op === "focus") {
            try { el.focus({ preventScroll: true }); } catch (_) { try { el.focus(); } catch (__) { /* focus refused: the caller checks the active element */ } }
            return state();
        }
        if (op === "caretEnd" || op === "selectAll") {
            const all = op === "selectAll";
            try {
                if (kind === "input" || kind === "textarea") {
                    if (all && typeof el.select === "function") el.select();
                    else {
                        const len = readValue().length;
                        el.setSelectionRange(len, len);
                    }
                } else if (kind === "contenteditable") {
                    const sel = own.win.getSelection();
                    const range = own.doc.createRange();
                    range.selectNodeContents(el);
                    if (!all) range.collapse(false);
                    sel.removeAllRanges();
                    sel.addRange(range);
                }
            } catch (_) { /* selection API refused by this editor: the caller reads the caret back */ }
            return state();
        }
        if (op === "selection") {
            let all = null;
            try {
                if (kind === "input" || kind === "textarea") {
                    const len = readValue().length;
                    all = el.selectionStart === 0 && el.selectionEnd === len;
                } else if (kind === "contenteditable") {
                    const sel = own.win.getSelection();
                    const n = (s) => String(s || "").replace(/[\s ]+/g, " ").trim();
                    all = !!sel && sel.rangeCount > 0 && n(sel.toString()) === n(readValue());
                }
            } catch (_) { all = null; }
            return state({ allSelected: all });
        }
        if (op === "setValue") {
            // Repli : setter natif du prototype (React 18/19) puis input/change synthétiques (isTrusted=false).
            const value = String(spec.value === undefined || spec.value === null ? "" : spec.value);
            const next = spec.append ? readValue() + value : value;
            try { el.focus({ preventScroll: true }); } catch (_) { /* focus refused: the caller checks the active element */ }
            if (kind === "contenteditable") {
                el.textContent = next;
                try { el.dispatchEvent(new own.win.InputEvent("input", { bubbles: true, inputType: "insertText", data: value })); } catch (_) { /* InputEvent refused by the page: the value is read back by the caller */ }
            } else {
                const proto = kind === "textarea" ? own.win.HTMLTextAreaElement : (kind === "select" ? own.win.HTMLSelectElement : own.win.HTMLInputElement);
                let setter = null;
                try { setter = proto && Object.getOwnPropertyDescriptor(proto.prototype, "value").set; } catch (_) { /* no native value setter on this element: plain assignment below */ }
                if (setter) { try { setter.call(el, next); } catch (_) { el.value = next; } } else el.value = next;
                const Ev = own.win.Event || (typeof Event !== "undefined" ? Event : null);
                if (Ev) {
                    el.dispatchEvent(new Ev("input", { bubbles: true }));
                    el.dispatchEvent(new Ev("change", { bubbles: true }));
                }
            }
            return state();
        }
        if (op === "selectOption") {
            // L'utilisateur ne pourrait pas choisir, et un champ désactivé n'est pas envoyé : attendu (editOperation), puis refusé.
            if (lk ? lk.disabledOf(el) : el.disabled) {
                return { disabled: true, error: "<" + (describe(el) || "element") + "> is disabled: nothing was done." };
            }
            let options = Array.from(el.options || []);
            if (kind !== "select" && !options.length && typeof el.querySelectorAll === "function") {
                // Composant qui expose value et des <option> (ou équivalents) : même traitement que l'ancien chemin.
                try { options = Array.from(el.querySelectorAll("option")); } catch (_) { /* select not queryable: no option */ }
            }
            if (kind !== "select" && !options.length) {
                return { error: "<" + (describe(el) || "element") + "> is not a <select>: click the list, then the option (browser_click with locator role=option)." };
            }
            const want = spec.option || {};
            const n = (s) => String(s === undefined || s === null ? "" : s).replace(/\s+/g, " ").trim().toLowerCase();
            const valueOf = (o) => o.value !== undefined ? o.value : (typeof o.getAttribute === "function" ? o.getAttribute("value") : null);
            const textOf = (o) => o.text !== undefined ? o.text : (o.innerText !== undefined ? o.innerText : o.textContent);
            const match = options.find(o => want.value !== undefined && want.value !== null && valueOf(o) === String(want.value))
                || options.find(o => want.label !== undefined && want.label !== null && n(o.label || textOf(o)) === n(want.label))
                || options.find(o => want.text !== undefined && want.text !== null && n(textOf(o)) === n(want.text))
                || options.find(o => want.text !== undefined && want.text !== null && n(textOf(o)).includes(n(want.text)))
                || (Number.isInteger(want.index) ? options[want.index] : undefined);
            if (!match) return { error: "No option matches " + JSON.stringify(want) + " (options: " + options.slice(0, 15).map(o => JSON.stringify(textOf(o))).join(", ") + ")" };
            // option.disabled reste faux dans un <optgroup disabled>.
            const group = match.parentElement;
            if (match.disabled || (group && tagUp(group) === "OPTGROUP" && group.disabled)) {
                return { error: "Option " + JSON.stringify(textOf(match)) + " is disabled: nothing was done." };
            }
            el.value = valueOf(match);
            match.selected = true;
            const Ev = own.win.Event || (typeof Event !== "undefined" ? Event : null);
            if (Ev) {
                el.dispatchEvent(new Ev("input", { bubbles: true }));
                el.dispatchEvent(new Ev("change", { bubbles: true }));
            }
            return state({ selectedValue: el.value, selectedText: textOf(match) });
        }
        if (op === "check") {
            const target = tagUp(el) === "LABEL" && el.control ? el.control : el;
            return { success: true, ...info(target), checked: lk ? lk.checkedOf(target) : (target.checked === undefined ? null : !!target.checked), disabled: lk ? lk.disabledOf(target) : !!target.disabled };
        }
        if (op === "verify") {
            // Relecture pure (browser_fill_form) : l'état ACTUEL du champ comparé à la valeur voulue, ici, avant tout
            // masquage (un champ sensible n'en sort que verified). Une option : celle que selectOption choisirait
            // pour ce texte doit être l'option sélectionnée maintenant.
            const want = spec.expect || {};
            // Élément remplacé ou retiré par la page (mark d'un nœud détaché) : sa valeur ne dit plus rien du formulaire.
            if (el.isConnected === false) return { error: "Field removed or replaced by the page since the gesture: run browser_interactive_map again." };
            const n = (v) => String(v === undefined || v === null ? "" : v).replace(/[\s ]+/g, " ").trim();
            if (want.checked !== undefined) {
                const checked = lk ? lk.checkedOf(el) : (el.checked === undefined ? null : !!el.checked);
                return state({ checked, verified: checked === !!want.checked });
            }
            if (want.option !== undefined) {
                let options = Array.from(el.options || []);
                if (kind !== "select" && !options.length && typeof el.querySelectorAll === "function") {
                    try { options = Array.from(el.querySelectorAll("option")); } catch (_) { /* select not queryable: no option */ }  // comme selectOption
                }
                const low = (v) => n(v).toLowerCase();
                const textOf = (o) => o.text !== undefined ? o.text : (o.innerText !== undefined ? o.innerText : o.textContent);
                const wanted = low(want.option);
                const match = options.find(o => low(textOf(o)) === wanted) || options.find(o => low(textOf(o)).includes(wanted));
                const valueOf = (o) => o.value !== undefined ? o.value : (typeof o.getAttribute === "function" ? o.getAttribute("value") : null);
                const selected = Number.isInteger(el.selectedIndex) ? (options[el.selectedIndex] || null)
                    : (options.find(o => valueOf(o) === el.value) || null);
                // Liste multiple : l'option voulue doit être la SEULE sélectionnée (une sélection en plus partirait aussi).
                const chosen = el.multiple ? options.filter(o => o.selected) : (selected ? [selected] : []);
                return state({
                    selectedValue: selected ? valueOf(selected) : null, selectedText: selected ? textOf(selected) : null,
                    verified: !!match && chosen.length === 1 && chosen[0] === match
                });
            }
            // Un texte ne se relit que dans un champ de saisie : un libellé devenu sans champ lit "" et confirmerait un
            // effacement (relecture de Codex, 19/10).
            if (kind === "other" || kind === "select") return { error: `<${String(tagUp(el) || "element").toLowerCase()}> is not an input field: target the mark of the field itself.` };
            const actual = readValue();
            return state({ verified: kind === "contenteditable" ? n(actual) === n(want.value) : actual === String(want.value) });
        }
        return { error: "Unknown input operation: " + op };
    }

    if (spec.phase === "html5drop") {
        const src = store.probes.get(spec.srcProbe);
        const dst = store.probes.get(spec.dstProbe);
        if (!src || !dst) return { dispatched: false };
        const view = viewOf(dst.el).win;
        const DT = view.DataTransfer || (typeof DataTransfer !== "undefined" ? DataTransfer : null);
        const DE = view.DragEvent || (typeof DragEvent !== "undefined" ? DragEvent : null);
        if (!DT || !DE) return { dispatched: false };
        const dataTransfer = new DT();
        const fire = (el, type) => el.dispatchEvent(new DE(type, { bubbles: true, cancelable: true, dataTransfer }));
        fire(src.el, "dragstart");
        fire(dst.el, "dragenter");
        fire(dst.el, "dragover");
        fire(dst.el, "drop");
        fire(src.el, "dragend");
        return { dispatched: true };
    }

    if (spec.phase === "js") {
        // Repli sans débogueur : événements synthétiques (isTrusted=false), signalés comme tels à l'appelant.
        const el = locate(spec.locate);
        if (!el) return notFound(spec.locate);
        try { el.scrollIntoView({ behavior: "instant", block: "center", inline: "center" }); } catch (_) { /* element cannot scroll into view (detached): the click reports where it landed */ }
        const r = rectOf(el);
        const cx = r.left + r.width / 2;
        const cy = r.top + r.height / 2;
        const view = viewOf(el).win;
        const ME = (view && view.MouseEvent) || (typeof MouseEvent !== "undefined" ? MouseEvent : null);
        const fire = (type, extra) => {
            if (!ME) return;
            try { el.dispatchEvent(new ME(type, Object.assign({ bubbles: true, cancelable: true, view, clientX: cx, clientY: cy }, extra || {}))); } catch (_) { /* event refused by the page: the caller reads the result back */ }
        };
        if (spec.action === "hover") {
            fire("mouseover");
            fire("mouseenter", { bubbles: false });
        } else if (spec.action === "contextmenu") {
            fire("mousedown", { button: 2, buttons: 2 });
            fire("mouseup", { button: 2, buttons: 0 });
            fire("contextmenu", { button: 2, buttons: 0 });
        } else {
            if (typeof el.focus === "function") { try { el.focus(); } catch (_) { /* focus refused: the caller checks the active element */ } }
            const count = spec.clickCount === 2 ? 2 : 1;
            for (let i = 1; i <= count; i++) {
                if (typeof el.click === "function") el.click();
                else fire("click", { detail: i });
            }
            if (count === 2) fire("dblclick", { detail: 2 });
        }
        return { success: true, ...info(el), coordinates: { x: Math.round(cx), y: Math.round(cy) } };
    }

    if (spec.phase === "jsdrag") {
        const src = locate(spec.from);
        const dst = locate(spec.to);
        if (!src) return notFound(spec.from);
        if (!dst) return notFound(spec.to);
        const view = viewOf(dst).win;
        const DT = view.DataTransfer || (typeof DataTransfer !== "undefined" ? DataTransfer : null);
        const DE = view.DragEvent || (typeof DragEvent !== "undefined" ? DragEvent : null);
        if (!DT || !DE) return { error: "DragEvent unavailable in the page" };
        const dataTransfer = new DT();
        const fire = (el, type) => el.dispatchEvent(new DE(type, { bubbles: true, cancelable: true, dataTransfer }));
        fire(src, "dragstart");
        fire(dst, "dragenter");
        fire(dst, "dragover");
        fire(dst, "drop");
        fire(src, "dragend");
        return { success: true, from: info(src), to: info(dst) };
    }

    return { error: "Unknown mouse phase: " + spec.phase };
}

// -----------------------------------------------------------------------------
// Souris réelle, côté extension : séquences CDP Input.dispatchMouseEvent (événements isTrusted) sur l'onglet visé,
// sans jamais le mettre au premier plan. Repli JavaScript signalé si le débogueur est indisponible.
// -----------------------------------------------------------------------------
const MOUSE_KIT_SOURCE = agyMouseKit.toString();
const TEXT_KIT_SOURCE = agyTextKit.toString();
const LOCATOR_KIT_SOURCE = agyLocatorKit.toString();
// Moteur de localisation aussi utilisé côté extension (motifs, comparaison des noms renvoyés par l'arbre AX).
// Without install, the kit itself (never the "installed" true of chrome.scripting's fallback).
const LK = /** @type {Exclude<ReturnType<typeof agyLocatorKit>, true>} */ (agyLocatorKit());
// Rôle et nom de chaque mark, relevés à sa pose et gardés dans la page (monde isolé) : une mark dont la page a remplacé
// l'élément est retrouvée par eux quand un seul élément les porte encore (recoverMark du kit souris).
const SOM_META_SCRIPT = `(() => {
    const lk = (${LOCATOR_KIT_SOURCE})();
    const meta = new Map();
    const old = window.__nexus_som_meta instanceof Map ? window.__nexus_som_meta : null;
    const som = window.__nexus_som_elements;
    if (som instanceof Map) for (const [mark, el] of som) {
        // Élément déjà remplacé (mark gardée d'un instantané précédent) : son rôle et son nom relevés à la pose.
        if (el && el.isConnected === false) {
            if (old && old.has(mark)) meta.set(mark, old.get(mark));
            continue;
        }
        try {
            const role = lk.roleOf(el);
            const name = lk.norm(lk.accessibleName(el));
            if (role && name) meta.set(mark, { role, name });
        } catch (_) { /* role or name unreadable for this element: no recovery data for its mark */ }
    }
    window.__nexus_som_meta = meta;
    return meta.size;
})()`;
const MOUSE_BUTTON_MASK = { none: 0, left: 1, right: 2, middle: 4 };
// Événement de confiance qui prouve l'effet d'un clic, selon le bouton.
const MOUSE_PROOF_EVENT = { left: "click", right: "contextmenu", middle: "auxclick" };
const MOUSE_COMMAND_TIMEOUT_MS = 10000;
const MOUSE_RETRY_MS = 60;
// Fin du message d'un geste refusé avant tout événement (lue par le serveur MCP : accord rendu, geste non parti).
const NOTHING_SENT = "Nothing was sent.";

/**
 * Attente interrompue par l'arrêt d'urgence (frappe, glisser, attentes de chargement, de réseau, de téléchargement) :
 * lève l'erreur d'arrêt avant, pendant (réveil immédiat) et après.
 * @returns {Promise<void>}
 */
function sleepMs(ms) {
    assertNotStopped();
    return new Promise((resolve, reject) => {
        let timer = null;
        const wake = () => {
            clearTimeout(timer);
            stopWaiters.delete(wake);
            try { assertNotStopped(); resolve(); } catch (error) { reject(error); }
        };
        stopWaiters.add(wake);
        timer = setTimeout(wake, ms);
    });
}

/** Attente entre deux relectures d'un état : courte au début (20 ms), puis un quart du temps déjà attendu, max au plus. */
function pollMs(startedAt, max = 100) {
    return Math.min(max, Math.max(20, (Date.now() - startedAt) / 4));
}

/** First max characters of a text, never ending on half an emoji. */
function headOf(text, max) {
    const head = text.slice(0, max);
    return /[\uD800-\uDBFF]$/.test(head) ? head.slice(0, -1) : head;
}

async function withTimeout(promise, ms, message) {
    let timer;
    const guard = new Promise((_, reject) => { timer = setTimeout(() => reject(Object.assign(new Error(message), { timedOut: true })), ms); });
    try {
        return await Promise.race([promise, guard]);
    } finally {
        clearTimeout(timer);
    }
}

function mouseTimeout(params, fallback) {
    const raw = params.timeoutMs !== undefined ? params.timeoutMs : params.timeout;
    const parsed = parseInt(raw, 10);
    return Number.isFinite(parsed) && parsed >= 0 ? parsed : fallback;
}

function mouseButton(params) {
    const button = String(params.button || "left").toLowerCase();
    if (!Object.prototype.hasOwnProperty.call(MOUSE_PROOF_EVENT, button)) {
        throw new Error(`Unknown mouse button '${params.button}' (left, right or middle)`);
    }
    return button;
}

function mouseClickCount(params) {
    const raw = params.clickCount !== undefined ? params.clickCount
        : (params.click_count !== undefined ? params.click_count : (params.double ? 2 : 1));
    const count = parseInt(raw, 10);
    if (count !== 1 && count !== 2) throw new Error("click_count must be 1 (single click) or 2 (double click)");
    return count;
}

// Preuve d'un geste : dblclick pour un double clic gauche (deux click ne prouvent pas un double clic) ; Chrome
// n'émet dblclick que pour le bouton principal, les autres boutons gardent leur événement.
function mouseProofEvent(button, clickCount) {
    return button === "left" && clickCount === 2 ? "dblclick" : MOUSE_PROOF_EVENT[button];
}

function mouseProbeTypes(kind, button, clickCount) {
    if (kind === "hover") return ["mouseover", "mousemove"];
    if (button === "right") return ["contextmenu", "auxclick"];
    if (button === "middle") return ["auxclick"];
    return clickCount === 2 ? ["click", "dblclick"] : ["click"];
}

/**
 * Séquence d'un clic réel : déplacement, puis une paire pressed/released par clic (clickCount 1 puis 2).
 */
function mouseClickSequence(x, y, button = "left", clickCount = 1, modifiers = 0) {
    const mask = MOUSE_BUTTON_MASK[button] || 1;
    const sequence = [{ type: "mouseMoved", x, y, button: "none", buttons: 0 }];
    for (let n = 1; n <= clickCount; n++) {
        const press = { type: "mousePressed", x, y, button, buttons: mask, clickCount: n };
        const release = { type: "mouseReleased", x, y, button, buttons: 0, clickCount: n };
        if (modifiers) { press.modifiers = modifiers; release.modifiers = modifiers; }
        sequence.push(press, release);
    }
    return sequence;
}
// Input.dispatchMouseEvent : Ctrl (Alt 1, Ctrl 2, Meta 4, Shift 8).
const CTRL_MODIFIER = 2;

/**
 * Séquence d'un glisser réel : bouton gauche enfoncé au départ, déplacements intermédiaires (buttons: 1), relâché à l'arrivée.
 */
function mouseDragSequence(from, to, steps) {
    const round = (v) => Math.round(v * 100) / 100;
    const sequence = [
        { type: "mouseMoved", x: from.x, y: from.y, button: "none", buttons: 0 },
        { type: "mousePressed", x: from.x, y: from.y, button: "left", buttons: 1, clickCount: 1 }
    ];
    for (let i = 1; i <= steps; i++) {
        sequence.push({
            type: "mouseMoved",
            x: round(from.x + (to.x - from.x) * (i / steps)),
            y: round(from.y + (to.y - from.y) * (i / steps)),
            button: "left",
            buttons: 1
        });
    }
    sequence.push({ type: "mouseReleased", x: to.x, y: to.y, button: "left", buttons: 0, clickCount: 1 });
    return sequence;
}

function mousePageError(details) {
    return Object.assign(new Error(details?.exception?.description || details?.text || "Page script error (mouse)"), { pageError: true });
}

/**
 * Exécute une phase de agyMouseKit par CDP dans le monde isolé « nexus-browser » du cadre (contextId obligatoire :
 * jamais le monde de la page, qui pourrait remplacer les marqueurs, les sondes ou le registre AX). Renvoie la valeur,
 * ou { __dialog } si une boîte s'ouvre.
 * Le kit (110 Ko) est envoyé une fois par monde, puis gardé là : renvoyé et recompilé à chaque phase, il coûtait 2 à
 * 10 ms chaque fois, sept fois par saisie (24/12). Monde qui ne l'a plus : rien n'a été exécuté, il est renvoyé.
 */
async function mousePageCall(target, spec, contextId) {
    if (!contextId) throw new Error("No isolated world: no script run in the page world.");
    const world = `${sessionKey(target)}|${contextId}`;
    const call = async (expression) => await sendCommandWatchingDialogs(target, "Runtime.evaluate", { expression, returnByValue: true, awaitPromise: false, contextId });
    const args = JSON.stringify(spec);
    let result = kitWorlds.has(world)
        ? await call(`typeof globalThis.__nexusBrowserKit === "function" ? globalThis.__nexusBrowserKit(${args}) : "${KIT_MISSING}"`) : null;
    if (!result || result.result?.value === KIT_MISSING) {
        result = await call(`${KIT_INSTALL}(${args})`);
        kitWorlds.add(world);
    }
    if (result?.__dialog) return result;
    if (result?.exceptionDetails) throw mousePageError(result.exceptionDetails);
    return result?.result?.value;
}

const kitWorlds = new Set();  // mondes isolés (session et contexte) qui ont déjà reçu le kit
const KIT_MISSING = "nexus-browser-kit-missing";
// Range le kit dans le monde isolé et le rend : code fixe, les données de la phase ne sont que son argument (JSON).
const KIT_INSTALL = `(globalThis.__nexusBrowserKit = (spec) => (${MOUSE_KIT_SOURCE})(spec, (${TEXT_KIT_SOURCE})(false), (${LOCATOR_KIT_SOURCE})()))`;

/**
 * Débogueur absent ou inutilisable (onglet protégé, autre débogueur, onglet détaché) : repli JavaScript permis.
 */
function isDebuggerUnavailable(error) {
    if (!error || error.pageError) return false;
    const message = String(error.message || error);
    return /debugger|attach|detached|cannot be debugged|Protected internal URL|Cannot access|No tab with id|target closed/i.test(message);
}

async function dispatchMouse(target, params, limitMs = MOUSE_COMMAND_TIMEOUT_MS) {
    assertNotStopped();
    const call = sendCommandWatchingDialogs(target, "Input.dispatchMouseEvent", params);
    call.catch(() => {});
    const ms = Math.min(limitMs, MOUSE_COMMAND_TIMEOUT_MS);
    return await withTimeout(call, ms, `Input.dispatchMouseEvent ${params.type}: no response after ${ms} ms`);
}

// Glisser : échéance de l'extension, sous les 20 s du pont (au-delà, l'agent recevait un délai dépassé pendant que le
// glisser continuait, bouton enfoncé). Chrome n'acquitte un déplacement qu'à l'image suivante, et un onglet de fond
// lourd en dessine parfois une par seconde (google.com, 20/12/2026 : 14 s pour 12 points, échec au-delà de 18).
const DRAG_DEADLINE_MS = 15000;
const DRAG_END_MS = 3000;         // gardé pour l'arrivée et le relâchement
const DRAG_MOVES_BUDGET_MS = 5000;  // visé pour tous les déplacements quand ils sont lents
const DRAG_SLOW_MOVE_MS = 150;
const DRAG_MAX_STEPS = 100;

/**
 * Suite d'un glisser après l'événement i ([départ, appui, points..., arrivée, relâchement]) : quand un déplacement est
 * lent, les points intermédiaires restants sont réduits, régulièrement répartis, à ce qui tient dans leftMs. L'arrivée
 * et le relâchement restent toujours ; au moins un point part avant l'arrivée (un glisser natif naît d'un déplacement).
 */
function thinDrag(events, i, costMs, leftMs, moves) {
    const next = Math.max(i + 1, 2);
    const ahead = events.slice(next, -2);
    if (costMs <= DRAG_SLOW_MOVE_MS && leftMs > 0) return events;
    const keep = Math.max(moves ? 0 : 1, Math.floor(leftMs / Math.max(1, costMs)) - 1);
    if (keep >= ahead.length) return events;
    const kept = Array.from({ length: keep }, (_, j) => ahead[Math.floor((j + 1) * ahead.length / (keep + 1))]);
    return [...events.slice(0, next), ...kept, ...events.slice(-2)];
}

/**
 * Envoie la séquence ; s'arrête dès qu'une boîte de dialogue s'ouvre. Un bouton enfoncé est toujours relâché
 * (le relâchement part dès que la page est débloquée).
 */
// Onglets dont la page se croit active (Emulation.setFocusEmulationEnabled) pour la session de débogage en cours.
// Clés `${tabId}|${sessionId}` : session principale, et sessions des iframes hors processus où l'agent agit.
const focusEmulatedTabs = new Set();

function forgetFocusEmulation(tabId) {
    for (const key of [...focusEmulatedTabs]) if (key.startsWith(`${tabId}|`)) focusEmulatedTabs.delete(key);
    endLoading(tabId).catch(error => swallowed("end of a loading hold", error));
}

// Chargement d'une page de l'agent. Chrome ne réveille les minuteries d'une page cachée qu'une fois par seconde : un site qui
// charge ses scripts par vagues (RequireJS de Magento : une minuterie par vague) était prêt 20 fois plus tard qu'un onglet
// visible (mesuré le 25/12 : 6,9 s contre 0,3 s). Seule l'émulation du focus lève ce frein (ni le flux d'images ni
// setWebLifecycleState). Elle est donc tenue pendant le chargement que l'agent a demandé, dans ses propres onglets et jamais
// devant l'utilisateur, puis levée : une lecture ne l'active toujours pas. Une page cachée ne lance pas ses vidéos ; une page
// qui se croit visible, si : voir applySound.
const LOADING_QUIET_MS = 1000;  // page chargée et plus aucune requête utile depuis ce temps : prête
const LOADING_MAX_MS = 10000;  // au plus, par chargement demandé, même si la page se recharge sans cesse
const LOADING_POLL_MS = 100;
const loadingTabs = new Map();  // tabId -> { on: début de l'émulation, at: début du chargement }
const awaitedLoads = new Map();  // tabId -> heure d'une navigation demandée dont le document n'est pas encore là

/**
 * Navigation demandée par l'agent : l'émulation part quand le nouveau document arrive (Page.frameNavigated), pas avant,
 * sinon la page quittée se croirait regardée (message marqué lu, vidéo lancée).
 */
function awaitLoad(tabId) {
    awaitedLoads.set(tabId, Date.now());
}

function mainDocumentArrived(tabId) {
    const asked = awaitedLoads.get(tabId);
    awaitedLoads.delete(tabId);
    if (asked && Date.now() - asked < NAVIGATION_SETTLE_MS) {
        startLoading(tabId).catch(error => swallowed("rendering while loading", error));
    }
}

/** Onglet tout juste ouvert par l'agent, derrière : débogueur attaché et rendu dès le début de sa page. */
async function renderOpenedTab(tabId, url) {
    if (!/^https?:/i.test(String(url || "")) || isChromeProtectedPage(url) || stopActive()) return;
    if (await tryDebugger(tabId, "debugger of a new tab")) {
        await startLoading(tabId).catch(error => swallowed("rendering of a new tab", error));
    }
}

/** Onglet que l'utilisateur a sous les yeux : actif dans une fenêtre qui n'est pas réduite. */
async function isInFront(tab) {
    return Boolean(tab?.active) && (await chrome.windows.get(tab.windowId)).state !== "minimized";
}

async function startLoading(tabId) {
    const owner = tabOwners.get(tabId);
    if (!owner || owner.adopted) return;  // l'onglet de l'utilisateur, même confié, n'est pas concerné
    quietTabs.add(tabId);
    saveQuietTabs();
    const held = loadingTabs.get(tabId);
    if (held) held.at = Date.now();  // autre page demandée avant la fin
    await applySound(tabId);
    const target = { tabId };
    // Devant l'utilisateur ou touché pendant cette attente ; émulation déjà là : chargement tenu, ou geste, qui la garde.
    if (!quietTabs.has(tabId) || focusEmulatedTabs.has(sessionKey(target))) return;
    const load = { on: Date.now(), at: Date.now() };
    loadingTabs.set(tabId, load);
    focusEmulatedTabs.add(sessionKey(target));
    // Surveillé tout de suite : une page bloquée (boîte, script sans fin) ne répond pas à la commande.
    Promise.all([watchLoading(tabId, load), chrome.debugger.sendCommand(target, "Emulation.setFocusEmulationEnabled", { enabled: true })]).catch(async error => {
        // Onglet fermé pendant son chargement : rien d'anormal (la plupart des lignes du journal en 2.51).
        if (!/No tab with (given )?id/i.test(String(error?.message || error))) swallowed("rendering while loading", error);
        if (loadingTabs.get(tabId) === load) await endLoading(tabId);
    });
}

/** Fin du chargement : page prête, délai atteint, boîte de dialogue, ou onglet venu devant l'utilisateur. */
async function watchLoading(tabId, load) {
    let busyAt = load.at;
    while (loadingTabs.get(tabId) === load) {
        // Pas sleepMs : l'arrêt d'urgence détache le débogueur, ce qui termine cette attente.
        await new Promise(resolve => { setTimeout(resolve, LOADING_POLL_MS); });
        const tab = await chrome.tabs.get(tabId);
        const now = Date.now();
        if (tab.pendingUrl || tab.status === "loading" || openRequests(tabId).active.length) busyAt = now;
        if (pendingDialogs.has(tabId) || now - busyAt >= LOADING_QUIET_MS || now - load.at >= LOADING_MAX_MS || await isInFront(tab)) break;
    }
    if (loadingTabs.get(tabId) === load) await endLoading(tabId);
}

/** Seule fin d'un chargement tenu, quel qu'en soit le motif. keepVisible : le geste qui arrive garde l'émulation. */
async function endLoading(tabId, keepVisible = false) {
    if (!loadingTabs.delete(tabId)) return;
    const target = { tabId };
    if (!keepVisible && focusEmulatedTabs.delete(sessionKey(target))) {
        chrome.debugger.sendCommand(target, "Emulation.setFocusEmulationEnabled", { enabled: false })
            .catch(error => swallowed("end of rendering while loading", error));
    }
    await applySound(tabId);
}

function saveQuietTabs() {
    chrome.storage.session.set({ [QUIET_KEY]: [...quietTabs] }).catch(error => swallowed("quiet tabs", error));
}

/**
 * Son d'un onglet suivi (quietTabs) : coupé dès qu'il en sort, jusqu'à ce que l'onglet soit vu, touché par un geste de l'agent,
 * rendu ou fermé (letSound). Jamais coupé d'avance : Chrome n'applique plus à un onglet dont une extension a touché le son le
 * réglage du site (« Couper le son du site »). Rien n'est mis en pause. Appelé à chaque changement ; ce que l'utilisateur a
 * coupé ou rétabli reste (Chrome dit qui a changé le son).
 */
async function applySound(tabId) {
    try {
        const tab = await chrome.tabs.get(tabId);
        if (quietTabs.has(tabId) && await isInFront(tab) && quietTabs.delete(tabId)) saveQuietTabs();
        // Plus aucune attente d'ici à la commande : un geste passé entre-temps est vu.
        const { muted, reason, extensionId } = tab.mutedInfo || {};
        const quiet = quietTabs.has(tabId) && tab.audible;
        if (quiet && !muted && reason !== "user") await chrome.tabs.update(tabId, { muted: true });
        else if (!quiet && muted && extensionId === chrome.runtime.id) await chrome.tabs.update(tabId, { muted: false });
    } catch (error) { if (!TAB_GONE.test(String(error?.message || error))) swallowed("sound of a tab", error); }
}

/** Onglet touché par un geste de l'agent, rendu ou fermé : plus suivi, son rendu. */
function letSound(tabId) {
    if (!quietTabs.delete(tabId)) return;
    saveQuietTabs();
    applySound(tabId);
}

async function tabShown(tabId) {
    try {
        if (quietTabs.has(tabId) && await isInFront(await chrome.tabs.get(tabId))) letSound(tabId);
    } catch (error) { if (!TAB_GONE.test(String(error?.message || error))) swallowed("sound of a tab shown", error); }
}

// Service worker relancé : un chargement tenu est fini (le débogueur, lui, est resté attaché) ; un onglet que l'extension avait
// coupé et ne suit plus (chrome.storage.session est vidé par un rechargement de l'extension) retrouve son son.
extensionStateReady.then(async () => {
    for (const tabId of quietTabs) {
        if (loadingTabs.has(tabId)) continue;
        chrome.debugger.sendCommand({ tabId }, "Emulation.setFocusEmulationEnabled", { enabled: false }).catch(() => {});  // plus attaché
    }
    for (const tab of await chrome.tabs?.query?.({ muted: true }) || []) if (tab.mutedInfo?.extensionId === chrome.runtime.id) await applySound(tab.id);
}).catch(error => swallowed("sound after an extension restart", error));
const FOCUS_EMULATION_SETTLE_MS = 150;
const FOCUS_EMULATION_SAFE_MS = 30;
// Iframe hors processus : son propre processus de rendu prend l'émulation plus tard (mesuré le 15/10 : premier clic
// perdu après 150 ms, la frappe suivante dans le même cadre reçue).
const FOCUS_EMULATION_CHILD_SETTLE_MS = 600;
const FOCUS_EMULATION_MAX_WAIT_MS = 1000;
// Entre le déplacement qui ouvre un clic et l'appui : le temps qu'une boîte ouverte par le survol soit annoncée.
const HOVER_DIALOG_WAIT_MS = 80;
// Clic qui donne le focus à un champ avant une saisie : rien n'attend l'image suivante. Une boîte ouverte par ce survol est dite
// quand même, avec le fait que l'appui est déjà parti (pressNote), et le texte ne part pas.
const FOCUS_CLICK = /** @type {[number, null, boolean, number]} */ ([0, null, false, 0]);
// Relances d'un geste perdu dans une iframe d'une autre origine (aucun événement arrivé) : toutes les 150 ms, dans le
// même budget qu'avant, au lieu d'une seule attente de 0,6 s.
const FOCUS_RETRY_STEP_MS = 150;

/** La page principale se croit-elle active ? (document.hasFocus, relu depuis le monde isolé : la page ne peut pas
 * remplacer la fonction pour fausser l'attente) */
async function pageHasFocus(target) {
    return await pageSays(target, "document.hasFocus()");
}

/** Aucun geste n'a encore été reçu par la page : la preuve d'un clic perdu (untouched) y est possible. */
async function pageNeverActivated(target) {
    return await pageSays(target, "navigator.userActivation?.hasBeenActive === false") === true;
}

async function pageSays(target, expression) {
    try {
        const contextId = await rootContextId(rootOf(target));
        const res = await chrome.debugger.sendCommand(target, "Runtime.evaluate", { expression, returnByValue: true, contextId });
        return res?.result?.value === true;
    } catch (_) {
        return null;
    }
}

/**
 * Page d'un onglet en arrière-plan : Chrome y ignore les appuis de souris CDP tant qu'elle ne se croit pas active
 * (mesuré le 15/10 sur le vrai Chrome : page HTTP, mouseMoved reçu mais mousePressed/Released perdus, aucun
 * pointerdown ; émulation du focus activée → clic de confiance reçu). Elle rend aussi la page visible (rendu et
 * chargement paresseux repris). Activée avant une action de souris, de clavier ou un défilement, et le temps d'un
 * chargement demandé (startLoading), jamais sur une simple lecture ; levée par Chrome au détachement du débogueur.
 */
async function ensureFocusEmulation(target, quick = false) {
    if (!target?.tabId) return;
    const loading = loadingTabs.get(target.tabId);
    const on = focusEmulatedTabs.has(sessionKey(target));
    if (on && !loading) return;
    await endLoading(target.tabId, true);
    // Active depuis plus longtemps que le délai ci-dessous : rien à attendre.
    if (on && Date.now() - loading.on >= FOCUS_EMULATION_SETTLE_MS + FOCUS_EMULATION_SAFE_MS) return;
    try {
        if (!on) await chrome.debugger.sendCommand(target, "Emulation.setFocusEmulationEnabled", { enabled: true });
        focusEmulatedTabs.add(sessionKey(target));
        // Prise d'effet asynchrone (mesuré : le tout premier clic juste après l'activation était perdu, les suivants
        // arrivaient) ; une seule fois par session de débogage. Page principale : on attend qu'elle se dise active
        // (au plus 1 s) ; iframe hors processus : délai mesuré, son document n'a pas le focus de toute façon.
        // quick : un clic, dont la sonde prouve qu'aucun événement n'est arrivé avant une unique relance après ce même
        // délai (performMouseAction) ; il ne paie le délai que si le premier clic est perdu (banc du 13/12 : 0,6 s
        // par clic dans une iframe d'une autre origine ; banc du 21/12, page principale : 0 perdu sur 240 premiers clics,
        // 150 ms de moins chacun ; banc du 24/12 : sans aucune attente, 3 perdus sur 101 premiers clics, refaits).
        if (target.sessionId) {
            if (!quick) await sleepMs(FOCUS_EMULATION_CHILD_SETTLE_MS);
        } else {
            const deadline = Date.now() + FOCUS_EMULATION_MAX_WAIT_MS;
            while ((await pageHasFocus(target)) === false && Date.now() < deadline) await sleepMs(5);
            // Page déjà cliquée (débogueur détaché au repos puis rattaché, onglet repris à l'utilisateur) : un premier clic perdu
            // n'y serait pas prouvable, donc jamais refait. Le court délai sans aucune perte mesurée y est gardé.
            if (!quick) await sleepMs(FOCUS_EMULATION_SETTLE_MS + FOCUS_EMULATION_SAFE_MS);
            else if (!(await pageNeverActivated(target))) await sleepMs(FOCUS_EMULATION_SAFE_MS);
        }
    } catch (_) {
        // Domaine indisponible : la séquence part quand même, la sonde de confiance dira si le clic est arrivé.
    }
}

/** deadline (ms) : celle d'un glisser, dont les points intermédiaires s'adaptent alors au rythme de l'onglet (thinDrag). */
async function runMouseSequence(target, sequence, moveDelayMs = 0, deadline = null, quick = false, hoverWaitMs = HOVER_DIALOG_WAIT_MS) {
    await ensureFocusEmulation(target, quick);
    const started = Date.now();
    let events = sequence;
    let moves = 0;  // déplacements envoyés bouton enfoncé
    let pressed = null;
    const release = () => {
        if (!pressed) return;
        const releaseEvent = { ...pressed, type: "mouseReleased", buttons: 0 };
        pressed = null;
        try {
            const pending = chrome.debugger.sendCommand(target, "Input.dispatchMouseEvent", releaseEvent);
            if (pending && typeof pending.catch === "function") pending.catch(() => {});
        } catch (error) { swallowed("mouse button release", error); }
    };
    for (let i = 0; i < events.length; i++) {
        const event = events[i];
        const sentAt = Date.now();
        // Déplacement qui ouvre un clic : sa réponse (ou la boîte qu'il ouvre) n'est attendue que HOVER_DIALOG_WAIT_MS. Chrome
        // ne l'acquitte qu'à l'image suivante (0,9 à 1 s dans un onglet de fond, 7 clics sur 86 mesurés au banc du
        // 21/12/2026) alors que l'appui qui le suit, dans l'ordre, le fait traiter tout de suite.
        if (deadline === null && event.type === "mouseMoved" && events[i + 1]?.type === "mousePressed") {
            const moved = dispatchMouse(target, event).catch(error => { if (!error?.emergencyStop) swallowed("mouse move before a click", error); });
            if (hoverWaitMs) await Promise.race([moved, sleepMs(hoverWaitMs)]);
            // Boîte ouverte par ce survol : l'appui ne part pas. Annoncée plus tard, l'appui est déjà parti (pressed, dit).
            const hovered = pendingDialogs.get(target.tabId);
            if (hovered) return { dialog: hovered, sent: i + 1, moves, pressed: false };
            continue;
        }
        const waypoint = deadline !== null && pressed !== null && event.type === "mouseMoved" && events[i + 1]?.type === "mouseMoved";
        let result;
        try {
            result = await dispatchMouse(target, event, deadline === null ? undefined
                : Math.max(1000, deadline - sentAt - (waypoint ? DRAG_END_MS : 0)));
        } catch (error) {
            // Point intermédiaire resté sans réponse : le glisser va droit à l'arrivée, puis relâche.
            if (!(waypoint && error.timedOut)) {
                if (event.type === "mousePressed") pressed = event;
                release();
                throw error;
            }
        }
        if (event.type === "mousePressed") pressed = event;
        else if (event.type === "mouseReleased") pressed = null;
        else if (pressed) moves++;
        if (result?.__dialog) {
            release();
            return { dialog: result.__dialog, sent: i + 1, moves, pressed: event.type === "mousePressed" };
        }
        if (moveDelayMs > 0 && pressed && event.type === "mouseMoved") {
            try { await sleepMs(moveDelayMs); } catch (error) { release(); throw error; }
        }
        if (deadline !== null && event.type === "mouseMoved") {
            const now = Date.now();
            events = thinDrag(events, i, now - sentAt, Math.min(DRAG_MOVES_BUDGET_MS - (now - started), deadline - DRAG_END_MS - now), moves);
        }
    }
    return { dialog: null, sent: events.length, moves };
}

// -----------------------------------------------------------------------------
// Cadres : le cadre principal, plus un « contexte racine » par cadre d'une autre origine que son parent (iframe
// cross-origin du même processus : monde isolé dans la session principale ; iframe hors processus (OOPIF) : session
// enfant obtenue par Target.setAutoAttach flatten, adressée par sessionId depuis Chrome 125). Les cadres same-origin
// sont parcourus par le script de page de leur contexte racine.
// -----------------------------------------------------------------------------
// tabId -> Map(sessionId -> { sessionId, targetId, type, url, parentSessionId, parentFrameId })
const childSessions = new Map();
// `${tabId}|${sessionId}|${frameId}` -> executionContextId du monde isolé « nexus-browser »
const isolatedWorlds = new Map();
// tabId -> Map(mark -> clé du contexte racine) pour les marqueurs posés dans un cadre d'une autre origine
const markRoots = new Map();
// tabId -> true (sessions enfants actives) ou message d'erreur (Target.setAutoAttach refusé)
const crossOriginSupport = new Map();
const domEnabledSessions = new Set();
// tabId -> horodatage de la dernière action (clic, saisie, touche) : point de départ de wait_download
const lastActionAt = new Map();
// tabId -> { id, at }: download that the agent's last navigation of the tab started (a file URL). wait_download takes
// it whatever its origin (a page on a.com navigated to a file on cdn.b.com), as long as no later action came after it.
const navigationDownloads = new Map();
const FRAME_WORLD_NAME = "nexus-browser";
let axTokenSeq = 0;
// `${tabId}|${frameId}|${loaderId}` -> document du cadre lisible par le script de son parent (même origine)
const frameReach = new Map();
// Contextes racines où Accessibility.queryAXTree a échoué ou n'a pas répondu (moteur DOM ensuite).
const axUnavailable = new Set();
const AX_QUERY_TIMEOUT_MS = 1500;

function sessionKey(target) {
    return `${target.tabId}|${target.sessionId || ""}`;
}

function originOf(url) {
    try { return new URL(url).origin; } catch (_) { return String(url || ""); }
}

function rootOf(where) {
    return where && where.target ? where : { key: "top", label: "top", target: where, contextId: null, parent: null };
}

/**
 * Session enfant attachée (Target.attachedToTarget) : réseau suivi, auto-attachement des cadres plus profonds
 * (non récursif côté Chrome : à redemander à chaque niveau).
 */
function trackChildSession(source, params) {
    const tabId = source.tabId;
    const info = params?.targetInfo || {};
    if (!params?.sessionId) return;
    if (!childSessions.has(tabId)) childSessions.set(tabId, new Map());
    childSessions.get(tabId).set(params.sessionId, {
        sessionId: params.sessionId,
        targetId: info.targetId,
        type: info.type,
        url: info.url,
        parentSessionId: source.sessionId || null,
        parentFrameId: info.parentFrameId || null
    });
    if (info.type !== "iframe") return;
    const child = { tabId, sessionId: params.sessionId };
    for (const [method, commandParams] of /** @type {Array<[string, object]>} */ ([
        ["Page.enable", {}],
        ["Network.enable", {}],
        ["Target.setAutoAttach", { autoAttach: true, waitForDebuggerOnStart: false, flatten: true }]
    ])) {
        try {
            const pending = chrome.debugger.sendCommand(child, method, commandParams);
            if (pending && typeof pending.catch === "function") pending.catch(() => {});
        } catch (error) { swallowed("child frame session setup", error); }
    }
}

/**
 * Session enfant finie, et avec elle celles des cadres qu'elle contenait (Chrome n'annonce pas leur détachement) : gardées,
 * chaque recherche les interrogeait en vain (« Session with given id not found », 1 811 échecs relevés le 20/12/2026).
 * Leurs requêtes en cours ne finiront jamais : closes, sinon l'attente du réseau ne voyait jamais la page au repos.
 */
function forgetChildSession(tabId, sessionId) {
    for (const key of [...kitWorlds]) if (key.startsWith(`${tabId}|${sessionId}|`)) kitWorlds.delete(key);
    const sessions = childSessions.get(tabId);
    if (sessions) {
        sessions.delete(sessionId);
        for (const [id, info] of [...sessions]) if (info.parentSessionId === sessionId) forgetChildSession(tabId, id);
    }
    const inFlight = tabInFlightRequests.get(tabId);
    for (const key of [...(inFlight?.keys() || [])]) if (key.startsWith(`${sessionId}:`)) inFlight.delete(key);
    for (const rec of tabNetwork.get(tabId)?.records || []) {
        if (rec.sessionId === sessionId && rec.state === "pending") {
            Object.assign(rec, { state: "failed", failed: true, canceled: true, errorText: "frame removed" });
        }
    }
    const prefix = `${tabId}|${sessionId}|`;
    for (const key of [...isolatedWorlds.keys()]) if (key.startsWith(prefix)) isolatedWorlds.delete(key);
    domEnabledSessions.delete(`${tabId}|${sessionId}`);
    focusEmulatedTabs.delete(`${tabId}|${sessionId}`);
    mainFrames.delete(`${tabId}|${sessionId}`);
}

function forgetTabFrames(tabId) {
    childSessions.delete(tabId);
    captureDurations.delete(captureTargetKey({ tabId }));
    for (const key of [...mainFrames.keys()]) if (key.startsWith(`${tabId}|`)) mainFrames.delete(key);
    for (const key of [...axUnavailable]) if (key.includes(`|${tabId}|`)) axUnavailable.delete(key);
    for (const key of [...frameReach.keys()]) if (key.startsWith(`${tabId}|`)) frameReach.delete(key);
    markRoots.delete(tabId);
    crossOriginSupport.delete(tabId);
    const prefix = `${tabId}|`;
    for (const key of [...isolatedWorlds.keys()]) if (key.startsWith(prefix)) isolatedWorlds.delete(key);
    for (const key of [...domEnabledSessions]) if (key.startsWith(prefix)) domEnabledSessions.delete(key);
    for (const key of [...kitWorlds]) if (key.startsWith(prefix)) kitWorlds.delete(key);
}

const NO_ANSWER = Symbol("no answer");

/** Réponse de promise, ou NO_ANSWER au bout de ms (la promesse est alors abandonnée, son échec compris). */
async function answeredWithin(promise, ms) {
    promise.catch(() => {});
    let timer;
    const late = new Promise(resolve => { timer = setTimeout(() => resolve(NO_ANSWER), ms); });
    try { return await Promise.race([promise, late]); } finally { clearTimeout(timer); }
}

/**
 * Contextes racines de l'onglet : [top, puis cadres d'une autre origine (même processus, puis hors processus)].
 * maxMs : un cadre hors processus qui ne décrit pas son arbre dans ce délai est rendu sans ses cadres internes (partial).
 */
async function listFrameRoots(target, maxMs = 0) {
    const tabId = target.tabId;
    const top = { key: "top", label: "top", target, contextId: null, frameId: null, sessionId: null, parent: null, origin: null };
    const roots = [top];
    const sessions = [{ target, sessionId: null, info: null }];
    for (const [sid, info] of childSessions.get(tabId) || []) {
        if (info.type === "iframe") sessions.push({ target: { tabId, sessionId: sid }, sessionId: sid, info });
    }
    const oopifFrameIds = new Set(sessions.filter(s => s.info).map(s => s.info.targetId));
    const coveredBy = new Map();  // frameId -> contexte racine qui le parcourt
    const sessionRoot = new Map();
    const bare = (s) => ({ frame: { id: s.info.targetId, url: s.info.url }, partial: true });
    const treeOf = async (s) => {
        const asked = chrome.debugger.sendCommand(s.target, "Page.getFrameTree");
        const res = maxMs && s.info ? await answeredWithin(asked, maxMs) : await asked;
        return res === NO_ANSWER ? bare(s) : res?.frameTree;
    };
    // Délai demandé : tous interrogés à la fois, sinon chaque cadre occupé l'ajouterait.
    const asked = maxMs ? new Map(sessions.map(s => [s, treeOf(s)])) : null;
    for (const pending of asked?.values() || []) pending.catch(() => {});  // relue dans la boucle
    for (const s of sessions) {
        let tree = null;
        try { tree = await (asked ? asked.get(s) : treeOf(s)); } catch (error) {
            // Cadre parti sans que Chrome l'annonce : session oubliée, rien d'anormal à journaliser.
            if (s.sessionId && /-32001|Session with given id not found/i.test(String(error?.message || error))) forgetChildSession(tabId, s.sessionId);
            else swallowed("frame tree", error);
        }
        if (!tree?.frame && maxMs && s.info && childSessions.get(tabId)?.has(s.sessionId)) tree = bare(s);
        if (!tree?.frame) continue;
        const walk = async (node, parentOrigin, parentRoot, isSessionRoot) => {
            const f = node.frame || {};
            const origin = f.securityOrigin || originOf(f.url);
            let root = parentRoot;
            if (isSessionRoot) {
                if (!s.sessionId) {
                    top.frameId = f.id;
                    top.origin = origin;
                    root = top;
                } else {
                    root = {
                        key: `${s.sessionId}:${f.id}`, label: `${origin} (out-of-process iframe)`, target: s.target,
                        contextId: null, frameId: f.id, sessionId: s.sessionId, origin, url: f.url, oopif: true, partial: !!node.partial,
                        ownerTarget: s.info.parentSessionId ? { tabId, sessionId: s.info.parentSessionId } : target,
                        parentFrameId: s.info.parentFrameId, parentSessionId: s.info.parentSessionId
                    };
                    roots.push(root);
                }
                sessionRoot.set(s.sessionId || "", root);
            } else if (origin !== parentOrigin && !oopifFrameIds.has(f.id) && !(await frameReachable(s.target, f))) {
                root = {
                    key: `${s.sessionId || "main"}:${f.id}`, label: `${origin} (cross-origin iframe)`, target: s.target,
                    contextId: null, frameId: f.id, sessionId: s.sessionId, origin, url: f.url, oopif: false,
                    ownerTarget: s.target, parentFrameId: f.parentId || null
                };
                roots.push(root);
            }
            coveredBy.set(f.id, root);
            for (const c of node.childFrames || []) await walk(c, origin, root, false);
        };
        await walk(tree, null, null, true);
    }
    for (const root of roots) {
        if (root === top) continue;
        root.parent = (root.parentFrameId && coveredBy.get(root.parentFrameId))
            || (root.oopif ? sessionRoot.get(root.parentSessionId || "") : null)
            || top;
        if (root.parent === root) root.parent = top;
    }
    return roots;
}

/**
 * Cadre du même processus dont l'origine annoncée diffère de celle du parent : vraiment inaccessible au script du
 * parent ? (mesuré : un iframe srcdoc same-origin est annoncé avec l'origine "://"). Le <iframe> propriétaire est
 * interrogé (contentDocument lisible = cadre déjà parcouru par son parent) ; résultat gardé par document chargé.
 */
async function frameReachable(target, frame) {
    const key = `${target.tabId}|${frame.id}|${frame.loaderId || ""}`;
    if (frameReach.has(key)) return frameReach.get(key);
    let reachable = false;
    try {
        await ensureDomAgent(target);
        const owner = await chrome.debugger.sendCommand(target, "DOM.getFrameOwner", { frameId: frame.id });
        // Lu depuis le monde isolé du cadre parent : la page ne peut pas fausser contentDocument.
        const resolved = owner?.backendNodeId
            ? await chrome.debugger.sendCommand(target, "DOM.resolveNode", {
                backendNodeId: owner.backendNodeId,
                executionContextId: await worldFor(target, frame.parentId || await mainFrameId(target))
            }) : null;
        const objectId = resolved?.object?.objectId;
        if (objectId) {
            const res = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
                objectId,
                functionDeclaration: "function () { try { return !!(this.contentDocument && this.contentDocument.documentElement); } catch (_) { return false; } }",
                returnByValue: true
            });
            reachable = res?.result?.value === true;
            const pending = chrome.debugger.sendCommand(target, "Runtime.releaseObject", { objectId });
            if (pending && typeof pending.catch === "function") pending.catch(() => {});
        }
    } catch (_) {
        reachable = false;
    }
    if (frameReach.size > 500) frameReach.clear();
    frameReach.set(key, reachable);
    return reachable;
}

async function ensureDomAgent(target) {
    const key = sessionKey(target);
    if (domEnabledSessions.has(key)) return;
    try { await chrome.debugger.sendCommand(target, "DOM.enable"); } catch (error) { swallowed("DOM agent", error); }
    domEnabledSessions.add(key);
}

// `${tabId}|${sessionId}` -> identifiant du cadre principal de la session (Page.getFrameTree)
const mainFrames = new Map();

async function mainFrameId(target, refresh = false) {
    const key = sessionKey(target);
    if (!refresh && mainFrames.has(key)) return mainFrames.get(key);
    const tree = (await chrome.debugger.sendCommand(target, "Page.getFrameTree"))?.frameTree;
    const frameId = tree?.frame?.id;
    if (!frameId) throw new Error("Main frame not found (Page.getFrameTree): no script run.");
    mainFrames.set(key, frameId);
    return frameId;
}

/**
 * Monde isolé « nexus-browser » d'un cadre de la session target (créé une fois, recréé si le cadre a navigué). Même
 * séparation que les scripts de contenu : DOM partagé, variables et objets JavaScript invisibles pour la page.
 */
async function worldFor(target, frameId, refresh = false, label = null) {
    const key = `${target.tabId}|${target.sessionId || ""}|${frameId}`;
    if (!refresh && isolatedWorlds.has(key)) return isolatedWorlds.get(key);
    const res = await chrome.debugger.sendCommand(target, "Page.createIsolatedWorld", {
        frameId, worldName: FRAME_WORLD_NAME, grantUniveralAccess: false
    });
    if (!res?.executionContextId) throw new Error(`Isolated world unavailable for frame ${label || frameId}`);
    isolatedWorlds.set(key, res.executionContextId);
    return res.executionContextId;
}

/**
 * Monde isolé du cadre d'un contexte racine : cadre principal compris (plus aucun script de l'extension dans le monde
 * de la page, sauf browser_eval et la transcription YouTube, qui lisent la page elle-même).
 */
async function rootContextId(root, refresh = false) {
    if (!root?.target) throw new Error("Unknown root context");
    const frameId = root.key === "top" ? (root.frameId || await mainFrameId(root.target, refresh)) : root.frameId;
    return await worldFor(root.target, frameId, refresh, root.label);
}

function isContextLost(error) {
    return !error?.pageError && /context|Execution context|frame/i.test(String(error?.message || error));
}

/**
 * Phase du kit de page dans un contexte racine, toujours dans le monde isolé de son cadre.
 */
async function pageCall(where, spec) {
    const root = rootOf(where);
    for (let attempt = 0; ; attempt++) {
        const contextId = await rootContextId(root, attempt > 0);
        try {
            return await mousePageCall(root.target, spec, contextId);
        } catch (error) {
            if (attempt === 0 && isContextLost(error)) continue;
            throw error;
        }
    }
}

/**
 * Phase du kit (ou code) exécutée sur l'élément <iframe> propriétaire du cadre du contexte racine (dans le cadre parent).
 */
async function ownerCall(root, spec, code = `function (spec) { spec.__owner = this; return (${MOUSE_KIT_SOURCE})(spec, (${TEXT_KIT_SOURCE})(false), (${LOCATOR_KIT_SOURCE})()); }`) {
    const ownerTarget = root.ownerTarget || root.target;
    await ensureDomAgent(ownerTarget);
    const owner = await chrome.debugger.sendCommand(ownerTarget, "DOM.getFrameOwner", { frameId: root.frameId });
    if (!owner?.backendNodeId) throw new Error(`Owner <iframe> element not found for frame ${root.label}`);
    // <iframe> propriétaire résolu dans le monde isolé de SON cadre (jamais le monde de la page parente).
    const parentContext = root.parent && sessionKey(root.parent.target) === sessionKey(ownerTarget)
        ? await rootContextId(root.parent)
        : await worldFor(ownerTarget, root.parentFrameId || await mainFrameId(ownerTarget));
    const resolveParams = { backendNodeId: owner.backendNodeId, executionContextId: parentContext };
    const resolved = await chrome.debugger.sendCommand(ownerTarget, "DOM.resolveNode", resolveParams);
    const objectId = resolved?.object?.objectId;
    if (!objectId) throw new Error(`Owner <iframe> element not resolved for frame ${root.label}`);
    try {
        const result = await sendCommandWatchingDialogs(ownerTarget, "Runtime.callFunctionOn", {
            objectId,
            functionDeclaration: code,
            arguments: [{ value: spec }],
            returnByValue: true
        });
        if (result?.__dialog) return result;
        if (result?.exceptionDetails) throw mousePageError(result.exceptionDetails);
        return result?.result?.value;
    } finally {
        try {
            const pending = chrome.debugger.sendCommand(ownerTarget, "Runtime.releaseObject", { objectId });
            if (pending && typeof pending.catch === "function") pending.catch(() => {});
        } catch (error) { swallowed("owner object release", error); }
    }
}

/**
 * Points locaux d'un contexte racine -> repère du viewport principal, en franchissant chaque <iframe> propriétaire
 * (bordure et marge intérieure comprises). check=true : chaque cadre parent doit être atteint au point (pas couvert).
 */
async function projectToTop(root, points, check = true) {
    let pts = points;
    let depth = 0;
    for (let cur = root, guard = 0; cur && cur.key !== "top" && guard < 16; cur = cur.parent, guard++) {
        const res = await ownerCall(cur, { phase: "hop", points: pts, check });
        if (res?.__dialog) return res;
        if (!res?.ok) return { ok: false, coveredBy: res?.coveredBy || null, coverAdvice: res?.coverAdvice || "", reason: res?.reason || null, frame: cur.label };
        pts = res.points;
        depth += 1 + (res.depth || 0);
    }
    return { ok: true, points: pts, depth };
}

/**
 * Boxes read in a frame of another site, as they show in the main page: a CSS transform on the iframe moves and resizes them.
 * Untouched when the frame cannot be placed.
 */
async function boxesInTop(root, boxes, what) {
    if (!boxes.length) return boxes;
    try {
        const corners = boxes.flatMap(b => [{ x: b.x, y: b.y }, { x: b.x + b.width, y: b.y }, { x: b.x, y: b.y + b.height },
            { x: b.x + b.width, y: b.y + b.height }]);
        const proj = await projectToTop(root, corners, false);
        if (!proj.ok || proj.points.length !== corners.length) return boxes;
        return boxes.map((box, i) => {
            const at = proj.points.slice(i * 4, i * 4 + 4);
            const x = Math.min(...at.map(p => p.x)), y = Math.min(...at.map(p => p.y));
            return { ...box, x, y, width: Math.max(...at.map(p => p.x)) - x, height: Math.max(...at.map(p => p.y)) - y };
        });
    } catch (error) {
        swallowed(what, error);
        return boxes;
    }
}

const roundedBox = (box, by = 1) => ({ ...box, x: Math.round(box.x * by) / by, y: Math.round(box.y * by) / by,
    width: Math.round(box.width * by) / by, height: Math.round(box.height * by) / by });

async function revealRoot(root) {
    for (let cur = root, guard = 0; cur && cur.key !== "top" && guard < 16; cur = cur.parent, guard++) {
        const res = await ownerCall(cur, { phase: "reveal" });
        if (res?.__dialog) return res;
    }
    return null;
}

function frameLabelOf(root, local) {
    if (!root || root.key === "top") return local || "top";
    return local ? `${root.label} > ${local}` : root.label;
}

/**
 * Accessibility.queryAXTree (rôle et nom calculés par Chrome) : les éléments trouvés sont rangés dans le contexte
 * racine sous un jeton ; le kit de page les filtre ensuite (visibilité, états). null : moteur DOM.
 */
async function axRegister(root, locator) {
    if (!locator?.role || locator.text || String(locator.engine || "auto").toLowerCase() === "dom") return null;
    // Cadre principal seulement : mesuré sur Chromium 155, la requête sur le document d'un cadre d'une autre
    // origine ne répond pas (même processus) ou ne renvoie rien (hors processus) ; ces cadres passent par le DOM.
    if (root.key !== "top") return null;
    try {
        await ensureDomAgent(root.target);
        // Registre AX rangé dans le monde isolé : la page ne peut ni le lire ni y glisser ses propres éléments.
        const contextId = await rootContextId(root);
        const docParams = { expression: "document", returnByValue: false, contextId };
        const docObj = await chrome.debugger.sendCommand(root.target, "Runtime.evaluate", docParams);
        const docId = docObj?.result?.objectId;
        if (!docId) return null;
        const described = await chrome.debugger.sendCommand(root.target, "DOM.describeNode", { objectId: docId });
        const backendNodeId = described?.node?.backendNodeId;
        if (!backendNodeId) return null;
        // Empty document a new tab starts with, until its page answers (no address yet): nothing to find there, and reading its
        // tree leaves Chrome a stale one that a later Accessibility.enable crashes the page on (maskedAxNodes).
        if (described.node.documentURL === "") return null;
        if (axUnavailable.has(root.key + "|" + sessionKey(root.target))) return null;
        let ax;
        let fullTree = false;
        try {
            // Chromium 155 : queryAXTree peut attendre son délai même sur le document principal
            // avec des iframes. L'arbre AX déjà calculé répond immédiatement, noms calculés compris.
            try {
                ax = await withTimeout(chrome.debugger.sendCommand(root.target, "Accessibility.getFullAXTree", {
                    ...(root.frameId ? { frameId: root.frameId } : {})
                }), AX_QUERY_TIMEOUT_MS, "Accessibility.getFullAXTree: no response");
                if (!Array.isArray(ax?.nodes)) throw new Error("Accessibility tree unavailable");
                fullTree = true;
            } catch (_) {
                ax = await withTimeout(chrome.debugger.sendCommand(root.target, "Accessibility.queryAXTree", {
                    backendNodeId, role: String(locator.role).toLowerCase()
                }), AX_QUERY_TIMEOUT_MS, "Accessibility.queryAXTree: no response");
            }
        } catch (error) {
            axUnavailable.add(root.key + "|" + sessionKey(root.target));
            return null;
        }
        if (!Array.isArray(ax?.nodes)) return null;
        const namePat = locator.name !== undefined && locator.name !== null && locator.name !== "" ? LK.pattern(locator.name, !!locator.exact) : null;
        const hits = ax.nodes.filter(n => n.backendDOMNodeId && (!n.ignored || locator.includeHidden)
            && (!fullTree || String(n.role?.value || "").toLowerCase() === String(locator.role).toLowerCase())
            && (!namePat || LK.matches(n.name?.value || "", namePat))).slice(0, 50);
        if (!hits.length) return null;
        const token = `ax${++axTokenSeq}`;
        let registered = 0;
        for (const n of hits) {
            try {
                const resolveParams = { backendNodeId: n.backendDOMNodeId, executionContextId: contextId };
                const obj = await chrome.debugger.sendCommand(root.target, "DOM.resolveNode", resolveParams);
                const objectId = obj?.object?.objectId;
                if (!objectId) continue;
                await chrome.debugger.sendCommand(root.target, "Runtime.callFunctionOn", {
                    objectId,
                    functionDeclaration: `function (token, role, name) {
                        let w = this.ownerDocument && this.ownerDocument.defaultView;
                        for (let i = 0; w && i < 32; i++) {
                            let fe = null;
                            try { fe = w.frameElement; } catch (_) { /* cross-origin parent: the walk stops at this frame */ }
                            if (!fe || !fe.ownerDocument) break;
                            w = fe.ownerDocument.defaultView;
                        }
                        if (!w) return false;
                        const reg = w.__nexusBrowserAx && typeof w.__nexusBrowserAx === "object" ? w.__nexusBrowserAx : (w.__nexusBrowserAx = {});
                        if (!reg[token]) { for (const k of Object.keys(reg)) delete reg[k]; reg[token] = []; }
                        reg[token].push({ el: this, role, name });
                        return true;
                    }`,
                    arguments: [{ value: token }, { value: String(locator.role).toLowerCase() }, { value: n.name?.value || "" }],
                    returnByValue: true
                });
                registered++;
                const pending = chrome.debugger.sendCommand(root.target, "Runtime.releaseObject", { objectId });
                if (pending && typeof pending.catch === "function") pending.catch(() => {});
            } catch (error) { swallowed("accessibility node registration", error); }
        }
        return registered ? token : null;
    } catch (_) {
        return null;  // domaine indisponible : moteur DOM
    }
}

/**
 * Candidats d'un localisateur dans tous les contextes racines (cadre principal puis cadres d'autres origines).
 */
async function findAcrossRoots(target, locator, options = {}) {
    const roots = options.roots || await listFrameRoots(target);
    const perRoot = [];
    let total = 0;
    let hidden = 0;
    let nearest = [];
    const engines = new Set();
    for (const root of roots) {
        let res;
        let axToken = null;
        try {
            axToken = await axRegister(root, locator);
            res = await pageCall(root, { phase: "find", locator, axToken, limit: options.limit || 20, around: options.around });
        } catch (error) {
            if (root.key === "top") throw error;
            continue;  // cadre disparu ou inaccessible pendant la recherche
        }
        if (res?.__dialog) return { dialog: res.__dialog };
        if (res?.invalid) return { invalid: true, error: res.error };
        if (!res || res.error || typeof res.count !== "number") continue;
        engines.add(axToken ? "ax" : "dom");
        // nth: the candidate's index over every frame, as a gesture's locator counts it (frames in this order).
        (res.candidates || []).forEach((c, i) => { c.frame = frameLabelOf(root, c.frame); c.nth = total + i; });
        perRoot.push({ root, axToken, count: res.count, candidates: res.candidates || [], viewport: res.viewport });
        total += res.count;
        hidden += res.hidden || 0;
        if (Array.isArray(res.nearest)) nearest = nearest.concat(res.nearest);
    }
    if (total) nearest = [];
    else nearest = nearest.sort((a, b) => b.score - a.score).filter((n, i, all) =>
        all.findIndex(o => o.role === n.role && o.name === n.name) === i).slice(0, 3);
    return { roots, perRoot, total, hidden, nearest, engine: [...engines].join("+") || "dom" };
}

function describeCandidate(c, index) {
    const id = c.id ? `#${c.id}` : "";
    return `[${index}] ${c.role || c.tag} "${headOf(String(c.name || c.text || ""), 60)}" <${c.tag}${id}> frame ${c.frame || "top"}`;
}

// Text criteria that exact:true makes exact (locator_kit): a candidate's own name can replace the locator's only
// when name is the only one of them, otherwise exact:true would also change how the others compare.
const LOCATOR_TEXT_KEYS = ["label", "text", "placeholder", "altText", "alt", "title", "hasText"];

/**
 * A locator that designates this candidate alone, ready to resend: the locator with the candidate's exact name when
 * that name is complete and no other match carries it (every match listed), otherwise the locator with its nth.
 */
function retryLocator(locator, candidates, total, c, index) {
    const base = { ...(locator || {}) };
    delete base.nth;
    const name = typeof c.name === "string" ? c.name : "";
    const byName = name && name.length < 120 && candidates.length === total
        && !LOCATOR_TEXT_KEYS.some(k => base[k] !== undefined && base[k] !== null && base[k] !== "")
        && candidates.filter(o => o.name === name).length === 1;
    if (byName) {
        const out = { ...base, name, exact: true };
        if (!out.role && c.role) out.role = c.role;
        return out;
    }
    return { ...base, nth: Number.isInteger(c.nth) ? c.nth : index };
}

function ambiguityError(locator, total, candidates) {
    const list = candidates.slice(0, 10).map((c, i) =>
        `${describeCandidate(c, i)} -> ${JSON.stringify(retryLocator(locator, candidates, total, c, i))}`).join("; ");
    const more = total > 10 ? `; ${total - 10} more: browser_find lists them all with their nth` : "";
    return `Ambiguous locator ${JSON.stringify(locator)}: ${total} elements match. Resend with the locator given after ` +
        `"->" for the element you mean: ${list}${more}`;
}

function notFoundError(locator, hidden, nearest) {
    const extra = hidden ? ` (${hidden} hidden match(es) ignored: includeHidden:true to see them)` : "";
    const close = Array.isArray(nearest) && nearest.length
        ? `. Closest accessible names: ${nearest.map(n => `${n.role} "${n.name}" -> ${JSON.stringify(n.locator)}`).join("; ")}` +
            "; otherwise browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers"
        : ". browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers";
    return `No element matches the locator ${JSON.stringify(locator)}${extra}${close}`;
}

/**
 * Message d'erreur d'un échec de préparation (introuvable, ambigu, couvert...).
 */
function prepareError(prep, locate) {
    if (!prep) return "Element not found";
    if (prep.ambiguous && Array.isArray(prep.candidates)) {
        return ambiguityError(locate?.locator, prep.count, prep.candidates);
    }
    return prep.error || "Element not found";
}

/**
 * Prépare l'action dans un contexte racine : localise, fait défiler, choisit un point atteignable, puis le ramène au
 * viewport principal (cadres d'une autre origine : <iframe> propriétaires amenés dans la vue et non couverts).
 */
async function prepareInRoot(root, locate, options) {
    const spec = {
        phase: "prepare", locate, scroll: options.scroll || "center", probe: options.probe || null,
        allowUnreachable: !!options.allowUnreachable, allPoints: root.key !== "top", forEdit: !!options.forEdit,
        passThrough: !!options.passThrough, requireEnabled: !!options.requireEnabled, viaLabel: !!options.viaLabel
    };
    const prep = await pageCall(root, spec);
    if (prep?.__dialog || !prep?.success) return prep;
    prep.root = root;
    prep.locate = locate;
    prep.frame = frameLabelOf(root, "");
    if (root.key === "top" || !prep.point) return prep;
    const revealed = await revealRoot(root);
    if (revealed?.__dialog) return revealed;
    const proj = await projectToTop(root, prep.points && prep.points.length ? prep.points : [prep.point], true);
    if (proj?.__dialog) return proj;
    if (!proj.ok) {
        const reason = proj.coveredBy
            ? `frame ${proj.frame} is covered by <${proj.coveredBy}>`
            : `frame ${proj.frame} is not reachable (${proj.reason || "outside the viewport"})`;
        const error = `<${String(prep.tagName || "element").toLowerCase()}> in ${root.label}: ${reason}: no mouse action sent.${proj.coverAdvice || ""}`;
        if (options.allowUnreachable) return { ...prep, point: null, unreachable: error };
        await releaseMouseProbes(root, [prep.probeId], prep.layers);
        return { notReachable: true, error };
    }
    // Iframe hors processus : son moteur de rendu doit aussi se croire actif (focus clavier dans le cadre).
    if (root.sessionId) await ensureFocusEmulation(root.target, !!options.quickFocus);
    prep.localPoint = prep.point;
    prep.point = proj.points[0];
    prep.frameDepth = (prep.frameDepth || 0) + proj.depth;
    return prep;
}

/**
 * Une tentative de localisation dans tous les contextes : localisateur (strict sur l'ensemble des cadres), marqueur
 * (contexte où il a été posé), sinon cadre principal d'abord puis cadres d'autres origines.
 */
async function prepareOnce(target, locate, options) {
    return await locateAndRun(target, locate, (root, loc) => prepareInRoot(root, loc, options));
}

/**
 * Trouve le contexte racine de la cible puis y exécute run(root, locateEffectif) : localisateur strict sur l'ensemble
 * des cadres (nth global), marqueur dans le contexte où il a été posé, sinon cadre principal puis autres cadres.
 */
async function locateAndRun(target, locate, run) {
    const roots = await listFrameRoots(target);
    const top = roots[0];
    if (locate.locator) {
        const found = await findAcrossRoots(target, locate.locator, { roots, limit: 10 });
        if (found.dialog) return { __dialog: found.dialog };
        if (found.invalid) return { invalid: true, error: found.error };
        if (found.total === 0) return { notFound: true, error: notFoundError(locate.locator, found.hidden, found.nearest) };
        const nth = locate.locator.nth;
        if ((nth === undefined || nth === null) && found.total > 1) {
            const candidates = found.perRoot.flatMap(p => p.candidates);
            return { ambiguous: true, error: ambiguityError(locate.locator, found.total, candidates) };
        }
        let index = nth === undefined || nth === null ? 0 : parseInt(nth, 10);
        if (!Number.isInteger(index)) return { invalid: true, error: `Invalid nth: ${nth}` };
        if (index < 0) index += found.total;
        if (index < 0 || index >= found.total) {
            return { notFound: true, error: `nth=${nth} out of range: ${found.total} element(s) match the locator ${JSON.stringify(locate.locator)}` };
        }
        for (const part of found.perRoot) {
            if (index < part.count) {
                return await run(part.root, { locator: locate.locator, pick: index, axToken: part.axToken });
            }
            index -= part.count;
        }
        return { notFound: true, error: notFoundError(locate.locator, found.hidden) };
    }
    if (locate.mark !== undefined && locate.mark !== null) {
        const key = markRoots.get(target.tabId)?.get(Number(locate.mark));
        const root = key ? roots.find(r => r.key === key) : top;
        if (!root) return { notFound: true, error: `The frame of mark #${locate.mark} is gone: run browser_interactive_map again.` };
        return await run(root, locate);
    }
    let first = null;
    for (const root of roots) {
        let prep;
        try {
            prep = await run(root, locate);
        } catch (error) {
            if (root.key === "top") throw error;
            continue;
        }
        if (prep?.__dialog) return prep;
        // Élément actif : dans le cadre principal, un <iframe> focalisé renvoie au cadre qui a vraiment le focus.
        if (locate.active && prep?.success && String(prep.tagName || "").toUpperCase() === "IFRAME" && roots.length > 1) {
            await releaseMouseProbes(root, [prep.probeId]);
            first = first || { notFound: true, error: "Focus is in a cross-origin frame that was not found" };
            continue;
        }
        if (prep?.success) return prep;
        if (!prep?.notFound) return prep;  // couvert, ambigu... : pas de recherche ailleurs
        first = first || prep;
    }
    return first || { notFound: true, error: "Element not found" };
}

/**
 * Localise et prépare avec attente automatique : réessaie tant que l'élément est introuvable ou couvert, jusqu'au
 * délai (un localisateur ambigu échoue tout de suite, comme Playwright).
 */
// Un contrôle présent mais désactivé (formulaire qui valide, bouton activé après un chargement) : attendu au moins
// ce temps, même quand l'échéance de recherche de l'élément est plus courte.
const ENABLE_WAIT_MS = 5000;

async function prepareAnywhere(target, locate, options) {
    const start = Date.now();
    let lastCover = null;
    for (;;) {
        const prep = await prepareOnce(target, locate, options);
        if (prep?.__dialog || prep?.success) return prep;
        const limit = prep?.disabled ? Math.max(options.timeoutMs, ENABLE_WAIT_MS) : options.timeoutMs;
        if (!(prep?.notFound || prep?.notReachable) || Date.now() - start >= limit) return prep;
        // Couvert par une fenêtre modale ou un bandeau de cookies (reconnus) : il ne s'en ira pas tout seul ; dit dès
        // qu'il est vu deux fois de suite, au lieu d'attendre toute l'échéance (1,2 s par clic couvert, banc du 13/12).
        // Une couche inconnue (transition, toast) est attendue comme avant.
        if (prep?.notReachable && prep.cover && prep.coveredBy && prep.coveredBy === lastCover) return prep;
        lastCover = prep?.notReachable && prep.cover ? prep.coveredBy : null;
        await sleepMs(MOUSE_RETRY_MS);
    }
}

async function readMouseProbe(where, probeId, remove = true) {
    if (!probeId) return null;
    try {
        const report = await pageCall(where, { phase: "probe", probeId, remove });
        return report && !report.__dialog && !report.missing ? report : null;
    } catch (_) {
        return null;
    }
}

async function releaseMouseProbes(where, probeIds, layerIds = null) {
    const ids = probeIds.filter(Boolean);
    const layers = (layerIds || []).filter(Boolean);
    if (!ids.length && !layers.length) return;
    try { await pageCall(where, { phase: "release", probeIds: ids, layerIds: layers }); } catch (error) { swallowed("mouse probe release", error); }
}

// Repli sans débogueur : monde ISOLÉ de l'extension (celui des scripts de contenu), jamais le monde de la page.
async function runPageScript(tabId, func, args) {
    const [frame] = await withTimeout(
        chrome.scripting.executeScript({ target: { tabId }, world: "ISOLATED", func, args }),
        MOUSE_COMMAND_TIMEOUT_MS,
        `JavaScript injection: no response after ${MOUSE_COMMAND_TIMEOUT_MS} ms (dialog open?)`
    );
    return frame?.result;
}

/**
 * Repli sans débogueur (onglet protégé, autre débogueur attaché) : ancien chemin JavaScript, signalé comme tel.
 * Cadre principal seulement (et ses cadres same-origin).
 */
async function mouseJsFallback(tabId, spec, reason, timeoutMs) {
    if (!chrome.scripting?.executeScript) {
        throw new Error(`Debugger unavailable (${reason}) and no JavaScript fallback possible: no action.`);
    }
    const start = Date.now();
    let value;
    try {
        for (;;) {
            await runPageScript(tabId, agyTextKit, [true]);
            await runPageScript(tabId, agyLocatorKit, [true]);
            value = await runPageScript(tabId, agyMouseKit, [spec, null, null]);
            if (!value?.notFound || Date.now() - start >= timeoutMs) break;
            await sleepMs(MOUSE_RETRY_MS);
        }
    } catch (error) {
        throw new Error(`Debugger unavailable (${reason}) and JavaScript injection refused (${error.message || error}): no action.`);
    }
    if (!value) return { error: `JavaScript fallback returned no result (${reason})` };
    if (value.notFound || value.error) return { error: value.ambiguous && value.candidates ? ambiguityError(spec.locate?.locator, value.count, value.candidates) : (value.error || "Element not found") };
    if (spec.phase === "edit") return { data: { ...value, method: "js_fallback", fallback_reason: reason } };
    const proof = spec.action === "hover" ? { trusted_hover: false } : { trusted_click: false };
    return {
        data: {
            ...value,
            method: "js_fallback",
            ...proof,
            fallback_reason: reason,
            warning: "Debugger unavailable: synthetic JavaScript events (isTrusted=false), which many sites ignore. Check the effect."
        }
    };
}

/** Boîte ouverte pendant un clic : l'appui est-il parti ? Déjà envoyé, la page bloquée le traite une fois la boîte fermée. */
function pressNote(run) {
    if (run.pressed === true) return { note: "The mouse press was already sent: the click can still act once the dialog closes, even if you dismiss it. Read the page before clicking again." };
    if (run.pressed === false && run.sent === 1) return { note: "The pointer moving over the element opened this dialog: the press was not sent, nothing was clicked." };
    return {};
}

/**
 * Clic ou survol réel sur l'élément décrit par locate ({selector,index} | {text} | {mark} | {locator}), dans le cadre principal ou un cadre d'une autre origine.
 */
async function performMouseAction(params, options) {
    const tabId = await resolveTargetTab(params);
    const { kind, locate, timeoutMs } = options;
    const button = kind === "hover" ? null : options.button;
    const clickCount = kind === "hover" ? 0 : options.clickCount;
    const jsSpec = {
        phase: "js",
        locate,
        action: kind === "hover" ? "hover" : (button === "right" ? "contextmenu" : "click"),
        clickCount
    };
    lastActionAt.set(tabId, Date.now());

    let target;
    try {
        target = await ensureDebugger(tabId);
    } catch (error) {
        return await mouseJsFallback(tabId, jsSpec, error.message || String(error), timeoutMs);
    }

    let prep;
    try {
        prep = await prepareAnywhere(target, locate, {
            // pointerdown en plus : prouve qu'AUCUN événement n'a atteint l'élément (condition de la relance unique).
            probe: kind === "hover" ? mouseProbeTypes(kind, button, clickCount)
                : [...mouseProbeTypes(kind, button, clickCount), "pointerdown"],
            passThrough: true,
            requireEnabled: kind !== "hover",
            viaLabel: kind !== "hover" && button === "left",
            quickFocus: kind !== "hover",
            timeoutMs
        });
    } catch (error) {
        if (!isDebuggerUnavailable(error)) throw error;
        attachedDebuggers.delete(tabId);
        return await mouseJsFallback(tabId, jsSpec, error.message || String(error), timeoutMs);
    }
    if (prep?.__dialog) return { data: { ...dialogInterruption(prep.__dialog), method: "cdp" } };
    // Échec avant tout événement : dit tel quel (le serveur MCP rend alors l'accord d'un geste sortant non parti).
    if (!prep?.success) return { error: `${prepareError(prep, locate)} ${NOTHING_SENT}` };
    const root = prep.root || rootOf(target);

    const { x, y } = prep.point;
    // Lien target=_blank cliqué dans l'onglet de fond d'un agent : Chrome ouvrait le nouvel onglet AU PREMIER PLAN, à
    // la place de celui que l'utilisateur regardait, avant que keepOpenedTabBehind ne le lui rende (page de
    // l'utilisateur cachée un instant, banc du 13/12). Le clic part avec Ctrl, comme un Ctrl+clic de l'utilisateur :
    // Chrome ouvre le lien dans un onglet d'arrière-plan, sans jamais toucher à l'onglet visible.
    let backgroundLink = false;
    if (kind === "click" && button === "left" && clickCount === 1 && prep.blankLink) {
        try { backgroundLink = !(await chrome.tabs.get(tabId))?.active; } catch (error) { swallowed("tab state before a new-tab link", error); }
    }
    const sequence = kind === "hover"
        ? [{ type: "mouseMoved", x, y, button: "none", buttons: 0 }]
        : mouseClickSequence(x, y, button, clickCount, backgroundLink ? CTRL_MODIFIER : 0);
    // Premier clic d'un onglet, page principale : part dès que la page se dit active, sans le délai fixe ; la sonde dit
    // s'il s'est perdu. Pas sur un document intégré : une perte y serait invisible, le délai fixe reste.
    // Premier survol : de même, refait une fois si l'élément n'a rien vu.
    const first = root.key === "top" && !prep.embeds && !focusEmulatedTabs.has(sessionKey(target));
    const quick = first && kind !== "hover";
    let run;
    try {
        run = await runMouseSequence(target, sequence, 0, null, first);
    } catch (error) {
        await releaseMouseProbes(root, [prep.probeId], prep.layers);
        throw error;
    } finally {
        scheduleDebuggerDetach(tabId);
    }

    const report = {
        success: true,
        method: "cdp",
        tagName: prep.tagName,
        text: prep.text,
        id: prep.id,
        coordinates: { x, y },
        frameDepth: prep.frameDepth
    };
    if (prep.recoveredMark) report.recovered_mark = prep.recoveredMark;
    if (prep.viaLabel) report.clicked_label = prep.viaLabel;
    if (backgroundLink) report.new_tab = "in the background (browser_list_tabs lists it)";
    if (root.key !== "top") Object.assign(report, { frame: prep.frame, crossOriginFrame: true });
    if (kind !== "hover") Object.assign(report, { button, clickCount });
    if (run.dialog) {
        // La page est bloquée par la boîte : la sonde ne peut pas être relue (retirée plus tard, la couche traversée
        // rendue d'elle-même au prochain passage).
        return { data: { ...dialogInterruption(run.dialog), ...report, trusted_click: null, ...pressNote(run) } };
    }

    let probe = await readMouseProbe(root, prep.probeId, false);
    // Relance d'un geste perdu. La preuve est relue après l'attente : une page occupée a pu ne traiter le premier envoi
    // que pendant celle-ci, un second ferait alors deux gestes. Arrêt d'urgence ou envoi refusé pendant la relance : sonde
    // retirée et couche traversée rendue, comme pour le premier envoi.
    const resend = async (waitMs, missed) => {
        try {
            await sleepMs(waitMs);
            probe = await readMouseProbe(root, prep.probeId, false);
            if (!missed(probe)) return false;
            run = await runMouseSequence(target, sequence);
            if (!run.dialog) probe = await readMouseProbe(root, prep.probeId, false);
            return true;
        } catch (error) {
            await releaseMouseProbes(root, [prep.probeId], prep.layers);
            throw error;
        } finally {
            scheduleDebuggerDetach(tabId);
        }
    };
    const unseen = (p) => !!p && p.trusted === 0;
    if (kind === "hover" && first && unseen(probe)) {
        await resend(FOCUS_EMULATION_SETTLE_MS, unseen);
        if (run.dialog) return { data: { ...dialogInterruption(run.dialog), ...report, trusted_click: null } };
    }
    // Page principale : perdu seulement si le document n'a rien vu (un élément redessiné reçoit le clic sans que la sonde le
    // compte) et si Chrome n'a jamais compté d'appui, ni avant ni après. Sans ces deux preuves, jamais de relance : le clic
    // partirait deux fois.
    // Cadre hors processus : le document du cadre n'a rien vu ; un appui reçu par un autre élément n'est pas perdu.
    const lost = (p) => !!p && p.any === 0 && (!quick || p.untouched === true);
    if (kind !== "hover" && (quick || (root.key !== "top" && root.sessionId)) && lost(probe)) {
        // Iframe hors processus : son processus de rendu prend parfois l'émulation du focus après le premier clic
        // (mesuré le 16/10 : environ 1 premier clic sur 5 perdu). La sonde prouve qu'AUCUN événement (pas même
        // pointerdown) n'a atteint le document du cadre, et le point a été vérifié : pas de doublon possible.
        // Le premier clic part sans attendre la prise de l'émulation (quickFocus) : une relance toutes les 150 ms pendant
        // 1,2 s, chacune seulement si la sonde prouve que rien n'est arrivé.
        // Page principale : une seule relance.
        const retryMs = quick ? FOCUS_RETRY_STEP_MS : 2 * FOCUS_EMULATION_CHILD_SETTLE_MS;
        for (let waited = 0; waited < retryMs && lost(probe); waited += FOCUS_RETRY_STEP_MS) {
            if (!await resend(FOCUS_RETRY_STEP_MS, lost)) break;
            if (run.dialog) return { data: { ...dialogInterruption(run.dialog), ...report, trusted_click: null, resent: true, ...pressNote(run) } };
            report.resent = true;
        }
    }
    await releaseMouseProbes(root, [prep.probeId], prep.layers);
    if (prep.layers) report.passed_layers = prep.layers.length;
    if (kind === "hover") {
        report.trusted_hover = probe ? probe.trusted > 0 : null;
    } else {
        const proofEvent = mouseProofEvent(button, clickCount);
        report.trusted_click = probe ? probe.seen.includes(proofEvent) : null;
        report.trusted_events = probe ? probe.seen.filter(type => type !== "pointerdown") : null;
        if (report.trusted_click === false && proofEvent === "dblclick" && probe.seen.includes("click")) {
            report.warning = "The clicks reached the element but no dblclick did (element re-rendered after the first click?): check the effect.";
        } else if (report.trusted_click === false && probe.seen.includes("pointerdown")) {
            // Un menu qui s'ouvre (ou un choix pris) dès l'appui : ce qui vient d'apparaître reçoit le relâché, jamais l'élément
            // (Select2, 01/01/2027 : huit clics utiles annoncés « aucun événement »).
            report.trusted_press = true;
            report.warning = "The press reached the element, its release went to what appeared there: usual for a menu that opens, or an option taken, on press. Check the effect, do not click again blindly.";
        } else if (report.trusted_click === false) {
            report.warning = "No trusted event reached the element (re-rendered during the click?): check the effect.";
        } else if (report.trusted_click === null) {
            report.note = "Effect not read back: the page changed during the click (navigation?).";
        }
    }
    return { data: report.trusted_click === true || report.trusted_hover === true ? leanMouseReport(report, button, kind) : report };
}

/**
 * Réponse d'un geste dont l'effet est prouvé, sans ce qui n'apprend rien à l'agent : point, profondeur de cadre nulle,
 * bouton gauche, simple clic, id absent, événements réduits au seul clic attendu (banc du 18/12 : une moitié des
 * jetons d'un clic). Un geste non prouvé garde tout, pour comprendre où il est parti.
 */
function leanMouseReport(report, button, kind) {
    const lean = { ...report };
    delete lean.coordinates;
    if (!lean.frameDepth) delete lean.frameDepth;
    if (lean.button === "left") delete lean.button;
    if (lean.clickCount === 1) delete lean.clickCount;
    if (lean.id === null || lean.id === undefined) delete lean.id;
    // Simple clic seulement : un double clic garde ses événements, qui montrent que le dblclick est bien arrivé.
    if (kind !== "hover" && report.clickCount === 1 && Array.isArray(lean.trusted_events) && lean.trusted_events.length === 1 && lean.trusted_events[0] === MOUSE_PROOF_EVENT[button]) {
        delete lean.trusted_events;
    }
    return lean;
}

// -----------------------------------------------------------------------------
// Core Actions & Helpers
// -----------------------------------------------------------------------------

function isProtectedUrl(url) {
    if (!url || url === "about:blank") return false;
    return url.startsWith("chrome://") || 
           url.startsWith("chrome-extension://") || 
           url.startsWith("devtools://") || 
           url.startsWith("edge://") || 
           (url.startsWith("about:") && url !== "about:blank");
}

// Pages que Chrome interdit à toute extension (aucun script, aucun débogueur) : pages internes et galerie du Chrome
// Web Store. Reconnues tout de suite : l'attente de chargement tournait jusqu'au délai (30 s constatés le 27/10) avant
// l'erreur brute de Chrome (« The extensions gallery cannot be scripted »).
const CHROME_PROTECTED_RAW = /cannot be scripted|cannot access a chrome|cannot access contents of url "(chrome|edge|devtools|chrome-extension)|cannot attach to this target|chrome-extension:\/\/ url of different extension/i;

function isChromeProtectedPage(url) {
    if (isProtectedUrl(url)) return true;
    try {
        const u = new URL(String(url || ""));
        const host = u.hostname.toLowerCase();
        return host === "chromewebstore.google.com" || (host === "chrome.google.com" && /^\/webstore(\/|$)/.test(u.pathname));
    } catch (_) {
        return false;
    }
}

function chromeProtectedMessage(url) {
    let where = "";
    try {
        const u = new URL(String(url));
        where = ` (${/^https?:$/.test(u.protocol) ? u.origin : `${u.protocol}//${u.host}`})`;
    } catch (_) { /* not a URL: the message names no site */ }
    return `Page protected by Chrome${where}: no extension may read or drive it (Chrome Web Store, chrome:// pages). ` +
        "Use NexusWindows to inspect the window or take a desktop screenshot in the background, or use the " +
        "Chrome Web Store API. Foreground interaction is only needed if the desktop action requires it.";
}

/** Erreur brute de Chrome sur une page protégée : remplacée par le message clair (sinon renvoyée telle quelle). */
function clearProtectedError(message, url = null) {
    return CHROME_PROTECTED_RAW.test(String(message || "")) ? chromeProtectedMessage(url) : message;
}

async function ensureDebugger(tabId) {
    let tab = null;
    try { tab = await chrome.tabs.get(tabId); } catch (error) { swallowed("tab before attaching the debugger", error); }
    
    if (tab && isProtectedUrl(tab.url)) {
        throw new Error(`Protected internal URL cannot be debugged: ${tab.url}`);
    }

    const target = { tabId };
    // Un seul attachement à la fois par onglet : une seconde commande arrivée pendant l'attachement attend sa fin
    // (elle repartait avant le suivi des iframes, ou prenait « already attached » pour une reprise et coupait les
    // sessions d'iframes de la première).
    if (!attachedDebuggers.has(tabId) || debuggerAttaching.has(tabId)) {
        let attaching = debuggerAttaching.get(tabId);
        if (!attaching) {
            attaching = attachDebugger(target).finally(() => debuggerAttaching.delete(tabId));
            debuggerAttaching.set(tabId, attaching);
        }
        // Une boîte ouverte pendant l'attachement bloque ses commandes : la suite répond quand même (boîte dite, handle_dialog).
        const watch = waitForDialog(tabId);
        try { if (!pendingDialogs.has(tabId)) await Promise.race([attaching, watch.promise]); } finally { watch.cancel(); }
        attaching.catch(() => {});
    }
    scheduleDebuggerDetach(tabId);
    return target;
}
const debuggerAttaching = new Map();  // tabId -> attachement en cours
const ATTACH_OPTIONAL_MS = 3000;

/**
 * Débogueur utile mais pas indispensable (ouvrir, naviguer, recharger, fermer) : null s'il est refusé ou si la page n'y répond pas
 * (script sans fin, boîte ouverte avant l'attachement), et l'action se fait quand même, au lieu d'attendre jusqu'au délai du pont.
 */
async function tryDebugger(tabId, why, limitMs = ATTACH_OPTIONAL_MS) {
    try { return await withTimeout(ensureDebugger(tabId), limitMs, "page not answering"); } catch (error) { swallowed(why, error); return null; }
}

async function attachDebugger(target) {
    const tabId = target.tabId;
    let resumed = false;
    try {
        await chrome.debugger.attach(target, "1.3");
    } catch (e) {
        if (!(e.message && e.message.includes("is already attached"))) {
            console.log("[CDP Attach]", e.message);
            throw new Error(`CDP attach error: ${e.message}`);
        }
        // Déjà attaché par CETTE extension avant un redémarrage du service worker : session reprise (domaines,
        // réseau et suivi des iframes relancés), sinon les cadres hors processus seraient perdus.
        resumed = true;
    }
    attachedDebuggers.add(tabId);
    try {
        await setupDebuggerSession(target, resumed);
    } catch (error) {
        attachedDebuggers.delete(tabId);
        throw new Error(`CDP attach error: ${error.message || error}`);
    }
}

/**
 * Domaines CDP d'une session (nouvelle ou reprise) : page, exécution, console, réseau dès l'attachement, et
 * auto-attachement à plat des iframes hors processus (Chrome 125+). Reprise : auto-attachement coupé puis remis,
 * pour que Chrome annonce de nouveau les cadres déjà ouverts (Target.attachedToTarget).
 */
async function setupDebuggerSession(target, resumed = false) {
    const tabId = target.tabId;
    resetNetworkTracking(tabId);
    await chrome.debugger.sendCommand(target, "Page.enable");
    await chrome.debugger.sendCommand(target, "Runtime.enable");
    await chrome.debugger.sendCommand(target, "Log.enable");
    // Suivi réseau dès l'attachement : wait_network_idle voit aussi les requêtes lancées avant son appel.
    await chrome.debugger.sendCommand(target, "Network.enable");
    networkLog(tabId).epoch++;
    try {
        if (resumed) {
            await chrome.debugger.sendCommand(target, "Target.setAutoAttach", {
                autoAttach: false, waitForDebuggerOnStart: false, flatten: true
            });
            childSessions.delete(tabId);
        }
        await chrome.debugger.sendCommand(target, "Target.setAutoAttach", {
            autoAttach: true, waitForDebuggerOnStart: false, flatten: true
        });
        crossOriginSupport.set(tabId, true);
    } catch (error) {
        crossOriginSupport.set(tabId, `Target.setAutoAttach refused: ${error.message || error}`);
    }
}

function inFlightRequests(tabId) {
    let open = tabInFlightRequests.get(tabId);
    if (!open) {
        open = new Map();
        tabInFlightRequests.set(tabId, open);
    }
    return open;
}

function noteRequestActivity(source, params) {
    const open = tabInFlightRequests.get(source.tabId)?.get(networkKey(source, params?.requestId));
    if (open) open.activity = Date.now();
}

function resetNetworkTracking(tabId) {
    tabInFlightRequests.set(tabId, new Map());
}

function clearDebuggerIdleTimer(tabId) {
    const timer = debuggerIdleTimers.get(tabId);
    if (timer !== undefined) clearTimeout(timer);
    debuggerIdleTimers.delete(tabId);
}

/**
 * (Ré)arme le détachement du débogueur après DEBUGGER_IDLE_MS sans utilisation.
 */
function scheduleDebuggerDetach(tabId) {
    clearDebuggerIdleTimer(tabId);
    debuggerIdleTimers.set(tabId, setTimeout(() => detachIdleDebugger(tabId), DEBUGGER_IDLE_MS));
}

async function detachIdleDebugger(tabId) {
    debuggerIdleTimers.delete(tabId);
    if (!attachedDebuggers.has(tabId)) return;
    // Jamais pendant une commande sur CET onglet, un téléversement, une boîte de dialogue à laquelle l'agent doit
    // répondre, ni pendant l'enregistrement réseau demandé (borné à NETWORK_RECORD_MAX_S).
    if (tabInUse(tabId)) {
        scheduleDebuggerDetach(tabId);
        return;
    }
    networkRecording.delete(tabId);
    await detachDebugger(tabId);
}

async function detachDebugger(tabId) {
    clearDebuggerIdleTimer(tabId);
    attachedDebuggers.delete(tabId);
    tabInFlightRequests.delete(tabId);
    forgetTabFrames(tabId);
    // detach() volontaire : onDetach n'est pas émis, l'émulation du focus tombe avec la session, et Chrome ferme la boîte
    // de dialogue ouverte (gardée en mémoire, elle bloquait l'onglet pour toujours).
    forgetFocusEmulation(tabId);
    pendingDialogs.delete(tabId);
    try {
        if (chrome.debugger?.detach) await chrome.debugger.detach({ tabId });
    } catch (error) {
        // Onglet déjà fermé : le débogueur est parti avec lui, rien d'anormal (281 lignes de journal en une semaine).
        if (/No tab with (given )?id/i.test(String(error?.message || error))) return;
        swallowed("debugger detach", error);
    }
}

/**
 * Pilote d'un onglet tel que vu par le client qui demande (jamais l'identifiant d'un autre) : agent, à moi ou non, et
 * état : "mine", "orphan" (orphelin de mon agent, à reprendre), "other" (autre agent ou session vivante), "user".
 */
function publicOwner(tabId, client) {
    const owner = tabOwners.get(tabId);
    if (!owner) return { owner: null, mine: false, state: "user" };
    const mine = ownedBy(owner, client);
    const state = mine ? "mine" : (orphanFor(owner, client) ? "orphan" : "other");
    return { owner: ownerLabel(owner), mine, adopted: !!owner.adopted, state };
}

/**
 * Domaine seul d'une adresse (https://mail.google.com), jamais son chemin ni ses paramètres : jetons, identifiants de
 * document ou de session restent dans l'onglet. Adresse sans origine (file:, data:, about:) : son schéma seul.
 */
function tabOrigin(url) {
    if (typeof url !== "string" || !url) return null;
    try {
        const parsed = new URL(url);
        if (parsed.origin && parsed.origin !== "null") return parsed.origin;
        return parsed.host ? `${parsed.protocol}//${parsed.host}` : parsed.protocol;
    } catch (_) {
        return null;
    }
}

/**
 * Onglet tel que le client qui demande a le droit de le voir. Ses onglets (ouverts ou adoptés par lui) : titre et URL
 * complets. Ceux de Julien et des autres agents (sessions orphelines comprises) : domaine seul, titre masqué
 * (redacted) ; leur tab_id et leur domaine suffisent pour les désigner (browser_adopt_tab à la demande de Julien).
 */
function publicTab(t, client) {
    const who = publicOwner(t.id, client);
    const base = {
        id: t.id,
        index: t.index,
        windowId: t.windowId,
        active: t.active,
        pinned: t.pinned,
        groupId: t.groupId !== undefined ? t.groupId : -1
    };
    if (who.mine) return { ...base, title: t.title, url: t.url || t.pendingUrl, favIconUrl: t.favIconUrl, ...who };
    return { ...base, title: null, url: tabOrigin(t.url || t.pendingUrl), redacted: true, ...who };
}

async function listTabs(params = {}, client = null) {
    const tabs = await chrome.tabs.query({});
    return { data: tabs.map(t => publicTab(t, client)) };
}

async function getActiveTab(client = null) {
    // Lecture seule : l'onglet actif de Julien ne devient jamais l'onglet de l'agent par ce biais (domaine seul).
    let [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    if (!tab) [tab] = await chrome.tabs.query({ active: true });
    return { data: tab ? publicTab(tab, client) : null };
}

/**
 * Onglet visé par une commande de page : tab_id explicite OBLIGATOIRE, et onglet du client qui la demande
 * (authorizeCommand). Trois agents partagent ce Chrome : aucun repli sur un « dernier onglet » ni sur l'onglet actif.
 */
const MISSING_TAB_MESSAGE = "No tab given: pass tab_id or open a tab with new_tab (browser_new_tab, " +
    "which returns its id); never a fallback to the user's active tab or to another agent's tab.";

// Adresses qu'un agent peut ouvrir ou visiter : jamais un fichier local (file://), une page interne de Chrome ou un
// script (javascript:), qui donneraient accès aux secrets du poste ou aux réglages du navigateur.
const NAVIGABLE_URL = /^(https?:\/\/|data:|about:blank$)/i;

function checkNavigableUrl(url) {
    const text = String(url || "").trim();
    if (!NAVIGABLE_URL.test(text)) {
        throw new Error(`URL refused: ${text.slice(0, 80)} (http, https, data: or about:blank only; never file://, chrome://, javascript:).`);
    }
    return text;
}

async function resolveTargetTab(params = {}) {
    const id = requestedTabId(params);
    if (id === null) {
        const given = params.tabId ?? params.tab_id;
        if (given !== undefined && given !== null && given !== "") throw new Error(`Invalid tab_id: ${given}`);
        throw new Error(MISSING_TAB_MESSAGE);
    }
    try {
        await chrome.tabs.get(id);
    } catch (_) {
        throw new Error(`Target tab ${id} no longer exists`);
    }
    return id;
}

// -----------------------------------------------------------------------------
// Indicateur « agent au travail » : le logo NexusBrowser de la barre d'outils tourne sur lui-même (axe vertical)
// tant qu'un agent travaille, le logo seul (ni pastille ni point : Julien, 22/10 et 03/11). Rien n'est dessiné dans les pages : ni l'onglet que l'utilisateur
// regarde ni celui de l'agent ne reçoivent d'élément (une page le verrait). Retiré après un court délai sans commande.
// -----------------------------------------------------------------------------
const BUSY_LINGER_MS = 1618;
const BUSY_SPIN_FRAMES = 32;  // un tour en BUSY_LINGER_MS, environ 20 images par seconde
const BUSY_FLASH_FRAMES = 8;  // éclat du logo au démarrage, avant le premier tour (Julien, 04/11)
const busyAgents = new Map();  // agent → commandes en cours
let busyHideTimer = null;
let busySpinTimer = null;
let busySpinFrame = 0;
let busyFrames = null;  // [{16, 24, 32: ImageData}] : l'éclat puis un tour, calculées une fois

function busyStart(agent) {
    busyAgents.set(agent, (busyAgents.get(agent) || 0) + 1);
    if (busyHideTimer) { clearTimeout(busyHideTimer); busyHideTimer = null; }
    refreshBusyIndicator();
}

function busyEnd(agent) {
    const left = (busyAgents.get(agent) || 1) - 1;
    if (left > 0) busyAgents.set(agent, left);
    else busyAgents.delete(agent);
    if (busyAgents.size || busyHideTimer) return;
    busyHideTimer = setTimeout(() => { busyHideTimer = null; refreshBusyIndicator(); }, BUSY_LINGER_MS);
}

/** Images du logo vu de face puis de biais (rotation sur l'axe vertical), pour l'icône de la barre d'outils. */
async function spinFrames() {
    if (busyFrames) return busyFrames;
    if (typeof OffscreenCanvas === "undefined" || typeof createImageBitmap === "undefined") return (busyFrames = []);
    try {
        // Chaque taille part de l'icône fixe de la barre de la même taille (cerclage fin, logo agrandi) : la pièce
        // qui tourne garde exactement la taille de l'icône au repos. L'icône 48 est le médaillon complet, plus petit
        // une fois réduit. Découpée au cercle : rien ne dépasse du rond quand la pièce tourne.
        const sources = {};
        for (const size of [16, 24, 32]) {
            const icon = await createImageBitmap(await (await fetch(chrome.runtime.getURL(`icons/icon${size}.png`))).blob());
            const disc = new OffscreenCanvas(icon.width, icon.height);
            const discCtx = disc.getContext("2d");
            discCtx.beginPath();
            discCtx.arc(icon.width / 2, icon.height / 2, icon.width / 2, 0, 2 * Math.PI);
            discCtx.clip();
            discCtx.drawImage(icon, 0, 0);
            sources[size] = disc;
        }
        const frames = [];
        for (let i = 0; i < BUSY_FLASH_FRAMES; i++) {
            // Éclat : le logo de face s'illumine puis revient, sans rien dessiner autour (logo seul).
            const glow = Math.sin((Math.PI * (i + 1)) / (BUSY_FLASH_FRAMES + 1)) * 0.55;
            const frame = {};
            for (const size of [16, 24, 32]) {
                const canvas = new OffscreenCanvas(size, size);
                const ctx = canvas.getContext("2d");
                ctx.imageSmoothingQuality = "high";
                ctx.drawImage(sources[size], 0, 0, size, size);
                ctx.globalCompositeOperation = "source-atop";
                ctx.fillStyle = `rgba(255, 255, 255, ${glow.toFixed(3)})`;
                ctx.fillRect(0, 0, size, size);
                frame[size] = ctx.getImageData(0, 0, size, size);
            }
            frames.push(frame);
        }
        for (let i = 0; i < BUSY_SPIN_FRAMES; i++) {
            const angle = (2 * Math.PI * i) / BUSY_SPIN_FRAMES;
            const turn = Math.cos(angle);  // 1 de face, 0 de profil, négatif : revers
            const scale = Math.max(0.06, Math.abs(turn));
            const frame = {};
            for (const size of [16, 24, 32]) {
                const canvas = new OffscreenCanvas(size, size);
                const ctx = canvas.getContext("2d");
                ctx.imageSmoothingQuality = "high";
                const width = size * scale;
                const left = (size - width) / 2;
                ctx.save();
                if (turn < 0) { ctx.translate(size, 0); ctx.scale(-1, 1); }  // revers : la face vue en miroir
                ctx.drawImage(sources[size], turn < 0 ? size - left - width : left, 0, width, size);
                ctx.restore();
                // Relief : la pièce s'assombrit en tournant vers son profil (aucun halo ni couleur ajoutée).
                ctx.globalCompositeOperation = "source-atop";
                ctx.fillStyle = `rgba(0, 0, 0, ${(0.45 * (1 - scale)).toFixed(3)})`;
                ctx.fillRect(0, 0, size, size);
                frame[size] = ctx.getImageData(0, 0, size, size);
            }
            frames.push(frame);
        }
        busyFrames = frames;
    } catch (_) {
        busyFrames = [];
    }
    return busyFrames;
}

async function startBusySpin() {
    if (busySpinTimer) return;
    busySpinTimer = setInterval(() => {}, 1000);  // réservé tout de suite : un second appel ne double pas l'animation
    const frames = await spinFrames();
    clearInterval(busySpinTimer);
    busySpinTimer = null;
    if (!busyAgents.size || !frames.length || !chrome.action?.setIcon) return;
    busySpinTimer = setInterval(() => {
        // L'éclat ne passe qu'une fois ; ensuite les tours s'enchaînent.
        busySpinFrame = busySpinFrame + 1 < frames.length ? busySpinFrame + 1 : Math.min(BUSY_FLASH_FRAMES, frames.length - 1);
        try { chrome.action.setIcon({ imageData: frames[busySpinFrame] })?.catch?.(() => {}); } catch (error) { swallowed("busy icon frame", error); }
    }, Math.round(BUSY_LINGER_MS / BUSY_SPIN_FRAMES));
}

function stopBusySpin() {
    if (busySpinTimer) { clearInterval(busySpinTimer); busySpinTimer = null; }
    busySpinFrame = 0;
    try {
        const icons = chrome.runtime?.getManifest?.()?.action?.default_icon;
        if (icons) chrome.action?.setIcon?.({ path: icons })?.catch?.(() => {});
    } catch (error) { swallowed("busy icon reset", error); }
}

async function refreshBusyIndicator() {
    if (typeof chrome === "undefined") return;
    const on = busyAgents.size > 0;
    try { chrome.action?.setBadgeText?.({ text: "" }); } catch (error) { swallowed("badge reset", error); }  // ancien point bleu d'une version précédente
    if (on) await startBusySpin();
    else stopBusySpin();
}

async function groupTabs(params = {}) {
    if (!chrome.tabGroups || !chrome.tabs?.group) {
        return { data: { warning: "Tab groups API is not supported in this browser context", tabIds: [] } };
    }

    let tabIds = [];
    if (Array.isArray(params.tabIds) && params.tabIds.length > 0) {
        tabIds = params.tabIds.map(id => parseInt(id, 10)).filter(id => !isNaN(id));
    } else {
        tabIds = [await resolveTargetTab(params)];
    }

    if (tabIds.length === 0) {
        throw new Error("No valid tabId specified or found to group");
    }

    const title = params.title || "Nexus";
    const color = params.color || "purple";
    const collapsed = Boolean(params.collapsed);

    let windowId = null;
    try {
        const firstTab = await chrome.tabs.get(tabIds[0]);
        windowId = firstTab?.windowId;
    } catch (error) { swallowed("window of the first grouped tab", error); }

    let groupId = null;
    if (windowId && chrome.tabGroups.query) {
        try {
            const existingGroups = await chrome.tabGroups.query({ windowId });
            const existing = existingGroups.find(g => g.title === title);
            if (existing) {
                groupId = existing.id;
            }
        } catch (error) { swallowed("existing tab groups", error); }
    }

    if (groupId !== null) {
        groupId = await chrome.tabs.group({ tabIds: /** @type {[number, ...number[]]} */ (tabIds), groupId });
    } else {
        // Sans fenêtre donnée, Chrome crée le groupe dans la fenêtre courante et y emmène l'onglet.
        groupId = await chrome.tabs.group({ tabIds: /** @type {[number, ...number[]]} */ (tabIds), ...(windowId ? { createProperties: { windowId } } : {}) });
    }

    // Onglet de l'utilisateur que l'agent vient de déplacer : seul celui-là est remis à sa place quand il est rendu.
    const moved = tabIds.map(id => tabOwners.get(id)).filter(owner => owner?.adopted && owner.restore);
    for (const owner of moved) owner.restore.agentGroupId = groupId;
    if (moved.length) await saveExtensionState();

    // Titre, couleur et repli ne sont annoncés que s'ils ont vraiment été appliqués (relus dans la réponse de Chrome).
    let updateError = chrome.tabGroups.update ? null : "chrome.tabGroups.update unavailable";
    let updatedGroup = null;
    if (!updateError) {
        try {
            updatedGroup = await chrome.tabGroups.update(groupId, { title, color, collapsed });
        } catch (error) {
            updateError = error?.message || String(error);
        }
    }
    if (!updatedGroup) {
        return {
            data: {
                groupId,
                tabIds,
                updated: false,
                warning: `Tabs grouped, but title, color and collapse not applied (${updateError || "no response from Chrome"}).`
            }
        };
    }
    return {
        data: {
            groupId: updatedGroup.id ?? groupId,
            title: updatedGroup.title,
            color: updatedGroup.color,
            collapsed: updatedGroup.collapsed,
            updated: true,
            tabIds
        }
    };
}

async function selectTab(params) {
    const tabId = await resolveTargetTab(params);
    const tab = await chrome.tabs.update(tabId, { active: true });
    if (params?.focusWindow && tab?.windowId && chrome.windows?.update) {
        await chrome.windows.update(tab.windowId, { focused: true });
    }
    return { data: { success: true, tab } };
}

// Chrome refuse tout nouvel onglet du profil tant qu'un bouton de la souris tient un onglet, dans n'importe quelle fenêtre
// (« Tabs cannot be edited right now ») : le geste de l'utilisateur est attendu, dans la limite du délai du pont (20 s).
const TAB_STRIP_LOCKED = /tabs cannot be edited/i;
const OPEN_LOCKED_MS = 8000;
const OPEN_RETRY_MS = 150;
const OPEN_ROUNDS = 3;  // autre refus : la liste des fenêtres est relue (fenêtre fermée entre-temps), sans insister

/**
 * Fenêtres NORMALES où ouvrir un onglet, la dernière utilisée d'abord. Sans windowId, Chrome vise la dernière fenêtre
 * active : si c'est une fenêtre d'application (PWA, Codex LB), il ne peut pas y ajouter d'onglet et ouvre une nouvelle
 * fenêtre qui prend le premier plan à Julien. Liste vide : aucune fenêtre normale. undefined : au choix de Chrome.
 */
async function normalWindowIds() {
    if (!chrome.windows?.getLastFocused) return [undefined];
    const ids = [];
    try {
        const win = await chrome.windows.getLastFocused({ windowTypes: ["normal"] });
        if (win?.id !== undefined && win.type === "normal") ids.push(win.id);
    } catch (_) {
        // aucune fenêtre normale
    }
    if (chrome.windows.getAll) {
        for (const win of await chrome.windows.getAll({ windowTypes: ["normal"] })) {
            if (win.type === "normal" && !ids.includes(win.id)) ids.push(win.id);
        }
    }
    return ids;
}

/**
 * Onglet ouvert dans une fenêtre normale existante, malgré un refus passager de Chrome ; tab null : il n'en existe aucune,
 * seul cas où une fenêtre est créée. refused : ce que Chrome a refusé avant, dit dans la réponse et les journaux.
 */
async function openInNormalWindow(url, active) {
    const started = Date.now();
    let refusals = 0;
    let lastError = null;
    const refused = () => refusals ? `${lastError?.message || lastError} (${refusals} refusal${refusals > 1 ? "s" : ""}, ${Date.now() - started} ms)` : null;
    let rounds = 0;  // sans les attentes d'un geste de l'utilisateur
    let seenNone = false;
    for (;;) {
        const ids = await normalWindowIds();
        if (!ids.length) {
            // Relu une fois : Chrome qui démarre peut répondre avant que sa première fenêtre soit connue.
            if (seenNone) return { tab: null, refused: refused() };
            seenNone = true;
            await sleepMs(OPEN_RETRY_MS);
            continue;
        }
        let locked = false;
        for (const windowId of ids) {
            try {
                const tab = await chrome.tabs.create(windowId === undefined ? { url, active } : { url, active, windowId });
                return { tab, refused: refused() };
            } catch (error) {
                refusals++;
                lastError = error;
                swallowed("new tab refused by Chrome", error);
                locked = TAB_STRIP_LOCKED.test(String(error?.message || error));
                if (locked) break;  // vaut pour toutes les fenêtres du profil
            }
        }
        if (!locked) rounds++;
        if (Date.now() - started >= OPEN_LOCKED_MS || rounds >= OPEN_ROUNDS) {
            throw new Error(`Chrome refused the new tab, nothing was done: ${refused()}. ` +
                (locked ? "The user is holding a tab with the mouse: try again in a moment." : "No window was opened instead."));
        }
        await sleepMs(OPEN_RETRY_MS);
    }
}

/**
 * Fenêtre normale créée parce qu'il n'y en a aucune. Derrière, elle est réduite ensuite : Chrome l'affiche malgré
 * state "minimized" à la création (mesuré le 29/12 : état « normal »), et sans focused: false il lui donne même le focus.
 */
async function createNormalWindow(url, active) {
    const win = await chrome.windows.create(active ? { url, focused: true, type: "normal" } : { url, focused: false, state: "minimized", type: "normal" });
    if (!active && Number.isInteger(win?.id) && win.state !== "minimized" && chrome.windows.update) {
        try { await chrome.windows.update(win.id, { state: "minimized" }); } catch (error) { swallowed("new window kept minimized", error); }
    }
    return win;
}

/**
 * Onglet d'une fenêtre que l'on vient de créer : celui que Chrome renvoie, sinon relu par chrome.tabs.query. Jamais
 * l'identifiant de la FENÊTRE (il désignerait un autre onglet, peut-être celui de Julien).
 */
async function tabOfNewWindow(win) {
    let tab = win?.tabs?.[0] || null;
    if (!tab && Number.isInteger(win?.id) && chrome.tabs?.query) {
        try { [tab] = await chrome.tabs.query({ windowId: win.id }); } catch (error) { swallowed("first tab of a new window", error); }
    }
    if (!tab || !Number.isInteger(tab.id)) {
        throw new Error(`Window ${win?.id ?? "?"} created, but its tab was not found: no tab assigned to the agent.`);
    }
    return tab;
}

/** Sélecteur de compte d'une adresse Google et semblables (/u/1/, authuser=1) : "0" par défaut. */
function accountSelector(parsed) {
    const inPath = /\/u\/(\d+)(?:\/|$)/.exec(parsed.pathname);
    return inPath ? inPath[1] : (parsed.searchParams.get("authuser") || "0");
}

/**
 * Onglet de l'utilisateur déjà ouvert sur le site demandé (même origine, même compte), libre de tout agent ou proposé par
 * une autre IA qui a fini son tour (freelyOfferedTo ; seulement à défaut d'un onglet libre) : celui où
 * il vient de se connecter quand l'agent le lui a demandé. Le plus récemment utilisé ; null s'il n'y en a pas.
 */
/**
 * Onglet dans lequel Julien travaille en ce moment : l'onglet affiché de la fenêtre Chrome qui a le focus clavier. Il
 * le garde ; s'il écrit à l'IA (Chrome sans le focus, même côte à côte), son onglet est libre et repris.
 */
async function userBusyTabs() {
    try {
        const win = await chrome.windows?.getLastFocused?.();
        if (!win?.focused) return new Set();
        const shown = await chrome.tabs.query({ active: true, windowId: win.id });
        return new Set(shown.map(tab => tab.id));
    } catch (error) { swallowed("focused tab", error); return new Set(); }
}

async function userTabForSite(url, client) {
    let wanted;
    try { wanted = new URL(url); } catch (_) { return null; }
    if (wanted.protocol !== "https:" && wanted.protocol !== "http:") return null;
    let tabs = [];
    try { tabs = await chrome.tabs.query({}); } catch (error) { swallowed("tabs for reuse", error); return null; }
    const candidates = tabs.filter(tab => {
        if (!Number.isInteger(tab.id) || (tabOwners.has(tab.id) && !freelyOfferedTo(tab.id, tabOwners.get(tab.id), client)) || tab.incognito || isProtectedUrl(tab.url)) return false;
        try {
            const seen = new URL(tab.url || tab.pendingUrl || "");
            return seen.origin === wanted.origin && accountSelector(seen) === accountSelector(wanted);
        } catch (_) { return false; }
    });
    const busy = await userBusyTabs();
    const free = candidates.filter(tab => !busy.has(tab.id));
    free.sort((a, b) => Number(tabOwners.has(a.id)) - Number(tabOwners.has(b.id)) || (b.lastAccessed || 0) - (a.lastAccessed || 0));
    return { tabs: free, busy: candidates.length > free.length };
}

const NO_NORMAL_WINDOW = "no normal Chrome window was open";
let windowCreation = Promise.resolve();

/**
 * Onglet dans une fenêtre existante (tab), sinon dans une fenêtre créée (createdTab). Une création à la fois, après une
 * nouvelle recherche : deux agents qui ouvrent un onglet ensemble sans fenêtre n'en créent qu'une.
 */
async function openTabOrWindow(url, active) {
    const found = await openInNormalWindow(url, active);
    if (found.tab) return { ...found, createdTab: null };
    const turn = windowCreation.then(async () => {
        const again = await openInNormalWindow(url, active);
        if (again.tab) return { ...again, createdTab: null };
        swallowed("window created for a new tab", NO_NORMAL_WINDOW);
        return { tab: null, refused: found.refused || again.refused, createdTab: await tabOfNewWindow(await createNormalWindow(url, active)) };
    });
    windowCreation = turn.then(() => {}, () => {});
    return await turn;
}

async function createTab(params, client = null) {
    const url = checkNavigableUrl(params.url || "about:blank");
    // Site déjà ouvert par l'utilisateur (il s'y est connecté à la demande de l'agent) : son onglet est repris tel quel,
    // à sa place et en arrière-plan, au lieu d'un nouvel onglet que le site traite en visiteur inconnu (connexion à
    // refaire, contrôle anti-robot). reuse=false : toujours un nouvel onglet.
    let userBusy = false;
    if (params.reuse !== false && validClient(client)) {
        const found = await userTabForSite(url, client);
        userBusy = Boolean(found?.busy && !found.tabs.length);
        for (const mine of found?.tabs || []) {
            const offered = tabOwners.get(mine.id) || null;
            if (offered && !freelyOfferedTo(mine.id, offered, client)) continue;
            // Proposé par une autre IA : sa place d'origine, chez Julien, reste celle où le remettre.
            const restore = offered ? offered.restore : Number.isInteger(mine.index)
                ? { windowId: mine.windowId, index: mine.index, groupId: Number.isInteger(mine.groupId) ? mine.groupId : -1 } : null;
            // Pris par un autre agent pendant la recherche : le suivant, sinon un nouvel onglet.
            if (await rememberTabOwner(mine.id, client, "adopted", restore ? { restore } : {}, offered) === null) continue;
            return { data: { ...newTabFields({ ...mine, url: maskUrl(mine.url || "") }), adopted: true, reused_user_tab: true,
                owner: client.agent, note: "The user's own tab on this site was taken over as it is (their session, the page " +
                "they left it on); it stays where it is. browser_navigate moves it if needed; browser_close_tab hands it back " +
                "without closing it. reuse=False is only for a tab that must keep its page." } };
        }
    }
    let active = false;
    if (params.active === true) {
        active = true;
    } else if (params.background === false) {
        active = true;
    }

    // Une boîte ouverte par la page pendant l'ouverture est dite, comme pour navigate.
    const opened = (tab, extra) => {
        const dialog = pendingDialogs.get(tab.id);
        if (!dialog && debuggerAttaching.has(tab.id)) extra.note = "The page has not answered yet: it may still be loading, be kept busy by a script, or show a " +
            "dialog opened before the tab could be watched. Read it again in a moment; if it stays silent, browser_navigate to the same address shows such a dialog.";
        return { data: { ...newTabFields(tab, url), ...extra, owner: client?.agent || null, ...(dialog ? dialogInterruption(dialog) : {}) } };
    };
    const { tab, refused, createdTab } = await openTabOrWindow(url, active);
    const refusedNote = refused ? { openRefused: refused } : {};
    if (createdTab) {
        await ownOrClose(createdTab.id, client);
        await renderOpenedTab(createdTab.id, active ? null : url);
        return opened(createdTab, { windowCreated: true, windowReason: NO_NORMAL_WINDOW, ...refusedNote });
    }
    await ownOrClose(tab.id, client);
    await renderOpenedTab(tab.id, active ? null : url);
    let assignedGroupId = tab.groupId !== undefined ? tab.groupId : -1;

    const groupParam = params.group !== undefined ? params.group : "Nexus";
    if (groupParam && chrome.tabGroups && chrome.tabs?.group) {
        try {
            const groupTitle = typeof groupParam === "string" ? groupParam : "Nexus";
            const grpRes = await groupTabs({
                tabIds: [tab.id],
                title: groupTitle,
                color: params.groupColor || "purple",
                collapsed: Boolean(params.collapsed)
            });
            if (grpRes?.data?.groupId) {
                assignedGroupId = grpRes.data.groupId;
            }
        } catch (grpErr) {
            console.log("[NexusBrowser] Auto-group notice:", grpErr.message);
        }
    }

    const busyNote = userBusy ? { note: "The user is working in their own tab on this site (the tab shown in the Chrome window " +
        "they are using): it was left to them and this new tab opened instead. If the site asks to sign in here, ask the user." } : {};
    return opened(tab, { groupId: assignedGroupId, ...busyNote, ...refusedNote });
}

/**
 * Ce qu'un agent fait de l'onglet qu'il vient d'ouvrir (son id surtout) : pas l'objet Tab entier de Chrome, dont les
 * champs audible, autoDiscardable, frozen, mutedInfo, lastAccessed, splitViewId... coûtaient une centaine de tokens à
 * chaque ouverture (banc du 13/12).
 */
function newTabFields(tab, asked = null) {
    const out = {};
    for (const key of ["id", "url", "pendingUrl", "title", "status", "active", "groupId"]) {
        if (tab && tab[key] !== undefined && tab[key] !== "") out[key] = tab[key];
    }
    // L'adresse que l'agent vient de demander et l'arrière-plan, sa règle : rien d'appris (banc du 23/12).
    if (out.pendingUrl && out.pendingUrl === asked) delete out.pendingUrl;
    if (out.active === false) delete out.active;
    return out;
}

/**
 * Onglet ouvert pour l'agent mais dont l'attribution n'a pas pu être enregistrée : refermé, jamais laissé à l'abandon
 * (même correctif que chrome-devtools-mcp 1.12 pour new_page).
 */
async function ownOrClose(tabId, client) {
    try {
        await rememberTabOwner(tabId, client);
    } catch (error) {
        const reason = error?.message || error;
        try {
            await chrome.tabs.remove(tabId);
        } catch (closeError) {
            // Fermeture impossible : la propriété en mémoire reste, l'onglet n'est jamais laissé sans maître ni dit fermé.
            throw new Error(`Tab ${tabId} opened but not assigned to the agent (${reason}), and it could not be closed (${closeError?.message || closeError}): close it with browser_close_tab(${tabId}).`);
        }
        tabOwners.delete(tabId);
        throw new Error(`Tab ${tabId} opened but not assigned to the agent (${reason}): closed.`);
    }
}

/**
 * Onglet de l'utilisateur confié à l'agent qui le demande : refusé par défaut, seulement avec userAsked=true (il l'a
 * demandé explicitement), jamais l'onglet d'un autre agent. Marqué « (adopted) » dans l'état des onglets.
 */
async function adoptTab(params = {}, client = null) {
    const tabId = await resolveTargetTab(params);
    const owner = tabOwners.get(tabId);
    if (ownedBy(owner, client)) return { data: { tabId, adopted: !!owner.adopted, already: true, owner: owner.agent } };
    if (orphanFor(owner, client)) {
        const reclaimed = await reclaimOrphan(tabId, owner, client);
        return reclaimed ? { data: reclaimed } : await adoptTab(params, client);
    }
    // 1 : cette adoption, elle-même une commande sur l'onglet.
    if (owner && !offeredTo(tabId, owner, client, 1)) return { error: foreignTabMessage(tabId, owner, client) };
    if (params.userAsked !== true) {
        return { error: `Adoption of tab ${tabId} refused by default: it is the user's tab. Only if the user explicitly asked for it, retry with user_asked=True.` };
    }
    let tab = null;
    try { tab = await chrome.tabs.get(tabId); } catch (error) { swallowed("tab to adopt", error); }
    if (tab && isProtectedUrl(tab.url)) return { error: `Tab ${tabId} is protected (${tab.url}): never handed to an agent.` };
    // Place d'origine gardée (fenêtre, position, groupe) : l'onglet rejoint le groupe de l'agent, comme ceux qu'il ouvre,
    // et release_tab le remet où Julien l'avait.
    const restore = owner ? owner.restore : tab && Number.isInteger(tab.index)
        ? { windowId: tab.windowId, index: tab.index, groupId: Number.isInteger(tab.groupId) ? tab.groupId : -1 } : null;
    // Pris par un autre agent pendant la lecture de l'onglet : jugé de nouveau avec son propriétaire du moment.
    if (await rememberTabOwner(tabId, client, "adopted", restore ? { restore } : {}, owner || null) === null) return await adoptTab(params, client);
    let groupId = null;
    if (params.group && chrome.tabGroups && chrome.tabs?.group) {
        try { groupId = (await groupTabs({ tabIds: [tabId], title: String(params.group), color: "purple" }))?.data?.groupId ?? null; }
        catch (error) { console.log("[NexusBrowser] Adopted tab not grouped:", error?.message || error); }
    }
    return { data: { tabId, adopted: true, owner: client.agent, title: tab?.title || "", url: maskUrl(tab?.url || ""), groupId } };
}

/**
 * Onglet adopté rendu à Julien : de retour dans son groupe d'origine (ou hors groupe) et à sa position, si possible. Sorti
 * entre-temps du groupe où l'agent l'avait mis, ou passé dans une autre fenêtre, il a été rangé par Julien : laissé là.
 * Vrai seulement si Chrome le montre revenu dans son groupe d'origine (ou hors groupe).
 */
async function restoreAdoptedPlace(tabId, restore) {
    let tab;
    try { tab = await chrome.tabs.get(tabId); } catch (_) { return false; }
    if (tab.groupId !== restore.agentGroupId || tab.windowId !== restore.windowId) return false;
    let groupId = restore.groupId;
    if (groupId >= 0) {
        try { await chrome.tabs.group({ tabIds: [tabId], groupId }); }
        catch (_) { groupId = -1; }  // groupe disparu
    }
    if (groupId < 0) await chrome.tabs.ungroup(tabId);
    // Son groupe a pu passer dans une autre fenêtre, et l'onglet l'y suivre : sa position d'avant n'y veut rien dire.
    // Dans un autre groupe que celui où il vient d'être remis : Julien l'a rangé entre-temps, laissé là.
    tab = await chrome.tabs.get(tabId);
    if (tab.windowId === restore.windowId && tab.groupId === groupId) {
        await chrome.tabs.move(tabId, { index: restore.index });
        tab = await chrome.tabs.get(tabId);
    }
    return tab.groupId === restore.groupId;
}

/**
 * Onglet orphelin (session morte du même agent) repris par ce client : sans userAsked, il était déjà à l'agent.
 * Un onglet de Julien adopté par l'ancienne session le reste (« adopté », rendu à Julien par release_tab).
 * null : une autre session l'a repris entre-temps.
 */
async function reclaimOrphan(tabId, owner, client) {
    const taken = await rememberTabOwner(tabId, client, owner.adopted ? "adopted" : "created", owner.restore ? { restore: owner.restore } : {}, owner);
    if (taken === null) return null;
    return { tabId, reclaimed: true, adopted: !!owner.adopted, owner: client.agent };
}

/**
 * Battement d'une session (serveur MCP) : son signe de vie est déjà noté par handleCommand. reclaim=true (premier
 * battement après démarrage) : si cette session ne possède encore aucun onglet, elle reprend les orphelins de son
 * agent. Jamais ceux d'un autre agent ni d'une session vivante.
 * idleTabs, endedTabs : onglets d'une conversation dont le tour, ou la session, vient de finir (offerTabs).
 */
async function heartbeat(params = {}, client = null) {
    const reclaimed = [];
    if (validClient(client)) await offerTabs(client, params.idleTabs, params.endedTabs);
    if (params.reclaim === true && validClient(client)) {
        const owners = [...tabOwners.entries()];
        if (!owners.some(([, owner]) => ownedBy(owner, client))) {
            for (const [tabId, owner] of owners) {
                if (orphanFor(owner, client) && await reclaimOrphan(tabId, owner, client)) reclaimed.push(tabId);
            }
        }
    }
    return { data: { alive: true, sessionDeadAfterS: Math.round(SESSION_DEAD_MS / 1000), reclaimed } };
}

/** Onglet de Julien laissé comme avant l'agent : débogueur détaché, remis à sa place s'il en avait été déplacé. */
async function putBack(tabId, owner) {
    networkRecording.delete(tabId);
    await detachDebugger(tabId);
    // Jamais déplacé par l'agent (repris par browser_new_tab, ou adopté sans groupe) : rien à remettre, rien à en dire.
    const moved = owner?.adopted && Number.isInteger(owner.restore?.agentGroupId);
    let restored = false;
    if (moved) {
        try { restored = await restoreAdoptedPlace(tabId, owner.restore); }
        catch (error) { console.log("[NexusBrowser] Released tab not put back:", error?.message || error); }
    }
    return moved ? { restored } : {};
}

/** L'agent rend son onglet à Julien sans le fermer : propriété retirée, débogueur détaché. */
async function releaseTab(params = {}) {
    const tabId = requestedTabId(params);
    const placed = await putBack(tabId, tabOwners.get(tabId));
    await forgetTabOwner(tabId);
    return { data: { tabId, released: true, ...placed } };
}

async function closeTab(params = {}) {
    const tabId = await resolveTargetTab(params);
    // Onglet de l'utilisateur (adopté, ou repris par browser_new_tab) : rendu, jamais fermé.
    if (tabOwners.get(tabId)?.adopted) {
        const released = await releaseTab(params);
        if (released?.data) return { data: { ...released.data, success: true, closedTabId: null, handed_back: true } };
        return released;
    }
    // Une boîte ouverte (ou le beforeunload qu'ouvre la fermeture) bloque chrome.tabs.remove jusqu'au délai du pont
    // (20 s, vu sur x.com le 03/11) : signalée aussitôt, sans l'accepter.
    const open = pendingDialogs.get(tabId);
    if (open) throw new Error(`${describeDialog(open)}. Answer it first with handle_dialog (browser_handle_dialog), then close the tab.`);
    // Débogueur attaché d'abord, comme pour navigate : le beforeunload de la page est vu.
    await tryDebugger(tabId, "debugger before closing a tab");
    const watch = waitForDialog(tabId);
    const removal = chrome.tabs.remove(tabId);
    try {
        /** @type {{ dialog?: any }} */
        const outcome = await Promise.race([removal.then(() => ({})), watch.promise.then(dialog => ({ dialog }))]);
        if (outcome.dialog) {
            removal.catch(() => {});
            return { data: { success: false, closedTabId: null, ...dialogInterruption(outcome.dialog) } };
        }
    } finally {
        watch.cancel();
    }
    await forgetTabOwner(tabId);
    return { data: { success: true, closedTabId: tabId } };
}

async function navigateTab(params) {
    if (params.history === "back" || params.history === "forward") {
        // Précédent / suivant de l'historique de SON onglet : seulement des pages que l'onglet a déjà ouvertes.
        const tabId = await resolveTargetTab(params);
        resetNetworkTracking(tabId);
        // Historique lu par CDP, pas chrome.tabs.goBack : Chrome saute les pages quittées sans geste de l'utilisateur
        // (intervention contre la manipulation de l'historique), et un onglet d'agent n'en a souvent aucun ; goBack
        // répondait « Cannot find a next page in history » juste après une navigation (mesuré le 20/10).
        const target = await ensureDebugger(tabId);
        const { currentIndex, entries = [] } = await chrome.debugger.sendCommand(target, "Page.getNavigationHistory");
        const entry = entries[currentIndex + (params.history === "back" ? -1 : 1)];
        if (!entry) throw new Error(`No ${params.history === "back" ? "previous" : "next"} page in this tab's history`);
        // Même contrat que la navigation explicite : un onglet adopté peut avoir file:// ou chrome:// dans son passé.
        checkNavigableUrl(entry.url);
        awaitLoad(tabId);
        await chrome.debugger.sendCommand(target, "Page.navigateToHistoryEntry", { entryId: entry.id });
        scheduleDebuggerDetach(tabId);
        return { data: { success: true, history: params.history } };
    }
    if (!params.url) throw new Error("Missing url parameter");
    const url = checkNavigableUrl(params.url);
    const tabId = await resolveTargetTab(params);

    resetNetworkTracking(tabId);
    // Débogueur attaché d'abord : une boîte beforeunload de la page quittée est vue (rapportée, onglet gardé derrière).
    const target = await tryDebugger(tabId, "debugger before navigation");
    let before = null;
    try { before = (await chrome.tabs.get(tabId))?.url || null; } catch (error) { swallowed("address before navigation", error); }
    const loader = target ? () => mainDocumentLoader(target) : null;
    const loaderBefore = loader ? await loader() : null;
    const startedAt = Date.now();
    // A new navigation replaces the download of the previous one.
    navigationDownloads.delete(tabId);
    awaitLoad(tabId);
    const updatedTab = await chrome.tabs.update(tabId, { url });
    return await withHandoff(tabId, slimTabAnswer(await settleNavigation(tabId, updatedTab, { before, url, loader, loaderBefore, startedAt })));
}

// Champs de l'objet Tab de Chrome que la réponse d'une navigation ne rend pas (audible, frozen, mutedInfo, lastAccessed,
// splitViewId...) : une centaine de tokens à chaque navigation (18/12/2026), comme newTabFields pour browser_new_tab.
const CHROME_TAB_KEYS = new Set(["active", "audible", "autoDiscardable", "discarded", "favIconUrl", "frozen", "groupId", "height",
    "highlighted", "id", "incognito", "index", "lastAccessed", "mutedInfo", "openerTabId", "pendingUrl", "pinned", "selected",
    "sessionId", "splitViewId", "status", "title", "url", "width", "windowId"]);

function slimTabAnswer(result) {
    const data = result?.data;
    if (!data || typeof data !== "object" || Array.isArray(data) || !Number.isInteger(data.id)) return result;
    const extra = Object.fromEntries(Object.entries(data).filter(([key]) => !CHROME_TAB_KEYS.has(key)));
    return { ...result, data: { ...newTabFields(data), ...extra } };
}

/** Document du cadre principal (loaderId) : un nouveau document chargé en change, une navigation refusée non. */
async function mainDocumentLoader(target) {
    try {
        const { frameTree } = await chrome.debugger.sendCommand(target, "Page.getFrameTree");
        return frameTree?.frame?.loaderId || null;
    } catch (error) {
        swallowed("main document before/after navigation", error);
        return null;
    }
}

/**
 * Attend la fin d'une navigation lancée par l'extension : la réponse décrit la NOUVELLE page, jamais l'ancienne
 * encore en place (un geste ou un wait_load enchaîné visait la page quittée, mesuré le 03/11). Une navigation que
 * Chrome refuse sans erreur (data: de premier niveau ouverte par une extension) est dite, pas annoncée réussie.
 */
async function settleNavigation(tabId, tab, { before = null, url = null, loader = null, loaderBefore = null, startedAt = null } = {}) {
    if (!tab?.pendingUrl && tab?.status !== "loading") return { data: tab };
    const started = Date.now();
    const deadline = started + NAVIGATION_SETTLE_MS;
    let current = tab;
    while (Date.now() < deadline) {
        if (pendingDialogs.has(tabId)) return { data: { ...current, ...dialogInterruption(pendingDialogs.get(tabId)) } };
        await sleepMs(pollMs(started));
        try { current = await chrome.tabs.get(tabId); } catch (error) {
            if (TAB_GONE.test(String(error?.message || ""))) return { error: tabGoneMessage(tabId) };
            break;
        }
        if (current?.pendingUrl || current?.status === "loading") continue;
        if (url && before && current?.url === before && before !== url) {
            const scheme = String(url).split(":")[0].toLowerCase();
            if (scheme === "data") {
                // Chrome refuse aux extensions toute page data: de premier niveau ; la même page se construit sans
                // premier plan ni clavier dans un onglet vide (axe « invisible »), jamais par la barre d'adresse.
                return { error: `Chrome refused to open a data: URL from an extension: the tab stays on ${before}. Nothing else was done. Same page, still in the background: browser_navigate to about:blank, then browser_eval with document.open(); document.write(<the HTML>); document.close().` };
            }
            // Même adresse qu'avant : refus de Chrome (même document) ou redirection du site vers l'adresse de départ
            // (nouveau document chargé). Annoncer un refus après une redirection faisait renvoyer une navigation faite.
            const loaderAfter = loader && loaderBefore ? await loader() : null;
            if (loaderAfter && loaderAfter !== loaderBefore) {
                return { data: { ...current, redirected_back: true,
                    note: `The page of ${url} loaded and the site redirected the tab back to ${before} (a sign-in or ` +
                        "consent wall, a moved page): read the page before acting." } };
            }
            // Adresse qui sert un fichier : Chrome le télécharge et l'onglet reste sur sa page, comme après un refus
            // (risf.fr le 18/12 : 3 « refused » suivis d'un wait_download réussi). Le téléchargement est cherché avant.
            const download = await downloadStartedByNavigation(url, startedAt);
            if (download) {
                navigationDownloads.set(tabId, { id: download.id, at: startedAt });
                return { data: { ...current, download_started: true, download_id: download.id,
                    note: `${url} started a download; the tab stays on ${before}. browser_wait_download waits for the file.` } };
            }
            if (loaderAfter) return { error: `Chrome refused to open ${url}: the tab stays on ${before}. Nothing else was done.` };
            return { error: `The tab is back on ${before} after opening ${url}: Chrome refused it, or the site loaded it ` +
                "and redirected back (the navigation may have run). Read the page before resending." };
        }
        return { data: { ...current, ...await failedLoad(tabId, loader) } };
    }
    return { data: { ...current, note: `Still loading after ${NAVIGATION_SETTLE_MS / 1000} s: browser_wait_load or browser_wait_for before acting.` } };
}

/** Chrome's own error page (site down, unknown name, HTTP error without content) ends like a page that loaded, under the address asked. */
async function failedLoad(tabId, loader) {
    if (!loader) return {};
    try {
        const { frameTree } = await chrome.debugger.sendCommand({ tabId }, "Page.getFrameTree");
        if (!frameTree?.frame?.unreachableUrl) return {};
    } catch (error) { swallowed("error page after navigation", error); return {}; }
    return { load_failed: true, note: "Chrome shows its own error page instead of the site (no answer, or an error without content): browser_axtree mode=\"snapshot\" reads its reason." };
}

/**
 * Téléchargement commencé depuis la navigation (startedAt) dont l'adresse, avant ou après redirections, est celle
 * demandée. chrome.downloads ne dit pas l'onglet d'origine : l'adresse et l'heure font la preuve.
 */
async function downloadStartedByNavigation(url, startedAt) {
    if (!url || !startedAt || !chrome.downloads?.search) return null;
    // Chrome downloads by navigation only over http(s): any other scheme is a refusal, no need to look.
    if (!/^https?:/i.test(String(url))) return null;
    const href = (u) => { try { return new URL(u).href; } catch (_) { return u; } };
    const wanted = href(url);
    // Chrome peut créer l'entrée du téléchargement juste après que l'onglet a cessé de charger : quelques relectures
    // brèves (500 ms au plus) avant de conclure au refus.
    for (let attempt = 0; ; attempt++) {
        try {
            // Seconde de marge : startTime de Chrome et Date.now() du service worker ne tombent pas au même instant.
            const items = await chrome.downloads.search({ startedAfter: new Date(startedAt - 1000).toISOString(), orderBy: ["-startTime"] });
            const found = (items || []).find(d => [d.url, d.finalUrl].some(u => u && href(u) === wanted));
            if (found || attempt >= 5) return found || null;
        } catch (error) {
            swallowed("download started by a navigation", error);
            return null;
        }
        await sleepMs(100);
    }
}

/** Enregistrement réseau gardé (débogueur attaché) pendant une durée bornée, même sans commande. */
async function recordNetwork(params = {}) {
    const tabId = await resolveTargetTab(params);
    const seconds = Math.max(1, Math.min(NETWORK_RECORD_MAX_S, parseInt(params.durationS ?? params.duration_s, 10) || 120));
    await ensureDebugger(tabId);
    const until = Date.now() + seconds * 1000;
    networkRecording.set(tabId, until);
    return { data: { tabId, recording: true, until: new Date(until).toISOString(), duration_s: seconds, max_s: NETWORK_RECORD_MAX_S } };
}

async function stopNetworkRecording(params = {}) {
    const tabId = await resolveTargetTab(params);
    const was = networkRecording.delete(tabId);
    const busy = (tabCommandsInFlight.get(tabId) || 0) > 1 || activeUploads.has(tabId) || pendingDialogs.has(tabId);
    if (!busy) await detachDebugger(tabId);
    return { data: { tabId, recording: false, wasRecording: was, detached: !busy, buffered: networkLog(tabId).records.length } };
}

async function reloadTab(params) {
    const tabId = await resolveTargetTab(params);
    resetNetworkTracking(tabId);
    const target = await tryDebugger(tabId, "debugger before a reload");
    awaitLoad(tabId);
    await chrome.tabs.reload(tabId, { bypassCache: params.bypassCache || false });
    let tab = null;
    try { tab = await chrome.tabs.get(tabId); } catch (error) { swallowed("tab to reload", error); }
    const settled = await settleNavigation(tabId, tab, { loader: target ? () => mainDocumentLoader(target) : null });
    if (settled.error || settled.data?.dialogOpened) return settled;
    const { load_failed, note } = settled.data || {};
    return { data: { success: true, ...(load_failed ? { load_failed } : {}), ...(note ? { note } : {}) } };
}

/**
 * browser_eval : expression de l'AGENT dans le MONDE DE LA PAGE (ses variables, comme la console DevTools). Seul
 * chemin de l'extension vers ce monde, avec la transcription YouTube (qui lit le lecteur de la page).
 */
// Scripts browser_eval en cours, par onglet et texte du script, et résultats arrivés après le délai de réponse du
// moteur : le délai ne coupe pas le script dans la page. Un script identique renvoyé pendant qu'il tourne est refusé
// (un paquet Partner Center est parti deux fois le 05/11 après une relance) ; renvoyé après sa fin tardive, il rend ce
// résultat sans tourner une deuxième fois.
const runningEvals = new Map();
const lateEvalResults = new Map();
const LATE_EVAL_KEEP_MS = 10 * 60 * 1000;

function evalKey(tabId, code) { return `${tabId}|${code}`; }

// Page rechargée ou quittée pendant le script (souvent par le script lui-même) : Chrome répond par une erreur brute
// {"code":-32000,"message":"Inspected target navigated or closed"}, remontée telle quelle sans outcome (20 fois).
const TARGET_NAVIGATED = /Inspected target navigated or closed/i;
const EVAL_NAVIGATED_MESSAGE = "The page navigated, reloaded or closed while browser_eval ran (often the script's own " +
    "doing: a location change, a form submitted): its result is lost and the script may have run in part. Read the " +
    "page (browser_content, browser_wait_load) before resending anything.";

// Types d'erreur du langage et du DOM : un autre nom vient de la page et n'entre jamais dans le journal.
const SCRIPT_ERROR_TYPES = new Set(["Error", "TypeError", "ReferenceError", "SyntaxError", "RangeError", "URIError",
    "EvalError", "AggregateError", "DOMException"]);

/**
 * Exception levée par le script de browser_eval lui-même : « script error TypeError: … ». Ce début fixe dit au journal
 * du moteur (Journal.ErreurPropre) que le script a échoué, pas l'outil ; aucune autre erreur ne commence ainsi.
 */
function scriptErrorMessage(details) {
    const desc = String(details.exception?.description || details.text || "Evaluation error in page context");
    const type = details.exception?.className;
    if (!SCRIPT_ERROR_TYPES.has(type)) return `script error: ${desc}`;
    const named = desc.startsWith(type) && /^(:|\r?\n|$)/.test(desc.slice(type.length));
    return named ? `script error ${desc}` : `script error ${type}: ${desc}`;
}

/**
 * `agentScript` : script écrit par l'IA (action eval). Hors de `params`, que l'appelant contrôle : un script de
 * l'extension qui échoue (transcription YouTube) reste une panne de l'outil.
 */
async function evaluateScript(params, agentScript = false) {
    let tabId = await resolveTargetTab(params);
    const code = params.code || params.script || params.expression;
    if (!code) throw new Error("Missing code/expression to evaluate");

    const key = evalKey(tabId, code);
    const now = Date.now();
    for (const [k, old] of [...lateEvalResults]) if (now - old.finishedAt > LATE_EVAL_KEEP_MS) lateEvalResults.delete(k);
    const late = lateEvalResults.get(key);
    if (late) {
        lateEvalResults.delete(key);
        const took = Math.round((late.finishedAt - late.startedAt) / 1000);
        if (late.error) {
            throw new Error(`${late.error} (identical script whose call timed out, finished ${took}s after its start; ` +
                "it was not run again)");
        }
        return { data: {
            result: late.value,
            earlier_run: true,
            note: `Result of the identical script still running when its call timed out (finished ${took}s after its ` +
                "start): it was not run again."
        } };
    }
    if (runningEvals.has(key)) {
        const started = runningEvals.get(key);
        throw new Error(`Script still running in this tab (identical script started ${Math.round((now - started) / 1000)}s ` +
            "ago): do not resend. Nothing was sent. Read the page state, or send the same script again once it " +
            "has finished to get its result.");
    }
    const replyWithinMs = Number.isFinite(params.replyWithinMs) ? params.replyWithinMs : 0;
    runningEvals.set(key, now);
    let outcome;
    try {
        const target = await ensureDebugger(tabId);
        // replMode : comme la console DevTools, await au premier niveau et let/const redéclarables d'un appel à
        // l'autre (« await is only valid in async functions », « Identifier 'out' has already been declared » : 32 échecs
        // du 27/11 au 03/12).
        let result;
        try {
            result = await sendCommandWatchingDialogs(target, "Runtime.evaluate", {
                expression: code,
                returnByValue: true,
                awaitPromise: true,
                userGesture: true,
                replMode: true
            });
        } catch (error) {
            if (TARGET_NAVIGATED.test(String(error?.message || error))) throw new Error(EVAL_NAVIGATED_MESSAGE);
            throw error;
        }
        if (result?.__dialog) {
            outcome = { data: dialogInterruption(result.__dialog), dialog: true };
            return { data: outcome.data };
        }
        if (result?.exceptionDetails) {
            const details = result.exceptionDetails;
            outcome = { error: agentScript ? scriptErrorMessage(details)
                : details.exception?.description || details.text || "Evaluation error in page context" };
            throw new Error(outcome.error);
        }
        outcome = { data: result?.result?.value !== undefined ? result.result.value : result?.result };
        return { data: outcome.data };
    } catch (error) {
        if (!outcome) outcome = { error: String(error?.message || error) };
        throw error;
    } finally {
        runningEvals.delete(key);
        const finishedAt = Date.now();
        // Réponse arrivée après le délai du moteur : l'agent a reçu « timed out » et ne l'a jamais vue.
        if (replyWithinMs > 0 && finishedAt - now >= replyWithinMs && outcome && !outcome.dialog) {
            lateEvalResults.set(key, { value: outcome.data, error: outcome.error, startedAt: now, finishedAt });
        }
    }
}

/**
 * Script de l'EXTENSION (lecture, carte des éléments, capture, exports) dans le monde isolé « nexus-browser » du cadre
 * principal : DOM partagé, mais ni ses variables (marqueurs, sondes) ni les fonctions qu'il appelle ne sont visibles
 * ou remplaçables par la page. Contexte recréé une fois s'il a disparu (navigation).
 */
async function evaluateIsolated(params) {
    const tabId = await resolveTargetTab(params);
    const code = params.code;
    const target = await ensureDebugger(tabId);
    const root = rootOf(target);
    for (let attempt = 0; ; attempt++) {
        let result;
        try {
            const contextId = await rootContextId(root, attempt > 0);
            result = await sendCommandWatchingDialogs(target, "Runtime.evaluate", {
                expression: code, contextId, returnByValue: true, awaitPromise: true
            });
        } catch (error) {
            if (attempt === 0 && isContextLost(error)) continue;
            throw error;
        }
        if (result?.__dialog) return { data: dialogInterruption(result.__dialog) };
        if (result?.exceptionDetails) {
            const desc = result.exceptionDetails.exception?.description || result.exceptionDetails.text;
            throw new Error(desc || "Extension script error in the page");
        }
        return { data: result?.result?.value !== undefined ? result.result.value : result?.result };
    }
}

// Champ sensible (kit de localisation) d'après les attributs du nœud DOM ; nœud illisible : masqué par prudence.
async function axNodeSensitive(target, backendNodeId) {
    try {
        const { node } = await chrome.debugger.sendCommand(target, "DOM.describeNode", { backendNodeId });
        if (!node) return false;
        const attrs = {};
        const list = node.attributes || [];
        for (let i = 0; i + 1 < list.length; i += 2) attrs[String(list[i]).toLowerCase()] = list[i + 1];
        return LK.sensitiveField({ tagName: node.nodeName, getAttribute: (name) => (name in attrs ? attrs[name] : null) });
    } catch (_) {
        return true;
    }
}

/**
 * Nœuds AX du cadre principal, et ceux d'un champ sensible (carte, code ; Chrome ne masque que les mots de passe) : sa
 * valeur et celle de ses nœuds de texte descendants (StaticText, InlineTextBox, qui la répètent comme nom). Le nom des
 * éléments qui l'entourent est rendu sans elle.
 */
async function maskedAxNodes(target) {
    // Never Accessibility.enable, which getFullAXTree does not need: when a tree was read on the empty document that a new tab or
    // popup starts with, enabling after its page arrived crashes that page (Chrome 151, 26/12/2026), and every later command
    // of the tab waited for its timeout.
    const axResult = await chrome.debugger.sendCommand(target, "Accessibility.getFullAXTree", {});
    const raw = axResult?.nodes || [];
    const byId = new Map(raw.map(n => [n.nodeId, n]));
    const masked = new Set();
    const parentOf = new Map(raw.flatMap(n => (n.childIds || []).map(child => [child, n.nodeId])));
    const secrets = new Map();  // element around sensitive fields -> their values
    const flat = (text) => String(text ?? "").replace(/\s+/g, " ").trim();
    for (const n of raw) {
        if (n.ignored || !n.backendDOMNodeId || !n.value || n.value.value === undefined || n.value.value === "") continue;
        if (!(await axNodeSensitive(target, n.backendDOMNodeId))) continue;
        const stack = [n.nodeId];
        while (stack.length) {
            const id = stack.pop();
            if (masked.has(id)) continue;
            masked.add(id);
            for (const child of byId.get(id)?.childIds || []) stack.push(child);
        }
        // Chrome names a row, a cell, a link or a label by its content, the value of the field inside included (29/12/2026).
        const secret = flat(n.value.value);
        for (let id = parentOf.get(n.nodeId), i = 0; secret && id !== undefined && i < 1000; id = parentOf.get(id), i++) {
            secrets.set(id, [...(secrets.get(id) || []), secret]);
        }
    }
    for (const [id, values] of secrets) {
        const around = byId.get(id);
        values.sort((a, b) => b.length - a.length);  // "12" (month) must not cut a card number that contains it
        for (const key of ["name", "description"]) {
            const said = flat(around?.[key]?.value);
            const safe = values.reduce((text, secret) => text.split(secret).join(LK.MASKED_VALUE), said);
            if (safe !== said) around[key] = { ...around[key], value: safe };
        }
    }
    return { raw, byId, masked };
}

// Instantané compact (façon snapshot ARIA de Playwright MCP) : une ligne par nœud utile, « - rôle "nom" [états] [#N] »,
// en retrait selon l'arbre. Les numéros [#N] sont des marqueurs : browser_click(mark=N), browser_fill(mark=N)...
const SNAPSHOT_REF_ROLES = new Set(["button", "link", "textbox", "searchbox", "checkbox", "radio", "combobox",
    "listbox", "option", "menuitem", "menuitemcheckbox", "menuitemradio", "tab", "switch", "slider", "spinbutton",
    "treeitem", "DisclosureTriangle", "ToggleButton", "PopUpButton", "InputTime", "date", "Date", "DateTime", "ColorWell"]);
// Rôles sans valeur propre : leurs enfants remontent d'un cran (div, span, mise en page, mise en forme du texte).
const SNAPSHOT_FLAT_ROLES = new Set(["generic", "none", "presentation", "InlineTextBox", "LineBreak", "Ignored", "LabelText",
    "LayoutTable", "LayoutTableRow", "LayoutTableCell", "Pre", "Abbr", "Ruby", "Mark", "Time", "Section", "ListMarker",
    "superscript", "subscript", "emphasis", "strong", "code", "insertion", "deletion", "Canvas",
    "SvgRoot", "graphics-document", "graphics-symbol", "graphics-object"]);
// Cadres : l'arbre AX s'arrête à leur bord ; une ligne dit qu'ils existent, sinon l'agent croyait leurs champs absents.
const SNAPSHOT_FRAME_ROLES = new Set(["Iframe", "IframePresentational"]);
const SNAPSHOT_OPAQUE_ROLES = new Set(["InputTime", "date", "Date", "DateTime"]);
const SNAPSHOT_STATES = ["checked", "pressed", "selected", "expanded", "disabled", "required", "invalid", "readonly"];
const SNAPSHOT_CELL_ROLES = new Set(["cell", "gridcell", "columnheader", "rowheader"]);
// Roles named by their own content: a text inside that is part of the name says nothing more.
const SNAPSHOT_CONTENT_NAMED_ROLES = new Set([...SNAPSHOT_REF_ROLES, ...SNAPSHOT_CELL_ROLES, "heading", "row"]);
const SNAPSHOT_TEXT_MAX = 100;
const SNAPSHOT_MAX_LINES = 400;
// A closed drop-down list (<select>) longer than SNAPSHOT_LIST_MAX options: its first ones, the selected one and the count of
// the others. Two lists of countries and states were 88 % of an address form.
const SNAPSHOT_LIST_MAX = 10;
const SNAPSHOT_LIST_FIRST = 5;
// Kept first when the snapshot is cut (0 before 1), with their ancestors; the rest of the page keeps a quarter of the lines.
const SNAPSHOT_FIRST_ROLES = new Map([["dialog", 0], ["alertdialog", 0], ["alert", 0], ["main", 1]]);
const SNAPSHOT_REST_SHARE = 0.25;

function isEmptyCell(node) {
    return SNAPSHOT_CELL_ROLES.has(node.role) && !node.name && !node.value && !node.states.length && !node.children.length;
}

function snapshotText(value) {
    const text = String(value ?? "").replace(/\s+/g, " ").trim();
    return text.length > SNAPSHOT_TEXT_MAX ? headOf(text, SNAPSHOT_TEXT_MAX - 1) + "…" : text;
}

function snapshotQuote(text) {
    return JSON.stringify(String(text));
}

/**
 * Arbre réduit aux nœuds utiles ; les candidats à un numéro (contrôles actifs) sont listés dans l'ordre du document.
 * scopeNode (backendNodeId) : seulement le sous-arbre de cet élément. Une longue liste fermée y est abrégée (shortenList), sauf
 * si elle est elle-même la zone ; lists : toutes ses options, pour dire un changement parmi celles laissées de côté.
 */
function snapshotTree(raw, byId, masked, scopeNode = null) {
    const candidates = [];
    const lists = [];
    let frames = 0;
    const root = scopeNode ? raw.find(n => n.backendDOMNodeId === scopeNode)
        : (raw.find(n => n.role?.value === "RootWebArea") || raw[0]);
    // said: what the nearest named ancestor already says; part: a piece of it is said too, not only the whole.
    const build = (id, depth, said) => {
        const n = byId.get(id);
        if (!n || depth > 256) return [];
        const role = n.role?.value || "";
        const hide = masked.has(n.nodeId);
        const childrenOf = (now) => (n.childIds || []).flatMap(child => build(child, depth + 1, now));
        if (n.ignored || SNAPSHOT_FLAT_ROLES.has(role)) return childrenOf(said);
        if (SNAPSHOT_FRAME_ROLES.has(role)) {
            const inside = childrenOf(null);
            if (!inside.length) frames++;
            return [{ role: "iframe", name: snapshotText(n.name?.value), states: inside.length ? [] : ["content not included"], value: "", children: inside }];
        }
        if (role === "StaticText") {
            const text = hide ? LK.MASKED_VALUE : snapshotText(n.name?.value);
            // Texte déjà dit par le nom du parent (lien, bouton, titre) : pas répété. Le nom d'une boîte ou d'une région ne vient
            // pas de son contenu : seul le même texte entier est omis (« 10 » disparaissait sous « Transfer 100 EUR »).
            if (!text || (said && (said.part ? said.text.includes(text) : said.text === text))) return [];
            return [{ role: "text", name: text, children: [] }];
        }
        const name = role === "RootWebArea" ? "" : snapshotText(hide && role !== "textbox" ? LK.MASKED_VALUE : n.name?.value);
        const props = Object.fromEntries((n.properties || []).map(p => [p.name, p.value?.value]));
        const states = [];
        if (role === "heading" && props.level) states.push(`level=${props.level}`);
        for (const key of SNAPSHOT_STATES) {
            const v = props[key];
            if (v === true || v === "true") states.push(key);
            else if (v === "mixed") states.push(`${key}=mixed`);
        }
        const rawValue = n.value?.value;
        const value = rawValue === undefined || rawValue === null || rawValue === "" ? ""
            : (hide ? LK.MASKED_VALUE : snapshotText(rawValue));
        const node = { role, name, states, value, children: [] };
        if (SNAPSHOT_REF_ROLES.has(role) && n.backendDOMNodeId && props.disabled !== true) {
            node.backendNodeId = n.backendDOMNodeId;
            candidates.push(node);
        }
        // Texte des enfants déjà dit par le nom ou la valeur (texte d'un champ = sa valeur) : pas répété.
        // Parties internes d'un champ date ou heure (heures, minutes, bouton du sélecteur) : le champ suffit.
        node.children = SNAPSHOT_OPAQUE_ROLES.has(role) ? []
            : childrenOf(name || value ? { text: [name, value].filter(Boolean).join(" "), part: Boolean(value) || SNAPSHOT_CONTENT_NAMED_ROLES.has(role) } : said);
        if (role === "combobox" && n !== root && !states.includes("expanded")) {
            const popup = node.children.find(child => child.role === "MenuListPopup");
            const options = popup ? shortenList(popup, node) : null;
            if (options) lists.push({ owner: node, id: n.backendDOMNodeId, options });
        }
        // An empty cell holds its column: left out, the cells after it were read under the wrong heading. A row of empty cells says nothing.
        if (role === "row" && node.children.every(isEmptyCell)) node.children = [];
        // Conteneur anonyme sans contenu (groupe vide, liste vide) : omis.
        if (!name && !value && !node.backendNodeId && !node.children.length && role !== "img" && role !== "separator" &&
            !SNAPSHOT_CELL_ROLES.has(role)) return [];
        return [node];
    };
    const tree = root ? build(root.nodeId, 0, null) : [];
    return { tree, candidates: candidates.filter(node => !node.leftOut), frames, lists };
}

/** Closed list: keeps its first options and the selected ones; every option as one text, null when the list is short. */
function shortenList(popup, owner) {
    const options = [];
    const collect = (node) => { for (const child of node.children) { if (child.role === "option") options.push(child); else collect(child); } };
    collect(popup);
    if (options.length <= SNAPSHOT_LIST_MAX) return null;
    const kept = new Set(options.filter((o, i) => i < SNAPSHOT_LIST_FIRST || o.states.includes("selected")));
    for (const o of options) if (!kept.has(o)) o.leftOut = true;
    const prune = (node) => {
        node.children = node.children.filter(child => (child.role === "option" ? kept.has(child) : (prune(child), child.children.length > 0)));
    };
    prune(popup);
    popup.children.push({ role: "more", count: options.length - kept.size, owner, children: [] });
    return options.map(o => o.name).join("\n");
}

/**
 * text: lines of the tree, at most maxLines plus the lines saying what is missing. Cut: the open dialogs and the main content first,
 * a quarter of the lines for the rest (menus, header), everything in page order; without them, the start of the page.
 * all: every line, cut or not, for the comparison with the next snapshot: a line the cut pushed out has not left the page.
 */
function renderSnapshot(tree, maxLines) {
    const entries = [];
    const rankOf = (node, inherited) => {
        const own = Math.min(inherited, SNAPSHOT_FIRST_ROLES.get(node.role) ?? 2);
        node.rank = node.children.reduce((rank, child) => Math.min(rank, rankOf(child, own)), own);
        return node.rank;
    };
    for (const node of tree) rankOf(node, 2);
    const walk = (nodes, indent) => {
        for (const node of nodes) {
            const pad = "  ".repeat(indent);
            const add = (text, count = 1) => entries.push({ text, pad, rank: node.rank, count });
            if (node.role === "text") { add(`${pad}- text: ${snapshotQuote(node.name)}`); continue; }
            if (node.role === "more") {
                // A disabled list has no mark, and none of its options can be picked.
                const { ref, states } = node.owner;
                const how = states.includes("disabled") ? ", disabled" : (ref ? `; all: browser_axtree mode="snapshot" selector="#${ref}"` : "") +
                    "; pick one by its text: browser_select_option";
                add(`${pad}- … ${node.count} more options (closed list${how})`, node.count);
                continue;
            }
            // Nœud anonyme dont le seul contenu est un texte : sur une ligne (« - paragraph: "..." »).
            const only = !node.name && !node.value && node.children.length === 1 && node.children[0].role === "text"
                ? node.children[0] : null;
            let line = `${pad}- ${node.role === "RootWebArea" ? "document" : node.role}`;
            if (node.name) line += ` ${snapshotQuote(node.name)}`;
            for (const s of node.states) line += ` [${s}]`;
            if (node.ref) line += ` [#${node.ref}]`;
            if (node.value) line += `: ${snapshotQuote(node.value)}`;
            else if (only) line += `: ${snapshotQuote(only.name)}`;
            add(line);
            if (!only) walk(node.children, indent + 1);
        }
    };
    walk(tree, 0);
    const all = entries.map(e => e.text);
    if (entries.length <= maxLines) return { text: all.join("\n"), all };
    const rest = entries.filter(e => e.rank === 2);
    const first = entries.filter(e => e.rank < 2).sort((a, b) => a.rank - b.rank);  // stable: page order within a rank
    const share = Math.min(rest.length, Math.max(Math.floor(maxLines * SNAPSHOT_REST_SHARE), maxLines - first.length));
    const kept = new Set([...first.slice(0, maxLines - share), ...rest.slice(0, share)]);
    const lines = [];
    let omitted = 0;
    let gap = 0;
    for (const entry of entries) {
        if (!kept.has(entry)) { gap += entry.count; omitted += entry.count; continue; }
        if (gap) lines.push(`${entry.pad}- … ${gap} nodes left out here`);
        gap = 0;
        lines.push(entry.text);
    }
    lines.push(`- … ${omitted} more nodes (snapshot cut at ${maxLines} lines${first.length && rest.length ? ", dialogs and main content first" : ""}: max_lines)`);
    return { text: lines.join("\n"), all };
}

/**
 * Numéros des contrôles de l'instantané : chaque nœud DOM est résolu dans le monde isolé de l'extension et rangé dans
 * __nexus_som_elements (la table de browser_interactive_map), donc visé par tous les gestes par mark.
 */
async function registerSnapshotRefs(target, candidates, numbering) {
    return await withSnapshotObjects(target, (objectGroup) => registerNodes(target, candidates, numbering, objectGroup));
}

let snapshotObjects = 0;
/**
 * Runs work with an object group of its own (two snapshots may overlap), released afterwards: a handle keeps its node in
 * memory after the page removed it, as long as the debugger stays attached.
 */
async function withSnapshotObjects(target, work) {
    const objectGroup = `nexus-snapshot-${++snapshotObjects}`;
    try {
        return await work(objectGroup);
    } finally {
        chrome.debugger.sendCommand(target, "Runtime.releaseObjectGroup", { objectGroup }).catch(() => {});
    }
}

async function registerNodes(target, candidates, numbering, objectGroup) {
    const root = rootOf(target);
    for (let attempt = 0; ; attempt++) {
        try {
            const contextId = await rootContextId(root, attempt > 0);
            const handles = [];
            for (const node of candidates) {
                try {
                    const res = await chrome.debugger.sendCommand(target, "DOM.resolveNode", {
                        backendNodeId: node.backendNodeId, executionContextId: contextId, objectGroup
                    });
                    if (res?.object?.objectId) handles.push({ node, objectId: res.object.objectId });
                } catch (error) { swallowed("snapshot node resolution", error); }
            }
            if (numbering.resume) await resumeMarks(target, contextId, handles, numbering);
            // Un élément déjà numéroté par l'instantané précédent du même document garde son numéro ; les nouveaux
            // prennent la suite (numbering.refs : backendNodeId -> numéro).
            const refs = handles.map(h => {
                let ref = numbering.refs.get(h.node.backendNodeId);
                if (!ref) {
                    ref = numbering.next++;
                    numbering.refs.set(h.node.backendNodeId, ref);
                }
                return ref;
            });
            await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
                executionContextId: contextId,
                functionDeclaration: "function(refs, clear, ...els) { if (!(window.__nexus_som_elements instanceof Map)) " +
                    "window.__nexus_som_elements = new Map(); if (clear) window.__nexus_som_elements.clear(); " +
                    "els.forEach((el, i) => window.__nexus_som_elements.set(refs[i], el)); return els.length; }",
                arguments: [{ value: refs }, { value: numbering.clear }, ...handles.map(h => ({ objectId: h.objectId }))],
                returnByValue: true
            });
            await chrome.debugger.sendCommand(target, "Runtime.evaluate", {
                expression: SOM_META_SCRIPT, contextId, returnByValue: true
            });
            handles.forEach((h, i) => { h.node.ref = refs[i]; });
            if (numbering.clear) markRoots.delete(target.tabId);  // a zone keeps the marks set elsewhere, frames included
            return handles.length;
        } catch (error) {
            if (attempt === 0 && isContextLost(error)) continue;
            throw error;
        }
    }
}

/**
 * First snapshot after browser_interactive_map or browser_vision_inspect, or after an address change without a new document: the
 * page still holds the marks the agent was given. An element that has one keeps it and the others take the next numbers, so a
 * number never moves to another element. A new document has no table: numbers start at 1.
 */
async function resumeMarks(target, contextId, handles, numbering) {
    const { result } = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
        executionContextId: contextId,
        functionDeclaration: "function(...els) { const table = window.__nexus_som_elements; if (!(table instanceof Map)) return null; " +
            "const known = new Map(); let last = 0; for (const [mark, el] of table) { known.set(el, mark); last = Math.max(last, mark); } " +
            "return { last, marks: els.map(el => known.get(el) || 0) }; }",
        arguments: handles.map(h => ({ objectId: h.objectId })),
        returnByValue: true
    }) || {};
    const held = result?.value;
    if (!held?.marks) { markRoots.delete(target.tabId); return; }
    numbering.next = Math.max(numbering.next, numbering.resume, held.last + 1, ...[...(markRoots.get(target.tabId)?.keys() || [])].map(mark => mark + 1));
    held.marks.forEach((mark, i) => { if (mark) numbering.refs.set(handles[i].node.backendNodeId, mark); });
}

// tabId -> dernier instantané : document (url), zone (selector), numéros (backendNodeId -> [#N]) et toutes ses lignes.
// Effacé par browser_interactive_map et vision_inspect, qui renumérotent les marks à partir de 1.
const snapshotStates = new Map();
// Numéros gardés au plus pour un document (application monopage ouverte longtemps) ; au-delà, renumérotés de 1.
const SNAPSHOT_MAX_REFS = 5000;

/** Nœud DOM (backendNodeId) du premier élément du sélecteur CSS dans le cadre principal, ou de l'élément d'une mark (« #12 »,
 * jamais un sélecteur CSS valide). */
async function snapshotScopeNode(target, selector) {
    if (/^#[0-9]+$/.test(selector)) {
        const expression = `window.__nexus_som_elements instanceof Map ? window.__nexus_som_elements.get(${Number(selector.slice(1))}) : undefined`;
        return await withSnapshotObjects(target, async (objectGroup) => {
            const read = async (refresh) => await chrome.debugger.sendCommand(target, "Runtime.evaluate",
                { expression, contextId: await rootContextId(rootOf(target), refresh), objectGroup });
            const { result } = await read(false).catch(error => { if (isContextLost(error)) return read(true); throw error; });
            if (!result?.objectId) throw new Error(`No element of the main frame has the mark ${selector} any more: take a new snapshot of the page`);
            const { node } = await chrome.debugger.sendCommand(target, "DOM.describeNode", { objectId: result.objectId });
            return node.backendNodeId;
        });
    }
    const { root } = await chrome.debugger.sendCommand(target, "DOM.getDocument", { depth: 0 });
    let nodeId = 0;
    try {
        ({ nodeId } = await chrome.debugger.sendCommand(target, "DOM.querySelector", { nodeId: root.nodeId, selector }));
    } catch (error) {
        throw new Error(`Invalid selector ${JSON.stringify(selector)}: ${error.message || error}`);
    }
    if (!nodeId) throw new Error(`No element matches the selector ${JSON.stringify(selector)} in the main frame`);
    const { node } = await chrome.debugger.sendCommand(target, "DOM.describeNode", { nodeId });
    return node.backendNodeId;
}

/**
 * Lignes ajoutées et retirées depuis l'instantané précédent, comptées comme des multiensembles (une ligne répétée
 * compte autant de fois), dans l'ordre de chaque instantané. Les numéros [#N] étant stables, une ligne inchangée
 * reste identique.
 */
function snapshotChanges(before, after) {
    const count = new Map();
    for (const line of before) count.set(line, (count.get(line) || 0) + 1);
    const added = [];
    for (const line of after) {
        const n = count.get(line) || 0;
        if (n) count.set(line, n - 1);
        else added.push(line);
    }
    const removed = [];
    for (const line of before) {
        const n = count.get(line) || 0;
        if (n) { count.set(line, n - 1); removed.push(line); }
    }
    return { added, removed };
}

const READ_SETTLE_MS = 5000;

/**
 * Arbre AX de la page (ou d'une zone) et ses nœuds utiles. Vide juste après une ouverture ou une navigation : le document ou
 * son premier contenu n'est pas encore là, et l'arbre vide passait pour la page. Il est relu jusqu'au premier contenu, tant que la page
 * charge ou a moins de READ_SETTLE_MS ; toujours vide, la réponse le dit (said).
 */
async function readAxTree(tabId, target, selector = "") {
    const started = Date.now();
    for (;;) {
        const scopeNode = selector ? await snapshotScopeNode(target, selector) : null;
        const { raw, byId, masked } = await maskedAxNodes(target);
        if (scopeNode && !raw.some(n => n.backendDOMNodeId === scopeNode)) {
            throw new Error(`The element of ${JSON.stringify(selector)} is not in the accessibility tree (hidden or empty)`);
        }
        const read = { raw, masked, ...snapshotTree(raw, byId, masked, scopeNode) };
        if (read.tree.length || pendingDialogs.has(tabId)) return { ...read, said: {} };
        const tab = await chrome.tabs.get(tabId);
        const loading = Boolean(tab?.pendingUrl || tab?.status === "loading");
        if (Date.now() - started >= READ_SETTLE_MS || !(loading || await justOpened(tabId, tab?.url))) {
            return { ...read, said: { ...(loading ? { loading } : {}), note: loading
                ? "The page is still loading and shows nothing yet: wait for it (browser_wait_load or browser_wait_for), then read again."
                : "Nothing readable here: an empty page, one that fills itself later (browser_wait_for), or one drawn as an image (browser_screenshot)." } };
        }
        await sleepMs(pollMs(started));
    }
}

/** Document de moins de READ_SETTLE_MS : une application peut encore se remplir, même chargement fini. */
async function justOpened(tabId, url) {
    if (/^about:/.test(url || "")) return false;
    try {
        return (await evaluateIsolated({ tabId, code: "performance.now()" }))?.data < READ_SETTLE_MS;
    } catch (error) { return isContextLost(error); }  // emporté par une navigation : le nouveau document arrive
}

async function getAccessibilitySnapshot(tabId, params = {}) {
    const target = await ensureDebugger(tabId);
    const selector = typeof params.selector === "string" && params.selector.trim() ? params.selector.trim() : "";
    const { tree, candidates, frames, lists, said } = await readAxTree(tabId, target, selector);
    let url = "";
    let title = "";
    try { ({ url = "", title = "" } = await chrome.tabs.get(tabId)); } catch (error) { swallowed("tab address and title for the snapshot", error); }
    // Même document : numéros gardés, relus dans la page (resume) si l'état manque ou si l'adresse a changé. Autre document : table
    // repartie de 1 (les marks d'avant sont mortes).
    const prev = snapshotStates.get(tabId);
    const same = !!prev && prev.url === url && prev.refs.size < SNAPSHOT_MAX_REFS;
    // Instantané de toute la page : seules ses marks restent ; d'une zone : celles d'ailleurs sont gardées.
    const numbering = same ? { refs: prev.refs, next: prev.next, clear: !selector, resume: prev.partial ? prev.next : 0 }
        : { refs: new Map(), next: 1, clear: !selector, resume: !selector && prev && prev.refs.size >= SNAPSHOT_MAX_REFS ? 0 : (prev?.next || 1) };
    const refs = await registerSnapshotRefs(target, candidates, numbering);
    const maxLines = Math.max(20, Math.min(2000, parseInt(params.maxLines ?? params.max_lines, 10) || SNAPSHOT_MAX_LINES));
    const { text: snapshot, all: lines } = renderSnapshot(tree, maxLines);
    const options = new Map(lists.map(list => [list.id, list.options]));
    snapshotStates.set(tabId, { url, selector, refs: numbering.refs, next: numbering.next, lines, options,
        // Marks of the page that refs does not know: a zone read after a map.
        partial: Boolean(selector && numbering.resume) });
    const data = /** @type {any} */ ({ url, title, refs, ...said });
    if (selector) data.selector = selector;
    const wantChanges = params.changesOnly === true || params.changes_only === true;
    if (wantChanges && same && prev.selector === selector) {
        const { added, removed } = snapshotChanges(prev.lines, lines);
        for (const { owner, id, options: now } of lists) {
            // A list whose options left out changed (states of another country): its lines may be the same.
            if (prev.options.has(id) && prev.options.get(id) !== now) {
                added.push(`- … the options of combobox ${snapshotQuote(owner.name)}${owner.ref ? ` [#${owner.ref}]` : ""} changed`);
            }
        }
        if (!added.length && !removed.length) {
            return { data: { ...data, changes: "none", ...(frames ? { note: `${frames} iframe(s) not compared: a change inside one ` +
                "is not seen here (browser_find or browser_interactive_map read them)." } : {}) } };
        }
        const delta = { added: added.join("\n"), removed: removed.join("\n") };
        // Différence plus longue que l'instantané : l'instantané entier, plus lisible.
        if (delta.added.length + delta.removed.length < snapshot.length) return { data: { ...data, changes: "diff", ...delta } };
    }
    if (wantChanges) data.changes = "full";
    return { data: { ...data, snapshot } };
}

async function getAccessibilityTree(params = {}) {
    let tabId = await resolveTargetTab(params);
    if (String(params.mode || "full") === "snapshot") return await getAccessibilitySnapshot(tabId, params);

    const target = await ensureDebugger(tabId);
    const { raw, masked, said } = await readAxTree(tabId, target);
    const nodes = raw.map(n => {
        const hide = masked.has(n.nodeId);
        const isText = hide && n.role?.value !== "textbox";
        return {
            nodeId: n.nodeId,
            role: n.role?.value,
            name: isText && n.name?.value ? LK.MASKED_VALUE : n.name?.value,
            value: hide && n.value?.value ? LK.MASKED_VALUE : n.value?.value,
            description: n.description?.value,
            ignored: n.ignored,
            backendDOMNodeId: n.backendDOMNodeId
        };
    }).filter(n => !n.ignored && (n.name || n.value || n.role === "button" || n.role === "link"));

    return { data: { nodeCount: nodes.length, nodes: nodes.slice(0, 100), ...said } };
}

async function getConsoleLogs(params = {}) {
    let tabId = await resolveTargetTab(params);
    // Messages de la console : mêmes règles que les corps réseau (jetons, mots de passe, cartes), à toute profondeur
    // (texte, arguments, aperçus d'objets { name, value }).
    return { data: (tabConsoleLogs.get(tabId) || []).map(entry => maskLogValue(entry)) };
}

async function getPageContent(params = {}) {
    let tabId = await resolveTargetTab(params);
    const mode = String(params.mode || "interactive");
    const top = await evaluateIsolated({ tabId, code: pageContentScript(params) });
    if (mode === "html" || !top || top.error || (top.data && top.data.dialogOpened)) return top;
    // Cadres d'une autre origine : texte ajouté sous un en-tête, éléments interactifs avec leur cadre.
    for (const { root, value } of await crossOriginFrameEvaluations(tabId, pageContentScript(params))) {
        if (mode === "text") {
            if (typeof top.data === "string" && value) top.data += `\n\n--- frame ${root.label} ---\n${value}`;
        } else if (top.data && Array.isArray(top.data.elements) && value && Array.isArray(value.elements)) {
            const rects = await boxesInTop(root, value.elements.map(el => el.rect), "frame offset for page content");
            for (const [i, el] of value.elements.entries()) {
                top.data.elements.push({
                    ...el,
                    frame: frameLabelOf(root, el.frame === "top" ? "" : el.frame),
                    crossOriginFrame: true,
                    rect: roundedBox(rects[i])
                });
            }
            top.data.frames = [...(top.data.frames || []), { frame: root.label, url: value.url }];
        }
    }
    return top;
}

// Valeur d'un mot de passe, d'un code à usage unique ou d'une carte bancaire : jamais renvoyée (marqueur à la place).
// Une seule définition (kit de localisation), injectée dans les scripts de page écrits en gabarit texte.
const SENSITIVE_FIELD_EXPR = `(${LOCATOR_KIT_SOURCE})()`;

function pageContentScript(params) {
    return `(() => {
            const mode = ${JSON.stringify(String(params.mode || "interactive"))};
            if (mode === "text") return document.body ? document.body.innerText : "";
            const lk = ${SENSITIVE_FIELD_EXPR};
            if (mode === "html") {
                if (!document.documentElement) return "";
                // Attribut value d'un champ sensible (React le recopie depuis la saisie), composants compris, masqué dans
                // une copie du DOM.
                const copy = document.documentElement.cloneNode(true);
                for (const el of copy.querySelectorAll ? copy.querySelectorAll("[value]") : []) {
                    if (lk.sensitiveField(el)) el.setAttribute("value", lk.MASKED_VALUE);
                }
                return copy.outerHTML;
            }
            
            function scanNode(doc, prefix = "") {
                const elements = [];
                if (!doc || !doc.querySelectorAll) return elements;
                const nodes = doc.querySelectorAll("button, a, input, select, textarea, osds-button, [role='button'], [tabindex], iframe");
                nodes.forEach((el, idx) => {
                    const rect = lk.pageBox(el);
                    if (rect.width > 0 && rect.height > 0) {
                        elements.push({
                            index: idx,
                            tag: el.tagName.toLowerCase(),
                            text: ((lk.sensitiveField(el) ? "" : (el.innerText || el.value)) || el.placeholder || (el.getAttribute ? el.getAttribute("aria-label") : "") || "").trim().slice(0, 80),
                            ...(lk.sensitiveField(el) ? { value: lk.MASKED_VALUE } : {}),
                            type: el.type || null,
                            id: el.id || null,
                            className: typeof el.className === "string" ? el.className : (el.className?.baseVal || null),
                            frame: prefix || "top",
                            rect: { x: Math.round(rect.x), y: Math.round(rect.y), width: Math.round(rect.width), height: Math.round(rect.height) }
                        });
                    }
                    if (el.shadowRoot) {
                        try {
                            elements.push(...scanNode(el.shadowRoot, (prefix ? prefix + " > " : "") + (el.tagName.toLowerCase() + "#shadow")));
                        } catch (e) { /* closed or foreign shadow root: skipped */ }
                    }
                    if (el.tagName.toLowerCase() === "iframe" && el.contentDocument) {
                        try {
                            elements.push(...scanNode(el.contentDocument, (prefix ? prefix + " > " : "") + (el.id || "iframe")));
                        } catch (e) { /* cross-origin frame: its document is not readable, skipped */ }
                    }
                });
                return elements;
            }
            return { title: document.title, url: window.location.href, elements: scanNode(document) };
        })()`;
}

/**
 * Paramètre locator : objet (ou chaîne JSON) {role, name, label, text, placeholder, testId, altText, title, hasText,
 * exact, nth, includeHidden, checked, disabled, expanded, pressed, selected, level, engine}.
 */
function parseLocator(raw) {
    if (raw === undefined || raw === null || raw === "") return null;
    let loc = raw;
    if (typeof raw === "string") {
        try { loc = JSON.parse(raw); } catch (_) { throw new Error(`Unreadable locator (JSON object expected): ${raw}`); }
    }
    if (!loc || typeof loc !== "object" || Array.isArray(loc)) {
        throw new Error("locator must be an object, for example {\"role\":\"button\",\"name\":\"Submit\"}");
    }
    return loc;
}

/**
 * Cible commune à toutes les actions : locator, puis mark, selector (+index), text ; sinon l'élément qui a le focus
 * quand c'est permis (saisie).
 */
function targetLocate(params, { allowActive = false, allowText = true } = {}) {
    const locator = parseLocator(params.locator);
    if (locator) return { locator };
    if (params.mark !== undefined && params.mark !== null && params.mark !== "") {
        const mark = parseInt(params.mark, 10);
        if (!mark) throw new Error("Missing 'mark' number");
        return { mark };
    }
    if (params.selector) return { selector: params.selector, index: parseInt(params.index, 10) || 0 };
    if (allowText && (params.text || params.textMatch)) return { text: params.text || params.textMatch };
    return allowActive ? { active: true } : null;
}

/** Field to fill in by a CSS selector: the only visible match, never silently the first one (fieldOf in the page kit). */
function fieldLocate(locate, params) {
    return locate?.selector && (params.index === undefined || params.index === null) ? { ...locate, onlyVisible: true } : locate;
}

async function hoverElement(params) {
    const locate = targetLocate(params);
    if (!locate) return { error: "Missing locator, selector, mark or text to hover" };
    return await performMouseAction(params, { kind: "hover", locate, timeoutMs: mouseTimeout(params, 1200) });
}

async function clickElement(params) {
    const locate = targetLocate(params);
    if (!locate) return { error: "Missing locator, selector, mark or text to click" };
    return await performMouseAction(params, {
        kind: "click",
        locate,
        button: mouseButton(params),
        clickCount: mouseClickCount(params),
        timeoutMs: mouseTimeout(params, 1200)
    });
}

// -----------------------------------------------------------------------------
// Clavier réel : Input.dispatchKeyEvent (key, code, windowsVirtualKeyCode, modificateurs) et Input.insertText
// -----------------------------------------------------------------------------
const KEY_DEFINITIONS = {
    Enter: { key: "Enter", code: "Enter", keyCode: 13, text: "\r" },
    Tab: { key: "Tab", code: "Tab", keyCode: 9 },
    Escape: { key: "Escape", code: "Escape", keyCode: 27 },
    Backspace: { key: "Backspace", code: "Backspace", keyCode: 8 },
    Delete: { key: "Delete", code: "Delete", keyCode: 46 },
    Insert: { key: "Insert", code: "Insert", keyCode: 45 },
    Home: { key: "Home", code: "Home", keyCode: 36 },
    End: { key: "End", code: "End", keyCode: 35 },
    PageUp: { key: "PageUp", code: "PageUp", keyCode: 33 },
    PageDown: { key: "PageDown", code: "PageDown", keyCode: 34 },
    ArrowLeft: { key: "ArrowLeft", code: "ArrowLeft", keyCode: 37 },
    ArrowUp: { key: "ArrowUp", code: "ArrowUp", keyCode: 38 },
    ArrowRight: { key: "ArrowRight", code: "ArrowRight", keyCode: 39 },
    ArrowDown: { key: "ArrowDown", code: "ArrowDown", keyCode: 40 },
    Space: { key: " ", code: "Space", keyCode: 32, text: " " },
    ContextMenu: { key: "ContextMenu", code: "ContextMenu", keyCode: 93 },
    Shift: { key: "Shift", code: "ShiftLeft", keyCode: 16 },
    Control: { key: "Control", code: "ControlLeft", keyCode: 17 },
    Alt: { key: "Alt", code: "AltLeft", keyCode: 18 },
    Meta: { key: "Meta", code: "MetaLeft", keyCode: 91 }
};
const KEY_ALIASES = {
    enter: "Enter", return: "Enter", tab: "Tab", esc: "Escape", escape: "Escape", backspace: "Backspace",
    delete: "Delete", del: "Delete", insert: "Insert", ins: "Insert", home: "Home", end: "End", pageup: "PageUp",
    pagedown: "PageDown", left: "ArrowLeft", arrowleft: "ArrowLeft", up: "ArrowUp", arrowup: "ArrowUp",
    right: "ArrowRight", arrowright: "ArrowRight", down: "ArrowDown", arrowdown: "ArrowDown", space: "Space",
    spacebar: "Space", contextmenu: "ContextMenu", menu: "ContextMenu", shift: "Shift", ctrl: "Control",
    control: "Control", alt: "Alt", option: "Alt", meta: "Meta", cmd: "Meta", command: "Meta", win: "Meta"
};
const MODIFIER_BITS = { Alt: 1, Control: 2, Meta: 4, Shift: 8 };
const PUNCTUATION_KEYS = {
    ",": ["Comma", 188], ".": ["Period", 190], "-": ["Minus", 189], "=": ["Equal", 187], "/": ["Slash", 191],
    ";": ["Semicolon", 186], "'": ["Quote", 222], "[": ["BracketLeft", 219], "]": ["BracketRight", 221],
    "\\": ["Backslash", 220], "`": ["Backquote", 192]
};
// Raccourcis d'édition : la commande accompagne la touche (exécutée même quand l'association native manque).
const SHORTCUT_COMMANDS = {
    "Control+a": ["selectAll"], "Meta+a": ["selectAll"], "Control+c": ["copy"], "Control+x": ["cut"],
    "Control+v": ["paste"], "Control+z": ["undo"], "Control+y": ["redo"], "Control+Shift+z": ["redo"]
};
const KEY_COMMAND_TIMEOUT_MS = 10000;

function characterKey(ch) {
    if (ch === "\n" || ch === "\r") return { ...KEY_DEFINITIONS.Enter };
    if (ch === "\t") return { ...KEY_DEFINITIONS.Tab };
    if (ch === " ") return { ...KEY_DEFINITIONS.Space };
    if (/^[a-z]$/i.test(ch)) {
        const upper = ch.toUpperCase();
        return { key: ch, code: `Key${upper}`, keyCode: upper.charCodeAt(0), text: ch, shift: ch !== ch.toLowerCase() };
    }
    if (/^[0-9]$/.test(ch)) return { key: ch, code: `Digit${ch}`, keyCode: 48 + Number(ch), text: ch };
    if (PUNCTUATION_KEYS[ch]) return { key: ch, code: PUNCTUATION_KEYS[ch][0], keyCode: PUNCTUATION_KEYS[ch][1], text: ch };
    return { key: ch, code: "", keyCode: 0, text: ch };
}

function keyDefinition(name) {
    const raw = String(name);
    const alias = KEY_ALIASES[raw.toLowerCase()] || raw;
    if (KEY_DEFINITIONS[alias]) return { ...KEY_DEFINITIONS[alias] };
    const fn = /^F([1-9]|1[0-2])$/i.exec(raw);
    if (fn) return { key: `F${fn[1]}`, code: `F${fn[1]}`, keyCode: 111 + Number(fn[1]) };
    if ([...raw].length === 1) return characterKey(raw);
    throw new Error(`Unknown key '${name}' (e.g. Enter, Tab, Escape, Backspace, ArrowDown, F5, a, Control+A)`);
}

/**
 * "Control+Shift+K", "ctrl+a", "Enter", "+" -> { modifiers: ["Control", "Shift"], key: "K" }.
 */
function parseKeyCombo(combo) {
    const text = String(combo === undefined || combo === null ? "" : combo).trim();
    if (!text) throw new Error("Empty key");
    if ([...text].length === 1) return { modifiers: [], key: text };
    let parts = text.split("+");
    if (text.endsWith("++")) parts = [...text.slice(0, -2).split("+"), "+"];
    const key = parts.pop();
    const modifiers = [];
    for (const part of parts) {
        const mod = KEY_ALIASES[String(part).trim().toLowerCase()] || String(part).trim();
        if (!Object.prototype.hasOwnProperty.call(MODIFIER_BITS, mod)) throw new Error(`Unknown modifier '${part}' in '${combo}' (Control, Shift, Alt, Meta)`);
        if (!modifiers.includes(mod)) modifiers.push(mod);
    }
    return { modifiers, key: key.trim() || key };
}

async function sendKeyEvent(target, params) {
    // Frappe touche par touche : chaque touche vérifie l'arrêt d'urgence (frappe interrompue au caractère suivant).
    assertNotStopped();
    const call = sendCommandWatchingDialogs(target, "Input.dispatchKeyEvent", params);
    call.catch(() => {});
    return await withTimeout(call, KEY_COMMAND_TIMEOUT_MS, `Input.dispatchKeyEvent ${params.type}: no response after ${KEY_COMMAND_TIMEOUT_MS} ms`);
}

/** Appui : pressed() s'il est parti, même sans réponse dans le délai (resté en file, la page le reçoit plus tard) ; refusé, non. */
async function sendKeyPress(target, params, pressed) {
    try {
        const res = await sendKeyEvent(target, params);
        pressed();
        return res;
    } catch (error) {
        if (error?.timedOut) pressed();
        throw error;
    }
}

function releaseKeyQuietly(target, params) {
    try {
        const pending = chrome.debugger.sendCommand(target, "Input.dispatchKeyEvent", params);
        if (pending && typeof pending.catch === "function") pending.catch(() => {});
    } catch (error) { swallowed("key release", error); }
}

function keyFields(def, modifiers) {
    return {
        modifiers,
        key: def.key,
        code: def.code,
        windowsVirtualKeyCode: def.keyCode,
        nativeVirtualKeyCode: def.keyCode
    };
}

/**
 * Touche ou raccourci réel : modificateurs enfoncés, touche (keyDown si elle produit du texte, sinon rawKeyDown),
 * relâchements dans l'ordre inverse. Les touches enfoncées sont toujours relâchées, même si une boîte s'ouvre.
 * Renvoie { dialog } si la page a ouvert une boîte de dialogue.
 */
async function pressKeyCombo(target, combo) {
    await ensureFocusEmulation(target);
    const { modifiers, key } = parseKeyCombo(combo);
    // Lettre d'un raccourci : minuscule (Control+A envoie key "a"), majuscule seulement avec Shift.
    const def = keyDefinition(/^[a-z]$/i.test(key) ? key.toLowerCase() : key);
    let bits = 0;
    const held = [];
    const releaseAll = () => {
        let b = bits;
        for (const mod of held.reverse()) {
            b &= ~MODIFIER_BITS[mod];
            releaseKeyQuietly(target, { type: "keyUp", ...keyFields(KEY_DEFINITIONS[mod], b) });
        }
    };
    try {
        for (const mod of modifiers) {
            bits |= MODIFIER_BITS[mod];
            const res = await sendKeyPress(target, { type: "rawKeyDown", ...keyFields(KEY_DEFINITIONS[mod], bits) }, () => held.push(mod));
            if (res?.__dialog) { releaseAll(); return { dialog: res.__dialog }; }
        }
    } catch (error) {
        releaseAll();
        throw error;
    }
    const textual = !(bits & (MODIFIER_BITS.Alt | MODIFIER_BITS.Control | MODIFIER_BITS.Meta)) && def.text;
    const shifted = (bits & MODIFIER_BITS.Shift) && def.key.length === 1;
    const fields = keyFields(shifted ? { ...def, key: def.key.toUpperCase() } : def, bits);
    /** @type {import("devtools-protocol").Protocol.Input.DispatchKeyEventRequest} */
    const down = { type: textual ? "keyDown" : "rawKeyDown", ...fields };
    if (textual) {
        const text = shifted ? def.text.toUpperCase() : def.text;
        down.text = text;
        down.unmodifiedText = text;
    }
    const commands = SHORTCUT_COMMANDS[[...modifiers, def.key.length === 1 ? def.key.toLowerCase() : def.key].join("+")];
    if (commands) down.commands = commands;
    let sentDown = false;
    try {
        const res = await sendKeyPress(target, down, () => { sentDown = true; });
        if (res?.__dialog) {
            releaseKeyQuietly(target, { type: "keyUp", ...fields });
            releaseAll();
            return { dialog: res.__dialog };
        }
        await sendKeyEvent(target, { type: "keyUp", ...fields });
        sentDown = false;
        for (const mod of [...held].reverse()) {
            bits &= ~MODIFIER_BITS[mod];
            await sendKeyEvent(target, { type: "keyUp", ...keyFields(KEY_DEFINITIONS[mod], bits) });
            held.splice(held.indexOf(mod), 1);
        }
    } catch (error) {
        // Arrêt d'urgence ou erreur : jamais une touche laissée enfoncée.
        if (sentDown) releaseKeyQuietly(target, { type: "keyUp", ...fields });
        releaseAll();
        throw error;
    }
    return { dialog: null, key: def.key, modifiers };
}

/**
 * Échéance de frappe donnée par le moteur (deadlineMs) : la frappe s'arrête avant que le transport n'abandonne, pour
 * un résultat partiel connu au lieu d'un délai dépassé à l'issue inconnue (texte à moitié tapé sur x.com, 24/11).
 */
function typingDeadline(params) {
    const ms = Number(params.deadlineMs);
    return Number.isFinite(ms) && ms > 0 ? Date.now() + ms : null;
}

function typingBudgetError(typed, total) {
    return `Typing stopped at its time limit (timeout) after ${typed} of ${total} characters were typed; no key was ` +
        `sent after them. Read the field, then send only the remaining characters (from character ${typed + 1}).`;
}

/**
 * Frappe touche par touche (keydown, keypress, beforeinput, input, keyup de confiance par caractère).
 * deadline (Date.now) : arrêt avant le caractère suivant une fois dépassée ({ stopped: true, typed }).
 */
async function typeCharacters(target, text, deadline = null) {
    await ensureFocusEmulation(target);
    let typed = 0;
    for (const ch of String(text)) {
        if (deadline !== null && Date.now() >= deadline) return { dialog: null, typed, stopped: true };
        if (ch === "\n") {
            const r = await pressKeyCombo(target, "Enter");
            if (r.dialog) return { dialog: r.dialog, typed };
            typed++;
            continue;
        }
        const def = characterKey(ch);
        const fields = keyFields(def, def.shift ? MODIFIER_BITS.Shift : 0);
        let sentDown = false;
        try {
            const down = await sendKeyPress(target, { type: "keyDown", ...fields, text: def.text, unmodifiedText: def.text }, () => { sentDown = true; });
            if (down?.__dialog) {
                releaseKeyQuietly(target, { type: "keyUp", ...fields });
                return { dialog: down.__dialog, typed };
            }
            await sendKeyEvent(target, { type: "keyUp", ...fields });
        } catch (error) {
            if (sentDown) releaseKeyQuietly(target, { type: "keyUp", ...fields });
            throw error;
        }
        typed++;
    }
    return { dialog: null, typed };
}

function keyList(raw) {
    if (raw === undefined || raw === null || raw === "") return [];
    if (Array.isArray(raw)) return raw.map(String).filter(Boolean);
    return [String(raw)];
}

function sameText(actual, expected, kind) {
    if (kind === "contenteditable") {
        const n = (s) => String(s === undefined || s === null ? "" : s).replace(/[\s ]+/g, " ").trim();
        return n(actual) === n(expected);
    }
    return String(actual === undefined || actual === null ? "" : actual) === String(expected);
}

function shortValue(value) {
    const text = String(value === undefined || value === null ? "" : value);
    return text.length > 500 ? `${headOf(text, 500)}…` : text;
}

// Valeur relue d'un champ, telle que l'agent la reçoit : marqueur pour un champ sensible (mot de passe, code, carte).
function shownValue(value, sensitive) {
    return sensitive ? LK.MASKED_VALUE : shortValue(value);
}

// Résultat d'une opération du kit de saisie (état, coche, option) : valeur masquée pour un champ sensible.
function maskEditState(state) {
    if (!state || typeof state !== "object" || !state.sensitive) return state;
    // Toutes les représentations de la valeur (texte du champ, option choisie), pas seulement value (Codex, 18/10).
    const masked = { ...state, value: LK.MASKED_VALUE };
    for (const key of ["text", "selectedValue", "selectedText"]) if (key in masked) masked[key] = LK.MASKED_VALUE;
    return masked;
}

/**
 * Repli sans débogueur : setter natif injecté par chrome.scripting (cadre principal), signalé comme tel.
 */
async function editJsFallback(tabId, locate, opts, reason) {
    const result = await mouseJsFallback(tabId, {
        phase: "edit", locate, op: "setValue", value: opts.value, append: !opts.replace
    }, reason, opts.timeoutMs);
    if (result.data) {
        const expected = opts.replace ? opts.value : null;
        result.data.verified = expected === null ? null : sameText(result.data.value, expected, result.data.kind);
        result.data.value = shownValue(result.data.value, result.data.sensitive);
        result.data.trusted_input = false;
        result.data.warning = "Debugger unavailable: value set by the native setter and synthetic events (isTrusted=false). Check the effect.";
        if (opts.keys.length) result.data.keys_not_sent = opts.keys;
    }
    return result;
}

/**
 * Saisie de confiance dans un champ (input, textarea, contenteditable) du cadre principal ou d'un cadre d'une autre
 * origine : focus par vrai clic CDP (ou DOM focus), remplacement par Ctrl+A réel (sélection JavaScript en repli),
 * texte par Input.insertText (ou touche par touche), touches spéciales, puis valeur relue (verified).
 * Repli setter natif signalé : débogueur indisponible, focus impossible, ou frappe restée sans aucun effet.
 */
async function typeIntoElement(tabId, locate, opts) {
    lastActionAt.set(tabId, Date.now());
    let target;
    try {
        target = await ensureDebugger(tabId);
    } catch (error) {
        if (opts.mode === "trusted") throw new Error(`Trusted typing impossible: debugger unavailable (${error.message || error})`);
        return await editJsFallback(tabId, locate, opts, error.message || String(error));
    }
    try {
        return await typeWithDebugger(target, locate, opts);
    } finally {
        scheduleDebuggerDetach(tabId);
    }
}

async function typeWithDebugger(target, locate, opts) {
    // Texte d'un seul bloc (insertText) : pas d'attente fixe de l'émulation du focus dans une iframe d'une autre
    // origine ; le clic de focus puis le texte sont refaits une fois après ce délai s'ils ne sont pas arrivés (banc du
    // 14/12 : 0,6 s par saisie). Touche par touche : l'attente fixe d'avant.
    const quick = !opts.perKey;
    const prep = await prepareAnywhere(target, locate, {
        // pointerdown : prouve, avec any et untouched, que le clic de focus n'est jamais arrivé (relance unique).
        probe: ["pointerdown", "keydown", "beforeinput", "input"], allowUnreachable: true, forEdit: true, timeoutMs: opts.timeoutMs, quickFocus: quick
    });
    if (prep?.__dialog) return { data: { ...dialogInterruption(prep.__dialog), method: "cdp" } };
    if (!prep?.success) return { error: prepareError(prep, locate) };
    const root = prep.root || rootOf(target);
    const ref = { probeRef: prep.probeId };
    const edit = async (op, extra) => {
        const res = await pageCall(root, { phase: "edit", locate: ref, op, ...(extra || {}) });
        if (res?.__dialog) throw Object.assign(new Error("dialog"), { dialog: res.__dialog });
        return res;
    };
    /** @type {Record<string, any>} */
    const base = {
        tagName: prep.tagName, id: prep.id, replace: opts.replace,
        ...(root.key !== "top" ? { frame: prep.frame, crossOriginFrame: true } : {}),
        ...(prep.recoveredMark ? { recovered_mark: prep.recoveredMark } : {}),
        ...(prep.note ? { note: prep.note } : {})
    };
    const finish = async (data) => {
        await releaseMouseProbes(root, [prep.probeId]);
        return { data };
    };
    try {
        let state = await edit("state");
        if (!state?.success) { await releaseMouseProbes(root, [prep.probeId]); return { error: state?.error || "Field not found" }; }
        base.kind = state.kind;
        if (state.kind === "select") {
            await releaseMouseProbes(root, [prep.probeId]);
            return { error: `<select>: use browser_select_option (same locator).` };
        }
        if (state.kind === "other") {
            await releaseMouseProbes(root, [prep.probeId]);
            return { error: `<${String(state.tagName || "element").toLowerCase()}> is not an input field (input, textarea or contenteditable).` };
        }
        if (state.disabled || state.readOnly) {
            await releaseMouseProbes(root, [prep.probeId]);
            return { error: `${state.disabled ? "Disabled" : "Read-only"} field: nothing typed.` };
        }
        if (state.kind === "picker" && opts.mode === "trusted") {
            await releaseMouseProbes(root, [prep.probeId]);
            return { error: `<input type=${state.type}>: trusted typing is not available for a picker field (date, time, color, range): use the default mode.` };
        }
        const before = state.value;
        const replace = opts.replace || state.kind === "picker";  // une date ou une heure se remplace, jamais ne s'ajoute
        const expected = replace ? opts.value : before + opts.value;
        const setter = async (reason) => {
            const res = await edit("setValue", { value: opts.value, append: !replace });
            const probe = await readMouseProbe(root, prep.probeId);
            return {
                data: {
                    success: true, ...base, method: "native_setter_fallback", fallback_reason: reason,
                    verified: sameText(res?.value, expected, state.kind), value: shownValue(res?.value, state.sensitive),
                    trusted_input: probe ? probe.seen.includes("input") : null,
                    ...(opts.keys.length ? { keys_not_sent: opts.keys } : {}),
                    warning: "Fallback: value set by the native setter and synthetic events (isTrusted=false), which some sites ignore. Check the effect."
                }
            };
        };
        if (opts.mode === "setter") return await setter("setter mode requested");
        if (state.kind === "picker") return await setter(`<input type=${state.type}>: picker field, value set as Playwright does`);

        // 1. Focus : vrai clic au point vérifié, sinon DOM focus. Première saisie d'un onglet, page principale : sans le
        // délai fixe de l'émulation du focus, comme le premier clic (performMouseAction). Le focus obtenu par le clic
        // prouve que la page reçoit les entrées ; sinon le délai est attendu, et le clic refait une fois seulement s'il
        // est prouvé perdu. Le texte, lui, n'est jamais envoyé deux fois.
        const first = quick && root.key === "top" && !prep.embeds && !focusEmulatedTabs.has(sessionKey(target));
        await ensureFocusEmulation(target, first);
        let focus = state.focused ? "already" : null;
        let settled = !first;
        if (!focus && prep.point) {
            const run = await runMouseSequence(target, mouseClickSequence(prep.point.x, prep.point.y, "left", 1), ...FOCUS_CLICK);
            if (run.dialog) return { data: { ...dialogInterruption(run.dialog), ...base, method: "cdp", ...pressNote(run) } };
            state = await edit("state");
            if (state.focused) focus = "click";
            for (let waited = 0; !focus && quick && root.sessionId && waited < FOCUS_EMULATION_CHILD_SETTLE_MS; waited += FOCUS_RETRY_STEP_MS) {
                await sleepMs(FOCUS_RETRY_STEP_MS);
                const again = await runMouseSequence(target, mouseClickSequence(prep.point.x, prep.point.y, "left", 1), ...FOCUS_CLICK);
                if (again.dialog) return { data: { ...dialogInterruption(again.dialog), ...base, method: "cdp", ...pressNote(again) } };
                state = await edit("state");
                if (state.focused) focus = "click";
            }
            if (!focus && first) {
                await sleepMs(FOCUS_EMULATION_SETTLE_MS);
                settled = true;
                // Focus et preuve lus après l'attente : le clic traité pendant celle-ci par une page occupée n'est pas refait.
                state = await edit("state");
                const seen = state.focused ? null : await readMouseProbe(root, prep.probeId, false);
                if (seen && seen.any === 0 && seen.untouched === true) {
                    const again = await runMouseSequence(target, mouseClickSequence(prep.point.x, prep.point.y, "left", 1), ...FOCUS_CLICK);
                    if (again.dialog) return { data: { ...dialogInterruption(again.dialog), ...base, method: "cdp", ...pressNote(again) } };
                    state = await edit("state");
                }
                if (state.focused) focus = "click";
            }
        }
        if (!focus) {
            state = await edit("focus");
            if (state.focused) focus = "dom";
        }
        if (!focus) {
            const reason = `focus not possible${prep.unreachable ? ` (${prep.unreachable})` : ""}`;
            if (opts.mode === "trusted") { await releaseMouseProbes(root, [prep.probeId]); return { error: `Trusted typing impossible: ${reason}` }; }
            return await setter(reason);
        }

        if (!settled && focus !== "click") await sleepMs(FOCUS_EMULATION_SETTLE_MS + FOCUS_EMULATION_SAFE_MS);

        // 2. Remplacement : Ctrl+A réel puis contrôle de la sélection ; ajout : caret en fin de texte.
        let selection = null;
        if (opts.replace && state.value.length) {
            const r = await pressKeyCombo(target, "Control+A");
            if (r.dialog) return { data: { ...dialogInterruption(r.dialog), ...base, method: "cdp" } };
            selection = "ctrl+a";
            const sel = await edit("selection");
            if (sel.allSelected === false) {
                await edit("selectAll");
                selection = "javascript";
            }
        } else if (!opts.replace) {
            await edit("caretEnd");
        }

        // 3. Texte : Input.insertText (beforeinput/input de confiance) ou touche par touche.
        if (opts.value.length) {
            if (opts.perKey) {
                const r = await typeCharacters(target, opts.value, opts.deadline ?? null);
                if (r.dialog) return { data: { ...dialogInterruption(r.dialog), ...base, method: "cdp", typedLength: r.typed } };
                if (r.stopped) {
                    await releaseMouseProbes(root, [prep.probeId]);
                    return { error: typingBudgetError(r.typed, [...opts.value].length) };
                }
            } else {
                assertNotStopped();
                const r = await sendCommandWatchingDialogs(target, "Input.insertText", { text: opts.value });
                if (r?.__dialog) return { data: { ...dialogInterruption(r.__dialog), ...base, method: "cdp" } };
            }
        } else if (opts.replace && state.value.length) {
            const r = await pressKeyCombo(target, "Backspace");
            if (r.dialog) return { data: { ...dialogInterruption(r.dialog), ...base, method: "cdp" } };
        }

        // 4. Relecture avant les touches finales (Entrée peut légitimement vider ou soumettre le champ).
        let after = await edit("state");
        let probe = await readMouseProbe(root, prep.probeId, false);
        for (let waited = 0; quick && root.sessionId && opts.value.length && probe && !probe.seen.includes("input")
            && sameText(after.value, before, state.kind) && waited < FOCUS_EMULATION_CHILD_SETTLE_MS; waited += FOCUS_RETRY_STEP_MS) {
            // Rien n'est arrivé (aucun input, valeur inchangée) : le texte encore, au plus jusqu'au délai d'avant.
            await sleepMs(FOCUS_RETRY_STEP_MS);
            assertNotStopped();
            const r = await sendCommandWatchingDialogs(target, "Input.insertText", { text: opts.value });
            if (r?.__dialog) return { data: { ...dialogInterruption(r.__dialog), ...base, method: "cdp" } };
            after = await edit("state");
            probe = await readMouseProbe(root, prep.probeId, false);
        }
        // Effet prouvé : un input de confiance (un beforeinput annulé par la page ne compte pas).
        const trustedInput = probe ? probe.seen.includes("input") : null;
        const verified = sameText(after.value, expected, state.kind);
        if (!verified && trustedInput === false && sameText(after.value, before, state.kind) && opts.mode !== "trusted") {
            return await setter("trusted typing had no effect on the field");
        }

        // 5. Touches spéciales et raccourcis.
        const pressed = [];
        for (const combo of opts.keys) {
            const r = await pressKeyCombo(target, combo);
            pressed.push(combo);
            if (r.dialog) return { data: { ...dialogInterruption(r.dialog), ...base, method: "cdp", verified, keys: pressed } };
        }
        /** @type {Record<string, any>} */
        const data = {
            success: true, ...base, method: "cdp", typing: opts.perKey ? "keys" : "insertText", focus, selection,
            verified, value: shownValue(after.value, state.sensitive || after.sensitive), trusted_input: trustedInput,
            trusted_events: probe ? [...new Set(probe.seen)].filter(type => type !== "pointerdown") : null
        };
        if (pressed.length) data.keys = pressed;
        if (!verified) {
            data.expected = shownValue(expected, state.sensitive || after.sensitive);
            data.warning = "Value read back differs from the expected value (input mask, filter or editor rewriting the text): check.";
        } else if (trustedInput) {
            // Saisie prouvée (valeur relue, événement de confiance) : sans ce qui n'apprend rien à l'agent, comme un clic.
            delete data.trusted_events;
            delete data.replace;
            if (data.selection === null) delete data.selection;
            if (!data.id) delete data.id;
        }
        return await finish(data);
    } catch (error) {
        if (error?.dialog) return { data: { ...dialogInterruption(error.dialog), ...base, method: "cdp" } };
        await releaseMouseProbes(root, [prep.probeId]);
        throw error;
    }
}

function typingMode(params) {
    const mode = String(params.mode || "auto").toLowerCase();
    if (!["auto", "trusted", "setter"].includes(mode)) throw new Error(`Unknown input mode '${params.mode}' (auto, trusted or setter)`);
    return mode;
}

function boolParam(value, fallback) {
    if (value === undefined || value === null || value === "") return fallback;
    if (typeof value === "string") return !["false", "0", "no", "non"].includes(value.toLowerCase());
    return !!value;
}

/** Line breaks as a field holds them: \r\n pressed Enter twice, and never matched the value read back. */
function fieldText(value) {
    return String(value ?? "").replace(/\r\n?/g, "\n");
}

/**
 * fill (remplace par défaut) et type (ajoute au texte existant par défaut) : frappe de confiance.
 */
async function fillElement(params, defaults = {}) {
    const tabId = await resolveTargetTab(params);
    const value = fieldText(params.value ?? params.text);
    let locate = defaults.locate || targetLocate(params, { allowActive: true, allowText: false });
    const perKey = boolParam(params.perKey !== undefined ? params.perKey : params.per_key, false);
    // Keys (Enter, or a line break typed key by key) act on the field's form. An engine older than visibleChecked reads the form
    // of the first match only for the accord of an outward action: with one, they keep going to that match.
    const pressesKeys = keyList(params.keys).length > 0 || (perKey && value.includes("\n"));
    if (!pressesKeys || params.visibleChecked === true) locate = fieldLocate(locate, params);
    return await typeIntoElement(tabId, locate, {
        value,
        replace: boolParam(params.replace, defaults.replace !== false),
        mode: typingMode(params),
        perKey,
        keys: keyList(params.keys),
        timeoutMs: mouseTimeout(params, defaults.timeoutMs || 1200),
        deadline: typingDeadline(params)
    });
}

/**
 * Frappe touche par touche dans l'élément qui a le focus, ou dans la cible donnée (locator, selector, mark).
 */
async function typeKeys(params) {
    const tabId = await resolveTargetTab(params);
    const text = fieldText(params.text);
    const locate = targetLocate(params, { allowText: false });
    const deadline = typingDeadline(params);
    if (locate) {
        return await typeIntoElement(tabId, locate, {
            value: text, replace: boolParam(params.replace, false), mode: "trusted", perKey: true,
            keys: keyList(params.keys), timeoutMs: mouseTimeout(params, 1200), deadline
        });
    }
    lastActionAt.set(tabId, Date.now());
    const target = await ensureDebugger(tabId);
    const r = await typeCharacters(target, text, deadline);
    if (r.dialog) return { data: { ...dialogInterruption(r.dialog), typedLength: r.typed } };
    // Jamais les touches finales (Entrée) après un texte incomplet : elles enverraient un message tronqué.
    if (r.stopped) return { error: typingBudgetError(r.typed, [...text].length) };
    for (const combo of keyList(params.keys)) {
        const k = await pressKeyCombo(target, combo);
        if (k.dialog) return { data: { ...dialogInterruption(k.dialog), typedLength: r.typed } };
    }
    return { data: { success: true, typedLength: r.typed, method: "cdp" } };
}

async function scrollPage(params = {}) {
    let tabId = await resolveTargetTab(params);
    // Onglet en arrière-plan : document caché, rendu et requestAnimationFrame suspendus, IntersectionObserver muet,
    // donc un fil infini (X, Reddit, LinkedIn, YouTube) ne charge plus la suite (mesuré le 26/10 sur x.com : 5 posts
    // sur 8 défilements). L'émulation du focus rend la page visible et active sans toucher à l'onglet ni à la fenêtre
    // de l'utilisateur (même mesure : visibilityState "visible", 21 posts ; Reddit : 3 → 24).
    const target = await ensureDebugger(tabId);
    await ensureFocusEmulation(target);

    const direction = String(params.direction || "down");
    const sign = direction === "up" || direction === "left" ? -1 : 1;
    const spec = {
        phase: "scroll",
        horizontal: direction === "left" || direction === "right",
        delta: sign * Math.abs(params.y !== undefined && params.y !== null ? Number(params.y) : 500),
        behavior: String(params.behavior || "instant")
    };
    // Panneau intérieur visé (locator, mark, selector) : lui ou son premier ancêtre défilable, dans son cadre.
    const locate = targetLocate(params, { allowText: false });
    let res;
    if (locate) {
        const start = Date.now();
        const timeoutMs = mouseTimeout(params, 1200);
        for (;;) {
            res = await locateAndRun(target, locate, (root, loc) => pageCall(root, { ...spec, locate: loc }));
            if (res?.__dialog || res?.success || !res?.notFound || Date.now() - start >= timeoutMs) break;
            await sleepMs(MOUSE_RETRY_MS);
        }
    } else {
        res = await pageCall(target, spec);
    }
    if (res?.__dialog) return { data: dialogInterruption(res.__dialog) };
    if (!res?.success) return { error: prepareError(res, locate) };
    // La page traite un défilement à l'image suivante (événement scroll, IntersectionObserver) : rendu avant la
    // réponse, sinon une liste virtualisée ou un fil infini lu juste après montrait l'état d'avant (banc du 13/12).
    if (await waitNextFrame(tabId, SCROLL_FIRST_FRAME_MS) === "timeout") {
        // Pas d'image en 250 ms : Chrome a cessé de dessiner cet onglet de fond, et la page n'a pas encore vu son
        // défilement (banc du 18/12 : 1 liste virtualisée sur 10 lue une position en retard, jusqu'à l'échec). Un flux
        // d'images minuscule, comme pour une capture, relance le rendu le temps d'une image.
        await withRenderingKept(target, () => waitNextFrame(tabId, SCROLL_SETTLE_MAX_MS));
    }
    return { data: res };
}

/** work() avec un flux d'images minuscule (jamais lu) qui garde le rendu d'un onglet de fond actif. */
async function withRenderingKept(target, work) {
    await acquireScreencast(target);
    try {
        return await work();
    } finally {
        await releaseScreencast(target);
    }
}
const SCROLL_SETTLE_MAX_MS = 600;
// Première attente, sans flux : un défilement qui se dessine tout seul répond en 220 ms au plus (banc du 18/12).
const SCROLL_FIRST_FRAME_MS = 250;

// Remise de secours de la barre de défilement après une capture d'élément au-delà de la vue (voir takeScreenshot).
const SCROLLBAR_RESTORE_FALLBACK_MS = 15000;
const SCREENSHOT_FORMATS = { png: "image/png", jpeg: "image/jpeg", jpg: "image/jpeg", webp: "image/webp" };
// Plus grande dimension d'image que Chrome sait rendre en une capture (limite de texture de Skia).
const FULL_PAGE_MAX_PX = 16384;

/**
 * Boîte d'un élément (repère de la vue, getBoundingClientRect) -> zone de Page.captureScreenshot, en repère de la
 * PAGE : défilement ajouté (Page.getLayoutMetrics, comme Puppeteer), sinon la capture d'une page défilée rognait
 * à côté de l'élément, puis zoom de la page appliqué. Partie hors du document (x ou y négatif) retirée.
 */
async function pageClip(target, rect) {
    let pageX = 0;
    let pageY = 0;
    let zoom = 1;
    try {
        const metrics = await chrome.debugger.sendCommand(target, "Page.getLayoutMetrics");
        /** @type {{ pageX?: number, pageY?: number }} */
        const view = metrics?.cssVisualViewport || metrics?.visualViewport || metrics?.cssLayoutViewport || metrics?.layoutViewport || {};
        pageX = Number(view.pageX) || 0;
        pageY = Number(view.pageY) || 0;
        // Zoom de la page (Ctrl + molette, zoom par défaut de Chrome) : la zone de capture est en pixels non zoomés.
        // Sans lui, Chrome à 90 % rognait à côté de l'élément (image blanche ; mesuré le 18/10).
        zoom = Number(metrics?.cssVisualViewport?.zoom) > 0 ? Number(metrics.cssVisualViewport.zoom) : 1;
    } catch (error) { swallowed("layout metrics for a clip", error); }
    let x = (Number(rect.x) + pageX) * zoom;
    let y = (Number(rect.y) + pageY) * zoom;
    let width = Number(rect.width) * zoom;
    let height = Number(rect.height) * zoom;
    if (x < 0) { width += x; x = 0; }
    if (y < 0) { height += y; y = 0; }
    return {
        x: Math.round(x), y: Math.round(y),
        width: Math.max(1, Math.round(width)), height: Math.max(1, Math.round(height)), scale: 1
    };
}

/**
 * Dans la page. Zones { l, t, r, b } du contenu de l'<iframe> fe, dans le repère du document qui le contient. Un cadre
 * transformé ou agrandi (lui ou un ancêtre) rend toute sa boîte : jamais une place calculée de travers.
 */
function liftBoxes(fe, boxes) {
    if (!boxes.length) return [];
    const win = fe.ownerDocument.defaultView;
    const rect = fe.getBoundingClientRect();
    for (let n = fe; n && n.nodeType === 1; n = n.assignedSlot || n.parentElement || (n.parentNode && n.parentNode.host) || null) {
        const st = win.getComputedStyle(n);
        if ([st.transform, st.rotate, st.scale, st.offsetPath].some(v => v && v !== "none" && !v.startsWith("matrix(1, 0, 0, 1, ")) || (st.zoom && Number(st.zoom) !== 1)) {
            return [{ l: Math.floor(rect.left), t: Math.floor(rect.top), r: Math.ceil(rect.left + rect.width), b: Math.ceil(rect.top + rect.height) }];
        }
    }
    const style = win.getComputedStyle(fe);
    const x = rect.left + (fe.clientLeft || 0) + (parseFloat(style.paddingLeft) || 0);
    const y = rect.top + (fe.clientTop || 0) + (parseFloat(style.paddingTop) || 0);
    return boxes.map(b => ({ l: Math.floor(b.l + x), t: Math.floor(b.t + y), r: Math.ceil(b.r + x), b: Math.ceil(b.b + y) }));
}

/**
 * Dans la page (monde isolé). on : champs sensibles rendus en disques, et rend { boxes : zones où un numéro a pu être dessiné,
 * fresh : champs remplis masqués pour la première fois } ; sinon l'ancien style est remis. Un cadre hors processus dessine de son côté : l'image peut montrer ce qu'il a dessiné
 * avant. S'ajoutent donc les places qu'un champ rempli avait depuis la première capture (déplacé, vidé ou retiré ensuite),
 * oubliées une fois quelques images dessinées ailleurs. unknown : l'utilisateur a vu ce cadre puis quitté l'onglet avant la
 * première capture ; ce qu'il montrait alors est inconnu tant qu'il n'a pas redessiné.
 */
function maskPageFields(on, kit, lift) {
    const saved = globalThis.__nexusCaptureMask || (globalThis.__nexusCaptureMask = []);
    const P = "-webkit-text-security";
    // Une page peut préparer une version à imprimer (beforeprint, matchMedia), carte comprise : masquée aussitôt, après ses écouteurs.
    const print = globalThis.__nexusPrintMask || (globalThis.__nexusPrintMask = { wins: new Map(), again: null });
    for (const [win, media] of print.wins) {
        try {
            win.removeEventListener("beforeprint", print.again);
            media?.removeEventListener("change", print.again);
        } catch (_) { /* frame gone: its listeners too */ }
    }
    print.wins.clear();
    if (!on) {
        const n = saved.length;
        for (const [el, value, priority] of saved.splice(0)) {
            try {
                if (el.style.getPropertyValue(P) !== "disc") continue;  // changé par la page depuis : à elle
                if (value) el.style.setProperty(P, value, priority); else el.style.removeProperty(P);
            } catch (_) { /* element gone or style locked: nothing left to restore */ }
        }
        return n;
    }
    const seen = new Set(saved.map(s => s[0]));
    let fields = 0;
    let fresh = 0;
    // Un pixel de marge ; un texte qui déborde de son élément compte aussi.
    const boxOf = (el) => {
        const rects = [el.getBoundingClientRect()];
        if (!/^(INPUT|TEXTAREA|SELECT)$/i.test(el.tagName)) {
            const range = el.ownerDocument.createRange();
            range.selectNodeContents(el);
            if (range.getBoundingClientRect) rects.push(range.getBoundingClientRect());
        }
        const shown = rects.filter(r => r && r.width > 0 && r.height > 0);
        return shown.length ? [{
            l: Math.floor(Math.min(...shown.map(r => r.left))) - 1, t: Math.floor(Math.min(...shown.map(r => r.top))) - 1,
            r: Math.ceil(Math.max(...shown.map(r => r.left + r.width))) + 1, b: Math.ceil(Math.max(...shown.map(r => r.top + r.height))) + 1
        }] : [];
    };
    const visit = (root, mask) => {
        const boxes = [];
        if (!root || !root.querySelectorAll) return boxes;
        const win = mask && root.defaultView;
        if (win && !print.wins.has(win)) {
            const media = win.matchMedia?.("print");
            print.wins.set(win, media);
            win.addEventListener("beforeprint", print.again);
            media?.addEventListener("change", print.again);
        }
        for (const el of root.querySelectorAll("*")) {
            if (el.shadowRoot) boxes.push(...visit(el.shadowRoot, mask));
            if (String(el.tagName).toUpperCase() === "IFRAME") {
                let doc = null;
                try { doc = el.contentDocument; } catch (_) { /* cross-origin frame: its document is not readable, skipped */ }
                boxes.push(...lift(el, visit(doc, mask)));
            }
            if (!el.style || String(el.type || "").toLowerCase() === "password" || !kit.sensitiveField(el)) continue;
            fields++;
            const filled = String((el.value ?? el.textContent) || "").length > 0;
            if (mask && !seen.has(el)) {
                saved.push([el, el.style.getPropertyValue(P), el.style.getPropertyPriority(P)]);
                seen.add(el);
                if (filled) fresh++;
            }
            if (mask) el.style.setProperty(P, "disc", "important");
            if (filled) boxes.push(...boxOf(el));
        }
        return boxes;
    };
    print.again = () => { visit(document, true); };
    const now = visit(document, true);
    // Rien n'est retenu dans la page principale : la capture la redessine toujours.
    if (globalThis.parent === globalThis.window) return { boxes: now, fresh };
    if (globalThis.innerWidth === 0 || globalThis.innerHeight === 0) return { boxes: [], fresh };
    let watch = globalThis.__nexusCardWatch;
    if (!watch) {
        if (!fields) return { boxes: now, fresh };
        const drawn = (then) => {
            let left = 5;
            const next = () => { if (left--) requestAnimationFrame(next); else then(); };
            next();
        };
        const places = [];
        const note = (boxes) => {
            const key = JSON.stringify(boxes);
            if (places.length && places.at(-1).key === key) return;
            const place = { key, boxes };
            places.push(place);
            if (places.length > 20) places.shift();
            if (places.length > 1) drawn(() => places.splice(0, places.indexOf(place)));
        };
        watch = globalThis.__nexusCardWatch = { places, note, unknown: false };
        const again = () => note(visit(document, false));
        for (const type of ["input", "scroll", "visibilitychange"]) document.addEventListener(type, again, true);
        // Annoncé après l'image où quelque chose a bougé : la place d'alors est notée avant la suivante.
        if (typeof PerformanceObserver === "function") new PerformanceObserver(again).observe({ type: "layout-shift" });
        if (document.visibilityState === "hidden" && performance.getEntriesByType("visibility-state").some(e => e.name === "visible")) {
            watch.unknown = true;
            drawn(() => { watch.unknown = false; });
        }
    }
    watch.note(now);
    return { boxes: [].concat(...watch.places.map(p => p.boxes)), fresh, unknown: watch.unknown };
}

/** maskPageFields pour une capture ou un PDF, dans un contexte racine ; état gardé dans le monde isolé : la page ne le voit pas. */
function captureMaskScript(on) {
    return `(${maskPageFields.toString()})(${on ? "true" : "false"}, ${on ? SENSITIVE_FIELD_EXPR : "null"}, ${liftBoxes.toString()})`;
}

/** Masque posé dans la page principale, cadres de même origine compris ; aucune image sans lui. Rend fresh (maskPageFields). */
async function maskMainPage(tabId) {
    const top = await evaluateIsolated({ tabId, code: captureMaskScript(true) });
    if (!Array.isArray(top?.data?.boxes)) {
        // Boîte de dialogue ou script refusé : aucune image d'une page dont les champs n'ont pas pu être masqués.
        throw new Error("Screenshot refused: sensitive fields cannot be masked in the page " +
            "(dialog open? browser_handle_dialog)");
    }
    return top.data.fresh;
}

// Délai laissé à un cadre occupé pour répondre ; au-delà, son contenu est inconnu. À la remise, rien n'attend sa réponse :
// il s'en acquitte dès qu'il est libre, avant toute demande suivante.
const FRAME_ANSWER_MAX_MS = 2000;
const FRAME_RESTORE_WAIT_MS = 500;

/**
 * Script on ou off dans chaque cadre d'une autre origine, tous à la fois : [{ root, boxes, fresh, unknown }], boxes nul sans réponse
 * sûre. Cadre dont l'arbre n'a pas été lu : jamais sûr, même s'il répond ensuite « aucun champ », car un cadre interne du
 * même processus peut tenir une carte (24/12 : 73 images avec le numéro en clair, cadre bloqué 2,5 à 3,6 s).
 * masked : cadres à qui le masque a été envoyé pendant cette capture. La remise va à chacun, même si l'arbre du cadre qui
 * le tient n'est pas relu à temps ; sinon son champ restait en points dans la page.
 */
async function maskFrames(target, on, masked, ms = on ? FRAME_ANSWER_MAX_MS : FRAME_RESTORE_WAIT_MS) {
    const code = captureMaskScript(on);
    const roots = (await listFrameRoots(target, ms)).slice(1);
    if (on) for (const root of roots) masked.set(root.key, root);
    else {
        const listed = new Set(roots.map(root => root.key));
        roots.push(...[...masked.values()].filter(root => !listed.has(root.key)));
    }
    return await Promise.all(roots.map(async (root) => {
        const answer = await answeredWithin(evaluateInFrame(root, code), ms);
        const value = answer === NO_ANSWER || root.partial ? null : answer?.value;
        const unknown = !!value?.unknown;
        return { root, boxes: !unknown && Array.isArray(value?.boxes) ? value.boxes : null, fresh: value?.fresh, unknown };
    }));
}

/**
 * Dans la page, sur un <iframe> (this) que la page principale dessine elle-même. lift : zones de son contenu dans le repère
 * du cadre racine de ce contexte (seen : seulement ce que l'<iframe> en montre). cover : ces zones découpées de l'<iframe> (clip-path), ou tout l'<iframe> retiré (opacité
 * nulle, boxes nul). held : la garde est toujours en place. off : style d'avant remis (par une minuterie si la remise
 * normale est bloquée). État gardé dans le monde isolé : la page ne le voit pas.
 */
function frameGuard(spec, lift) {
    const owner = this;
    const win = owner.ownerDocument.defaultView;
    if (spec.phase === "lift") {
        let boxes = spec.boxes;
        for (let fe = owner, depth = 0; fe && depth < 32; depth++) {
            boxes = lift(fe, boxes);
            const r = fe.getBoundingClientRect();
            if (spec.seen) {
                boxes = boxes.map(b => ({ l: Math.max(b.l, r.left), t: Math.max(b.t, r.top), r: Math.min(b.r, r.left + r.width), b: Math.min(b.b, r.top + r.height) }))
                    .filter(b => b.r > b.l && b.b > b.t);
            }
            try { fe = fe.ownerDocument.defaultView.frameElement; } catch (_) { fe = null; }
        }
        return { boxes };
    }
    const style = owner.style;
    const inPlace = () => {
        const guard = owner.__nexusGuard;
        const computed = win.getComputedStyle(owner);
        return !!guard && guard.props.every(([p, , , set]) => style.getPropertyValue(p) === set && style.getPropertyPriority(p) === "important")
            && (guard.veiled ? computed.opacity === "0" : String(computed.clipPath).startsWith("path("));
    };
    if (spec.phase === "held") return { ok: inPlace() };
    if (owner.__nexusGuard) owner.__nexusGuard.undo();
    if (spec.phase === "off") return { ok: true };
    const props = [["transition-property", "none"]];
    if (!spec.boxes) props.push(["opacity", "0"]);
    else {
        const computed = win.getComputedStyle(owner);
        if ((computed.clipPath && computed.clipPath !== "none") || (owner.currentCSSZoom || 1) !== 1) return { ok: false };
        // Zones qui se recouvrent réunies : la règle evenodd remontrerait leur partie commune.
        const holes = [];
        for (let box of spec.boxes) {
            for (let i = holes.length - 1; i >= 0; i--) {
                const h = holes[i];
                if (h.l >= box.r || h.r <= box.l || h.t >= box.b || h.b <= box.t) continue;
                box = { l: Math.min(h.l, box.l), t: Math.min(h.t, box.t), r: Math.max(h.r, box.r), b: Math.max(h.b, box.b) };
                holes.splice(i, 1);
                i = holes.length;
            }
            holes.push(box);
        }
        const x = (owner.clientLeft || 0) + (parseFloat(computed.paddingLeft) || 0);
        const y = (owner.clientTop || 0) + (parseFloat(computed.paddingTop) || 0);
        const area = (l, t, r, b) => `M ${l} ${t} H ${r} V ${b} H ${l} Z`;
        props.push(["clip-path", `path(evenodd, "${[area(-9999, -9999, 99999, 99999), ...holes.map(h => area(h.l + x, h.t + y, h.r + x, h.b + y))].join(" ")}")`]);
    }
    const hadStyle = owner.hasAttribute("style");
    const guard = { veiled: !spec.boxes, props: props.map(([p]) => [p, style.getPropertyValue(p), style.getPropertyPriority(p), ""]), undo: null };
    const timer = win.setTimeout(() => guard.undo(), 60000);
    guard.undo = () => {
        if (owner.__nexusGuard !== guard) return;
        owner.__nexusGuard = null;
        win.clearTimeout(timer);
        for (const [p, value, priority, set] of guard.props.slice().reverse()) {
            void win.getComputedStyle(owner).opacity;  // valeur d'avant appliquée avant de rendre la transition
            if (style.getPropertyValue(p) !== set) continue;  // changée par la page depuis : à elle
            if (value) style.setProperty(p, value, priority); else style.removeProperty(p);
        }
        if (!hadStyle && owner.getAttribute("style") === "") owner.removeAttribute("style");
    };
    owner.__nexusGuard = guard;
    props.forEach(([p, value], i) => {
        style.setProperty(p, value, "important");
        guard.props[i][3] = style.getPropertyValue(p);
    });
    return { ok: inPlace() };
}

/** frameGuard sur l'<iframe> du cadre root ; faux si elle échoue ou ne répond pas. */
async function guardCall(root, spec) {
    const res = await answeredWithin(ownerCall(root, spec, `function (spec) { return (${frameGuard.toString()}).call(this, spec, ${liftBoxes.toString()}); }`), FRAME_ANSWER_MAX_MS);
    if (res?.__dialog) throw new Error("Screenshot refused: dialog open (browser_handle_dialog).");
    return res === NO_ANSWER ? null : res;
}

/**
 * Un cadre hors processus dessine de son côté : la capture force une image neuve de la page, pas la sienne, et montrait
 * encore un numéro de carte en clair, même après l'attente de trois images du cadre (24/12 : 14 captures sur 470). Rien
 * ne dépend donc de lui : ses champs remplis sont découpés de l'<iframe> par la page principale, que la capture redessine
 * toujours. Défilement, zoom et échelle suivent d'eux-mêmes : la découpe est dans le repère de l'<iframe>.
 * Au moindre doute (cadre qui ne répond pas, champ qui bouge sans cesse, découpe refusée), l'<iframe> entier est retiré. read : réponses de maskFrames ; guards : clé -> { owner, boxes (nul : retiré), moved }. Rend vrai si une
 * garde a été posée ou changée : l'image prise avant n'est alors pas sûre.
 */
async function guardFrames(target, read, guards) {
    const wanted = new Map([...guards.values()].map(({ owner }) => [owner.key, { owner, boxes: [] }]));
    for (const { root, boxes } of read) {
        if (boxes && (!boxes.length || !root.sessionId)) continue;  // sans session à lui : dessiné par la page, masque compris
        // <iframe> le plus proche qui soit dessiné par la page principale elle-même.
        let owner = root;
        let lifted = boxes;
        while (owner.ownerTarget?.sessionId && owner.parent && owner.parent.key !== "top") {
            try {
                if (lifted) lifted = (await guardCall(owner, { phase: "lift", boxes: lifted }))?.boxes || null;
            } catch (error) { swallowed("field place in a nested frame", error); lifted = null; }
            owner = owner.parent;
        }
        const entry = wanted.get(owner.key) || { owner, boxes: [] };
        wanted.set(owner.key, entry);
        entry.boxes = entry.boxes && lifted && [...entry.boxes, ...lifted];
    }
    let changed = false;
    for (const { owner, boxes } of wanted.values()) {
        const before = guards.get(owner.key);
        const inside = (b) => before.boxes.some(c => c.l <= b.l && c.t <= b.t && c.r >= b.r && c.b >= b.b);
        let reason = "frame not reachable";
        try {
            if (before && (!before.boxes || boxes?.every(inside)) && (await guardCall(owner, { phase: "held" }))?.ok) continue;
            // Champ qui a bougé pendant une image : ses deux places découpées, une fois ; ensuite, tout le cadre.
            const moved = !!before;
            const attempts = !boxes || (moved && (!before.boxes || before.moved)) ? [null] : [moved ? [...before.boxes, ...boxes] : boxes, null];
            let done = false;
            for (const cut of attempts) {
                guards.set(owner.key, { owner, boxes: cut, moved });  // remis même si la réponse se perd
                done = !!(await guardCall(owner, { phase: "cover", boxes: cut }))?.ok;
                if (done) break;
            }
            changed = true;
            if (done) continue;
        } catch (error) { reason = error?.message || String(error); }
        // Retiré par la page entre-temps : plus rien à cacher ; ce qui le remplace est lu à son tour.
        if (!(await listFrameRoots(target, FRAME_ANSWER_MAX_MS)).some(r => r.frameId === owner.frameId)) { guards.delete(owner.key); continue; }
        throw new Error(`Screenshot refused: a card, code or password field in ${owner.label} could be neither masked nor ` +
            `left out of the image (${reason}): capture again.`);
    }
    return changed;
}

/**
 * L'image montre-t-elle bien la découpe ? Chrome a rendu une fois sur 366 (24/12, dessin par la carte graphique) une image
 * où seul le bord du trou était découpé. Un numéro ne peut pas se lire dans une zone sans aucun contour : c'est ce qui est
 * vérifié dans l'image, à la place de chaque trou. Rend les gardes dont ce n'est pas prouvé (fond bariolé, <iframe>
 * transformé, mise en page changée par la capture, image illisible).
 */
async function unprovenCuts(tabId, target, shot, guards) {
    const cuts = [...guards.values()].filter(g => g.boxes);
    if (!cuts.length) return [];
    let bitmap = null;
    try {
        const params = captureParams.get(shot);
        bitmap = await decodeImage(shot.data, SCREENSHOT_FORMATS[String(params.format || "png")]);
        const view = (await evaluateIsolated({ tabId, code: "[window.innerWidth, window.innerWidth - (document.documentElement.clientWidth || window.innerWidth)]" })).data;
        const area = params.clip || await pageClip(target, { x: 0, y: 0, width: view[0], height: 1 });
        const scale = bitmap.width / area.width;
        const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
        const ctx = canvas.getContext("2d", { willReadFrequently: true });
        ctx.drawImage(bitmap, 0, 0);
        const smooth = (rect, dx) => {
            // En retrait du bord : contour du trou, et bavures du JPEG.
            const edgeX = Math.min(10, rect.width * scale / 3);
            const edgeY = Math.min(10, rect.height * scale / 3);
            const x = Math.max(0, Math.floor((rect.x + dx - area.x) * scale + edgeX));
            const y = Math.max(0, Math.floor((rect.y - area.y) * scale + edgeY));
            const w = Math.min(bitmap.width, Math.ceil((rect.x + dx - area.x + rect.width) * scale - edgeX)) - x;
            const h = Math.min(bitmap.height, Math.ceil((rect.y - area.y + rect.height) * scale - edgeY)) - y;
            if (w <= 0 || h <= 0) return true;  // hors de l'image
            const data = ctx.getImageData(x, y, w, h).data;
            for (let i = 0; i < data.length; i++) {
                if ((i % (w * 4) >= 4 && Math.abs(data[i] - data[i - 4]) > 16) || (i >= w * 4 && Math.abs(data[i] - data[i - w * 4]) > 16)) return false;
            }
            return true;
        };
        const out = [];
        for (const guard of cuts) {
            const spots = (await guardCall(guard.owner, { phase: "lift", boxes: guard.boxes, seen: true }))?.boxes;
            let proven = !!spots;
            for (const b of spots || []) {
                const rect = await pageClip(target, { x: b.l, y: b.t, width: b.r - b.l, height: b.b - b.t });
                // La capture d'une page entière retire la barre de défilement : un contenu centré ou calé à droite se décale.
                proven &&= [0, view[1] / 2, view[1]].some(dx => smooth(rect, dx));
            }
            if (!proven) out.push(guard);
        }
        return out;
    } catch (error) {
        swallowed("cut fields looked for in the image", error);
        return cuts;
    } finally {
        if (typeof bitmap?.close === "function") bitmap.close();
    }
}

// Images reprises au plus, si la page change sans cesse ses cadres ou défait la garde.
const GUARD_ROUNDS_MAX = 5;
// Aucune reprise ne commence si elle risque de finir plus tard : le moteur abandonne à 20 s, remise des cadres comprise.
const GUARD_MAX_MS = 17000;

// Une seule fois par cadre : l'utilisateur l'a vu, puis a quitté l'onglet avant la première capture (voir maskPageFields).
const UNKNOWN_FRAME_MAX_MS = 1500;

async function captureGuarded(tabId, target, work, until, guards, masked) {
    let read = await maskFrames(target, true, masked);
    // Un cadre d'un onglet de fond ne dessine que pendant une capture : des images jetées le font dessiner.
    for (const last = Date.now() + UNKNOWN_FRAME_MAX_MS; read.some(r => r.unknown) && Date.now() < last; read = await maskFrames(target, true, masked)) {
        await work();
        await new Promise(resolve => { setTimeout(resolve, CAPTURE_NUDGE_MS); });
    }
    await guardFrames(target, read, guards);
    for (let round = 0, before = Date.now(); round < GUARD_ROUNDS_MAX; round++) {
        // Une reprise aussi longue que la précédente dépasserait l'échéance : refus clair plutôt qu'un délai du moteur.
        const took = Date.now() - before;
        before += took;
        if (before + took > until) break;
        // La page a pu ajouter un champ pendant la lecture des cadres.
        await maskMainPage(tabId);
        const result = await work();
        // Relu après l'image : un champ apparu ou qui a bougé, un cadre ajouté ou une garde défaite la font reprendre. Un onglet
        // de fond ne dessine que pour la capture : la page peut y ajouter une carte déjà remplie (requestAnimationFrame).
        const added = await maskMainPage(tabId);
        read = await maskFrames(target, true, masked);
        if (await guardFrames(target, read, guards) || added || read.some(r => r.fresh && !r.root.sessionId)) continue;
        const unproven = await unprovenCuts(tabId, target, result, guards);
        for (const { owner } of unproven) {
            guards.set(owner.key, { owner, boxes: null, moved: true });
            if (!(await guardCall(owner, { phase: "cover", boxes: null }))?.ok) throw new Error(`Screenshot refused: ${owner.label} could not be left out of the image: capture again.`);
        }
        if (unproven.length) continue;
        const labels = (veiled) => [...new Set([...guards.values()].filter(g => !g.boxes === veiled).map(g => g.owner.label))];
        const [blankedFields, hiddenFrames] = [labels(false), labels(true)];
        return { ...result, ...(blankedFields.length ? { blankedFields } : {}), ...(hiddenFrames.length ? { hiddenFrames } : {}) };
    }
    throw new Error("Screenshot refused: the page keeps changing its card, code or password fields or their frames, or answers too slowly: capture again.");
}

// Attente d'un cadre bloqué avant un PDF : le moteur abandonne à 20 s, impression comprise.
const PDF_MASK_MAX_MS = 15000;

/**
 * Un PDF est refait depuis le document : chaque cadre y imprime son masque, s'il l'a posé avant. Un cadre bloqué est donc
 * attendu (Chrome l'attendrait de toute façon pour imprimer) : l'impression demandée sans sa réponse passait devant le
 * masque, et le numéro sortait en clair (24/12 : 12 PDF sur 25, cadre bloqué 4,5 s). Toujours sans réponse : aucun PDF.
 * Tout est relu après l'impression, qui fait dessiner la page : une carte déjà remplie ajoutée alors sortait en clair.
 */
async function printGuarded(tabId, target, work, masked) {
    const until = Date.now() + PDF_MASK_MAX_MS;
    let result = null;
    for (;;) {
        // Un PDF long à imprimer est relu quand même.
        const left = Math.max(until - Date.now(), result ? FRAME_ANSWER_MAX_MS : 0);
        const read = left > 0 ? await answeredWithin(maskFrames(target, true, masked, left), left) : NO_ANSWER;
        if (read === NO_ANSWER) {
            throw new Error("PDF refused: a frame from another site did not answer, so its card, code or password fields could not be " +
                "masked (busy page, or dialog open: browser_handle_dialog). Try again later.");
        }
        if (!read.every(r => r.boxes || r.unknown)) {
            result = null;
            await sleepMs(100);  // cadre remplacé ou parti pendant la lecture : relu
            continue;
        }
        const added = await maskMainPage(tabId);
        if (result && !added && !read.some(r => r.fresh)) return result;
        if (result && Date.now() > until) throw new Error("PDF refused: the page keeps adding card, code or password fields: try again later.");
        result = await work();
    }
}

/**
 * work() (capture, PDF) exécuté avec les champs sensibles masqués (mot de passe affiché par un bouton « afficher », carte,
 * code), puis remis comme avant. image : work lit l'écran, voir guardFrames ; sinon un PDF, voir printGuarded.
 */
async function withSensitiveFieldsMasked(tabId, work, image = true) {
    // Une image à la fois par onglet : deux captures qui se chevauchaient partageaient le masquage, la première
    // finie remettait TOUS les champs en clair (et arrêtait le flux d'images) pendant que la seconde capturait.
    const previous = captureMaskQueues.get(tabId) || Promise.resolve();
    let release;
    const tail = previous.then(() => new Promise((resolve) => { release = resolve; }));
    captureMaskQueues.set(tabId, tail);
    await previous;
    try {
        const target = await ensureDebugger(tabId);
        const guards = new Map();
        const masked = new Map();
        try {
            await maskMainPage(tabId);
            return image ? await captureGuarded(tabId, target, work, Date.now() + GUARD_MAX_MS, guards, masked)
                : await printGuarded(tabId, target, work, masked);
        } finally {
            for (const { owner } of guards.values()) {
                await guardCall(owner, { phase: "off" }).catch(error => swallowed("frame shown again after a capture", error));
            }
            await evaluateIsolated({ tabId, code: captureMaskScript(false) }).catch(error => swallowed("fields shown again after a capture", error));
            await maskFrames(target, false, masked).catch(error => swallowed("fields shown again after a capture", error));
        }
    } finally {
        // previous est résolue : la promesse de tail est déjà créée, release est posé.
        await Promise.resolve();
        if (captureMaskQueues.get(tabId) === tail) captureMaskQueues.delete(tabId);
        release();
    }
}
const captureMaskQueues = new Map();  // tabId -> fin de la dernière image demandée sur cet onglet

// Attente bornée d'une page prête avant une capture (navigation, document, première image) : une seule échéance
// partagée par toutes les étapes d'une même capture, jamais une pause fixe.
const CAPTURE_SETTLE_MS = 5000;

/**
 * Avant une capture : une page en cours de navigation ou de chargement (onglet "loading", URL en attente, document
 * "loading" ou "interactive") est attendue jusqu'à la fin du chargement ou l'échéance. Sans cela, un clic qui
 * recharge la page suivi d'une capture donnait une image toute blanche (Partner Center, mesuré le 04/11).
 * Renvoie { deadline, loading } : loading vrai si la page chargeait encore à l'échéance.
 */
async function settleBeforeCapture(tabId) {
    const started = Date.now();
    const deadline = started + CAPTURE_SETTLE_MS;
    for (;;) {
        let loading;
        try {
            const tab = await chrome.tabs.get(tabId);
            loading = !!tab?.pendingUrl || tab?.status === "loading";
            if (!loading) {
                const state = await evaluateIsolated({ tabId, code: "document.readyState" });
                loading = state?.data === "loading" || state?.data === "interactive";
            }
        } catch (error) {
            // Onglet fermé : rien à attendre (la capture attendait 5 s puis échouait ailleurs).
            if (TAB_GONE.test(String(error?.message || ""))) throw new Error(tabGoneMessage(tabId));
            // Contexte détruit par la navigation en cours : la nouvelle page n'est pas encore là.
            loading = true;
        }
        if (!loading) return { deadline, loading: false };
        // Boîte de dialogue ouverte : rien à attendre, la capture la signale (champs sensibles non masquables).
        if (pendingDialogs.has(tabId) || Date.now() >= deadline) return { deadline, loading: !pendingDialogs.has(tabId) };
        await sleepMs(pollMs(started));
    }
}

/**
 * Dans la page (monde isolé) : promesse résolue une fois l'image suivante dessinée (deux requestAnimationFrame : la
 * première ouvre l'image, la seconde suit son rendu), ou à l'échéance.
 */
function nextFrameScript(ms) {
    return `new Promise((resolve) => {
        const timer = setTimeout(() => resolve("timeout"), ${Math.max(0, Math.round(ms))});
        const finish = () => { clearTimeout(timer); resolve("frame"); };
        if (typeof requestAnimationFrame !== "function") return finish();
        requestAnimationFrame(() => requestAnimationFrame(finish));
    })`;
}

async function waitNextFrame(tabId, ms) {
    try {
        const res = await evaluateIsolated({ tabId, code: nextFrameScript(ms) });
        return typeof res?.data === "string" ? res.data : "unknown";
    } catch (_) {
        return "unknown";
    }
}

function decodeImage(base64, mimeType) {
    return createImageBitmap(new Blob([Uint8Array.from(atob(base64), c => c.charCodeAt(0))], { type: mimeType || "image/png" }));
}

/**
 * Image d'une seule couleur (tous les pixels identiques) : vrai ou faux ; null quand l'image ne peut pas être lue
 * (pas d'OffscreenCanvas, image illisible).
 */
async function isUniformImage(base64, mimeType) {
    if (typeof OffscreenCanvas === "undefined" || typeof createImageBitmap === "undefined" || !base64) return null;
    try {
        const bitmap = await decodeImage(base64, mimeType);
        const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
        const ctx = canvas.getContext("2d");
        ctx.drawImage(bitmap, 0, 0);
        const pixels = ctx.getImageData(0, 0, bitmap.width, bitmap.height).data;
        const words = new Uint32Array(pixels.buffer, pixels.byteOffset, Math.floor(pixels.byteLength / 4));
        for (let i = 1; i < words.length; i++) if (words[i] !== words[0]) return false;
        return true;
    } catch (_) {
        return null;
    }
}

/** Indicateurs d'une capture prise sur une page pas prête, avec la marche à suivre : jamais un blanc silencieux. */
function captureReadiness(settle, shot) {
    const out = {};
    const notes = [];
    if (settle?.loading) {
        out.page_loading = true;
        notes.push(`The page was still loading after ${CAPTURE_SETTLE_MS / 1000} s: the image may be incomplete (browser_wait_load, then capture again).`);
    }
    if (shot?.blank) {
        out.blank = true;
        notes.push("The image is a single solid color: the page shows nothing yet or is blank (browser_wait_for the expected content, then capture again).");
    }
    if (shot?.blankedFields) {
        out.blanked_fields = shot.blankedFields;
        notes.push("The filled card, code or password fields of the frames in blanked_fields are cut out of the image: blank there does not mean empty.");
    }
    if (shot?.hiddenFrames) {
        out.hidden_frames = shot.hiddenFrames;
        notes.push("The frames in hidden_frames may show a card, code or password whose place or cut is not certain (moving, transformed, too busy, drawn over...): they are left out of the image (a later capture may show them).");
    }
    if (notes.length) out.note = notes.join(" ");
    return out;
}

/**
 * Page.captureScreenshot d'un onglet de fond, sans le mettre au premier plan. La capture force elle-même une image
 * neuve de la page (un changement fait juste avant y est), mais Chrome ne la livre qu'au dessin suivant de sa propre
 * fenêtre : fenêtre immobile, elle attendait 1 à 6 s, parfois 20 (mesuré les 18/10 et 23/12). Redemander le flux
 * d'images minuscule de l'onglet provoque ce dessin ; il est redemandé tant que la capture n'est pas livrée (6 images
 * d'écran environ : 50 ms à 120 Hz, 600 ms quand Chrome ne dessine plus qu'à 10 Hz, écran éteint). La page n'en voit
 * rien : ni visibilité ni focus ne changent, ce que ferait Emulation.setFocusEmulationEnabled, sans gain mesuré.
 * Page qui contient un cadre hors processus : la capture peut rester bloquée 17 à 30 s, quoi qu'on redemande (24/12 :
 * jusqu'à une sur deux). Seule une capture d'une autre zone la débloque, à chaque fois : elle donne une surface neuve à la
 * page. Celle-ci finie, l'image est reprise : prise pendant ce changement, elle montrait l'autre zone. Une capture lente
 * n'est pas une capture bloquée : rien n'est débloqué tant que la page elle-même ne répond pas ; ensuite, la reprise et les
 * captures suivantes de l'onglet attendent le double de la durée constatée, et l'image n'est plus jamais jetée quand
 * l'échéance ne laisse pas ce temps. Une seule capture à la fois par onglet, pour la même raison.
 */
async function sendCapture(target, params) {
    const key = captureTargetKey(target);
    const turn = (captureTurns.get(key) || Promise.resolve()).then(async () => {
        const until = Date.now() + CAPTURE_NUDGE_MAX_MS;
        for (;;) {
            const started = Date.now();
            const shot = await deliverCapture(target, params, until, Math.max(CAPTURE_STUCK_MS, (captureDurations.get(key) || 0) * 2));
            captureDurations.set(key, Date.now() - started);
            if (shot.image) return shot.image;
        }
    });
    const tail = turn.then(() => {}, () => {});
    captureTurns.set(key, tail);
    tail.then(() => { if (captureTurns.get(key) === tail) captureTurns.delete(key); });
    return await turn;
}
const captureDurations = new Map();  // onglet (captureTargetKey) -> durée de sa dernière capture (ms)
const captureTurns = new Map();  // onglet (captureTargetKey) -> fin de la dernière capture demandée

/** Une capture menée à bien ; image nulle si elle a dû être débloquée au bout de stuck ms (à reprendre). */
async function deliverCapture(target, params, until, stuck) {
    let pending = 1;
    const done = () => { pending--; };
    const shot = chrome.debugger.sendCommand(target, "Page.captureScreenshot", params);
    let settled = shot.then(done, done);
    let unblocking = false;
    let asked = false;
    let answered = false;
    if (await captureScreencasts.get(captureTargetKey(target))?.started) {
        // Au-delà de l'échéance (page bloquée, boîte de dialogue), la capture est seulement attendue.
        const started = Date.now();
        const stuckAt = hasChildFrames(target.tabId) ? started + stuck : Infinity;
        for (let delay = CAPTURE_NUDGE_MS; Date.now() < until; delay = Math.min(delay * 1.5, 100)) {
            // Pas sleepMs : une capture est une lecture, permise pendant l'arrêt d'urgence.
            await Promise.race([settled, new Promise(resolve => { setTimeout(resolve, delay); })]);
            if (!pending) break;
            if (!asked && Date.now() >= stuckAt) {
                asked = true;
                chrome.debugger.sendCommand(target, "Runtime.evaluate", { expression: "1", returnByValue: true })
                    .then(() => { answered = true; }, error => swallowed("page asked during a slow capture", error));
            }
            // Reste-t-il le temps d'une reprise deux fois plus longue ?
            if (answered && !unblocking && Date.now() + (Date.now() - started) * 2 <= until) {
                unblocking = true;
                const area = chrome.debugger.sendCommand(target, "Page.captureScreenshot", UNBLOCKING_CAPTURE)
                    .catch(error => swallowed("capture asked to unblock another", error));
                pending++;
                settled = Promise.all([settled, area.then(done)]).then(() => {});
            }
            // Refusé : la capture et son déblocage sont attendus quand même.
            await askDrawing(target).catch(error => swallowed("screencast asked again during a capture", error));
        }
    }
    const image = await shot;
    await settled;
    return { image: unblocking ? null : image };
}
/**
 * Le flux de target redemandé : c'est la demande qui fait dessiner Chrome. Depuis Chrome 159, une seconde demande est refusée
 * tant que le flux tourne (« Screencast is already active ») : il est alors arrêté puis redemandé.
 */
async function askDrawing(target) {
    if (!screencastStopsFirst) {
        try {
            await chrome.debugger.sendCommand(target, "Page.startScreencast", RENDERING_SCREENCAST);
            return;
        } catch (error) {
            if (!/already active/i.test(String(error?.message || error))) throw error;
            screencastStopsFirst = true;
        }
    }
    await chrome.debugger.sendCommand(target, "Page.stopScreencast");
    await chrome.debugger.sendCommand(target, "Page.startScreencast", RENDERING_SCREENCAST);
}
let screencastStopsFirst = false;
const hasChildFrames = (tabId) => [...(childSessions.get(tabId)?.values() || [])].some(info => info.type === "iframe");
const CAPTURE_NUDGE_MS = 16;
// Une capture normale arrive en 0,6 s au plus, écran éteint.
const CAPTURE_STUCK_MS = 1000;
const UNBLOCKING_CAPTURE = { format: "jpeg", quality: 1, clip: { x: 0, y: 0, width: 16, height: 16, scale: 1 } };
const CAPTURE_NUDGE_MAX_MS = 20000;

// Contenu affiché par un script juste après le chargement : une image d'une seule couleur est reprise pendant ce temps
// (Chrome peut retarder d'une seconde les minuteries d'un onglet de fond).
const CAPTURE_BLANK_MAX_MS = 1500;

/**
 * Capture d'un onglet de fond, flux d'images tenu le temps de la capture. settle (settleBeforeCapture) : une image
 * d'une seule couleur est reprise jusqu'à ce qu'elle montre quelque chose, pendant 1,5 s, ou jusqu'à l'échéance si la page
 * n'a encore peint aucun contenu ; shot.blank dit une image restée d'une seule couleur.
 */
async function captureScreenshot(target, params, settle = null) {
    await acquireScreencast(target);
    try {
        let shot = await sendCapture(target, params);
        captureParams.set(shot, params);
        if (!settle) return shot;
        const mimeType = SCREENSHOT_FORMATS[String(params?.format || "png")];
        const started = Date.now();
        let uniform = await isUniformImage(shot?.data, mimeType);
        while (uniform) {
            const left = Math.min(settle.deadline, started + CAPTURE_BLANK_MAX_MS) - Date.now();
            if (left <= 0 && (Date.now() >= settle.deadline || await contentPainted(target.tabId))) break;
            await new Promise(resolve => { setTimeout(resolve, pollMs(started, 250)); });
            shot = await sendCapture(target, params);
            uniform = await isUniformImage(shot?.data, mimeType);
        }
        if (uniform) shot = { ...shot, blank: true };
        captureParams.set(shot, params);
        return shot;
    } finally {
        await releaseScreencast(target);
    }
}

const captureParams = new WeakMap();  // image rendue par captureScreenshot -> paramètres de sa capture

/** La page a déjà peint un contenu (texte, image) ; vrai aussi quand elle ne le dit pas. */
async function contentPainted(tabId) {
    try {
        const res = await evaluateIsolated({ tabId, code: `performance.getEntriesByType("paint").some(e => e.name === "first-contentful-paint")` });
        return res?.data !== false;
    } catch (_) {
        return true;
    }
}

async function takeScreenshot(params = {}) {
    let tabId = await resolveTargetTab(params);
    const format = String(params.format || "png").toLowerCase();
    const mimeType = SCREENSHOT_FORMATS[format];
    if (!mimeType) throw new Error(`Unknown screenshot format: ${params.format} (png, jpeg or webp)`);
    const cdpFormat = format === "jpg" ? "jpeg" : format;

    const target = await ensureDebugger(tabId);
    const settle = await settleBeforeCapture(tabId);

    if (params.region) {
        // Zone de la vue (pixels CSS de la vue) agrandie : clip.scale (1/4 à 4) choisi par le serveur pour que l'image
        // tienne dans les plafonds de la règle commune ; lire un petit texte sans envoyer tout l'écran en grand.
        const r = params.region;
        const values = [r.x, r.y, r.width, r.height].map(Number);
        if (values.some(v => !Number.isFinite(v)) || values[2] <= 0 || values[3] <= 0) {
            return { error: "Invalid region: {x, y, width, height} in CSS pixels of the view." };
        }
        const scale = Math.min(4, Math.max(0.25, Number(params.scale) || 1));
        const clip = { ...(await pageClip(target, { x: values[0], y: values[1], width: values[2], height: values[3] })), scale };
        const shot = await withSensitiveFieldsMasked(tabId, () => captureScreenshot(target, { format: cdpFormat, clip }, settle));
        let zoom = 1;
        try {
            const metrics = await chrome.debugger.sendCommand(target, "Page.getLayoutMetrics");
            if (Number(metrics?.cssVisualViewport?.zoom) > 0) zoom = Number(metrics.cssVisualViewport.zoom);
        } catch (error) { swallowed("page zoom for an element screenshot", error); }
        const ratio = await evaluateIsolated({ tabId, code: "window.devicePixelRatio" });
        const devicePixelRatio = Number(ratio?.data) > 0 ? Number(ratio.data) : null;
        return { data: { dataUrl: `data:${mimeType};base64,${shot.data}`, mimeType, clip, zoom, devicePixelRatio, ...captureReadiness(settle, shot) } };
    }

    if (params.selector) {
        const sel = JSON.stringify(params.selector);
        const elRect = await evaluateIsolated({
            tabId,
            code: `(() => {
                const selector = ${sel};
                function findIn(root) {
                    if (!root) return null;
                    if (typeof selector === "string" && selector.startsWith("#") && /^[0-9]+$/.test(selector.slice(1))) {
                        const markNum = parseInt(selector.slice(1));
                        if (window.__nexus_som_elements && window.__nexus_som_elements.has(markNum)) {
                            return window.__nexus_som_elements.get(markNum);
                        }
                    }
                    if (root.querySelectorAll) {
                        try {
                            const els = root.querySelectorAll(selector);
                            if (els.length > 0) return els[0];
                        } catch (e) { /* invalid selector for this document: not found here */ }
                    }
                    if (root.querySelectorAll) {
                        for (const child of root.querySelectorAll("*")) {
                            if (child.shadowRoot) {
                                const found = findIn(child.shadowRoot);
                                if (found) return found;
                            }
                        }
                    }
                    return null;
                }
                const el = findIn(document);
                if (!el) return null;
                // Élément gardé dans le monde isolé : la remesure (élément au-delà de la vue) vise exactement le même,
                // composants (Shadow DOM) et repères compris.
                globalThis.__nexusCaptureTarget = el;
                globalThis.__nexusCaptureBox = ${SENSITIVE_FIELD_EXPR}.pageBox;
                el.scrollIntoView({ behavior: "instant", block: "center" });
                const r = globalThis.__nexusCaptureBox(el);
                if (r.width <= 0 || r.height <= 0) return null;
                return {
                    x: r.x, y: r.y, width: r.width, height: r.height,
                    viewWidth: document.documentElement?.clientWidth, viewHeight: document.documentElement?.clientHeight,
                    devicePixelRatio: window.devicePixelRatio
                };
            })()`
        });
        if (elRect?.data) {
            let rect = elRect.data;
            // captureBeyondViewport retire l'espace de la barre de défilement : la page se décale PENDANT la capture
            // (zone mesurée avant, image rognée à côté ; relevé par Codex le 24/10). Seulement pour un élément qui
            // dépasse vraiment la vue, et alors mesuré dans cette géométrie-là : barre masquée (scrollbar-width: none
            // sur <html>) le temps de la mesure et de la capture. Seule cette propriété est notée puis remise (les
            // autres styles, même changés par la page entre-temps, restent) ; une remise de secours part toute seule
            // (minuterie du monde isolé) si la remise normale est bloquée, par une boîte de dialogue par exemple.
            const inView = rect.viewWidth > 0 && rect.viewHeight > 0 && rect.x >= 0 && rect.y >= 0
                && rect.x + rect.width <= rect.viewWidth && rect.y + rect.height <= rect.viewHeight;
            let restoreScrollbar = null;
            if (!inView) {
                const measured = await evaluateIsolated({
                    tabId,
                    code: `(() => {
                        const root = document.documentElement, P = "scrollbar-width";
                        if (!root || !root.style || typeof root.style.getPropertyValue !== "function") return { applied: false };
                        // Remise encore en attente d'une capture précédente (boîte de dialogue fermée, nouvel essai
                        // avant la minuterie) : faite AVANT de noter l'état, sinon « none » serait pris pour l'origine
                        // (relevé par Codex le 24/10).
                        if (typeof globalThis.__nexusScrollbarRestore === "function") globalThis.__nexusScrollbarRestore();
                        const state = {
                            value: root.style.getPropertyValue(P), priority: root.style.getPropertyPriority(P),
                            hadStyle: typeof root.hasAttribute === "function" && root.hasAttribute("style"), done: false
                        };
                        // Remise liée à CETTE capture (sa minuterie n'appelle jamais celle d'une autre), idempotente.
                        const restore = () => {
                            if (state.done) return true;
                            state.done = true;
                            if (state.value) root.style.setProperty(P, state.value, state.priority);
                            else root.style.removeProperty(P);
                            if (!state.hadStyle && root.getAttribute("style") === "") root.removeAttribute("style");
                            if (globalThis.__nexusScrollbarRestore === finish) globalThis.__nexusScrollbarRestore = null;
                            return true;
                        };
                        const timer = typeof setTimeout === "function" ? setTimeout(restore, ${SCROLLBAR_RESTORE_FALLBACK_MS}) : null;
                        const finish = () => { if (timer !== null && typeof clearTimeout === "function") clearTimeout(timer); return restore(); };
                        globalThis.__nexusScrollbarRestore = finish;
                        root.style.setProperty(P, "none");
                        const el = globalThis.__nexusCaptureTarget;
                        const r = el && el.isConnected !== false ? globalThis.__nexusCaptureBox(el) : null;
                        return { applied: true, rect: r && r.width > 0 && r.height > 0 ? { x: r.x, y: r.y, width: r.width, height: r.height } : null };
                    })()`
                });
                // Boîte de dialogue ouverte par la page pendant la mesure : aucune capture (elle attendrait la boîte),
                // l'interruption est rendue telle quelle ; la minuterie remet la barre dès la boîte fermée.
                if (measured?.data?.dialogOpened) return measured;
                if (measured?.data?.applied) {
                    restoreScrollbar = async () => {
                        const done = await evaluateIsolated({
                            tabId, code: "globalThis.__nexusScrollbarRestore ? globalThis.__nexusScrollbarRestore() : true"
                        }).catch(() => null);
                        if (done?.data !== true) console.log("[NexusBrowser] Scrollbar restore deferred to the isolated-world timer.");
                    };
                }
                if (measured?.data?.applied && !measured.data.rect) {
                    await restoreScrollbar();
                    // Jamais une zone périmée annoncée juste : l'élément a disparu ou changé pendant la mesure.
                    return { error: "Element moved or disappeared while measuring the screenshot: try again." };
                }
                if (measured?.data?.rect) rect = { ...rect, ...measured.data.rect };
            }
            const clip = await pageClip(target, rect);
            let shot;
            try {
                shot = await withSensitiveFieldsMasked(tabId, () => captureScreenshot(target, {
                    format: cdpFormat,
                    clip,
                    captureBeyondViewport: !inView
                }, settle));
            } finally {
                if (restoreScrollbar) await restoreScrollbar();
            }
            // clip est en pixels CSS × zoom de la page (pageClip) : zoom rendu pour revenir aux pixels CSS.
            let zoom = 1;
            try {
                const metrics = await chrome.debugger.sendCommand(target, "Page.getLayoutMetrics");
                if (Number(metrics?.cssVisualViewport?.zoom) > 0) zoom = Number(metrics.cssVisualViewport.zoom);
            } catch (error) { swallowed("page zoom for a full-page screenshot", error); }
            const devicePixelRatio = Number(rect.devicePixelRatio) > 0 ? Number(rect.devicePixelRatio) : null;
            return { data: { dataUrl: `data:${mimeType};base64,${shot.data}`, mimeType, clip, zoom, devicePixelRatio, ...captureReadiness(settle, shot) } };
        } else {
            return { error: "Element not found for screenshot selector: " + params.selector };
        }
    }

    if (params.fullPage) {
        // Page entière (comme Puppeteer fullPage) : taille du contenu en pixels CSS, zoom de la page appliqué comme
        // pour un élément (pageClip), hauteur bornée à la taille d'image maximale de Chrome.
        const metrics = await chrome.debugger.sendCommand(target, "Page.getLayoutMetrics");
        /** @type {{ width?: number, height?: number }} */
        const size = metrics?.cssContentSize || metrics?.contentSize || {};
        const zoom = Number(metrics?.cssVisualViewport?.zoom) > 0 ? Number(metrics.cssVisualViewport.zoom) : 1;
        const width = Math.min(Math.max(1, Math.ceil(Number(size.width) || 0)), Math.floor(FULL_PAGE_MAX_PX / zoom));
        const fullHeight = Math.max(1, Math.ceil(Number(size.height) || 0));
        const height = Math.min(fullHeight, Math.floor(FULL_PAGE_MAX_PX / zoom));
        const clip = { x: 0, y: 0, width: Math.round(width * zoom), height: Math.round(height * zoom), scale: 1 };
        const shot = await withSensitiveFieldsMasked(tabId, () => captureScreenshot(target, {
            format: cdpFormat, clip, captureBeyondViewport: true
        }, settle));
        const ratio = await evaluateIsolated({ tabId, code: "window.devicePixelRatio" });
        const devicePixelRatio = Number(ratio?.data) > 0 ? Number(ratio.data) : null;
        return { data: {
            dataUrl: `data:${mimeType};base64,${shot.data}`, mimeType, clip, zoom, devicePixelRatio,
            fullPage: { width, height, truncated: height < fullHeight || width < Math.ceil(Number(size.width) || 0) },
            ...captureReadiness(settle, shot)
        } };
    }

    const shot = await withSensitiveFieldsMasked(tabId, () => captureScreenshot(target, { format: cdpFormat }, settle));
    const ratio = await evaluateIsolated({ tabId, code: "window.devicePixelRatio" });
    const devicePixelRatio = Number(ratio?.data) > 0 ? Number(ratio.data) : null;
    return { data: { dataUrl: `data:${mimeType};base64,${shot.data}`, mimeType, devicePixelRatio, ...captureReadiness(settle, shot) } };
}

/**
 * Headless PDF Generation directly via CDP Page.printToPDF
 */
async function printToPdf(params = {}) {
    let tabId = await resolveTargetTab(params);

    const target = await ensureDebugger(tabId);
    const pdfData = await withSensitiveFieldsMasked(tabId, () => chrome.debugger.sendCommand(target, "Page.printToPDF", {
        landscape: params.landscape || false,
        displayHeaderFooter: params.displayHeaderFooter || false,
        printBackground: true,
        scale: params.scale !== undefined ? Number(params.scale) : 1.0,
        paperWidth: params.paperWidth !== undefined ? Number(params.paperWidth) : 8.27,
        paperHeight: params.paperHeight !== undefined ? Number(params.paperHeight) : 11.69
    }), false);

    return { data: { pdfBase64: pdfData.data, mimeType: "application/pdf" } };
}

/**
 * Boîte de dialogue ouverte dans un onglet du client (type, message, adresse de la page), sans y répondre ni toucher à la
 * page : lue par le moteur avant d'accepter. dialog null : aucune connue ici (jamais la preuve qu'il n'y en a pas : une
 * boîte ouverte avant un redémarrage du service worker n'est pas revue).
 */
async function pendingDialog(params = {}) {
    const dialog = pendingDialogs.get(await resolveTargetTab(params));
    return { data: { dialog: dialog ? { ...publicDialog(dialog), origin: tabOrigin(dialog.url) } : null } };
}

async function handleJsDialog(params = {}) {
    // tab_id obligatoire : sans lui, l'agent répondrait peut-être à la boîte d'un autre agent ou de Julien.
    const tabId = await resolveTargetTab(params);
    const dialog = pendingDialogs.get(tabId) || null;
    const accept = params.accept !== false;
    const promptText = params.promptText !== undefined && params.promptText !== null
        ? String(params.promptText)
        : (params.prompt_text !== undefined && params.prompt_text !== null ? String(params.prompt_text) : "");
    const root = await ensureDebugger(tabId);
    // Boîte ouverte dans une iframe hors processus : la réponse part par la session de ce cadre.
    const target = dialog?.sessionId ? { tabId, sessionId: dialog.sessionId } : root;
    try {
        await chrome.debugger.sendCommand(target, "Page.handleJavaScriptDialog", { accept, promptText });
    } catch (error) {
        if (!dialog || !/No dialog is showing/i.test(String(error?.message || error))) throw error;
        // Déjà fermée (par l'utilisateur, ou avec une session du débogueur) : oubliée, sinon l'onglet restait bloqué.
        if (pendingDialogs.get(tabId) === dialog) pendingDialogs.delete(tabId);
        return { error: `The ${dialog.type} dialog of tab ${tabId} is already closed: no answer was given to it. The tab is usable ` +
            "again; read the page to see what happened." };
    }
    pendingDialogs.delete(tabId);
    return { data: { success: true, tabId, accepted: accept, dialog: dialog ? publicDialog(dialog) : null } };
}

// Commandes CDP brutes PERMISES (browser_cdp_send) : lecture de la page, captures, entrées et affichage de l'onglet de
// l'agent. Tout le reste est refusé (liste fermée, nom exact) : cookies et stockage (Storage.clearDataForOrigin
// déconnecterait Julien), corps et données POST des requêtes (mots de passe), Network.loadNetworkResource / IO.read,
// Fetch (onglet bloqué), scripts injectés à chaque document (Page.addScriptToEvaluateOnNewDocument), navigation
// (file://), téléchargements, fichiers téléversés, autres cibles et réglages du navigateur.
const CDP_ALLOWED = new Set([
    // DOM et styles, en lecture
    "DOM.enable", "DOM.disable", "DOM.getDocument", "DOM.querySelector", "DOM.querySelectorAll", "DOM.describeNode",
    "DOM.getBoxModel", "DOM.getContentQuads", "DOM.getOuterHTML", "DOM.getNodeForLocation", "DOM.getFrameOwner",
    "DOM.requestChildNodes", "DOM.performSearch", "DOM.getSearchResults", "DOM.discardSearchResults",
    "DOM.scrollIntoViewIfNeeded", "CSS.enable", "CSS.disable", "CSS.getComputedStyleForNode",
    // Accessibilité
    "Accessibility.enable", "Accessibility.disable", "Accessibility.getFullAXTree", "Accessibility.getPartialAXTree",
    "Accessibility.queryAXTree", "Accessibility.getChildAXNodes", "Accessibility.getRootAXNode",
    // Exécution : Runtime.evaluate dans le monde isolé par défaut, monde de la page sur demande (world: "page")
    "Runtime.enable", "Runtime.evaluate",
    // Page : captures, mesures, cadres, rechargement de SON onglet
    "Page.enable", "Page.captureScreenshot", "Page.getLayoutMetrics", "Page.printToPDF", "Page.getFrameTree",
    "Page.getNavigationHistory", "Page.reload", "Page.stopLoading",
    // Entrées (onglet de l'agent seulement : vérifié avant toute commande)
    "Input.dispatchMouseEvent", "Input.dispatchKeyEvent", "Input.insertText", "Input.dispatchTouchEvent",
    "Input.dispatchDragEvent", "Input.synthesizeScrollGesture", "Input.imeSetComposition",
    // Affichage
    "Emulation.setDeviceMetricsOverride", "Emulation.clearDeviceMetricsOverride", "Emulation.setEmulatedMedia",
    "Emulation.setEmulatedVisionDeficiency", "Emulation.setTouchEmulationEnabled", "Emulation.setEmitTouchEventsForMouse",
    "Emulation.setFocusEmulationEnabled", "Emulation.setDefaultBackgroundColorOverride", "Emulation.setScrollbarsHidden",
    "Emulation.setPageScaleFactor", "Emulation.setAutoDarkModeOverride",
    "Overlay.enable", "Overlay.disable", "Overlay.highlightNode", "Overlay.highlightRect", "Overlay.hideHighlight",
    // Réseau : activation seulement (le journal et les corps passent par les outils dédiés, secrets masqués)
    "Network.enable", "Network.disable", "Network.setCacheDisabled",
    // Console et performances
    "Log.enable", "Log.disable", "Log.clear", "Console.enable", "Console.disable", "Console.clearMessages",
    "Performance.enable", "Performance.disable", "Performance.getMetrics"
]);

// Paramètres refusés sur une commande permise : Page.reload(scriptToEvaluateOnLoad) injecterait un script dans le
// monde de la page avant ses propres scripts, comme Page.addScriptToEvaluateOnNewDocument (refusée).
const CDP_REFUSED_PARAMS = { "Page.reload": ["scriptToEvaluateOnLoad"] };

function cdpRefusal(method, commandParams) {
    const name = String(method || "").trim();
    if (!name) return "Missing CDP method";
    const refusedParam = (CDP_REFUSED_PARAMS[name] || []).find(key =>
        commandParams && typeof commandParams === "object" && Object.prototype.hasOwnProperty.call(commandParams, key));
    if (refusedParam) {
        return `CDP command refused: ${name} with ${refusedParam} (script injected into the page on load). ` +
            `Reload without this parameter, then run the script with browser_eval.`;
    }
    if (CDP_ALLOWED.has(name)) return null;
    if (name === "DOM.setFileInputFiles") {
        return "CDP command refused: DOM.setFileInputFiles is not in the list of allowed commands: use browser_upload " +
            "(secrets folders refused, real path and size checked, large files read by Chrome from the disk).";
    }
    return `CDP command refused: ${name} is not in the list of allowed commands (page reading, ` +
        "screenshots, input and display of the agent's tab). Cookies, storage, request bodies, Fetch, IO, " +
        "injected scripts, navigation and downloads go through the dedicated tools (browser_get_cookies, " +
        "browser_network_response, browser_navigate...).";
}

const CDP_WORLDS = new Set(["isolated", "page"]);
const CDP_IMAGE_METHODS = new Set(["Page.captureScreenshot", "Page.printToPDF"]);

async function sendCdpCommand(params) {
    const refusal = cdpRefusal(params.method, params.commandParams);
    if (refusal) throw new Error(refusal);
    const method = String(params.method).trim();
    const world = params.world === undefined || params.world === null || params.world === "" ? "isolated" : String(params.world);
    if (!CDP_WORLDS.has(world)) throw new Error(`Invalid world: ${world.slice(0, 40)} ("isolated" by default, or "page").`);
    if (world !== "isolated" && method !== "Runtime.evaluate") {
        throw new Error(`world="${world}" applies only to Runtime.evaluate (not to ${method}).`);
    }
    const tabId = await resolveTargetTab(params);
    let target = await ensureDebugger(tabId);
    let evaluationRoot = rootOf(target);
    if (params.mark !== undefined && params.mark !== null) {
        if (method !== "Runtime.evaluate" || world !== "isolated" || !Number.isInteger(params.mark) || params.mark < 1) {
            throw new Error("A mark context requires an integer mark and Runtime.evaluate in the isolated world.");
        }
        const key = markRoots.get(tabId)?.get(params.mark);
        if (key) {
            evaluationRoot = (await listFrameRoots(target)).find(root => root.key === key);
            if (!evaluationRoot) throw new Error(`The frame of mark #${params.mark} is gone: run browser_interactive_map again.`);
            target = evaluationRoot.target;
        }
    }
    let commandParams = params.commandParams && typeof params.commandParams === "object" && !Array.isArray(params.commandParams)
        ? { ...params.commandParams } : {};
    if (method === "Runtime.evaluate") {
        // Contexte imposé (jamais celui choisi par l'agent) et aucune API de la console (copy() écrirait le
        // presse-papiers) : monde isolé de l'extension par défaut ; monde de la PAGE sur demande explicite (comme
        // browser_eval et la console DevTools), pour lire l'état d'une application (store, __INITIAL_STATE__).
        delete commandParams.uniqueContextId;
        delete commandParams.contextId;
        commandParams.includeCommandLineAPI = false;
        if (world === "isolated") commandParams.contextId = await rootContextId(evaluationRoot);
        const result = await sendCommandWatchingDialogs(target, method, commandParams);
        if (result?.__dialog) return { data: dialogInterruption(result.__dialog) };
        return { data: { ...result, world } };
    }
    if (method.startsWith("Input.")) { assertNotStopped(); letSound(tabId); }
    const focusSet = method === "Emulation.setFocusEmulationEnabled";
    if (focusSet) await endLoading(tabId, commandParams.enabled === true);  // réglée par l'agent : plus levée d'office
    // Image brute (capture, PDF) : champs sensibles masqués comme dans browser_screenshot et browser_pdf.
    const send = () => method === "Page.captureScreenshot" ? captureScreenshot(target, commandParams)
        : chrome.debugger.sendCommand(target, method, commandParams);
    const result = CDP_IMAGE_METHODS.has(method)
        ? await withSensitiveFieldsMasked(tabId, send, method === "Page.captureScreenshot") : await send();
    if (focusSet) focusEmulatedTabs[commandParams.enabled ? "add" : "delete"](sessionKey(target));
    if (method === "Page.captureScreenshot" && (result?.blankedFields || result?.hiddenFrames)) {
        const { blankedFields, hiddenFrames, ...raw } = result;
        return { data: { ...raw, ...captureReadiness(null, { blankedFields, hiddenFrames }) } };
    }
    return { data: result };
}

// -----------------------------------------------------------------------------
// SOTA Enhancements: FileChooser, Vision Grounding (SoM), Semantics & Handoff
// -----------------------------------------------------------------------------

// Dernier dépôt par onglet : le même fichier redéposé dans le même champ pendant que la page envoie encore est refusé,
// et signalé sinon (la page peut le lister deux fois).
const recentUploads = new Map();
const SAME_UPLOAD_MS = 15 * 60 * 1000;

function noteUpload(tabId, selector, files, previous, since) {
    recentUploads.set(tabId, { selector, files: JSON.stringify(files), at: Date.now(), since });
    if (!previous) return {};
    return { warning: `The same file was already put in this field ${Math.round((Date.now() - previous.at) / 1000)}s ago: ` +
        "check that the page does not list it twice." };
}

// Ce qui est dit d'un dépôt : la vérification des tailles et le même fichier déjà déposé peuvent avertir tous les deux.
function uploadReport(placed, noted) {
    const warning = [placed.warning, noted.warning].filter(Boolean).join(" ");
    return { ...placed, ...noted, ...(warning ? { warning } : {}) };
}

/**
 * Tailles des fichiers que la page tient vraiment dans l'input, comparées à celles du disque (sizes, données par le
 * moteur). Chrome lit le fichier sur le disque au moment de l'envoi : un chemin qu'il ne voit pas (dossier virtualisé
 * d'une appli MSIX, fichier absent) donnait un File de 0 octet sans aucune erreur (Partner Center, 05/11, 208 Mo).
 * Lu dans le monde isolé : la page ne peut pas maquiller input.files. Écart : l'input est vidé et l'appel échoue.
 */
async function watchUploadInput(target, node, sizes) {
    if (!Array.isArray(sizes) || sizes.length === 0) return null;
    try {
        const contextId = await worldFor(target, await mainFrameId(target));
        const resolved = await chrome.debugger.sendCommand(target, "DOM.resolveNode", { ...node, executionContextId: contextId });
        const inputId = resolved?.object?.objectId;
        if (!inputId) return null;
        // Fichiers relevés au moment même du dépôt (écouteur de capture, avant ceux de la page) : un site qui remplace le
        // champ ou le vide aussitôt (MDPH Essonne, 05/11 : « No node with given id found ») est jugé sur ce qu'il a reçu.
        const watch = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
            objectId: inputId,
            functionDeclaration: `function () {
                const box = { input: this, files: null };
                const seen = () => { if (!box.files) box.files = Array.from(this.files || [], f => ({ name: f.name, size: f.size })); };
                this.addEventListener("input", seen, { capture: true, once: true });
                this.addEventListener("change", seen, { capture: true, once: true });
                return box;
            }`
        });
        chrome.debugger.sendCommand(target, "Runtime.releaseObject", { objectId: inputId }).catch(() => {});
        return watch?.result?.objectId || null;
    } catch (_) {
        return null;
    }
}

/**
 * Tailles des fichiers que la page a vraiment reçus, comparées à celles du disque (sizes, données par le moteur).
 * Chrome lit le fichier sur le disque au moment de l'envoi : un chemin qu'il ne voit pas (dossier virtualisé d'une
 * appli MSIX, fichier absent) donnait un File de 0 octet sans aucune erreur (Partner Center, 05/11, 208 Mo). Lu dans
 * le monde isolé : la page ne peut pas maquiller input.files. Écart : l'input est vidé et l'appel échoue, issue
 * inconnue : la page a déjà reçu input et change, et un site qui envoie dès le dépôt a pu commencer (28/12/2026 : dit
 * « rien d'envoyé, à renvoyer », l'appel pouvait faire envoyer le fichier deux fois).
 */
async function checkUploadedSizes(target, watchId, files, sizes) {
    if (!Array.isArray(sizes) || sizes.length === 0) return {};
    if (!watchId) {
        return { verified: false, warning: "Files put in the input, size not checked (Chrome did not let the field be followed): " +
            "check on the page that the file is whole (not 0 bytes) before submitting." };
    }
    let placed;
    try {
        const res = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
            objectId: watchId,
            functionDeclaration: "function () { return this.files || Array.from(this.input.files || [], f => ({ name: f.name, size: f.size })); }",
            returnByValue: true
        });
        placed = res?.result?.value;
    } catch (error) {
        chrome.debugger.sendCommand(target, "Runtime.releaseObject", { objectId: watchId }).catch(() => {});
        return { verified: false, warning: `Files put in the input, size not checked (${error?.message || error}): check the page.` };
    }
    const count = Array.isArray(placed) ? placed.length : 0;
    const wrong = count === sizes.length ? placed.findIndex((f, i) => Number(f?.size) !== Number(sizes[i])) : -2;
    if (wrong === -1) {
        chrome.debugger.sendCommand(target, "Runtime.releaseObject", { objectId: watchId }).catch(() => {});
        return { sizes: placed.map(f => f.size) };
    }
    let emptied = false;
    try {
        const input = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
            objectId: watchId, functionDeclaration: "function () { return this.input; }"
        });
        if (input?.result?.objectId) {
            await chrome.debugger.sendCommand(target, "DOM.setFileInputFiles", { objectId: input.result.objectId, files: [] });
            const left = await chrome.debugger.sendCommand(target, "Runtime.callFunctionOn", {
                objectId: watchId, functionDeclaration: "function () { return (this.input.files || []).length; }", returnByValue: true
            });
            emptied = left?.result?.value === 0;
        }
    } catch (error) {
        swallowed("upload input emptied", error);
    } finally {
        chrome.debugger.sendCommand(target, "Runtime.releaseObject", { objectId: watchId }).catch(() => {});
    }
    const detail = wrong >= 0
        ? `${files[wrong]}: ${placed[wrong].size} bytes in the page, ${sizes[wrong]} on the disk`
        : `${count} file(s) in the page, ${sizes.length} expected`;
    throw new Error(`Upload failed, outcome unknown: Chrome could not read the file (${detail}). ` +
        (emptied ? "The input was emptied" : "The input could not be emptied") + ", but the page saw the file and may have " +
        "started sending it: check what the page lists and remove it first. Then move the file to a folder Chrome can read " +
        "(Downloads, a project folder) and put it again.");
}

/**
 * Intercept and upload files directly to inputs or upload dropzones via CDP
 */
async function uploadFiles(params = {}) {
    let tabId = await resolveTargetTab(params);
    if (!params.files || !Array.isArray(params.files) || params.files.length === 0) {
        throw new Error("Missing 'files' parameter (array of absolute file paths)");
    }

    if (activeUploads.has(tabId)) throw new Error("An upload is already pending for this tab");
    const selector = params.selector || 'input[type="file"]';
    const previous = recentUploads.get(tabId);
    const same = Boolean(previous && previous.selector === selector && previous.files === JSON.stringify(params.files) &&
        Date.now() - previous.at < SAME_UPLOAD_MS);
    // Seules comptent les requêtes qui envoient, commencées depuis le dépôt (since : juste avant, la page peut envoyer avant la
    // réponse de Chrome) : un flux permanent (EventSource, attente longue) faisait refuser pendant 15 min.
    const sending = same ? [...inFlightRequests(tabId).values()].filter(r => r.at >= previous.since && !/^(GET|HEAD|OPTIONS)$/i.test(r.method)).length : 0;
    if (same && sending > 0) {
        throw new Error(`Upload refused: the same file was put in this field ${Math.round((Date.now() - previous.at) / 1000)}s ` +
            `ago and the page is still sending (${sending} request(s) in flight). Nothing was sent; check the page ` +
            "before resending.");
    }
    activeUploads.add(tabId);
    let target;
    let timeoutId;
    let fileChooserIntercepted = false;
    try {
        target = await ensureDebugger(tabId);
        await chrome.debugger.sendCommand(target, "DOM.enable");
        const doc = await chrome.debugger.sendCommand(target, "DOM.getDocument", { depth: -1 });
        const query = await chrome.debugger.sendCommand(target, "DOM.querySelector", {
            nodeId: doc.root.nodeId, selector
        });
        if (!query.nodeId) throw new Error(`Upload element not found: ${selector}`);
        const description = await chrome.debugger.sendCommand(target, "DOM.describeNode", { nodeId: query.nodeId });
        const attributes = description.node.attributes || [];
        const typeIndex = attributes.indexOf("type");
        if (description.node.nodeName === "INPUT" && typeIndex >= 0 && attributes[typeIndex + 1].toLowerCase() === "file") {
            const nodeTarget = description.node?.backendNodeId ? { backendNodeId: description.node.backendNodeId } : { nodeId: query.nodeId };
            const watchId = await watchUploadInput(target, nodeTarget, params.sizes);
            const since = Date.now();
            await chrome.debugger.sendCommand(target, "DOM.setFileInputFiles", { files: params.files, nodeId: query.nodeId });
            // Noté dès le dépôt, même si la taille est fausse : la page a pu commencer à envoyer.
            const noted = noteUpload(tabId, selector, params.files, same ? previous : null, since);
            const placed = await checkUploadedSizes(target, watchId, params.files, params.sizes);
            return { data: { success: true, method: "direct_dom", files: params.files, selector, ...uploadReport(placed, noted) } };
        }
        await chrome.debugger.sendCommand(target, "Page.setInterceptFileChooserDialog", { enabled: true });
        fileChooserIntercepted = true;
        const since = Date.now();
        return await new Promise((resolve, reject) => {
            timeoutId = setTimeout(() => reject(new Error("File chooser upload timed out after 10s")), 10000);
            pendingFileChoosers.set(tabId, {
                files: params.files,
                sizes: params.sizes,
                note: () => noteUpload(tabId, selector, params.files, same ? previous : null, since),
                resolve: data => resolve({ data }),
                reject
            });
            clickElement({ tabId, selector }).then(result => {
                if (result.error || result.data?.error) reject(new Error(result.error || result.data.error));
            }, reject);
        });
    } finally {
        clearTimeout(timeoutId);
        pendingFileChoosers.delete(tabId);
        try {
            if (target && fileChooserIntercepted) {
                await chrome.debugger.sendCommand(target, "Page.setInterceptFileChooserDialog", { enabled: false });
            }
        } catch (error) { swallowed("file chooser interception off", error); }
        activeUploads.delete(tabId);
    }
}

/**
 * Numéros des éléments (Set-of-Mark) dessinés sur la CAPTURE, dans le service worker : la page n'en voit rien.
 * Sans OffscreenCanvas (tests hors Chrome), la capture est rendue telle quelle.
 */
async function drawSomBadges(base64, markers, ratio) {
    if (!markers.length || typeof OffscreenCanvas === "undefined" || typeof createImageBitmap === "undefined") return base64;
    try {
        const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0));
        const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
        const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
        const ctx = canvas.getContext("2d");
        ctx.drawImage(bitmap, 0, 0);
        const font = Math.round(11 * ratio);
        ctx.font = `bold ${font}px monospace`;
        ctx.textBaseline = "top";
        for (const marker of markers) {
            const label = String(marker.mark);
            const x = Math.max(0, Math.round(marker.rect.x * ratio));
            const y = Math.max(0, Math.round(marker.rect.y * ratio));
            const width = ctx.measureText(label).width + 10 * ratio;
            const height = font + 4 * ratio;
            ctx.fillStyle = "#ff0055";
            ctx.fillRect(x, y, width, height);
            ctx.strokeStyle = "#ffffff";
            ctx.lineWidth = Math.max(1, ratio);
            ctx.strokeRect(x, y, width, height);
            ctx.fillStyle = "#ffffff";
            ctx.fillText(label, x + 5 * ratio, y + 2 * ratio);
        }
        const blob = await canvas.convertToBlob({ type: "image/png" });
        const out = new Uint8Array(await blob.arrayBuffer());
        let binary = "";
        for (let i = 0; i < out.length; i += 0x8000) binary += String.fromCharCode(...out.subarray(i, i + 0x8000));
        return btoa(binary);
    } catch (_) {
        return base64;
    }
}

/**
 * Gemini Set-of-Mark (SoM) Visual Grounding
 * Numbers the interactive elements, captures the page as it is, and draws the numbers on the capture only.
 */
async function visionInspect(params = {}) {
    let tabId = await resolveTargetTab(params);

    const target = await ensureDebugger(tabId);
    // Page en cours de chargement : attendue avant de numéroter ses éléments et de la capturer (settleBeforeCapture).
    const settle = await settleBeforeCapture(tabId);

    // 1. Inject SoM markers and register elements in page context
    markRoots.delete(tabId);  // marqueurs de vision : cadre principal seulement
    snapshotStates.delete(tabId);  // marks renumérotées de 1 : l'instantané suivant repart de zéro
    const markerData = await evaluateIsolated({
        tabId,
        code: `(() => {
            const lk = ${SENSITIVE_FIELD_EXPR};
            if (!window.__nexus_som_elements) {
                window.__nexus_som_elements = new Map();
            } else {
                window.__nexus_som_elements.clear();
            }
            const selector = "button, a, input, select, textarea, [role='button'], [role='link'], [role='tab'], [role='checkbox'], [role='menuitem'], [onclick], [tabindex]";
            const w = window.innerWidth || (document.documentElement ? document.documentElement.clientWidth : 1) || 1;
            const h = window.innerHeight || (document.documentElement ? document.documentElement.clientHeight : 1) || 1;

            function collectCandidates(root, list = []) {
                if (!root || !root.querySelectorAll) return list;
                try {
                    const found = Array.from(root.querySelectorAll(selector));
                    for (const el of found) list.push(el);
                    const all = root.querySelectorAll("*");
                    for (const el of all) {
                        if (el.shadowRoot) collectCandidates(el.shadowRoot, list);
                    }
                    const iframes = root.querySelectorAll("iframe");
                    for (const f of iframes) {
                        try {
                            if (f.contentDocument) collectCandidates(f.contentDocument, list);
                        } catch (_) { /* cross-origin frame: its document is not readable, skipped */ }
                    }
                } catch (_) { /* frames not queryable: none scanned */ }
                return list;
            }

            const candidates = collectCandidates(document);
            const seen = new Set();
            const markers = [];
            let markerId = 1;

            for (const el of candidates) {
                if (markerId > 80) break;
                if (seen.has(el)) continue;
                seen.add(el);

                let rect;
                try { rect = lk.pageBox(el); } catch(_) { continue; }
                if (rect.width <= 4 || rect.height <= 4) continue;
                if (!rect.inView) continue;

                let style;
                try { style = window.getComputedStyle(el); } catch (_) { /* computed style unavailable (detached element): treated as visible */ }
                if (style && (style.display === "none" || style.visibility === "hidden" || style.opacity === "0")) continue;

                window.__nexus_som_elements.set(markerId, el);

                const ymin = Math.max(0, Math.min(1000, Math.round((rect.top / h) * 1000)));
                const xmin = Math.max(0, Math.min(1000, Math.round((rect.left / w) * 1000)));
                const ymax = Math.max(0, Math.min(1000, Math.round((rect.bottom / h) * 1000)));
                const xmax = Math.max(0, Math.min(1000, Math.round((rect.right / w) * 1000)));

                markers.push({
                    mark: markerId,
                    tag: el.tagName ? el.tagName.toLowerCase() : "element",
                    role: (el.getAttribute ? el.getAttribute("role") : null) || null,
                    type: el.type || null,
                    text: ((lk.sensitiveField(el) ? "" : (el.innerText || el.value)) || el.placeholder || (el.getAttribute ? el.getAttribute("aria-label") : "") || "").trim().slice(0, 80),
                    ...(lk.sensitiveField(el) ? { value: lk.MASKED_VALUE } : {}),
                    rect: { x: Math.round(rect.x), y: Math.round(rect.y), width: Math.round(rect.width), height: Math.round(rect.height) },
                    box_2d: [ymin, xmin, ymax, xmax]
                });
                markerId++;
            }
            ${SOM_META_SCRIPT};

            return { markers, title: document.title, url: window.location.href, devicePixelRatio: window.devicePixelRatio };
        })()`
    });

    // 2. Capture telle que la page s'affiche : aucun badge n'est ajouté au document (une page le verrait).
    const shot = await withSensitiveFieldsMasked(tabId, () => captureScreenshot(target, {
        format: "png"
    }, settle));
    const markers = markerData?.data?.markers || [];
    const ratio = Number(markerData?.data?.devicePixelRatio) > 0 ? Number(markerData.data.devicePixelRatio) : 1;
    const image = await drawSomBadges(shot.data, markers, ratio);

    return {
        data: {
            title: markerData?.data?.title,
            url: markerData?.data?.url,
            markerCount: markers.length,
            markers,
            devicePixelRatio: Number(markerData?.data?.devicePixelRatio) > 0 ? Number(markerData.data.devicePixelRatio) : null,
            screenshotDataUrl: `data:image/png;base64,${image}`,
            ...captureReadiness(settle, shot)
        }
    };
}

/**
 * Sonde exécutée dans la page (monde isolé) : vérification humaine (Cloudflare), CAPTCHA, écran 2FA ou page de blocage.
 * Elle constate seulement : rien n'est cliqué, rempli ni contourné, la suite revient à l'utilisateur. Seule détection
 * de l'extension, pour browser_check_handoff comme pour la réponse d'une navigation : elle doit donc rester muette sur
 * une page ordinaire. Un widget visible compte, pas un reCAPTCHA invisible (v3 : badge seul, rien à passer) ; les
 * phrases ne comptent que sur une page courte (un écran de vérification, pas un article qui parle de 2FA).
 */
function handoffProbe() {
    const doc = document;
    const text = String((doc.body && doc.body.innerText) || "").toLowerCase();
    const title = String(doc.title || "").toLowerCase();
    const has = (selector) => { try { return !!doc.querySelector(selector); } catch (_) { return false; } };
    const shortPage = text.length < 3000;
    const says = (pattern) => shortPage && pattern.test(`${title}\n${text}`);

    if (has('.cf-turnstile, iframe[src*="challenges.cloudflare.com"], script[src*="challenges.cloudflare.com/turnstile"], #challenge-form, #challenge-error-text, #cf-challenge-running')
        || says(/just a moment\.\.\.|verif(y|ying) you are human|vérifi(er|ez|cation) que vous êtes (un )?humain|checking your browser before accessing/)) {
        return { handoffRequired: true, type: "cloudflare", message: "Cloudflare verification challenge detected." };
    }
    if (has('.g-recaptcha:not([data-size="invisible"]), iframe[src*="/recaptcha/"][src*="/anchor"]:not([src*="size=invisible"]), .h-captcha:not([data-size="invisible"]), iframe[src*="hcaptcha.com"][src*="frame=checkbox"], #px-captcha, iframe[src*="captcha-delivery.com"], iframe[src*="arkoselabs.com"], iframe[src*="funcaptcha.com"], .captcha-box, #captcha-box')) {
        return { handoffRequired: true, type: "captcha", message: "CAPTCHA challenge detected." };
    }
    // Page anti-robot vue sur PyPI : rien d'autre que son titre exact ne la distingue.
    if (shortPage && String(doc.title || "").trim() === "Client Challenge") {
        return { handoffRequired: true, type: "captcha", message: "Anti-bot verification page detected (Client Challenge)." };
    }
    if (has('input[autocomplete="one-time-code"]')
        || says(/validation en (deux|2) étapes|two-factor|2-step verification|two-step verification|authenticator|code envoyé par sms|appuyez sur oui sur votre téléphone/)) {
        return { handoffRequired: true, type: "2fa", message: "2FA authentication challenge detected (mobile verification required)." };
    }
    if (says(/you have been blocked|attention required! \| cloudflare|pardon our interruption|incapsula incident|unusual traffic from your computer network|trafic exceptionnel|are you a robot\?|automated (access|queries|requests)|access denied[\s\S]{0,300}(reference #|error code:? ?10\d\d|permission to access[\s\S]{0,200}on this server)/)) {
        return { handoffRequired: true, type: "blocked", message: "Block page detected: the site refused this visit (access denied or automated traffic suspected)." };
    }
    return { handoffRequired: false, message: "No verification, CAPTCHA, 2FA or block page detected." };
}

/**
 * Detect security challenges (2FA, SMS code, Authenticator, Cloudflare Turnstile, CAPTCHA) and block pages
 */
async function checkHandoff(params = {}) {
    let tabId = await resolveTargetTab(params);
    return await evaluateIsolated({ tabId, code: `(${handoffProbe.toString()})()` });
}

const HANDOFF_PROBE_MS = 2000;

/**
 * Page de vérification ou de blocage à l'arrivée d'une navigation : dite dans sa réponse (handoff), avec la détection
 * de check_handoff. La navigation, elle, a abouti : une sonde qui échoue ou tarde n'en fait jamais une erreur.
 */
async function withHandoff(tabId, settled) {
    if (!settled?.data || settled.error || settled.data.dialogOpened || settled.data.note) return settled;
    try {
        const probe = checkHandoff({ tabId });
        probe.catch(() => {});
        const found = (await withTimeout(probe, HANDOFF_PROBE_MS, "handoff probe timed out"))?.data;
        if (found?.handoffRequired === true) {
            return { data: { ...settled.data, handoff: { type: String(found.type), message: String(found.message) } } };
        }
    } catch (error) { swallowed("handoff probe after navigation", error); }
    return settled;
}

/**
 * Track ongoing and recent downloads
 */
async function getDownloadStatus(params = {}) {
    const items = await chrome.downloads.search({ limit: params.limit || 5, orderBy: ["-startTime"] });
    return {
        data: items.map(d => ({
            id: d.id,
            filename: d.filename,
            state: d.state,
            danger: d.danger,
            totalBytes: d.totalBytes,
            bytesReceived: d.bytesReceived,
            mime: d.mime,
            startTime: d.startTime,
            endTime: d.endTime
        }))
    };
}

// -----------------------------------------------------------------------------
// Journal réseau par onglet : tampon circulaire des requêtes vues par le débogueur (session principale et iframes
// hors processus). Les en-têtes secrets (Cookie, Authorization...) ne sortent jamais en clair.
// -----------------------------------------------------------------------------
const NETWORK_BUFFER_SIZE = 500;
const tabNetwork = new Map();
// En-têtes secrets : noms connus, et tout nom qui évoque un jeton, une clé, une session ou une signature.
const SECRET_HEADER = /^(cookie|set-cookie|set-cookie2)$|authorization|token|key|secret|csrf|xsrf|session|signature|password|auth/i;
// Paramètres d'URL secrets (requête et fragment) : jetons OAuth, clés d'API, signatures d'URL présignées (S3, GCS).
const SECRET_URL_PARAM = /^(code|key|sig|auth|x-amz-.+|x-goog-(signature|credential).*)$|token|secret|passw|signature|credential|session|api[_-]?key/i;
const TEXTUAL_MIME = /^(text\/|application\/(json|ld\+json|javascript|ecmascript|xml|xhtml\+xml|x-www-form-urlencoded|graphql|problem\+json|manifest\+json)|image\/svg\+xml)|\+json\b|\+xml\b/i;

function networkLog(tabId) {
    let log = tabNetwork.get(tabId);
    if (!log) {
        log = { records: [], byKey: new Map(), seq: 0, epoch: 0, since: Date.now() };
        tabNetwork.set(tabId, log);
    }
    return log;
}

function networkKey(source, requestId) {
    return source?.sessionId ? `${source.sessionId}:${requestId}` : String(requestId);
}

/** Masque la valeur des paramètres sensibles d'une chaîne de requête ou de fragment (« a=1&b=2 »), sans réencoder. */
function maskParams(text) {
    return text.split("&").map(part => {
        const eq = part.indexOf("=");
        if (eq <= 0) return part;
        let name = part.slice(0, eq);
        try { name = decodeURIComponent(name.replace(/\+/g, " ")); } catch (_) { /* malformed percent-encoding: the raw name is kept */ }
        return SECRET_URL_PARAM.test(name) || LK.sensitiveName(name) ? `${part.slice(0, eq)}=[masked]` : part;
    }).join("&");
}

/** URL sans les valeurs de ses paramètres sensibles (requête et fragment OAuth « #access_token=... »). */
function maskUrl(url) {
    if (typeof url !== "string" || !url) return url ?? null;
    const hashAt = url.indexOf("#");
    const beforeHash = hashAt >= 0 ? url.slice(0, hashAt) : url;
    const queryAt = beforeHash.indexOf("?");
    let out = queryAt >= 0 ? `${beforeHash.slice(0, queryAt + 1)}${maskParams(beforeHash.slice(queryAt + 1))}` : beforeHash;
    if (hashAt >= 0) {
        const hash = url.slice(hashAt + 1);
        const lead = /^[!/?]*/.exec(hash)[0];
        out += `#${hash.includes("=") ? lead + maskParams(hash.slice(lead.length)) : hash}`;
    }
    return out;
}

// En-têtes qui portent une URL (redirection OAuth « Location: ...?code=... », référent) : paramètres secrets masqués.
const URL_HEADER = /^(location|content-location|referer|origin)$/i;

function maskHeaders(headers) {
    if (!headers || typeof headers !== "object") return headers || null;
    const out = {};
    for (const [name, value] of Object.entries(headers)) {
        if (SECRET_HEADER.test(name)) out[name] = `[masked, ${String(value).length} chars]`;
        else out[name] = URL_HEADER.test(name) ? maskUrl(String(value)) : value;
    }
    return out;
}

function applyNetworkResponse(rec, response, type) {
    if (!response) return;
    rec.status = response.status;
    rec.statusText = response.statusText || "";
    rec.mimeType = response.mimeType || rec.mimeType || null;
    rec.responseHeaders = response.headers || null;
    rec.protocol = response.protocol || null;
    rec.remoteAddress = response.remoteIPAddress ? `${response.remoteIPAddress}:${response.remotePort}` : null;
    if (response.fromDiskCache || response.fromPrefetchCache) rec.fromCache = true;
    if (response.fromServiceWorker) rec.fromServiceWorker = true;
    if (type) rec.type = type;
}

function recordNetworkRequest(source, params) {
    if (!params?.requestId || !params.request) return;
    const log = networkLog(source.tabId);
    const key = networkKey(source, params.requestId);
    const previous = log.byKey.get(key);
    if (previous && params.redirectResponse) {
        // Redirection : la requête précédente est close avec son statut 3xx, une nouvelle entrée suit.
        applyNetworkResponse(previous, params.redirectResponse);
        previous.state = "redirected";
        previous.redirectedTo = params.request.url;
        previous.endTs = params.timestamp;
    }
    const rec = {
        seq: ++log.seq,
        key,
        requestId: params.requestId,
        sessionId: source.sessionId || null,
        epoch: log.epoch,
        url: params.request.url,
        method: params.request.method,
        type: params.type || null,
        frameId: params.frameId || null,
        initiator: params.initiator?.type || null,
        requestHeaders: params.request.headers || null,
        hasPostData: !!params.request.hasPostData,
        startedAt: params.wallTime ? Math.round(params.wallTime * 1000) : Date.now(),
        startTs: params.timestamp,
        endTs: null,
        status: null,
        statusText: null,
        mimeType: null,
        size: null,
        state: "pending",
        failed: false,
        errorText: null,
        canceled: false,
        fromCache: false,
        redirectedFrom: previous && params.redirectResponse ? previous.url : null
    };
    log.records.push(rec);
    log.byKey.set(key, rec);
    while (log.records.length > NETWORK_BUFFER_SIZE) {
        const old = log.records.shift();
        if (log.byKey.get(old.key) === old) log.byKey.delete(old.key);
    }
}

function recordNetworkResponse(source, params) {
    const rec = networkLog(source.tabId).byKey.get(networkKey(source, params?.requestId));
    if (rec) applyNetworkResponse(rec, params.response, params.type);
}

function recordNetworkEnd(source, method, params) {
    const rec = networkLog(source.tabId).byKey.get(networkKey(source, params?.requestId));
    if (!rec) return;
    rec.endTs = params.timestamp;
    if (method === "Network.loadingFinished") {
        rec.state = "finished";
        rec.size = params.encodedDataLength;
    } else {
        rec.state = "failed";
        rec.failed = true;
        rec.errorText = params.errorText || null;
        rec.canceled = !!params.canceled;
        rec.blockedReason = params.blockedReason || null;
        if (params.type) rec.type = params.type;
    }
}

function publicNetworkRecord(rec, includeHeaders) {
    const out = {
        request_id: rec.key,
        url: maskUrl(rec.url),
        method: rec.method,
        status: rec.status,
        statusText: rec.statusText || null,
        type: rec.type,
        mimeType: rec.mimeType,
        size: rec.size,
        duration_ms: rec.startTs !== undefined && rec.endTs !== null && rec.endTs !== undefined ? Math.round((rec.endTs - rec.startTs) * 1000) : null,
        state: rec.state,
        failed: rec.failed,
        startedAt: new Date(rec.startedAt).toISOString(),
        frame: rec.sessionId ? "out-of-process iframe" : "page"
    };
    if (rec.failed) Object.assign(out, { errorText: rec.errorText, canceled: rec.canceled, blockedReason: rec.blockedReason || null });
    if (rec.fromCache) out.fromCache = true;
    if (rec.redirectedFrom) out.redirectedFrom = maskUrl(rec.redirectedFrom);
    if (rec.redirectedTo) out.redirectedTo = maskUrl(rec.redirectedTo);
    if (includeHeaders) {
        out.requestHeaders = maskHeaders(rec.requestHeaders);
        out.responseHeaders = maskHeaders(rec.responseHeaders);
    }
    return out;
}

function statusMatches(status, wanted) {
    if (wanted === undefined || wanted === null || wanted === "") return true;
    if (status === null || status === undefined) return false;
    const text = String(wanted).trim().toLowerCase();
    const cls = /^([1-5])xx$/.exec(text);
    if (cls) return Math.floor(status / 100) === Number(cls[1]);
    const range = /^(\d{3})\s*-\s*(\d{3})$/.exec(text);
    if (range) return status >= Number(range[1]) && status <= Number(range[2]);
    return status === Number(text);
}

/**
 * Requêtes enregistrées de l'onglet (les plus récentes en dernier), filtrées : filter (fragment d'URL ou /regex/),
 * method, status (200, "4xx", "400-499"), resourceType (Fetch, XHR, Document...), failedOnly.
 */
async function getNetworkRequests(params = {}) {
    const tabId = await resolveTargetTab(params);
    // Attacher (si besoin) démarre l'enregistrement : seules les requêtes vues par le débogueur sont connues.
    const wasAttached = attachedDebuggers.has(tabId);
    await ensureDebugger(tabId);
    const log = networkLog(tabId);
    const urlPattern = params.filter !== undefined && params.filter !== null && params.filter !== "" ? LK.pattern(params.filter, false) : null;
    const method = params.method ? String(params.method).toUpperCase() : null;
    const resourceType = params.resourceType || params.resource_type || params.type;
    const failedOnly = boolParam(params.failedOnly !== undefined ? params.failedOnly : params.failed_only, false);
    const includeHeaders = boolParam(params.includeHeaders !== undefined ? params.includeHeaders : params.include_headers, false);
    const limit = Math.max(1, Math.min(NETWORK_BUFFER_SIZE, parseInt(params.limit, 10) || 50));
    const matching = log.records.filter(rec =>
        (!urlPattern || (urlPattern.re ? (urlPattern.re.lastIndex = 0, urlPattern.re.test(rec.url)) : rec.url.toLowerCase().includes(urlPattern.text.toLowerCase())))
        && (!method || rec.method === method)
        && (!resourceType || String(rec.type || "").toLowerCase() === String(resourceType).toLowerCase())
        && (!failedOnly || rec.failed || (rec.status !== null && rec.status >= 400))
        && statusMatches(rec.status, params.status));
    const requests = matching.slice(-limit).map(rec => publicNetworkRecord(rec, includeHeaders));
    if (boolParam(params.clear, false)) {
        log.records = [];
        log.byKey.clear();
    }
    const data = {
        count: requests.length,
        total_matching: matching.length,
        buffered: log.records.length,
        buffer_size: NETWORK_BUFFER_SIZE,
        recording_since: new Date(log.since).toISOString(),
        requests
    };
    const recordingUntil = networkRecording.get(tabId) || 0;
    data.recording_until = recordingUntil > Date.now() ? new Date(recordingUntil).toISOString() : null;
    if (!wasAttached) data.note = "Debugger attached by this call: only requests from now on will be recorded (debugger detached after 30 s of inactivity; browser_network_record keeps it attached for a bounded duration).";
    return { data };
}

/**
 * Corps de réponse d'une requête enregistrée (Network.getResponseBody), tronqué ; un corps binaire est signalé et
 * n'est rendu en base64 que sur demande (includeBinary).
 */
const PENDING_BODY_WAIT_MS = 3000;

async function getNetworkResponse(params = {}) {
    const tabId = await resolveTargetTab(params);
    const id = String(params.requestId || params.request_id || "").trim();
    if (!id) throw new Error("Missing request_id (request_id field of browser_network_requests)");
    const log = networkLog(tabId);
    let rec = log.byKey.get(id);
    if (!rec) rec = [...log.records].reverse().find(r => r.requestId === id) || null;
    if (!rec) throw new Error(`Request ${id} not in the network log of tab ${tabId} (buffer of ${NETWORK_BUFFER_SIZE} requests).`);
    const target = await ensureDebugger(tabId);
    if (rec.epoch !== log.epoch) {
        throw new Error(`Body unavailable: the debugger was detached then reattached since request ${id} (Chrome keeps bodies only during the debugging session). Run the action again, then read the body right away.`);
    }
    // Réponse dont la page s'est déjà servie (résultat affiché) mais dont Network.loadingFinished n'est pas encore
    // arrivé : attendue un instant plutôt que renvoyer l'agent vers browser_wait_network_idle (banc du 13/12).
    const pendingUntil = Date.now() + PENDING_BODY_WAIT_MS;
    while (rec.state === "pending" && Date.now() < pendingUntil) await sleepMs(50);
    if (rec.state === "pending") throw new Error(`Request ${id} still pending after ${PENDING_BODY_WAIT_MS / 1000} s: wait with browser_wait_network_idle.`);
    if (rec.failed) throw new Error(`Request ${id} failed (${rec.errorText || "no body"}): no body.`);
    const session = rec.sessionId ? { tabId, sessionId: rec.sessionId } : target;
    let res;
    try {
        res = await chrome.debugger.sendCommand(session, "Network.getResponseBody", { requestId: rec.requestId });
    } catch (error) {
        throw new Error(`Body unavailable for ${id} (${error.message || error}): redirect, response without body, or resource already released by Chrome.`);
    }
    const asked = parseInt(params.maxBytes !== undefined ? params.maxBytes : params.max_bytes, 10);
    const maxBytes = Number.isNaN(asked) ? 64 * 1024 : Math.max(0, Math.min(5 * 1024 * 1024, asked));
    const textual = TEXTUAL_MIME.test(rec.mimeType || "");
    const data = { request_id: rec.key, url: maskUrl(rec.url), status: rec.status, mimeType: rec.mimeType, base64Encoded: !!res?.base64Encoded };
    let body = String(res?.body || "");
    if (res?.base64Encoded && !textual) {
        const bytes = Math.floor(body.length * 3 / 4) - (body.endsWith("==") ? 2 : (body.endsWith("=") ? 1 : 0));
        Object.assign(data, { binary: true, size: bytes });
        if (boolParam(params.includeBinary !== undefined ? params.includeBinary : params.include_binary, false)) {
            // Coupé par groupes de 3 octets (4 caractères de base64), jamais au-delà de la limite.
            data.truncated = bytes > maxBytes;
            data.body = data.truncated ? body.slice(0, Math.floor(maxBytes / 3) * 4) : body;
        } else {
            data.body = null;
            data.note = "Binary body not returned (include_binary=true for base64, truncated).";
        }
        return { data };
    }
    if (res?.base64Encoded) {
        try {
            const raw = atob(body);
            const bytes = new Uint8Array(raw.length);
            for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
            body = new TextDecoder("utf-8").decode(bytes);
        } catch (error) { swallowed("base64 response body decoding", error); }
    }
    // Secrets masqués AVANT la troncature (une coupe ne laisse jamais passer la fin d'un jeton).
    const masked = maskSecretBody(body, rec.mimeType);
    body = masked.text;
    const utf8 = new TextEncoder().encode(body);
    Object.assign(data, { binary: false, size: utf8.length, truncated: utf8.length > maxBytes, body: headOfUtf8(body, utf8, maxBytes), masked: masked.count });
    return { data };
}

// Début d'un texte dans une limite en octets UTF-8, sans couper un caractère : max_bytes comptait des caractères, et une
// limite de 256 octets rendait 768 octets de chinois.
function headOfUtf8(text, utf8, maxBytes) {
    if (utf8.length <= maxBytes) return text;
    let end = maxBytes;
    while (end > 0 && (utf8[end] & 0xC0) === 0x80) end--;
    return new TextDecoder("utf-8", { ignoreBOM: true }).decode(utf8.subarray(0, end));
}

// -----------------------------------------------------------------------------
// Corps de réponse : champs secrets masqués à toute profondeur (JSON, formulaires, et motifs "clé": "valeur" d'un
// texte non analysable : JSON tronqué, script, HTML). Mêmes noms que les en-têtes et paramètres d'URL sensibles.
// -----------------------------------------------------------------------------
//
// Trois classes de clés :
// - liste blanche (jamais masquées, sauf valeur au format d'un identifiant connu) : pagination (nextPageToken,
//   pageToken, continuation_token, cursor, syncToken...) et métadonnées (token_type, expires_*, tokenizer...) ;
// - compteurs (total_tokens, prompt_tokens, max_tokens, promptTokenCount, tokens_used...) : un nombre passe tel quel,
//   toute autre valeur est jugée sur sa forme ;
// - clés ambiguës (« token » ou « session » au milieu d'un autre mot : resumeToken, sessionState...) : seule une
//   valeur qui RESSEMBLE à un secret est masquée. Toutes les autres clés de SECRET_BODY_KEY : toujours masquées.
const SECRET_BODY_KEY = /token|secret|passw|pwd|api[_-]?key|apikey|authori[sz]ation|session|cookie|credential|private[_-]?key|csrf|xsrf|signature|^auth$|^(sid|ssid|hsid|apisid|sapisid)$/i;
// Clés qui nomment un secret sans ambiguïté (le reste de SECRET_BODY_KEY ne tient qu'à « token » ou « session »).
const STRONG_SECRET_KEY = /secret|passw|pwd|api[_-]?key|apikey|authori[sz]ation|cookie|credential|private[_-]?key|csrf|xsrf|signature|^auth$|^(sid|ssid|hsid|apisid|sapisid)$|^(token|tokens|session|jwt|bearer)$|(^|[_.-]|[a-z])(access|refresh|id|auth|bearer|session|api|oauth|client|app|install(ation)?|personal|service|push|device|fcm|upload|reset|verification|confirm(ation)?|magic|login|security|secret|private|jwt|sso|saml)[_.-]?tokens?$|^session[_.-]?(id|key|token|cookie)$|session(id|key)$/i;
// Liste blanche : pagination et métadonnées du jeton.
const SECRET_BODY_ALLOWED = /^((next|prev|previous)[_-]?(page[_-]?)?token|page[_-]?token|continuation[_-]?token|(next|prev|previous)?[_-]?cursor|(next[_-]?)?sync[_-]?token|token[_-]?type|expires(_?\w*)?|token[_-]?expir\w*|tokeni[sz]er\w*)$/i;
// Compteurs de jetons de modèle de langue (OpenAI, Anthropic, Gemini, Bedrock...).
const TOKEN_COUNTER_KEY = /^(\w*_tokens(_details)?|\w*[a-z]Tokens|max_?(\w*_)?tokens|max\w*Tokens|\w*tokens?_?count|tokens?_?used|tokens?_?usage)$/i;
// Formats d'identifiants connus (jetons OAuth Google, GitHub, OpenAI, Stripe, Slack, AWS, JWT...), masqués partout.
const KNOWN_SECRET_VALUE = /^(Bearer\s|Basic\s|ya29\.|1\/\/0|gh[pousr]_|github_pat_|glpat-|sk-|sk_(live|test)_|rk_(live|test)_|xox[abprs]-|AKIA[0-9A-Z]{12}|ASIA[0-9A-Z]{12}|AIza[\w-]{30}|eyJ[\w-]+\.[\w-]+\.)/;
// Formats that nothing else has, masked whatever the name of the key: without « Basic », « Bearer » or a short « sk- », which
// ordinary values start with too (« Basic plan », the language « sk-SK »).
const SURE_SECRET_VALUE = /^(ya29\.[\w-]{8,}|gh[pousr]_[A-Za-z0-9]{16,}|github_pat_\w{16,}|glpat-[\w-]{16,}|sk-(?=[\w-]*\d)[\w-]{16,}|[sr]k_(live|test)_\w{8,}|xox[abprs]-[\w-]{8,}|(AKIA|ASIA)[0-9A-Z]{12,}|AIza[\w-]{30,}|eyJ[\w-]{8,}\.[\w-]+\.[\w-]*)/;
// Préfixes anti-XSSI de certaines API (Google : « )]}' »), gardés tels quels devant le JSON masqué.
const XSSI_PREFIX = /^(\)\]\}'[^\n]*\n?|for\s*\(;;\);|while\s*\(1\);)/;

/** Valeur qui ressemble à un secret : format d'identifiant connu, ou chaîne opaque longue (lettres et chiffres). */
function secretLooking(value) {
    if (typeof value !== "string") return false;
    const text = value.trim();
    if (KNOWN_SECRET_VALUE.test(text)) return true;
    return text.length >= 20 && !/\s/.test(text) && /^[\w+/=.~:-]+$/.test(text) && /[A-Za-z]/.test(text) && /\d/.test(text);
}

/**
 * Vrai si la valeur de cette clé doit être masquée. value absente (undefined) : jugement sur le nom seul, pour une
 * clé ambiguë on masque (texte non analysable).
 */
function secretBodyKey(name, value) {
    const key = String(name ?? "");
    if (SECRET_BODY_ALLOWED.test(key)) return typeof value === "string" && KNOWN_SECRET_VALUE.test(value.trim());
    // Carte, cryptogramme, code à usage unique, PIN, IBAN (cardNumber, cc_number, securityCode...) : mêmes noms que les
    // champs de formulaire masqués dans les lectures.
    if (LK.sensitiveName(key)) return true;
    const counter = TOKEN_COUNTER_KEY.test(key);
    const numeric = value === null || isRawNumber(value) || typeof value === "number" || typeof value === "boolean"
        || (typeof value === "string" && /^\s*\d+(\.\d+)?\s*$/.test(value));
    if (counter && numeric) return false;
    if (!SECRET_BODY_KEY.test(key)) return false;
    if (STRONG_SECRET_KEY.test(key)) return true;
    // Clé ambiguë (ou compteur dont la valeur n'est pas un nombre) : jugée sur sa valeur.
    if (value === undefined) return !counter;
    if (Array.isArray(value)) return value.some(secretLooking);
    if (value !== null && typeof value === "object") return false;  // contenu parcouru, ses clés jugées une à une
    return secretLooking(value);
}

function maskedValue(value) {
    return typeof value === "string" ? `[masked, ${value.length} chars]` : "[masked]";
}

// Number that JavaScript would change (a 64-bit identifier rounded, 1.10 read as 1.1), kept as it is written in the body.
function isRawNumber(value) {
    return /** @type {any} */ (JSON).isRawJSON(value);
}

function exactNumber(_key, value, context) {
    return typeof value === "number" && String(value) !== context.source ? /** @type {any} */ (JSON).rawJSON(context.source) : value;
}

/** String under a key that says nothing: a credential of a known format, or JSON inside the string. */
function maskJsonString(value, counter) {
    if (SURE_SECRET_VALUE.test(value.trim())) {
        counter.count++;
        return maskedValue(value);
    }
    if (!/^\s*[{[]/.test(value)) return value;
    const inner = maskSecretBody(value);
    counter.count += inner.count;
    return inner.count ? inner.text : value;
}

function maskJsonValue(value, counter, depth = 0) {
    if (typeof value === "string") return maskJsonString(value, counter);
    if (depth > 64 || value === null || typeof value !== "object" || isRawNumber(value)) return value;
    if (Array.isArray(value)) return value.map(item => maskJsonValue(item, counter, depth + 1));
    const out = {};
    for (const [key, item] of Object.entries(value)) {
        if (item !== null && item !== undefined && item !== "" && secretBodyKey(key, item)) {
            out[key] = maskedValue(item);
            counter.count++;
        } else {
            out[key] = maskJsonValue(item, counter, depth + 1);
        }
    }
    return out;
}

function maskFormBody(text, counter) {
    return text.split("&").map(part => {
        const eq = part.indexOf("=");
        if (eq <= 0) return part;
        let name = part.slice(0, eq);
        try { name = decodeURIComponent(name.replace(/\+/g, " ")); } catch (_) { /* malformed percent-encoding: the raw name is kept */ }
        let value = part.slice(eq + 1);
        try { value = decodeURIComponent(value.replace(/\+/g, " ")); } catch (_) { /* malformed percent-encoding: the raw value is kept */ }
        if (!secretBodyParam(name, value) || eq === part.length - 1) return part;
        counter.count++;
        return `${part.slice(0, eq)}=[masked]`;
    }).join("&");
}

/** Paramètre clé=valeur d'un formulaire ou d'une URL citée dans un corps : liste blanche et compteurs compris. */
function secretBodyParam(name, value) {
    return secretBodyKey(name, value) || (SECRET_URL_PARAM.test(name) && !SECRET_BODY_KEY.test(name));
}

/** { text, count } : corps textuel avec ses valeurs secrètes remplacées. */
function maskSecretBody(text, mimeType = "") {
    const counter = { count: 0 };
    const source = String(text ?? "");
    const prefix = (XSSI_PREFIX.exec(source) || [""])[0];
    const rest = source.slice(prefix.length);
    const trimmed = rest.trim();
    if (trimmed.startsWith("{") || trimmed.startsWith("[")) {
        try {
            const masked = maskJsonValue(/** @type {any} */ (JSON).parse(trimmed, exactNumber), counter);
            return { text: prefix + JSON.stringify(masked), count: counter.count };
        } catch (_) {
            // JSON incomplet ou texte mêlé : motifs ci-dessous.
        }
    }
    const form = /x-www-form-urlencoded/i.test(mimeType || "")
        || /^[\w.%+\-[\]]+=[^&\s]*(&[\w.%+\-[\]]+=[^&\s]*)+$/.test(trimmed);
    if (form) return { text: maskFormBody(source, counter), count: counter.count };
    // "clé" : "valeur" (JSON tronqué, objet dans un script) et clé=valeur dans une requête ou un fragment.
    let out = source.replace(/("((?:[^"\\]|\\.){1,80})"\s*:\s*)"((?:[^"\\]|\\.)*)"/g, (match, head, key, value) => {
        if (!value || !secretBodyKey(key, value)) return match;
        counter.count++;
        return `${head}"[masked, ${value.length} chars]"`;
    });
    out = out.replace(/([?&#]([A-Za-z0-9_.%-]{1,80})=)([^&#"'\s<]+)/g, (match, head, key, value) => {
        if (!secretBodyParam(key, value)) return match;
        counter.count++;
        return `${head}[masked]`;
    });
    return { text: out, count: counter.count };
}

// Identifiants connus cités au milieu d'un texte (« Authorization: Bearer ... », jeton GitHub dans un message).
const EMBEDDED_SECRET = /\b(Bearer|Basic)\s+[\w.~+\/=-]{8,}|\b(ya29\.|gh[pousr]_|github_pat_|glpat-|sk-|sk_(live|test)_|rk_(live|test)_|xox[abprs]-|AIza)[\w.-]{8,}|\b(AKIA|ASIA)[0-9A-Z]{12}\b|\beyJ[\w-]+\.[\w-]+\.[\w-]+/g;

function maskLogText(text) {
    return maskSecretBody(text).text.replace(EMBEDDED_SECRET, match => `[masked, ${match.length} chars]`);
}

/** Entrée de console masquée : textes, clés secrètes, et paires { name, value } des aperçus d'objets CDP. */
function maskLogValue(value, depth = 0) {
    if (typeof value === "string") return maskLogText(value);
    if (depth > 32 || value === null || typeof value !== "object") return value;
    if (Array.isArray(value)) return value.map(item => maskLogValue(item, depth + 1));
    const pair = typeof value.name === "string" && Object.prototype.hasOwnProperty.call(value, "value")
        && value.value !== null && value.value !== undefined && value.value !== "" && secretBodyKey(value.name, value.value);
    const out = {};
    for (const [key, item] of Object.entries(value)) {
        if (pair && key === "value") out[key] = maskedValue(item);
        else if (item !== null && item !== undefined && item !== "" && typeof item !== "object" && secretBodyKey(key, item)) {
            out[key] = maskedValue(item);
        } else out[key] = maskLogValue(item, depth + 1);
    }
    return out;
}

// -----------------------------------------------------------------------------
// Téléchargements
// -----------------------------------------------------------------------------
function publicDownload(d) {
    return {
        id: d.id,
        path: d.filename || null,
        // Masquées comme dans le journal réseau : une URL signée (X-Amz-Signature, token=) sortait en clair.
        url: maskUrl(d.finalUrl || d.url || ""),
        referrer: d.referrer ? maskUrl(d.referrer) : null,
        state: d.state,
        danger: d.danger,
        mime: d.mime,
        bytes: d.fileSize !== undefined && d.fileSize >= 0 ? d.fileSize : d.totalBytes,
        bytesReceived: d.bytesReceived,
        startTime: d.startTime,
        endTime: d.endTime || null,
        exists: d.exists,
        error: d.error || null
    };
}

/**
 * Attend la fin d'un téléchargement déclenché par l'onglet (lien, bouton...) et renvoie son chemin. Candidats :
 * téléchargements commencés depuis la dernière action de l'agent sur l'onglet (ou since_ms), d'abord ceux dont le
 * référent ou l'URL a l'origine de l'onglet. Jamais d'acceptation d'un fichier jugé dangereux.
 */
async function waitForDownload(params = {}, client = null) {
    if (!chrome.downloads?.search) throw new Error("chrome.downloads API unavailable");
    // L'onglet de l'agent est obligatoire : sans lui, le téléchargement d'un autre agent pourrait être pris.
    const tabId = await resolveTargetTab(params);
    const timeoutMs = Math.max(0, parseInt(params.timeoutMs !== undefined ? params.timeoutMs : params.timeout, 10) || 30000);
    const since = params.since !== undefined && params.since !== null
        ? Number(params.since)
        : (tabId !== null && lastActionAt.has(tabId) ? lastActionAt.get(tabId) - 1000 : Date.now() - 60000);
    let origin = null;
    if (tabId !== null) {
        try { origin = originOf((await chrome.tabs.get(tabId)).url); } catch (error) { swallowed("tab origin for the download", error); }
    }
    const fromTab = (d) => !origin || [d.referrer, d.url, d.finalUrl].some(u => u && originOf(u) === origin);
    // Download started by the agent's navigation of this tab (any origin, an about:blank tab included), unless a later
    // action of the agent (or an explicit since) came after that navigation.
    const navigation = tabId !== null ? navigationDownloads.get(tabId) : undefined;
    const navId = navigation && navigation.at >= (params.since !== undefined && params.since !== null
        ? Number(params.since) : (lastActionAt.get(tabId) ?? 0)) ? navigation.id : undefined;
    // Déjà rendu à un autre client : jamais donné ni montré à celui-ci.
    const foreign = (d) => downloadOwners.has(d.id) && !ownedBy(downloadOwners.get(d.id), client);
    const start = Date.now();
    let chosen = null;
    let candidates = [];
    for (;;) {
        const items = await chrome.downloads.search({ startedAfter: new Date(since).toISOString(), orderBy: ["-startTime"] });
        candidates = (items || []).filter(d => (!since || Date.parse(d.startTime) >= since) && (d.id === navId || !foreign(d)));
        if (navId !== undefined && !candidates.some(d => d.id === navId)) {
            // Started before since (a navigation more than 60 s ago): looked up by its id.
            candidates = [...((await chrome.downloads.search({ id: navId })) || []).filter(d => d.id === navId), ...candidates];
        }
        chosen = candidates.find(d => d.id === navId) || candidates.find(fromTab) || null;
        // Attribué à l'onglet du client : lui seul pourra en retirer l'entrée (download_erase).
        if (chosen) await rememberDownloadOwner(chosen.id, client);
        // Final answer: the navigation's download is used once.
        if (chosen && navId !== undefined && chosen.id === navId && ["complete", "interrupted"].includes(chosen.state)) navigationDownloads.delete(tabId);
        if (chosen && chosen.state === "complete") {
            return { data: { success: true, ...publicDownload(chosen), waited_ms: Date.now() - start } };
        }
        if (chosen && chosen.state === "interrupted") {
            return { error: `Download interrupted (${chosen.error || "unknown reason"}): ${maskUrl(chosen.finalUrl || chosen.url || "")}` };
        }
        if (Date.now() - start >= timeoutMs) break;
        await sleepMs(pollMs(start, 200));
    }
    if (chosen) {
        const danger = chosen.danger && !["safe", "accepted"].includes(chosen.danger)
            ? `; Chrome rates it "${chosen.danger}" and waits for the user's decision (never accepted by the agent)` : "";
        return { error: `Download not finished after ${timeoutMs} ms (state ${chosen.state}, ${chosen.bytesReceived}/${chosen.totalBytes} bytes${danger}): ${chosen.filename || maskUrl(chosen.url || "")}` };
    }
    // Fichier servi par un autre domaine sans référent : jamais attribué d'office (il peut être à l'utilisateur), dit à l'agent.
    const others = candidates.slice(0, 5).map(d => {
        const name = String(d.filename || "").split(/[\\/]/).pop();
        return `${name ? `"${maskLogText(name)}"` : "unnamed file"} from ${tabOrigin(d.finalUrl || d.url || "") || "unknown"} (${d.state})`;
    });
    const elsewhere = others.length ? ` Started since then from other sites: ${others.join("; ")}: yours only if your action started it, ` +
        "it may be the user's (browser_download_status gives the path)." : "";
    return { error: `No download${origin ? ` from ${origin}` : ""} started since ${new Date(since).toISOString()} (timeout ${timeoutMs} ms). A Chrome "Save as" window may be waiting for the user.${elsewhere}` };
}

/**
 * Retire une entrée de l'historique des téléchargements (le fichier sur disque n'est pas touché). Seulement un
 * téléchargement lancé depuis un onglet du client (attribué par wait_download) : jamais ceux de Julien ni d'un autre
 * agent.
 */
async function eraseDownload(params = {}, client = null) {
    const id = parseInt(params.id !== undefined ? params.id : params.downloadId, 10);
    if (!Number.isInteger(id)) throw new Error("Missing download id");
    if (!ownedBy(downloadOwners.get(id), client)) {
        return { error: `Download ${id} was not started from one of your tabs (browser_wait_download): refused. ` +
            "The user's and other agents' downloads are never erased." };
    }
    const erased = await chrome.downloads.erase({ id });
    downloadOwners.delete(id);
    await saveExtensionState();
    return { data: { success: true, erased: erased || [] } };
}

/**
 * Touche ou raccourci réel (Enter, Escape, Tab, F5, Control+A, Shift+Tab, Control+Shift+K...) sur l'élément qui a
 * le focus, par Input.dispatchKeyEvent (key, code, windowsVirtualKeyCode, modificateurs), émulation du focus comprise.
 */
async function pressKey(params = {}) {
    const tabId = await resolveTargetTab(params);
    const combo = String(params.key ?? "").trim();  // vide : refusé, jamais une Entrée par défaut (elle peut envoyer)
    parseKeyCombo(combo);  // erreur claire avant toute action
    lastActionAt.set(tabId, Date.now());
    const target = await ensureDebugger(tabId);
    try {
        const r = await pressKeyCombo(target, combo);
        if (r.dialog) return { data: dialogInterruption(r.dialog) };
        return { data: { success: true, key: combo, modifiers: r.modifiers, method: "cdp" } };
    } finally {
        scheduleDebuggerDetach(tabId);
    }
}

/**
 * Exécute une opération du kit de saisie sur la cible (localisée dans tous les cadres), sans action de souris.
 */
async function editOperation(params, locate, op, extra, timeoutMs) {
    const tabId = await resolveTargetTab(params);
    let target;
    try {
        target = await ensureDebugger(tabId);
    } catch (error) {
        const fallback = await mouseJsFallback(tabId, { phase: "edit", locate, op, ...extra }, error.message || String(error), timeoutMs);
        return fallback.data ? { ...fallback, data: maskEditState(fallback.data) } : fallback;
    }
    try {
        const runEdit = async (root, loc) => {
            const res = await pageCall(root, { phase: "edit", locate: loc, op, ...extra });
            if (res && res.success && root.key !== "top") Object.assign(res, { frame: frameLabelOf(root, ""), crossOriginFrame: true });
            return res;
        };
        const start = Date.now();
        let res;
        for (;;) {
            res = await locateAndRun(target, locate, runEdit);
            if (res?.__dialog || res?.success || !(res?.notFound || res?.disabled) || Date.now() - start >= timeoutMs) break;
            await sleepMs(MOUSE_RETRY_MS);
        }
        if (res?.__dialog) return { data: dialogInterruption(res.__dialog) };
        if (!res || !res.success) return { error: prepareError(res, locate) };
        return { data: maskEditState(res) };
    } finally {
        scheduleDebuggerDetach(tabId);
    }
}

/**
 * Option d'un <select> natif (localisateur, sélecteur ou marqueur) : valeur posée comme le fait Playwright
 * (selectOption), événements input et change ; une liste personnalisée (role=combobox) se pilote par clics.
 */
async function selectOption(params = {}) {
    const locate = fieldLocate(targetLocate(params, { allowText: false }), params) || { selector: "select", index: 0 };
    const option = {};
    if (params.value !== undefined && params.value !== null) option.value = String(params.value);
    if (params.text !== undefined && params.text !== null) option.text = String(params.text);
    if (params.label !== undefined && params.label !== null && !params.locator) option.label = String(params.label);
    if (params.optionIndex !== undefined && params.optionIndex !== null) option.index = parseInt(params.optionIndex, 10);
    if (!Object.keys(option).length) return { error: "Give value, text or optionIndex of the option to choose" };
    const tabId = await resolveTargetTab(params);
    if (tabId) lastActionAt.set(tabId, Date.now());
    return await editOperation(params, locate, "selectOption", { option }, mouseTimeout(params, 1200));
}

/**
 * Coche ou décoche (case, bouton radio, role=checkbox/switch) par un vrai clic, seulement si l'état diffère ;
 * l'état est relu ensuite (verified).
 */
/**
 * Relecture d'un champ sans aucun geste (browser_fill_form) : verified = l'état actuel correspond à expect
 * ({value} | {option} | {checked}), comparé dans la page ; la valeur d'un champ sensible reste masquée.
 */
async function fieldState(params = {}) {
    const locate = targetLocate(params, { allowText: false });
    if (!locate) return { error: "Missing locator, selector or mark of the field to read back" };
    const expect = params.expect && typeof params.expect === "object" ? params.expect : null;
    const kinds = expect ? ["value", "option", "checked"].filter(k => expect[k] !== undefined && expect[k] !== null) : [];
    if (kinds.length !== 1) return { error: "expect: exactly one key among value, option, checked" };
    const wanted = kinds[0] === "value" ? fieldText(expect.value) : expect[kinds[0]];
    return await editOperation(params, locate, "verify", { expect: { [kinds[0]]: wanted } }, mouseTimeout(params, 1200));
}

async function setChecked(params = {}) {
    const locate = targetLocate(params);
    if (!locate) return { error: "Missing locator, selector, mark or text of the checkbox" };
    const wanted = boolParam(params.checked, true);
    const timeoutMs = mouseTimeout(params, 1200);
    const before = await editOperation(params, locate, "check", {}, timeoutMs);
    if (before.error || before.data?.dialogOpened) return before;
    if (before.data.checked === null || before.data.checked === undefined) {
        return { error: `<${String(before.data.tagName || "element").toLowerCase()}> has no checked state (checkbox, radio, role=checkbox/switch expected)` };
    }
    if (before.data.disabled) return { error: "Checkbox disabled: no click." };
    if (before.data.checked === wanted) {
        return { data: { success: true, checked: wanted, changed: false, verified: true, method: "none" } };
    }
    const click = await performMouseAction(params, {
        kind: "click", locate, button: "left", clickCount: 1, timeoutMs
    });
    if (click.error || click.data?.dialogOpened) return click;
    // Une page qui tient elle-même sa case la met à jour un peu après le clic : relue, sinon une case cochée était annoncée vide.
    let checked = null;
    for (const until = Date.now() + CHECK_SETTLE_MS; ; await sleepMs(CHECK_REREAD_MS)) {
        const after = await editOperation(params, locate, "check", {}, 0);
        if (after.data?.dialogOpened) return after;
        checked = after.data ? after.data.checked : null;
        if (checked === wanted || Date.now() >= until) break;
    }
    const data = {
        ...click.data,
        checked,
        changed: checked !== before.data.checked,
        verified: checked === wanted
    };
    if (!data.verified) data.warning = `State read back ${JSON.stringify(checked)}, expected ${wanted} after the click (radio button, checkbox controlled by the page?). Read the box again before any other click: a second one could undo the first.`;
    return { data };
}
const CHECK_SETTLE_MS = 700;
const CHECK_REREAD_MS = 50;

/**
 * Candidats d'un localisateur dans tous les cadres (aucune action) : rôle, nom, état, valeur, boîte dans le repère du
 * viewport principal, cadre. Indique si une action serait sans ambiguïté (unique).
 */
async function findElements(params = {}) {
    const locator = parseLocator(params.locator);
    if (!locator) return { error: "Missing locator (ex. {\"role\":\"button\",\"name\":\"Valider\"})" };
    const tabId = await resolveTargetTab(params);
    // Boîte de dialogue ouverte, déjà là ou pendant la recherche : la page ne répond à rien (attentes de 17 et 20 s, 22/12).
    const open = pendingDialogs.get(tabId);
    if (open) return { data: dialogAlreadyOpen(open) };
    const watch = waitForDialog(tabId);
    try {
        const search = findInPage(tabId, locator, params);
        search.catch(() => {});  // boîte dite d'abord : son échec tardif n'apprend rien
        return await Promise.race([search, watch.promise.then(dialog => ({ data: dialogInterruption(dialog) }))]);
    } finally {
        watch.cancel();
    }
}

async function findInPage(tabId, locator, params) {
    const target = await ensureDebugger(tabId);
    // Attente d'un contenu (browser_wait_for) : la page d'un onglet de fond ne dessine aucune image, donc ce qui
    // apparaît au bout d'une animation (requestAnimationFrame) ou d'un IntersectionObserver n'apparaissait jamais
    // (banc du 13/12). L'émulation du focus la fait rendre comme un onglet visible, sans toucher à celui de l'utilisateur.
    if (boolParam(params.render, false)) await ensureFocusEmulation(target);
    const limit = Math.max(1, Math.min(100, parseInt(params.limit, 10) || 20));
    // around: the control that receives a click on each candidate (outward-action check of the engine).
    const found = await findAcrossRoots(target, locator, { limit, around: boolParam(params.around, false) });
    if (found.dialog) return { data: dialogInterruption(found.dialog) };
    if (found.invalid) return { error: found.error };
    const candidates = [];
    for (const part of found.perRoot) {
        const placed = part.candidates.filter(c => c.box);
        const boxes = part.root.key === "top" ? placed.map(c => c.box)
            : await boxesInTop(part.root, placed.map(c => c.box), "frame offset for found elements");
        placed.forEach((c, i) => { c.box = roundedBox(boxes[i], 10); });
        for (const c of part.candidates) {
            if (part.root.key !== "top") c.crossOriginFrame = true;
            candidates.push(c);
        }
    }
    const nth = locator.nth;
    return {
        data: {
            count: found.total,
            ...(found.hidden ? { hidden: found.hidden } : {}),
            unique: found.total === 1,
            strict_ok: found.total === 1 || (nth !== undefined && nth !== null && found.total > 0),
            engine: found.engine,
            // Une page sans autre cadre n'a rien à en dire ; crossOriginFrames : seulement quand Chrome en refuse le suivi.
            ...(found.roots.length > 1 ? { frames: found.roots.map(r => ({ frame: r.label, crossOrigin: r.key !== "top", outOfProcess: !!r.oopif })) } : {}),
            ...(typeof crossOriginSupport.get(tabId) === "string" ? { crossOriginFrames: crossOriginSupport.get(tabId) } : {}),
            candidates: candidates.slice(0, limit),
            ...(found.total === 0 ? { nearest: found.nearest, message: notFoundError(locator, found.hidden, found.nearest) } : {})
        }
    };
}
/**
 * Wait for document complete and network idle
 */
const TAB_GONE = /No tab with id/i;
function tabGoneMessage(tabId) { return `Tab ${tabId} was closed while waiting: nothing more to wait for (browser_list_tabs).`; }

async function waitForLoad(params = {}) {
    let tabId = await resolveTargetTab(params);

    const timeoutMs = params.timeoutMs || params.timeout || 8000;
    const startTime = Date.now();

    while (Date.now() - startTime < timeoutMs) {
        try {
            // Un onglet tout juste ouvert (browser_new_tab) est encore sur about:blank, déjà "complete" : tant que
            // Chrome navigue (pendingUrl, status "loading"), ce n'est pas le document attendu.
            const tab = await chrome.tabs.get(tabId);
            // Jugée sur la destination : une navigation qui quitte le Chrome Web Store garde encore son ancienne url.
            const destination = tab?.pendingUrl || tab?.url;
            if (isChromeProtectedPage(destination)) return { error: chromeProtectedMessage(destination) };
            if (tab?.pendingUrl || tab?.status === "loading") {
                await sleepMs(pollMs(startTime));
                continue;
            }
            const stateRes = await withTimeout(evaluateIsolated({
                tabId,
                code: `document.readyState`
            }), Math.max(1, timeoutMs - (Date.now() - startTime)), "page not answering");
            if (stateRes?.data === "complete") {
                return { data: { readyState: "complete", waitedMs: Date.now() - startTime } };
            }
        } catch (e) {
            // Page muette (script sans fin, moteur de rendu figé) : dite à l'échéance, avant que le pont ne coupe.
            if (e?.timedOut && Date.now() - startTime >= timeoutMs) {
                return { data: { readyState: "timeout", waitedMs: Date.now() - startTime,
                    note: "The page does not answer: a script keeps it busy, or it froze. Wait again, or browser_navigate to its address." } };
            }
            // Execution context destroyed during rapid navigation; continue polling until new context settles.
            // Page protected by Chrome reached by a redirect: said at once, never waited for until the timeout.
            if (CHROME_PROTECTED_RAW.test(String(e?.message || ""))) {
                let url = null;
                try { url = (await chrome.tabs.get(tabId))?.url || null; } catch (error) { swallowed("tab address before waiting for load", error); }
                return { error: chromeProtectedMessage(url) };
            }
            // Onglet fermé pendant l'attente : dit tout de suite, jamais rendu comme un délai dépassé « réussi ».
            if (TAB_GONE.test(String(e?.message || ""))) return { error: tabGoneMessage(tabId) };
        }
        await sleepMs(pollMs(startTime));
    }

    return { data: { readyState: "timeout", waitedMs: timeoutMs } };
}

// Requêtes dont la page attend son contenu (un script en route n'a pas encore lancé ses propres requêtes) ; les autres
// (EventSource, média, balise, image...) peuvent rester ouvertes toujours et ne comptent pas. Sans type annoncé : comptée.
const IDLE_COUNTED_TYPES = new Set(["Fetch", "XHR", "Document", "Script", "Stylesheet"]);
// Requête comptée mais muette depuis ce temps (attente longue de Google, API lente) : n'empêche plus « idle », mais elle
// est dite dans la réponse.
const IDLE_QUIET_MS = 5000;
const IDLE_LISTED = 5;

function openRequests(tabId) {
    const now = Date.now();
    const counted = [...(tabInFlightRequests.get(tabId)?.values() || [])].filter(r => !r.type || IDLE_COUNTED_TYPES.has(r.type));
    return { counted, active: counted.filter(r => now - r.activity < IDLE_QUIET_MS) };
}

/** Requêtes encore ouvertes, pour l'agent : domaine seul, type et âge. */
function publicOpenRequests(requests) {
    const now = Date.now();
    return requests.slice(0, IDLE_LISTED).map(r => ({ origin: tabOrigin(r.url), type: r.type, age_ms: now - r.at }));
}

/**
 * Wait until in-flight Fetch, XHR, Document, Script and Stylesheet requests drop to zero for at least idleMs
 */
async function waitForNetworkIdle(params = {}) {
    let tabId = await resolveTargetTab(params);

    const target = await ensureDebugger(tabId);
    await chrome.debugger.sendCommand(target, "Network.enable");

    const idleMs = params.idleMs !== undefined ? parseInt(params.idleMs) : 300;
    const timeoutMs = params.timeoutMs !== undefined ? parseInt(params.timeoutMs) : (params.timeout !== undefined ? parseInt(params.timeout) : 8000);
    const startTime = Date.now();
    let idleSince = null;

    while (Date.now() - startTime < timeoutMs) {
        // Onglet fermé ou débogueur détaché : plus aucune requête n'est suivie, ce n'est pas une page au repos.
        if (!attachedDebuggers.has(tabId)) {
            const open = await chrome.tabs.get(tabId).catch(() => null);
            return { error: open ? `Chrome's debugging of tab ${tabId} was stopped while waiting: its requests are no longer followed. Read the page, or wait again.` : tabGoneMessage(tabId) };
        }
        const { counted, active } = openRequests(tabId);
        if (active.length === 0) {
            if (idleSince === null) {
                idleSince = Date.now();
            } else if (Date.now() - idleSince >= idleMs) {
                return { data: { status: "idle", inFlight: counted.length, waitedMs: Date.now() - startTime, ...(counted.length ? {
                    open: publicOpenRequests(counted),
                    note: `Still open but silent for over ${IDLE_QUIET_MS / 1000} s, not waited for: a long poll, or a slow answer still to come.`
                } : {}) } };
            }
        } else {
            idleSince = null;
        }
        await sleepMs(50);
    }

    const { counted } = openRequests(tabId);
    return { data: { status: "timeout", inFlight: counted.length, waitedMs: timeoutMs, open: publicOpenRequests(counted) } };
}

/**
 * Retrieve session and domain cookies via CDP Network.getCookies
 */
/** Hôte local de développement : localhost, 127.0.0.1, [::1], *.localhost, *.test (jamais un autre domaine). */
function isLocalDevHost(host) {
    const name = String(host || "").trim().toLowerCase().replace(/^\./, "").replace(/\.$/, "");
    return name === "localhost" || name === "127.0.0.1" || name === "[::1]" || name === "::1"
        || name.endsWith(".localhost") || name.endsWith(".test");
}

function isLocalDevUrl(url) {
    try {
        const parsed = new URL(String(url));
        return (parsed.protocol === "http:" || parsed.protocol === "https:") && isLocalDevHost(parsed.hostname);
    } catch (_) {
        return false;
    }
}

const LOCAL_COOKIE_REFUSAL = "Cookie values refused: only for a local development origin " +
    "(localhost, 127.0.0.1, [::1], *.localhost, *.test), never for a real site (the user's session secrets). " +
    "Run again without include_values to get names and attributes.";

/**
 * Cookies via CDP Network.getCookies : noms et attributs. Valeurs jamais par défaut ; includeValues=true seulement si
 * TOUTES les URL visées (l'onglet, ou params.urls) sont locales de développement, refus clair sinon (avant tout appel
 * à Chrome), et seulement pour les cookies de domaines locaux.
 */
async function getCookies(params = {}) {
    let tabId = await resolveTargetTab(params);
    const asked = params.includeValues === true || params.include_values === true;

    let commandParams = {};
    if (params.urls && Array.isArray(params.urls)) {
        commandParams.urls = params.urls;
    } else {
        let tab = null;
        try { tab = await chrome.tabs.get(tabId); } catch (error) { swallowed("tab for its cookies", error); }
        if (tab?.url && !isProtectedUrl(tab.url)) {
            commandParams.urls = [tab.url];
        }
    }
    if (asked && !(commandParams.urls?.length && commandParams.urls.every(isLocalDevUrl))) {
        throw new Error(LOCAL_COOKIE_REFUSAL);
    }

    const target = await ensureDebugger(tabId);
    await chrome.debugger.sendCommand(target, "Network.enable");
    const result = await chrome.debugger.sendCommand(target, "Network.getCookies", commandParams);
    return {
        data: {
            cookieCount: (result.cookies || []).length,
            valuesIncluded: asked,
            cookies: (result.cookies || []).map(c => ({
                name: c.name,
                ...(asked && isLocalDevHost(c.domain) ? { value: c.value } : {}),
                domain: c.domain,
                path: c.path,
                expires: c.expires,
                httpOnly: c.httpOnly,
                secure: c.secure,
                sameSite: c.sameSite
            }))
        }
    };
}

// -----------------------------------------------------------------------------
// Exports de contenu (export_kit.js) : tout est lu dans la page de l'onglet visé (jamais mis au premier plan), avec
// la session de Julien ; aucun cookie ni valeur de champ ne sort de la page.
// -----------------------------------------------------------------------------
const EXPORT_KIT_SOURCE = agyExportKit.toString();
const EK = agyExportKit();
// Fichier binaire transporté en base64 par le pont (messages de 16 Mo au plus) : 8 Mo au plus.
const EXPORT_MAX_BYTES = 8 * 1024 * 1024;
const EXPORT_FETCH_TIMEOUT_MS = 40000;

function exportError(res) {
    if (res?.data?.dialogOpened) return res;
    if (res?.data && typeof res.data === "object" && res.data.error) return { error: res.data.error };
    if (!res?.data) return { error: "The page returned nothing (tab still loading or protected?)" };
    return null;
}

/** Contenu principal de la page (ou d'une zone : selector, locator) en markdown, text ou html, borné. */
async function exportContent(params = {}) {
    const tabId = await resolveTargetTab(params);
    const locator = parseLocator(params.locator);
    const spec = {
        format: params.format || "markdown",
        selector: params.selector || null,
        locator,
        maxChars: params.maxChars !== undefined ? params.maxChars : params.max_chars
    };
    const code = `(${EXPORT_KIT_SOURCE})().pageExport(${JSON.stringify(spec)}, ${locator ? `(${LOCATOR_KIT_SOURCE})()` : "null"})`;
    const res = await evaluateIsolated({ tabId, code });
    return exportError(res) || res;
}

/**
 * Google Docs, Sheets ou Slides ouvert dans l'onglet : URL d'export officielle, fetch depuis la page avec les
 * cookies de la session (credentials: "include"). Repli : même fetch depuis le service worker (droits d'hôte de
 * l'extension) si la page le refuse (CORS d'une redirection). Texte ou base64 renvoyé ; le serveur MCP écrit les
 * binaires sur disque. Aucun cookie n'est lu ni renvoyé.
 */
async function exportGsuite(params = {}) {
    const tabId = await resolveTargetTab(params);
    const tab = await chrome.tabs.get(tabId);
    const plan = EK.gsuitePlan(tab?.url || tab?.pendingUrl || "", params.format, params.gid);
    if (plan.error) return { error: plan.error };
    const opts = { binary: plan.binary, maxBytes: EXPORT_MAX_BYTES, timeoutMs: EXPORT_FETCH_TIMEOUT_MS };
    const res = await evaluateIsolated({ tabId, code: `(${EXPORT_KIT_SOURCE})().fetchResource(${JSON.stringify(plan.url)}, ${JSON.stringify(opts)})` });
    if (res?.data?.dialogOpened) return res;
    let fetched = res?.data || null;
    let via = "page";
    if (fetched?.networkError && typeof fetch === "function") {
        const pageError = fetched.networkError;
        fetched = await EK.fetchResource(plan.url, opts);
        via = "extension";
        if (fetched?.networkError) fetched.networkError = `page : ${pageError} ; extension : ${fetched.networkError}`;
    }
    if (fetched?.networkError && chrome.downloads?.download) {
        // Mesuré le 16/10 sur le vrai Chrome : l'URL d'export redirige vers *.googleusercontent.com, réponse opaque pour
        // fetch (page comme extension : « Failed to fetch »). Un téléchargement par Chrome suit la redirection avec la
        // session, comme Fichier > Télécharger : le fichier est lu par le client puis rangé ou supprimé.
        const fetchError = fetched.networkError;
        fetched = await downloadViaBrowser(plan.url, `nexus-browser-exports/${plan.document_id}.${plan.extension}`, EXPORT_FETCH_TIMEOUT_MS);
        via = "download";
        if (fetched?.networkError) fetched.networkError = `${fetchError}; download: ${fetched.networkError}`;
    }
    const verdict = EK.gsuiteVerdict(plan, fetched);
    if (verdict.error) {
        if (fetched?.downloadId !== undefined) await discardDownload(fetched.downloadId);
        return { error: verdict.error };
    }
    if (fetched?.downloadId !== undefined) {
        // Fichier gardé pour le client ; seule l'entrée de l'historique des téléchargements de Julien est retirée.
        try { await chrome.downloads.erase({ id: fetched.downloadId }); } catch (error) { swallowed("export download entry erase", error); }
    }
    const data = {
        kind: plan.kind,
        label: plan.label,
        document_id: plan.document_id,
        title: String(tab?.title || "").replace(/\s+-\s+Google (Docs|Sheets|Slides|Drive)$/i, "") || null,
        format: plan.format,
        extension: plan.extension,
        binary: plan.binary,
        mime: String(fetched.type || "").split(";")[0].trim() || plan.mime,
        bytes: fetched.bytes,
        filename: fetched.filename || null,
        export_url: plan.url,
        via
    };
    if (plan.kind === "spreadsheets") {
        data.gid = plan.gid;
        if ((plan.format === "csv" || plan.format === "tsv") && plan.gid === null) data.note = "No gid: first sheet of the spreadsheet only (give gid, or open the wanted sheet).";
    }
    if (via === "download") data.download_path = fetched.path;
    else if (plan.binary) data.base64 = fetched.base64;
    else data.text = fetched.text;
    return { data };
}

/**
 * Téléchargement par Chrome (cookies de la session, redirections suivies), sans boîte « Enregistrer sous », dans
 * Téléchargements\nexus-browser-exports\. Rend { ok, status, path, bytes, type, finalUrl, filename, downloadId } ou
 * { networkError }. L'entrée est retirée de l'historique des téléchargements de Julien (le fichier reste, lu par le
 * client qui le range ou le supprime).
 */
async function downloadViaBrowser(url, filename, timeoutMs) {
    let id;
    try {
        id = await chrome.downloads.download({ url, filename, saveAs: false, conflictAction: "uniquify" });
    } catch (error) {
        return { networkError: String(error?.message || error) };
    }
    return await new Promise((resolve) => {
        let done = false;
        const finish = (value) => {
            if (done) return;
            done = true;
            clearTimeout(timer);
            chrome.downloads.onChanged.removeListener(onChanged);
            resolve(value);
        };
        const timer = setTimeout(async () => {
            await discardDownload(id);
            finish({ networkError: `download not finished within ${timeoutMs} ms` });
        }, timeoutMs);
        async function check() {
            const [item] = await chrome.downloads.search({ id });
            if (!item || done) return;
            if (item.state === "complete") {
                finish({
                    ok: true, status: 200, path: item.filename, downloadId: id,
                    bytes: item.fileSize || item.totalBytes || item.bytesReceived || 0,
                    type: item.mime || "", finalUrl: item.finalUrl || item.url,
                    filename: String(item.filename || "").split(/[\\/]/).pop() || null
                });
            } else if (item.state === "interrupted") {
                await discardDownload(id);
                finish({ networkError: `download interrupted (${item.error || "unknown reason"})` });
            }
        }
        function onChanged(delta) {
            if (delta.id === id && (delta.state || delta.error)) check();
        }
        chrome.downloads.onChanged.addListener(onChanged);
        check();
    });
}

/** Fichier d'un téléchargement refusé ou inachevé supprimé, et entrée retirée de l'historique. */
async function discardDownload(id) {
    try { await chrome.downloads.removeFile(id); } catch (error) { swallowed("discarded download file removal", error); }
    try { await chrome.downloads.erase({ id }); } catch (error) { swallowed("discarded download entry erase", error); }
}

/** Transcription de la vidéo YouTube ouverte dans l'onglet (piste choisie par langue, json3 ou vtt). */
async function exportYoutubeTranscript(params = {}) {
    const tabId = await resolveTargetTab(params);
    const tab = await chrome.tabs.get(tabId);
    if (!EK.isYoutubeUrl(tab?.url || "")) return { error: `The tab is not a YouTube page (${String(tab?.url || "?").slice(0, 120)}).` };
    const spec = {
        lang: params.lang || null,
        format: params.format || "json3",
        maxChars: params.maxChars !== undefined ? params.maxChars : params.max_chars,
        enableCaptions: params.enableCaptions !== false,
        timeoutMs: EXPORT_FETCH_TIMEOUT_MS / 2
    };
    const res = await evaluateScript({ tabId, code: `(${EXPORT_KIT_SOURCE})().youtubeTranscript(${JSON.stringify(spec)})` });
    return exportError(res) || res;
}

/**
 * Token-optimized compact interactive element map
 * Returns numbered interactive elements ([#1], [#2]...) with labels, selectors, and box_2d coordinates.
 * Populates window.__nexus_som_elements so elements can be targeted directly.
 */
async function getInteractiveMap(params = {}) {
    let tabId = await resolveTargetTab(params);

    const viewportOnly = params.viewportOnly !== false;
    const maxElements = params.maxElements ? parseInt(params.maxElements) : 60;

    const buildScript = (startMark, budget) => `(() => {
        const lk = ${SENSITIVE_FIELD_EXPR};
        if (!window.__nexus_som_elements) {
            window.__nexus_som_elements = new Map();
        } else {
            window.__nexus_som_elements.clear();
        }

        const selector = "button, a, input, select, textarea, [contenteditable='true'], [contenteditable=''], [contenteditable='plaintext-only'], [role='textbox'], [role='button'], [role='link'], [role='tab'], [role='checkbox'], [role='menuitem'], [onclick], [tabindex]";
        const w = window.innerWidth || (document.documentElement ? document.documentElement.clientWidth : 1) || 1;
        const h = window.innerHeight || (document.documentElement ? document.documentElement.clientHeight : 1) || 1;

        function collectElements(root, elements = []) {
            if (!root || !root.querySelectorAll) return elements;
            try {
                const candidates = Array.from(root.querySelectorAll(selector));
                for (const el of candidates) elements.push(el);
                const all = root.querySelectorAll("*");
                for (const el of all) {
                    if (el.shadowRoot) {
                        collectElements(el.shadowRoot, elements);
                    }
                }
                const iframes = root.querySelectorAll("iframe");
                for (const f of iframes) {
                    try {
                        if (f.contentDocument) collectElements(f.contentDocument, elements);
                    } catch (e) { /* cross-origin frame: its document is not readable, skipped */ }
                }
            } catch (e) { /* frames not queryable: none scanned */ }
            return elements;
        }

        const rawList = collectElements(document);
        const seen = new Set();
        const results = [];
        let markId = ${startMark};

        for (const el of rawList) {
            if (seen.has(el)) continue;
            seen.add(el);

            let rect;
            try {
                rect = lk.pageBox(el);
            } catch(e) {
                continue;
            }

            if (rect.width <= 4 || rect.height <= 4) continue;
            if (${viewportOnly} && !rect.inView) continue;

            try {
                const style = window.getComputedStyle(el);
                if (style.display === "none" || style.visibility === "hidden" || style.opacity === "0") continue;
            } catch (e) { /* computed style unavailable (detached element): treated as visible */ }

            window.__nexus_som_elements.set(markId, el);

            const tag = el.tagName ? el.tagName.toLowerCase() : "element";
            const role = el.getAttribute ? el.getAttribute("role") : null;
            const type = el.type || null;
            // Jamais la valeur d'un champ mot de passe ; celle d'un champ de saisie n'est pas un libellé non plus.
            const fieldValue = (tag === "input" && ["button", "submit", "reset"].includes(String(type).toLowerCase())) ? el.value : "";
            // Éditeur riche (contenteditable, role=textbox) : son contenu est une saisie (peut-être sensible), jamais un libellé.
            const editorHost = !!el.isContentEditable || (role === "textbox" && tag !== "input" && tag !== "textarea");
            const ariaLabel = el.getAttribute ? el.getAttribute("aria-label") : "";
            // Libellé visible d'un champ (<label for>, <label> englobant, aria-labelledby) : sans lui, trois boutons
            // radio "size" ou quatre cases "topping" sont indiscernables pour l'agent. Jamais la valeur saisie.
            const labelledBy = el.getAttribute ? String(el.getAttribute("aria-labelledby") || "").split(/\\s+/)
                .map(id => (id && document.getElementById(id)?.textContent) || "").join(" ").trim() : "";
            const fieldLabel = el.labels && el.labels.length
                ? Array.from(el.labels).map(l => l.innerText || l.textContent || "").join(" ").trim() : "";
            const textRaw = editorHost ? (ariaLabel || labelledBy || fieldLabel || el.title || "")
                : (el.innerText || fieldValue || ariaLabel || labelledBy || fieldLabel || el.placeholder || el.title
                    || el.name || "");
            const label = String(textRaw).trim().slice(0, 60);

            let selectorHint = tag;
            if (el.id) {
                const safeId = (typeof window !== "undefined" && window.CSS && typeof CSS.escape === "function") ? CSS.escape(el.id) : el.id;
                selectorHint += "#" + safeId;
            } else if (el.name) {
                // Gabarit texte : chaque barre oblique inverse est doublée pour survivre à la sérialisation.
                const rawName = String(el.name);
                const safeName = (typeof CSS !== "undefined" && typeof CSS.escape === "function")
                    ? CSS.escape(rawName)
                    : rawName.replace(/["\\\\]/g, "\\\\$&").replace(/\\n/g, "\\\\a ");
                selectorHint += '[name="' + safeName + '"]';
            } else {
                const rawClass = typeof el.className === "string" ? el.className : (el.className?.baseVal || "");
                if (rawClass) {
                    const firstClass = rawClass.trim().split(/\\s+/)[0];
                    if (firstClass && !firstClass.includes("[") && !firstClass.includes("]") && !firstClass.includes("(") && !firstClass.includes(")") && !firstClass.includes(":") && !firstClass.includes(".") && !firstClass.includes("/") && !firstClass.includes("%")) {
                        const safeClass = (typeof CSS !== "undefined" && typeof CSS.escape === "function") ? CSS.escape(firstClass) : firstClass;
                        selectorHint += "." + safeClass;
                    }
                }
            }

            const ymin = Math.max(0, Math.min(1000, Math.round((rect.top / h) * 1000)));
            const xmin = Math.max(0, Math.min(1000, Math.round((rect.left / w) * 1000)));
            const ymax = Math.max(0, Math.min(1000, Math.round((rect.bottom / h) * 1000)));
            const xmax = Math.max(0, Math.min(1000, Math.round((rect.right / w) * 1000)));

            results.push({
                mark: markId,
                tag,
                role,
                type,
                label,
                selector: selectorHint,
                box_2d: [ymin, xmin, ymax, xmax],
                rect: { x: Math.round(rect.x), y: Math.round(rect.y), width: Math.round(rect.width), height: Math.round(rect.height) }
            });

            markId++;
            if (results.length >= ${budget}) break;
        }
        ${SOM_META_SCRIPT};

        return {
            title: typeof document !== "undefined" && document.title ? document.title : "",
            url: typeof window !== "undefined" && window.location ? window.location.href : "",
            viewport: { width: w, height: h },
            count: results.length,
            elements: results
        };
    })()`;

    const top = await evaluateIsolated({ tabId, code: buildScript(1, maxElements) });
    markRoots.delete(tabId);
    snapshotStates.delete(tabId);  // marks renumérotées de 1 : l'instantané suivant repart de zéro
    if (!top?.data || top.data.dialogOpened || !Array.isArray(top.data.elements)) return top;
    // Cadres d'une autre origine : marqueurs à la suite, boîtes ramenées au viewport principal, cadre indiqué.
    const elements = top.data.elements;
    const marks = new Map();
    const frames = [];
    // Marqueurs numérotés à la suite d'un cadre à l'autre : chaque cadre est traité avant d'évaluer le suivant.
    await crossOriginFrameEvaluations(tabId, () => {
        const used = elements.length;
        return used >= maxElements ? null : buildScript(used + 1, maxElements - used);
    }, async (root, value) => {
        if (!value || !Array.isArray(value.elements)) return;
        frames.push({ frame: root.label, url: value.url, count: value.elements.length });
        const rects = await boxesInTop(root, value.elements.map(el => el.rect), "frame offset for the interactive map");
        const vw = top.data.viewport?.width || 1;
        const vh = top.data.viewport?.height || 1;
        for (const [i, el] of value.elements.entries()) {
            const rect = roundedBox(rects[i]);
            const clamp = (v) => Math.max(0, Math.min(1000, Math.round(v)));
            elements.push({
                ...el,
                rect,
                box_2d: [clamp(rect.y / vh * 1000), clamp(rect.x / vw * 1000), clamp((rect.y + rect.height) / vh * 1000), clamp((rect.x + rect.width) / vw * 1000)],
                frame: root.label,
                crossOriginFrame: true
            });
            marks.set(el.mark, root.key);
        }
    });
    if (marks.size) markRoots.set(tabId, marks);
    top.data.count = elements.length;
    if (frames.length) top.data.frames = frames;
    return top;
}

/**
 * Évalue un script dans chaque cadre d'une autre origine (monde isolé) ; codeFor(root) peut renvoyer null pour sauter.
 */
async function crossOriginFrameEvaluations(tabId, codeFor, onResult) {
    const out = [];
    let target;
    try { target = await ensureDebugger(tabId); } catch (_) { return out; }
    let roots = [];
    try { roots = (await listFrameRoots(target)).slice(1); } catch (_) { return out; }
    for (const root of roots) {
        const code = typeof codeFor === "function" ? codeFor(root) : codeFor;
        if (!code) continue;
        const answer = await evaluateInFrame(root, code);
        if (!answer) continue;
        out.push(answer);
        if (onResult) await onResult(root, answer.value);
    }
    return out;
}

/** Script évalué dans le monde isolé d'un cadre (repris une fois si le cadre a navigué) ; null s'il n'a pas répondu. */
async function evaluateInFrame(root, code) {
    for (let attempt = 0; attempt < 2; attempt++) {
        try {
            const contextId = await rootContextId(root, attempt > 0);
            const res = await sendCommandWatchingDialogs(root.target, "Runtime.evaluate", {
                expression: code, contextId, returnByValue: true, awaitPromise: true
            });
            return res?.__dialog || res?.exceptionDetails ? null : { root, value: res?.result?.value };
        } catch (error) {
            if (!isContextLost(error)) return null;
        }
    }
    return null;
}

/**
 * Glisser-déposer réel : bouton gauche enfoncé sur la source, déplacements intermédiaires (buttons: 1), relâché sur la
 * destination, par CDP Input.dispatchMouseEvent (événements isTrusted, glisser HTML5 natif compris).
 * Cibles : sélecteurs, numéros de marqueurs ou coordonnées {x, y} du viewport principal.
 * Le DragEvent HTML5 synthétique n'est plus envoyé en plus (il déposait deux fois) : seulement en repli explicite,
 * si la source est draggable et qu'aucun drop de confiance n'a atteint la destination.
 */
async function dragAndDrop(params = {}) {
    const deadline = Date.now() + DRAG_DEADLINE_MS;
    const tabId = await resolveTargetTab(params);

    const side = (selector, mark, coords, locator) => {
        const loc = parseLocator(locator);
        if (loc) return { locate: { locator: loc } };
        if (coords && Array.isArray(coords) && coords.length >= 2) return { point: { x: Number(coords[0]), y: Number(coords[1]) } };
        if (coords && coords.x !== undefined && coords.y !== undefined) return { point: { x: Number(coords.x), y: Number(coords.y) } };
        if (mark !== undefined && mark !== null && !isNaN(parseInt(mark, 10))) return { locate: { mark: parseInt(mark, 10) } };
        if (selector) return { locate: { selector, index: 0 } };
        return null;
    };
    const from = side(params.from_selector || params.fromSelector,
        params.from_mark !== undefined ? params.from_mark : params.fromMark,
        params.from_coordinates || params.fromCoordinates, params.from_locator || params.fromLocator);
    const to = side(params.to_selector || params.toSelector,
        params.to_mark !== undefined ? params.to_mark : params.toMark,
        params.to_coordinates || params.toCoordinates, params.to_locator || params.toLocator);
    if (!from) return { error: "Source location not found for drag-and-drop: " + JSON.stringify(params) };
    if (!to) return { error: "Destination location not found for drag-and-drop: " + JSON.stringify(params) };

    const steps = params.steps !== undefined ? Math.min(DRAG_MAX_STEPS, Math.max(2, parseInt(params.steps, 10) || 2)) : 12;
    const delay = params.delayMs !== undefined ? Math.max(0, parseInt(params.delayMs, 10) || 0) : 15;
    const timeoutMs = mouseTimeout(params, 1200);

    let target;
    try {
        target = await ensureDebugger(tabId);
    } catch (error) {
        return await dragJsFallback(tabId, from, to, error.message || String(error), timeoutMs);
    }

    lastActionAt.set(tabId, Date.now());
    const probes = [];
    const fail = async (result) => {
        for (const p of probes) await releaseMouseProbes(p.root, [p.id]);
        return result;
    };
    let src = null;
    let dst = null;
    try {
        // Source centrée, destination amenée au plus près, puis point de la source relu sans défiler.
        if (from.locate) {
            src = await prepareAnywhere(target, from.locate, { scroll: "center", timeoutMs });
            if (src?.__dialog) return { data: { ...dialogInterruption(src.__dialog), method: "cdp" } };
            if (!src?.success) return { error: "Source : " + prepareError(src, from.locate) };
        }
        if (to.locate) {
            dst = await prepareAnywhere(target, to.locate, {
                scroll: "nearest", probe: ["dragenter", "dragover", "drop", "mouseup", "pointerup"], timeoutMs
            });
            if (dst?.__dialog) return await fail({ data: { ...dialogInterruption(dst.__dialog), method: "cdp" } });
            if (dst?.probeId) probes.push({ root: dst.root, id: dst.probeId });
            if (!dst?.success) return await fail({ error: "Destination : " + prepareError(dst, to.locate) });
        }
        if (from.locate) {
            src = await prepareAnywhere(target, from.locate, {
                scroll: "none", probe: ["mousedown", "pointerdown", "dragstart"], timeoutMs: 0
            });
            if (src?.__dialog) return await fail({ data: { ...dialogInterruption(src.__dialog), method: "cdp" } });
            if (src?.probeId) probes.push({ root: src.root, id: src.probeId });
            if (!src?.success) {
                return await fail({ error: "Source and destination are not reachable in the same view: " + prepareError(src, from.locate) });
            }
        }
    } catch (error) {
        if (!isDebuggerUnavailable(error)) throw error;
        attachedDebuggers.delete(tabId);
        return await dragJsFallback(tabId, from, to, error.message || String(error), timeoutMs);
    }

    const start = from.point || src.point;
    const end = to.point || dst.point;
    let run;
    try {
        run = await runMouseSequence(target, mouseDragSequence(start, end, steps), delay, deadline);
    } catch (error) {
        await fail(null);
        throw error;
    } finally {
        scheduleDebuggerDetach(tabId);
    }
    // steps : déplacements réellement envoyés bouton enfoncé (moins que demandé quand l'onglet se dessine lentement).
    const report = { success: true, method: "cdp", from: start, to: end, steps: run.moves };
    if (!run.dialog && run.moves < steps) report.steps_note = `The tab draws slowly: ${run.moves} moves sent instead of ${steps}, up to the destination.`;
    if (run.dialog) return { data: { ...dialogInterruption(run.dialog), ...report } };

    // Le drop natif peut suivre de peu le relâchement : relecture brève de la sonde de destination.
    let dstProbe = null;
    if (dst?.probeId) {
        // Rien de déplaçable nativement sous la source (draggable, lien, image, texte sélectionné) : aucun drop HTML5
        // ne viendra, une seule lecture (banc du 14/12 : 0,3 s d'attente après chaque glisser à la souris).
        const tries = src && src.dragCapable === false ? 1 : 5;
        for (let i = 0; i < tries; i++) {
            dstProbe = await readMouseProbe(dst.root, dst.probeId, false);
            if (!dstProbe || dstProbe.drops > 0) break;
            await sleepMs(MOUSE_RETRY_MS);
        }
    }
    let html5Fallback = false;
    const sameContext = src?.root && dst?.root && src.root.key === dst.root.key;
    if (src?.draggable && src.probeId && dstProbe && dstProbe.drops === 0 && sameContext) {
        try {
            const res = await pageCall(src.root, { phase: "html5drop", srcProbe: src.probeId, dstProbe: dst.probeId });
            if (res?.__dialog) {
                return { data: { ...dialogInterruption(res.__dialog), ...report, method: "cdp+html5_fallback", html5_fallback: true } };
            }
            html5Fallback = !!res?.dispatched;
        } catch (error) { swallowed("HTML5 drag-and-drop fallback", error); }
    }
    const srcProbe = src ? await readMouseProbe(src.root, src.probeId) : null;
    if (dst) await readMouseProbe(dst.root, dst.probeId);
    report.method = html5Fallback ? "cdp+html5_fallback" : "cdp";
    report.html5_fallback = html5Fallback;
    report.drop_events = dstProbe ? dstProbe.drops : null;
    report.trusted_drop = dstProbe ? dstProbe.drops > 0 : null;
    report.trusted_drag = srcProbe ? srcProbe.trusted > 0 : null;
    if (html5Fallback) {
        report.warning = "No trusted drop after the CDP sequence: synthetic HTML5 DragEvent sent once as a fallback.";
    }
    return { data: report };
}

/**
 * Repli sans débogueur du glisser : DragEvent HTML5 synthétiques (isTrusted=false), signalés comme tels.
 */
async function dragJsFallback(tabId, from, to, reason, timeoutMs) {
    const spec = {
        phase: "jsdrag",
        from: from.locate || { point: from.point },
        to: to.locate || { point: to.point }
    };
    const result = await mouseJsFallback(tabId, spec, reason, timeoutMs);
    if (result.data) {
        delete result.data.trusted_click;
        result.data.trusted_drop = false;
    }
    return result;
}
