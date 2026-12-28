// Lecture SANS GESTE de ce qu'un clic ou une touche déclencherait (accord lié à l'action exacte, 2.12.0). Envoyée par
// le serveur MCP et la CLI dans le monde isolé de l'onglet par le chemin existant du pont (cdp-send, Runtime.evaluate) :
// aucune action nouvelle de l'extension. Ne modifie rien dans la page (ni focus, ni défilement, ni valeur).
// Rend : libellé de l'élément cliquable, boutons d'envoi de son formulaire, champs de ce formulaire (jamais la valeur
// d'un champ sensible), destinataires et pièces jointes reconnaissables, URL et titre.
// spec : {mark} | {selector, index, typed} | {text} | {id, tag, point, box} (candidat de l'action find) | {} (élément actif) ;
// typed (toute cible) : le champ où browser_fill et browser_type_keys écrivent (fieldOf, editTargetOf) : celui d'un libellé, celui que
// l'élément contient s'il n'en est pas un (picker : une date, une couleur... dont l'extension n'envoie aucune touche), et sans index
// le seul visible du sélecteur plutôt que le premier (twin : ce n'est pas le premier) ;
// keys (["Alt+S"]) : raccourcis envoyés, dont les contrôles visés sont rendus (accesskey, aria-keyshortcuts) ;
// shortcutsUnnamed : combien d'entre eux n'ont aucun nom lisible.
// controls : ce que le clic active ({name, kind: button | link | area (ligne ou carte cliquable sans rôle) | setting | field | text}), avec la boîte de dialogue de la page qui
// l'entoure (dialog : ses textes, ses boutons et ses cases à cocher, bornés ; outer : les boîtes autour de celle-ci) ; enter : ce qu'Entrée active quand le focus n'est pas sur un
// bouton (bouton par défaut du formulaire) ; shortcutControls : de même pour les raccourcis ;
// otherDialogs : sans focus, les autres boîtes ouvertes. choice : une case ou un bouton radio, ou son libellé ; pick : une option ou un
// interrupteur ; pressed : une tuile (aria-pressed) ; own : le nom de l'élément visé dans un contrôle qui en a un autre ; popup : Entrée après une flèche y choisit une entrée ;
// checked : l'état lu du contrôle ; fieldsUnreadable : le formulaire a un éditeur dans un cadre d'une autre origine.
function triggerProbe(spec) {
    const win = typeof window !== "undefined" ? window : globalThis;
    const doc = typeof document !== "undefined" ? document : null;
    const clip = (v, n) => String(v === undefined || v === null ? "" : v).replace(/[\s ]+/g, " ").trim().slice(0, n || 200);
    const tag = (n) => String((n && n.tagName) || "").toUpperCase();
    const attr = (n, a) => (n && typeof n.getAttribute === "function" ? n.getAttribute(a) : null);
    // Arbre RENDU : un nœud placé dans un <slot> remonte par ce slot (le bouton du composant web qui l'affiche).
    const parentOf = (n) => n.assignedSlot || n.parentElement || (n.parentNode && n.parentNode.host) || null;
    const docOf = (n) => (n && n.ownerDocument) || doc;
    const roleOf = (n) => String(attr(n, "role") || "").toLowerCase();
    // Type d'un <input> selon HTML : absent, vide ou inconnu (type="short_text" de Typeform) = texte ; autres balises :
    // leur type (« textarea », « select-one »...).
    const INPUT_TYPES = new Set(["hidden", "text", "search", "tel", "url", "email", "password", "date", "month", "week",
        "time", "datetime-local", "number", "range", "color", "checkbox", "radio", "file", "submit", "image", "reset", "button"]);
    const typeOf = (n) => {
        if (tag(n) === "INPUT") {
            const t = String(attr(n, "type") || "").trim().toLowerCase();
            return INPUT_TYPES.has(t) ? t : "text";
        }
        return String(attr(n, "type") || (n && n.type) || "").toLowerCase();
    };
    const TEXT_TYPES = new Set(["text", "search", "email", "url", "tel", "password", "number"]);
    const ACTIVE_ROLES = new Set(["button", "link", "menuitem", "menuitemcheckbox", "menuitemradio", "tab", "option", "switch", "checkbox", "radio", "treeitem"]);
    const BUTTON_TYPES = new Set(["submit", "button", "image", "reset", "checkbox", "radio"]);
    const isTextInput = (n) => tag(n) === "INPUT" && TEXT_TYPES.has(typeOf(n));
    const activatingSelf = (n) => {
        const t = tag(n);
        if (t === "BUTTON" || t === "SUMMARY" || (t === "A" && attr(n, "href") !== null)) return true;
        if (t === "INPUT") return BUTTON_TYPES.has(typeOf(n));
        return ACTIVE_ROLES.has(roleOf(n));
    };
    // Bouton d'un composant web (<he-button>, <sl-button>...) : premier contrôle de sa shadow root.
    const shadowControl = (n) => {
        if (!n || !n.shadowRoot || !tag(n).includes("-")) return null;
        try { return Array.from(n.shadowRoot.querySelectorAll("*")).find(activatingSelf) || null; } catch (_) { return null; }
    };
    const activating = (n) => activatingSelf(n) || !!shadowControl(n);
    const editable = (n) => isTextInput(n) || tag(n) === "TEXTAREA" || tag(n) === "SELECT" || !!(n && n.isContentEditable)
        || ["textbox", "searchbox", "combobox"].includes(roleOf(n));
    const isField = (n) => !!n && editable(n) && !activating(n);
    // Même règle que les lectures de page (locator_kit.js, sensitiveName) : un champ nommé comme un secret (cardnumber,
    // cvv, otp, iban, pwd...) est masqué aussi sans type=password ni autocomplete, sinon sa valeur partait en clair
    // dans le résumé de l'accord.
    const SENSITIVE_NAME = /passw|pwd|passcode|mot.?de.?passe|mdp/i;
    const SENSITIVE_WORDS = new Set(["cvc", "cvv", "cvv2", "csc", "cvn", "ccv", "otp", "totp", "hotp", "pin", "iban",
        "pincode", "otpcode", "cardnumber", "cardnum", "cardno", "ccnumber", "ccnum", "ccno", "creditcard",
        "securitycode", "cardcode", "cardcvc", "cardcvv", "cardcsc", "cccsc", "cccvc", "cccvv",
        "numerocarte", "numcarte", "nocarte", "ncarte", "numerocb", "numcb", "cryptogramme", "codesecurite", "codecarte",
        "codesms", "smscode", "codeverification", "verificationcode", "codeconfirmation", "confirmationcode", "mfacode",
        "codemfa", "2facode", "code2fa", "factorcode", "codeacces", "accesscode", "clientsecret", "apikey",
        "accesstoken", "passphrase", "ssn"]);
    const SENSITIVE_FILLERS = new Set(["de", "du", "d", "la", "of", "the"]);  // « numéro de carte », « code d'accès »
    // Types dont le libellé ne dit rien d'un secret saisi (« Enregistrer ma carte », recherche par IBAN...).
    const SENSITIVE_LABEL_FREE = new Set(["checkbox", "radio", "button", "submit", "reset", "image", "file", "range", "color", "hidden", "search"]);
    // Dans un libellé, « pin » n'est un code qu'à côté d'un de ces mots (ou d'un nombre de chiffres).
    const SENSITIVE_PIN_WORDS = new Set(["code", "codes", "number", "numero", "digit", "digits", "chiffres", "enter", "saisir", "saisissez",
        "entrer", "entrez", "tapez", "your", "votre", "my", "mon", "ton", "new", "nouveau", "old", "ancien", "current", "actuel", "confirm", "confirmer",
        "confirmez", "repeat", "verify", "choose", "create", "set", "card", "carte", "bank", "sim", "debit", "credit", "security", "secret", "account",
        "login", "or", "ou", "and", "et", "otp", "ihre", "ihr", "neue", "neuer", "tu", "su", "seu", "nuevo", "novo", "nuovo", "uw", "je", "nieuwe"]);
    const SENSITIVE_LABEL_ENDS = new Set(["name", "title", "location", "description", "nom", "titre", "emplacement"]);
    const sensitiveName = (text, label) => {
        const raw = String(text || "").normalize("NFD").replace(/[\u0300-\u036f]/g, "");
        if (SENSITIVE_NAME.test(raw)) return true;
        const words = raw.replace(/([a-z0-9])([A-Z])/g, "$1 $2").replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
            .toLowerCase().split(/[^a-z0-9]+/).filter(w => w && !SENSITIVE_FILLERS.has(w));
        // Libellé : « Pin title », « API key name » nomment autre chose qu'un secret ; « pin » seul est aussi une épingle.
        if (label && SENSITIVE_LABEL_ENDS.has(words[words.length - 1])) return false;
        const pin = (i) => !label || words.length === 1 || [words[i - 1], words[i + 1]].some(w => /^\d+$/.test(w || "") || SENSITIVE_PIN_WORDS.has(w));
        return words.some((w, i) => (SENSITIVE_WORDS.has(w) && (w !== "pin" || pin(i))) || (i > 0 && SENSITIVE_WORDS.has(words[i - 1] + w)));
    };
    const sensitive = (n) => {
        const ac = String(attr(n, "autocomplete") || "").toLowerCase();
        if (typeOf(n) === "password" || /one-time-code|cc-|password/.test(ac)) return true;
        if (tag(n) !== "INPUT" && tag(n) !== "TEXTAREA") return false;
        if (sensitiveName(String(attr(n, "name") || "") + " " + String(attr(n, "id") || ""))) return true;
        if (SENSITIVE_LABEL_FREE.has(typeOf(n))) return false;
        return [clip(attr(n, "aria-label")), clip(n.labels ? Array.from(n.labels).map(l => l.textContent).join(" ") : "")]
            .some(t => t.length <= 60 && sensitiveName(t, true));
    };
    // Texte rendu : shadow roots et contenu distribué dans les <slot> compris (innerText s'arrête à l'hôte).
    const SKIP_TEXT = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE"]);
    const renderedText = (n, depth) => {
        depth = depth || 0;
        if (!n || depth > 40) return "";
        if (n.nodeType === 3) return String(n.data !== undefined ? n.data : n.textContent || "");
        if (n.nodeType !== 1 && n.nodeType !== 11) return "";
        if (SKIP_TEXT.has(tag(n))) return "";
        let kids = [];
        try {
            if (tag(n) === "SLOT" && typeof n.assignedNodes === "function") {
                kids = Array.from(n.assignedNodes({ flatten: true }));
                if (!kids.length) kids = Array.from(n.childNodes || []);
            } else {
                kids = Array.from((n.shadowRoot || n).childNodes || []);
            }
        } catch (_) { return ""; }
        return kids.map(k => renderedText(k, depth + 1)).join(" ");
    };
    const nameOf = (n) => {
        const d = docOf(n);
        const byIds = String(attr(n, "aria-labelledby") || "").split(/\s+/).filter(Boolean)
            .map(id => d && d.getElementById ? d.getElementById(id) : null).filter(Boolean).map(x => x.textContent).join(" ");
        const labels = n.labels ? Array.from(n.labels).map(l => l.textContent).join(" ") : "";
        // La valeur d'une case ou d'un bouton radio (« on » par défaut) n'est pas son nom : son libellé l'est.
        const buttonValue = tag(n) === "INPUT" && BUTTON_TYPES.has(typeOf(n)) ? (["checkbox", "radio"].includes(typeOf(n)) ? clip(labels) : n.value) : "";
        let img = null;
        try { img = typeof n.querySelector === "function" ? n.querySelector("img") : null; } catch (_) {}
        const text = n.innerText !== undefined && n.innerText !== null ? n.innerText : n.textContent;
        const fieldName = isField(n) ? (clip(labels) || attr(n, "placeholder") || attr(n, "title") || attr(n, "name")) : "";
        const inner = shadowControl(n);
        return clip(clip(byIds) || attr(n, "aria-label") || fieldName || buttonValue || clip(text)
            || (isField(n) ? "" : clip(renderedText(n))) || (inner ? nameOf(inner) : "") || attr(n, "alt")
            || attr(n, "title") || (img ? attr(img, "alt") : "") || labels, 160);
    };
    const descendants = (root) => {
        try { return Array.from(root.querySelectorAll("*")); } catch (_) { return []; }
    };
    // Descendants, shadow roots comprises (même portée que la recherche par texte du clic).
    const deepDescendants = (root, out, depth) => {
        out = out || [];
        if ((depth || 0) > 32) return out;
        for (const n of descendants(root)) {
            out.push(n);
            if (n.shadowRoot) deepDescendants(n.shadowRoot, out, (depth || 0) + 1);
        }
        return out;
    };
    function findDeep(root, selector, index, out) {
        if (!root || !root.querySelectorAll) return null;
        try {
            const els = root.querySelectorAll(selector);
            if (out) out.push(...els);
            else if (els && els[index]) return els[index];
        } catch (_) {}
        for (const child of descendants(root)) {
            if (child.shadowRoot) {
                const res = findDeep(child.shadowRoot, selector, index, out);
                if (res) return res;
            }
            if (tag(child) === "IFRAME") {
                try { if (child.contentDocument) { const res = findDeep(child.contentDocument, selector, index, out); if (res) return res; } } catch (_) {}
            }
        }
        return null;
    }
    // --- Boîte de dialogue de la page autour d'un contrôle, et ce qu'elle demande.
    const styleOf = (n) => { try { return win.getComputedStyle(n); } catch (_) { return null; } };
    const hidden = (n) => {
        if (attr(n, "hidden") !== null) return true;
        const style = styleOf(n);
        return !!style && (style.display === "none" || style.visibility === "hidden" || style.visibility === "collapse");
    };
    const isDialog = (n) => tag(n) === "DIALOG" || ["dialog", "alertdialog"].includes(roleOf(n)) || attr(n, "aria-modal") === "true";
    const SETTING_ROLES = new Set(["checkbox", "radio", "switch", "tab", "option", "treeitem", "menuitemcheckbox", "menuitemradio"]);
    const nearest = (n, selector) => (n && typeof n.closest === "function" ? n.closest(selector) : null);
    // Un lien ouvre une adresse, route de la page (#/transfer) comprise ; sans adresse, ou quand il appelle ou soumet (tel:, data-method), il agit comme un bouton.
    const opens = (a) => {
        const href = String(attr(a, "href") || "").trim();
        const method = attr(a, "data-method") || attr(a, "data-turbo-method");
        return !!href && !/^(#(?!!?\/)|javascript:|tel:|sms:|callto:|facetime)/i.test(href) && (!method || /^get$/i.test(method));
    };
    // La case ou le bouton radio qu'un <label> active.
    const boxOf = (n) => {
        const label = activating(n) ? null : nearest(n, "label");
        const box = label && label.control;
        return box && tag(box) === "INPUT" && ["checkbox", "radio"].includes(typeOf(box)) ? box : n;
    };
    const isChoice = (n) => {
        const box = boxOf(n), role = roleOf(box);
        return ["checkbox", "radio", "menuitemcheckbox", "menuitemradio"].includes(role)
            || (!role && tag(box) === "INPUT" && ["checkbox", "radio"].includes(typeOf(box)));
    };
    const isRadio = (n) => { const box = boxOf(n), role = roleOf(box); return ["radio", "menuitemradio"].includes(role) || (!role && typeOf(box) === "radio"); };
    const isPick = (n) => ["option", "switch"].includes(roleOf(boxOf(n)));
    const POPUPS = ["true", "menu", "listbox", "tree", "grid"];
    const checkedOf = (n) => {
        const box = boxOf(n), aria = attr(box, "aria-checked");
        if (aria === "true" || aria === "false") return aria === "true";
        return tag(box) === "INPUT" && ["checkbox", "radio"].includes(typeOf(box)) && !aria && !box.indeterminate ? !!box.checked : null;
    };
    const kindOf = (n) => {
        if (!activating(n)) {
            if (isField(n)) return "field";
            const style = styleOf(n);
            if (!style || style.cursor !== "pointer" || isDialog(n)) return "text";
            const link = nearest(n, "a");
            return link && !opens(link) ? "button" : "area";
        }
        if (tag(n) === "SUMMARY" || SETTING_ROLES.has(roleOf(n)) || (tag(n) === "INPUT" && ["checkbox", "radio"].includes(typeOf(n)))) return "setting";
        // Un bouton qui déplie ou ouvre un menu ne répond pas à la question.
        if (attr(n, "aria-expanded") !== null || POPUPS.includes(attr(n, "aria-haspopup"))) return "setting";
        if (roleOf(n) === "link" && tag(n) !== "A") return "link";  // ligne d'une messagerie
        if (tag(n) === "A" && roleOf(n) !== "button" && opens(n)) return "link";
        return "button";
    };
    // Balises en ligne : « Supprimer <b>notes.txt</b> définitivement ? » est un seul texte.
    const INLINE = new Set(["A", "ABBR", "B", "BDI", "BDO", "CITE", "CODE", "DEL", "DFN", "EM", "FONT", "I", "INS", "KBD", "MARK", "Q", "S", "SAMP",
        "SLOT", "SMALL", "SPAN", "STRONG", "SUB", "SUP", "TIME", "U", "VAR", "WBR"]);
    const SKIP_ROLES = new Set(["grid", "listbox", "menu", "menubar", "row", "table", "tablist", "tree", "treegrid"]);
    const firstLine = (root) => {
        let text = "", done = false;
        const walk = (n) => {
            for (const k of Array.from(n.childNodes || [])) {
                if (done) return;
                if (k.nodeType === 3) { text += k.data !== undefined ? k.data : k.textContent; continue; }
                if (k.nodeType !== 1 || hidden(k)) continue;
                const style = styleOf(k);
                const block = !INLINE.has(tag(k)) || (style && /^(block|flex|grid|table|list-item)/.test(style.display || ""));
                if (block && clip(text)) { done = true; return; }
                walk(k);
                if (block && clip(text)) done = true;
            }
        };
        if (root) walk(root);
        return clip(text, 160);
    };
    // Un texte trop long garde son début et sa fin (« ... cette action est irréversible »).
    const bounded = (v) => { const t = clip(v, 1e6); return t.length > 500 ? t.slice(0, 300) + " … " + t.slice(-200) : t; };
    // Un tableau de données a un en-tête ou plus de 3 lignes ; les autres sont de la mise en page, où tient parfois la question.
    const isDataTable = (n) => !["presentation", "none"].includes(roleOf(n)) && (descendants(n).some(c => tag(c) === "TH" || tag(c) === "CAPTION") || descendants(n).filter(c => tag(c) === "TR").length > 3);
    // Un <div> cliquable (cursor: pointer, que ses enfants héritent) sert de bouton.
    const pointer = (n) => { const style = n && n.nodeType === 1 ? styleOf(n) : null; return !!style && style.cursor === "pointer"; };
    const isPlainButton = (n) => {
        if (activating(n) || editable(n) || tag(n) === "LABEL" || !pointer(n) || pointer(parentOf(n)) || descendants(n).some(c => activating(c) || editable(c))) return false;
        const name = nameOf(n);
        return name.length > 0 && name.length <= 80 && !/[?？]/.test(name);
    };
    const readDialog = (dialog) => {
        const texts = [], buttons = [], options = [], links = [], chosen = [];
        let line = "", seen = 0;
        const add = (list, v) => { const t = bounded(v); if (t && !list.includes(t)) list.push(t); };
        const flush = () => { add(texts, line); line = ""; };
        const kidsOf = (n) => {
            if (tag(n) === "SLOT" && typeof n.assignedNodes === "function") { const given = Array.from(n.assignedNodes({ flatten: true })); if (given.length) return given; }
            if (tag(n) === "IFRAME") { const inner = n.contentDocument; return inner && inner.body ? [inner.body] : []; }
            return Array.from((n.shadowRoot || n).childNodes || []);
        };
        const walk = (n, depth) => {
            if (!n || depth > 60 || ++seen > 4000) return;
            if (n.nodeType === 3) { line += String(n.data !== undefined ? n.data : n.textContent || ""); return; }
            if (n.nodeType !== 1 || SKIP_TEXT.has(tag(n)) || hidden(n)) return;
            if (n !== dialog) {
                if (isDialog(n) || SKIP_ROLES.has(roleOf(n)) || (tag(n) === "TABLE" && isDataTable(n))) return;
                if (isPlainButton(n)) { flush(); buttons.push(clip(nameOf(n), 120)); return; }
                const box = tag(n) === "LABEL" ? n.control || null : null;
                if (activating(n) || (box && ["checkbox", "radio"].includes(typeOf(box)))) {
                    const kind = box ? "setting" : kindOf(n);
                    if (kind === "link") add(links, clip(nameOf(n), 120));
                    if (kind === "button" || (kind === "link" && tag(n) !== "A")) { flush(); buttons.push(clip(nameOf(n), 120)); return; }
                    if (kind === "setting") {
                        flush();
                        add(options, nameOf(n));
                        // Case ou bouton radio coché ; un état illisible compte comme coché (« Supprimer pour tous »).
                        if ((isChoice(n) || isPick(n)) && checkedOf(n) !== false && attr(boxOf(n), "aria-selected") !== "false") add(chosen, nameOf(n));
                        return;
                    }
                } else if (editable(n)) return;
            }
            const block = !INLINE.has(tag(n));
            if (block) flush();
            let kids = [];
            try { kids = kidsOf(n); } catch (_) {}
            for (const kid of kids) walk(kid, depth + 1);
            if (block) flush();
        };
        add(texts, attr(dialog, "aria-label"));
        walk(dialog, 0);
        flush();
        // Une longue liste sous la question : le début et la fin suffisent.
        const kept = texts.length > 16 ? texts.slice(0, 10).concat(texts.slice(-6)) : texts;
        return { texts: kept, buttons, options: options.slice(0, 5), chosen: chosen.slice(0, 20), links: links.slice(0, 20) };
    };
    const dialogsRead = new Map();
    // Les boîtes autour d'un contrôle, de la plus proche à la plus large ; une boîte sans texte donne ses boutons à la suivante, et
    // « own » dit les boutons propres d'une boîte qui en contient une autre.
    const dialogsOf = (node) => {
        const found = [];
        let below = [];
        for (let n = node, i = 0; n && i < 200; i++) {
            if (n.nodeType === 1 && isDialog(n)) {
                if (!dialogsRead.has(n)) dialogsRead.set(n, readDialog(n));
                const { texts, buttons, options, chosen, links } = dialogsRead.get(n);
                const all = buttons.concat(below);
                if (texts.length && found.length < 4) found.push({ texts, buttons: all.slice(0, 20), options, ...(chosen.length ? { chosen } : {}), ...(links.length ? { links } : {}), ...(found.length ? { own: buttons.slice(0, 20) } : {}) });
                below = all;
            }
            let up = parentOf(n);
            if (!up) { try { up = docOf(n).defaultView.frameElement; } catch (_) {} }
            n = up || null;
        }
        return found;
    };
    const around = (n) => {
        const [dialog, ...outer] = dialogsOf(n);
        return dialog ? { dialog, ...(outer.length ? { outer } : {}) } : {};
    };
    const controlOf = (n) => ({ name: nameOf(n), kind: kindOf(n), ...(isChoice(n) ? { choice: true, ...(isRadio(n) ? { radio: true } : {}) } : isPick(n) ? { pick: true } : {}),
        ...(attr(n, "aria-pressed") !== null ? { pressed: true } : {}), ...around(n) });
    // Sans élément actif : toutes les boîtes ouvertes, dont un écouteur de la page peut recevoir Entrée (la plus récente dans enter).
    const openDialog = () => {
        const shown = deepDescendants(doc).filter(n => {
            if (!isDialog(n) || (tag(n) === "DIALOG" && attr(n, "open") === null) || hidden(n)) return false;
            try { const r = n.getBoundingClientRect(); return r.width > 0 && r.height > 0; } catch (_) { return false; }
        });
        const [enter, ...otherDialogs] = shown.reverse().map(n => ({ name: "", kind: "button", ...around(n) })).filter(c => c.dialog);
        return enter ? { enter, ...(otherDialogs.length ? { otherDialogs } : {}) } : {};
    };
    // Contrôles que les raccourcis envoyés activent : shortcutFound dès qu'un élément en porte un, shortcuts = leurs noms.
    const combo = (text) => {
        const parts = String(text).toLowerCase().split("+").map(p => (p.trim() === "ctrl" ? "control" : p.trim()));
        const key = parts.pop();
        return parts.sort().concat(key).join("+");
    };
    const shortcutsOf = () => {
        const sent = (spec.keys || []).map(combo);
        if (!sent.length) return {};
        const letters = sent.filter(k => /^alt\+(shift\+)?.$/.test(k)).map(k => k.slice(-1));
        const aimed = deepDescendants(doc).filter(n =>
            String(attr(n, "accesskey") || "").toLowerCase().split(/\s+/).some(k => k && letters.includes(k))
            || String(attr(n, "aria-keyshortcuts") || "").split(/\s+/).some(k => k && sent.includes(combo(k))));
        const active = aimed.filter(activating);
        const names = active.map(nameOf);
        return { shortcutFound: aimed.length > 0, shortcutControls: active.slice(0, 5).map(controlOf), shortcuts: names.filter(Boolean).slice(0, 5), shortcutsUnnamed: names.filter(name => !name).length };
    };
    const notFound = (reason) => ({ success: false, notFound: true, reason, ...shortcutsOf(), tabTitle: clip(doc && doc.title, 200) });
    // A target that matched nothing: where to look instead of guessing another selector.
    const LOOK = ": browser_find with a locator (role and name) or browser_interactive_map lists what the page offers";
    const pageOnly = () => {
        let href = "";
        try { href = String(win.location && win.location.href || ""); } catch (_) {}
        return { success: true, page: true, ...shortcutsOf(), tabUrl: href, tabTitle: clip(doc && doc.title, 200) };
    };
    if (spec.page) return pageOnly();

    // --- Cible : même règle que les gestes (mark, sélecteur ou mark « #N », texte, candidat de find, élément actif).
    let el = null;
    let alsoLabels = [];
    let others = [];
    let twin;
    const writable = (n) => isTextInput(n) || tag(n) === "TEXTAREA" || tag(n) === "SELECT" || !!n.isContentEditable;
    const editTarget = (n) => {
        if (tag(n) === "LABEL" && n.control) return n.control;
        let inner = [];
        if (!writable(n)) try { inner = Array.from(n.querySelectorAll("input, textarea, select, [contenteditable='true'], [contenteditable='']")).filter(writable); } catch (_) {}
        return inner.length === 1 ? inner[0] : n;
    };
    const isPicker = (n) => tag(n) === "INPUT" && ["date", "time", "datetime-local", "month", "week", "color", "range"].includes(typeOf(n));
    const som = win.__nexus_som_elements;
    if (spec.mark !== undefined && spec.mark !== null) {
        el = som && typeof som.get === "function" ? (som.get(Number(spec.mark)) || null) : null;
        if (!el) return notFound("No element registered for mark #" + spec.mark + " in the main frame");
    } else if (spec.selector) {
        const sel = String(spec.selector);
        if (/^#[0-9]+$/.test(sel) && som && typeof som.has === "function" && som.has(Number(sel.slice(1)))) el = som.get(Number(sel.slice(1)));
        else el = findDeep(doc, sel, Number(spec.index) || 0);
        if (el && spec.typed && spec.index === undefined) {
            const all = [];
            findDeep(doc, sel, 0, all);
            const seen = all.filter(n => {
                try {
                    const r = n.getBoundingClientRect(), style = styleOf(n);
                    return r.width > 0 && r.height > 0 && !(style && (style.display === "none" || ["hidden", "collapse"].includes(style.visibility)));
                } catch (_) { return false; }
            });
            const fields = new Set(seen.map(editTarget));
            if (fields.size === 1 && !fields.has(editTarget(el))) { el = [...fields][0]; twin = true; }
        }
        if (!el) return notFound("Element not found for selector " + JSON.stringify(sel) + LOOK);
    } else if (spec.text) {
        // Comme la recherche par texte du clic : éléments dont le libellé contient le texte, puis leur cible interactive.
        // Toutes les cibles possibles sont rendues (le serveur les contrôle toutes : prudence).
        const search = clip(spec.text).toLowerCase();
        const targets = [];
        for (const n of deepDescendants(doc)) {
            if (["SCRIPT", "STYLE", "NOSCRIPT", "HTML", "BODY", "HEAD"].includes(tag(n))) continue;
            const own = [attr(n, "aria-label"), attr(n, "title"), attr(n, "placeholder"), attr(n, "alt"), n.innerText !== undefined ? n.innerText : n.textContent];
            if (!own.some(v => clip(v).toLowerCase().includes(search))) continue;
            let t = n;
            for (let i = 0; t && i < 12 && !activating(t) && !isField(t); i++) t = parentOf(t);
            const found = t && (activating(t) || isField(t)) ? t : n;
            const chosen = shadowControl(found) || found;  // hôte d'un composant : son bouton intérieur
            if (!targets.includes(chosen)) targets.push(chosen);
        }
        const interactive = targets.filter(n => activating(n) || isField(n));
        const pool = interactive.length ? interactive : targets;
        pool.sort((a, b) => nameOf(a).length - nameOf(b).length);
        el = pool[0] || null;
        if (!el) return notFound("No element with text " + JSON.stringify(search) + LOOK);
        others = pool.slice(1, 6);
        alsoLabels = others.map(nameOf).filter(Boolean);
    } else if (spec.id || spec.point) {
        const wanted = String(spec.tag || "").toUpperCase();
        const same = (r) => r && ["x", "y", "width", "height"].every(k => Math.abs(Number(r[k]) - Number(spec.box[k])) < 0.2);
        // Une saisie : le centre d'une enveloppe montre souvent un autre élément de même balise. Tous ceux qui ont la balise, l'id et la
        // boîte du candidat (cadres de même origine compris) doivent mener au même champ, sinon rien ne dit lequel reçoit la touche.
        if (spec.typed && spec.box && wanted) {
            const all = [];
            findDeep(doc, wanted.toLowerCase(), 0, all);
            const alike = all.filter(n => {
                try { return (!spec.id || attr(n, "id") === String(spec.id)) && same(n.getBoundingClientRect()); } catch (_) { return false; }
            });
            // Les blocs d'un éditeur sont l'éditeur. Un champ désactivé, en lecture seule ou caché (indice d'une recherche, formulaire
            // empilé) ne reçoit aucune touche de l'extension : il ne compte pas.
            const editHost = (n) => {
                while (n.isContentEditable && parentOf(n) && parentOf(n).isContentEditable) n = parentOf(n);
                return n;
            };
            const takes = (n) => {
                if (!(writable(n) || isPicker(n)) || n.disabled || n.readOnly) return false;
                const style = styleOf(n);
                return !(style && ["hidden", "collapse"].includes(style.visibility));
            };
            const fields = new Set(alike.map(editTarget).filter(takes).map(editHost));
            if (fields.size > 1) return { success: false, unreachable: true };
            el = [...fields][0] || alike[0] || null;
        }
        if (!el && spec.id && doc.getElementById) {
            const byId = doc.getElementById(String(spec.id));
            if (byId && (!wanted || tag(byId) === wanted)) el = byId;
        }
        if (!el && spec.point && typeof doc.elementFromPoint === "function") {
            let hit = doc.elementFromPoint(Number(spec.point.x), Number(spec.point.y));
            for (let i = 0; hit && hit.shadowRoot && i < 32; i++) {
                const inner = typeof hit.shadowRoot.elementFromPoint === "function" ? hit.shadowRoot.elementFromPoint(Number(spec.point.x), Number(spec.point.y)) : null;
                if (!inner || inner === hit) break;
                hit = inner;
            }
            for (let i = 0; hit && i < 8; i++, hit = parentOf(hit)) if (!wanted || tag(hit) === wanted) { el = hit; break; }
        }
        // Hors de la fenêtre, elementFromPoint ne rend rien : l'élément de même balise et de même boîte (sans défiler), le
        // plus profond : une enveloppe de même boîte cacherait le champ, et son formulaire ne serait plus lu.
        if (!el && spec.box && wanted) {
            el = [...deepDescendants(doc)].reverse().find(n => {
                try { return tag(n) === wanted && same(n.getBoundingClientRect()); } catch (_) { return false; }
            }) || null;
        }
        if (!el) return { success: false, unreachable: true };
    } else {
        let a = doc ? doc.activeElement : null;
        for (let i = 0; a && i < 64; i++) {
            let inner = null;
            if (a.shadowRoot && a.shadowRoot.activeElement) inner = a.shadowRoot.activeElement;
            else if (tag(a) === "IFRAME") {
                try { inner = a.contentDocument && a.contentDocument.activeElement; } catch (_) {}
                if (!inner) return { success: false, crossOriginFocus: true, ...shortcutsOf(), tabTitle: clip(doc && doc.title, 200) };
            }
            if (!inner || inner === a) break;
            a = inner;
        }
        if (!a || tag(a) === "BODY" || tag(a) === "HTML") return { ...notFound("No element has focus"), ...openDialog() };
        el = a;
    }
    // Mark d'un élément que la page a remplacé : l'extension agit sur son remplaçant, dont la boîte et le formulaire ne sont pas
    // ceux lus ici. stale : le serveur fait retrouver le remplaçant, puis relit.
    if (el.isConnected === false) return { ...notFound("The page replaced the marked element: run browser_interactive_map or browser_axtree again"), stale: true };
    if (spec.typed) el = editTarget(el);
    // La frappe va aussi dans un élément éditable qui a un rôle de contrôle (nom d'une page ou d'un onglet, renommé sur place).
    const typable = isField(el) || (!!spec.typed && writable(el));

    // --- Élément qui reçoit le clic (icône d'un bouton : le bouton), puis son formulaire.
    let clickable = null;
    for (let n = el, i = 0; n && n.nodeType === 1 && i < 8; n = parentOf(n), i++) {
        if (activating(n)) { clickable = n; break; }
    }
    // Un champ dans un contrôle (réponse dans un role=treeitem) : la frappe va au champ, son formulaire part de lui.
    const anchor = typable ? el : clickable || el;
    const controls = [anchor, ...others].map(controlOf);
    // L'élément visé dans une ligne, un lien ou une option porte parfois son propre nom (« Envoyer » dans « Bob Martin »).
    if (anchor === clickable) for (let n = el; n && n !== clickable && !controls[0].own; n = parentOf(n)) {
        const own = nameOf(n);
        if (own && own !== controls[0].name) controls[0].own = own;
    }
    // « Rendre public » puis une ligne d'aide dans le même libellé : la première ligne dit ce que fait la case.
    if (anchor === clickable && controls[0].choice && !controls[0].own) {
        const own = firstLine(tag(boxOf(anchor)) === "INPUT" && boxOf(anchor).labels ? Array.from(boxOf(anchor).labels)[0] : null);
        if (own && own !== controls[0].name) controls[0].own = own;
    }
    const fieldsIn = (root) => descendants(root).filter(n => isField(n) && !(n.isContentEditable && parentOf(n) && parentOf(n).isContentEditable));
    // Les champs dont la valeur est lue : shadow roots et éditeurs dans un cadre (TinyMCE) compris. Un cadre d'une autre origine
    // n'est « illisible » que s'il a l'allure d'un éditeur : un captcha ou une publicité ne porte aucune saisie.
    let fieldsUnreadable = false;
    const EDITOR_FRAME = /\b(rich ?text|text ?area|editors?|editeur|wysiwyg|tinymce|mce|ckeditor|cke|composer)\d*\b/;
    const isHost = (n) => !!n.isContentEditable && !(parentOf(n) && parentOf(n).isContentEditable);
    const writtenFields = (root) => {
        const found = [];
        for (const n of deepDescendants(root)) {
            if (isField(n) && (!n.isContentEditable || isHost(n))) { found.push({ f: n }); continue; }
            // Une date ou une case cochée part avec le formulaire : montrée et liée à l'accord, jamais un destinataire.
            if (isPicker(n)) { found.push({ f: n, picked: true }); continue; }
            if (tag(n) === "INPUT" && ["checkbox", "radio"].includes(typeOf(n))) { if (n.checked) found.push({ f: n, ticked: true }); continue; }
            if (tag(n) !== "IFRAME" || hidden(n)) continue;
            let inner = null, size = null;
            try { size = n.getBoundingClientRect(); } catch (_) {}
            if (!size || size.width < 2 || size.height < 2) continue;
            try { inner = n.contentDocument; } catch (_) {}
            const hints = ["title", "aria-label", "name", "id", "class"].map(a => attr(n, a) || "").join(" ")
                .normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, " ");
            if (!inner || !inner.body) { if (EDITOR_FRAME.test(hints)) fieldsUnreadable = true; continue; }
            const editors = inner.body.isContentEditable || inner.designMode === "on" ? [inner.body]
                : deepDescendants(inner.body).filter(e => (tag(e) === "TEXTAREA" || isHost(e)) && !hidden(e));
            for (const f of editors) found.push({ f, label: clip(attr(n, "title") || attr(n, "aria-label"), 160) || "editor", rich: tag(f) !== "TEXTAREA" });
        }
        return found;
    };
    // Formulaire concerné : <form>, sinon boîte de dialogue ou role=form, sinon le plus proche ancêtre qui contient un
    // champ et un bouton, s'il a l'allure d'une zone de rédaction (3 champs au plus : messagerie). Une section plus large
    // (champs et boutons sans lien) n'est pas un formulaire.
    let container = (anchor.form && anchor.form.nodeType === 1 ? anchor.form : null)
        || (typeof anchor.closest === "function" ? anchor.closest("form") : null);
    const isForm = !!container;
    // Un document en cours d'écriture (haut, titré ou mis en forme), pas un message : le « Publier » de l'en-tête n'est pas son bouton.
    const isDocument = (n) => {
        if (!isField(n) || !(n.isContentEditable || tag(n) === "TEXTAREA")) return false;
        let top = n;
        while (top.isContentEditable && parentOf(top) && parentOf(top).isContentEditable) top = parentOf(top);
        let height = 0;
        try { height = Number(top.getBoundingClientRect().height) || 0; } catch (_) {}
        return height > 200 || descendants(top).some(c => /^(H[1-6]|FIGURE|TABLE)$/.test(tag(c)))
            || descendants(nearest(top, "main") || nearest(top, "[role='main']") || top).some(c => roleOf(c) === "toolbar");
    };
    const inHeader = (n) => { for (; n; n = parentOf(n)) if (["HEADER", "NAV"].includes(tag(n)) || ["banner", "navigation"].includes(roleOf(n))) return true; return false; };
    let skipHeader = false;
    let block = false;  // ni formulaire ni boîte de dialogue : un simple bloc de la page
    if (!container && typeof anchor.closest === "function") container = anchor.closest("[role='dialog'], dialog, [role='form']");
    if (!container) {
        for (let n = parentOf(anchor), i = 0; n && n.nodeType === 1 && i < 10; n = parentOf(n), i++) {
            if (tag(n) === "BODY" || tag(n) === "HTML") break;
            const inside = fieldsIn(n).length;
            if ((inside || typable) && descendants(n).some(c => activating(c) && !(skipHeader && inHeader(c)))) { container = inside <= 3 ? n : null; block = !!container; break; }
            if (tag(n) === "MAIN" || roleOf(n) === "main") skipHeader = isDocument(anchor);
        }
    }
    const isSubmit = (n) => (tag(n) === "BUTTON" && ["", "submit"].includes(String(attr(n, "type") || "").toLowerCase()))
        || (tag(n) === "INPUT" && ["submit", "image"].includes(typeOf(n)));
    const buttonsIn = (root) => descendants(root).filter(n => activating(n) && !(skipHeader && inHeader(n)) && (tag(n) !== "A" || roleOf(n) === "button")
        && !["checkbox", "radio", "switch", "option", "tab", "treeitem"].includes(roleOf(n)));
    // Entrée hors d'un bouton : le bouton par défaut du formulaire (le premier de type submit), sinon un écouteur inconnu.
    // Boutons d'envoi que le formulaire possède, dans l'ordre du document : ceux placés dehors avec form="id" compris.
    const ownedSubmits = () => {
        const inside = new Set(descendants(container));
        let root = null;
        try { root = container.getRootNode(); } catch (_) {}
        return descendants(root && root.querySelectorAll ? root : docOf(container)).filter(n => isSubmit(n) && (n.form ? n.form === container : inside.has(n)));
    };
    const owned = isForm ? ownedSubmits() : [];
    const byDefault = owned[0] || null;
    const enter = byDefault ? controlOf(byDefault) : { name: "", kind: "button", ...around(anchor) };
    enter.newline = tag(anchor) === "TEXTAREA" || tag(anchor) === "SELECT" || !!anchor.isContentEditable;
    let submits = [];
    const fields = [];
    const recipients = [];
    const attachments = [];
    const RECIPIENT = /(^|[^a-z])(to|cc|bcc|recipients?|destinataires?|emails?|e-mail|mail|phone|tel|mobile|numero)([^a-z]|$)/i;
    if (container) {
        submits = (owned.length ? owned : buttonsIn(container)).slice(0, 20).map(nameOf).filter(Boolean);
        for (const { f, label: frame, rich, picked, ticked } of writtenFields(container)) {
            const type = rich ? "contenteditable" : typeOf(f) || (f.isContentEditable ? "contenteditable" : tag(f).toLowerCase());
            const label = frame || nameOf(f) || clip(attr(f, "name") || attr(f, "id"), 80);
            if (ticked) {
                // Un bouton radio se lit avec son groupe : « Oui » seul ne dit pas à quelle question.
                fields.push(type === "radio" && attr(f, "name") ? { label: clip(attr(f, "name"), 80), type, value: nameOf(f) || clip(f.value, 80) } : { label, type, value: "checked" });
                continue;
            }
            if (sensitive(f)) { fields.push({ label, type, masked: true }); continue; }
            if (picked) { fields.push({ label, type, value: clip(f.value, 80) }); continue; }
            let value;
            if (tag(f) === "SELECT") {
                const opts = Array.from(f.options || []);
                const chosen = opts.filter(o => o.selected);
                value = (chosen.length ? chosen : opts.slice(0, 1)).map(o => clip(o.text !== undefined ? o.text : o.textContent, 120)).join(", ");
            } else if (rich || f.isContentEditable || (typeof f.value !== "string")) {
                value = clip(f.innerText !== undefined && f.innerText !== null ? f.innerText : f.textContent, 131072);
            } else {
                value = clip(f.value, 131072);
            }
            const hints = [type, attr(f, "autocomplete"), attr(f, "name"), attr(f, "id"), attr(f, "aria-label"), label].map(v => clip(v, 80)).join(" ");
            if (type === "email" || type === "tel" || RECIPIENT.test(hints)) {
                for (const part of value.split(/[,;]+/)) if (clip(part)) recipients.push(clip(part, 200));
            } else {
                fields.push({ label, type, value });
            }
        }
        for (const n of descendants(container)) {
            const hover = String(attr(n, "data-hovercard-id") || "");
            const email = attr(n, "email") || (hover.includes("@") ? hover : null);
            if (email && clip(email)) recipients.push(clip(email, 200));
            if (tag(n) === "INPUT" && typeOf(n) === "file") {
                for (const file of Array.from(n.files || [])) if (file && file.name) attachments.push(clip(file.name, 200));
            }
        }
    }
    // Bouton dont aucun bloc ne donne la zone de rédaction (enfant direct de <body>, section de plus de 3 champs, bloc sans
    // zone de texte) : near rend la dernière zone de texte remplie placée avant lui, si elle est proche à l'écran et n'est
    // ni dans un autre formulaire, ni hors de l'élément de liste, de l'en-tête ou du volet du bouton. between : les
    // boutons qui les séparent (l'un d'eux envoie peut-être déjà ce texte) ; tall : un document plutôt qu'un message.
    const APART = new Set(["LI", "TR", "ARTICLE", "HEADER", "FOOTER", "NAV", "ASIDE"]);
    const APART_ROLES = new Set(["listitem", "row", "article", "banner", "contentinfo", "navigation", "complementary", "dialog", "alertdialog"]);
    const isWriting = (n) => (tag(n) === "TEXTAREA" || (!!n.isContentEditable && !(parentOf(n) && parentOf(n).isContentEditable)))
        && !activating(n) && !["searchbox", "combobox"].includes(roleOf(n));
    const writtenIn = (n) => clip(n.isContentEditable ? (n.innerText !== undefined && n.innerText !== null ? n.innerText : n.textContent) : n.value, 131072);
    const nearComposer = () => {
        if (anchor !== clickable || controls[0].kind !== "button" || (container && !(block && !descendants(container).some(isWriting)))) return null;
        const order = deepDescendants(docOf(anchor));
        const at = order.indexOf(anchor);
        const boxes = order.slice(0, Math.max(at, 0)).filter(isWriting);
        if (!boxes.length) return null;
        const above = (n) => { const up = new Set(); for (let p = parentOf(n); p; p = parentOf(p)) up.add(p); return up; };
        const mine = above(anchor);
        const separate = (n) => isDialog(n) || tag(n) === "FORM" || APART.has(tag(n)) || APART_ROLES.has(roleOf(n));
        const rect = (n) => { try { return n.getBoundingClientRect(); } catch (_) { return null; } };
        const b = rect(anchor);
        for (const f of boxes.reverse()) {
            const r = rect(f);
            if (!r || !b || r.width < 2 || r.height < 2 || hidden(f)) continue;
            if (sensitive(f) || f.readOnly || f.disabled || attr(f, "aria-readonly") === "true" || !writtenIn(f)) continue;
            const down = Math.max(b.y - (r.y + r.height), r.y - (b.y + b.height));
            const aside = Math.max(b.x - (r.x + r.width), r.x - (b.x + b.width));
            // Dessous, un bouton passé à la ligne ou aligné de l'autre côté est encore le sien ; à côté, il doit le toucher presque.
            if (down > 200 || aside > (down < 0 ? 200 : 600)) continue;
            const its = above(f);
            if ([...mine].some(n => !its.has(n) && separate(n)) || [...its].some(n => !mine.has(n) && separate(n))) continue;
            const between = order.slice(order.indexOf(f) + 1, at).filter(n => activating(n) && kindOf(n) === "button").map(nameOf).filter(Boolean);
            const height = Number(win.innerHeight) || 0;
            return { label: nameOf(f) === writtenIn(f).slice(0, 160) ? "" : nameOf(f), type: tag(f) === "TEXTAREA" ? "textarea" : "contenteditable",
                value: writtenIn(f), between: between.slice(-20), tall: r.height > Math.max(400, height * 0.6) };
        }
        return null;
    };
    const near = nearComposer();
    // Mesure silencieuse (2.46.0) : la forme de ce qui part, sans un mot de la page. form : un vrai <form> ; submit : le contrôle
    // l'envoie ; post : par POST ; search : une recherche ; card : une carte ou un IBAN saisi, ou un cadre de paiement.
    const shapeOf = () => {
        const sender = anchor === clickable && !isChoice(anchor) ? anchor : byDefault;  // Entrée sur une case envoie son formulaire
        const CARD = /cc[-_ ]?(num|no|csc|cvc|cvv|exp|name)|card|carte|\bcb\b|(num(ero)?|no)[-_ ]?cb\b|c[vs]c|cvv|ccv|cvn|cryptogramme|iban/i;
        const entered = (f) => typeOf(f) !== "password" && !!clip(f.value) && sensitive(f) && CARD.test(["autocomplete", "name", "id", "aria-label"].map(a => attr(f, a) || "")
            .concat(f.labels ? Array.from(f.labels).map(l => l.textContent) : []).join(" "));
        const method = isForm ? String((sender && isSubmit(sender) && attr(sender, "formmethod")) || attr(container, "method") || "").toLowerCase() : "";
        const inside = container ? descendants(container) : [];
        return {
            form: isForm,
            submit: sender ? isSubmit(sender) : isForm && (typable || isField(anchor)),  // sans bouton, Entrée dans le champ envoie
            post: method === "post",
            search: !!nearest(anchor, "[role='search'], search"),
            card: inside.some(n => (tag(n) === "INPUT" && entered(n)) || (tag(n) === "IFRAME" && /\bpayment\b/.test(attr(n, "allow") || "") && !hidden(n)))
        };
    };
    let shape = null;
    try { shape = shapeOf(); } catch (_) {}
    // Zone de rédaction (messagerie, commentaire) où l'on appuie sur Entrée : le bouton d'envoi peut être un cran plus
    // loin que le premier bouton (« Emoji »), ou une icône sans nom. outer : boutons des blocs qui l'entourent (3 champs et
    // 20 boutons au plus, jamais au-delà de <main>). enter / chord : Entrée, ou Ctrl+Entrée, peut envoyer sans qu'aucun
    // bouton lisible ne le dise ; faux pour un éditeur de document (haut, ou avec une barre de mise en forme).
    const host = (n) => { while (parentOf(n) && parentOf(n).isContentEditable) n = parentOf(n); return n; };
    const outer = [];
    let composer = null;
    const box = typable ? (el.isContentEditable ? host(el) : el) : null;
    // Jamais le texte déjà saisi (nom de repli d'un contenteditable sans libellé) : « search » dans un message n'en fait pas
    // une recherche.
    const boxName = box ? nameOf(box) : "";
    const ownName = box && box.isContentEditable && boxName === clip(box.innerText !== undefined && box.innerText !== null ? box.innerText : box.textContent, 160) ? "" : boxName;
    const hint = box ? [ownName, attr(box, "placeholder"), attr(box, "aria-placeholder"), attr(box, "data-placeholder"), attr(box, "name"), attr(box, "id"), roleOf(box), typeOf(box)].map(v => clip(v, 120)).join(" ")
        .normalize("NFD").replace(/[\u0300-\u036f]/g, "") : "";
    const multiline = !!box && (box.isContentEditable || tag(box) === "TEXTAREA");
    const messaging = /\b(messages?|reply|chat|comment(aire|s)?|repon(dre|se)|ecri(re|vez)|nachricht|mensa(je|gem)|messaggio|bericht)\b/i.test(hint);
    const chatInput = !!box && isTextInput(box) && messaging;
    if (box && (multiline || chatInput) && !sensitive(box) && !/\b(search|recherche|rechercher|query|filtre|filter|searchbox|combobox)\b/i.test(hint)) {
        let scope = container;
        for (let n = block ? parentOf(container) : null, i = 0; n && n.nodeType === 1 && i < 6; n = parentOf(n), i++) {
            if (["BODY", "HTML", "MAIN"].includes(tag(n)) || roleOf(n) === "main" || fieldsIn(n).length > 3) break;
            const around = buttonsIn(n);
            if (around.length > 20) break;
            for (const name of around.map(nameOf)) if (name && !submits.includes(name) && !outer.includes(name)) outer.push(name);
            scope = n;
        }
        const order = scope ? descendants(scope) : [];
        const buttons = scope ? buttonsIn(scope) : [];
        const inToolbar = (n) => { for (; n; n = parentOf(n)) if (roleOf(n) === "toolbar") return true; return false; };
        const unnamed = buttons.some(b => !nameOf(b) && !inToolbar(b) && order.indexOf(b) > order.indexOf(box));
        const formatting = order.some(n => roleOf(n) === "toolbar")
            || buttons.some(b => /^(bold|italic|gras|italique|fett|kursiv|negrita|cursiva|negrito|it[áa]lico|grassetto|corsivo|vet|cursief)\b/i.test(nameOf(b)));
        let height = 0;
        try { height = Number(box.getBoundingClientRect().height) || 0; } catch (_) {}
        const text = box.isContentEditable ? (box.innerText !== undefined && box.innerText !== null ? box.innerText : box.textContent) : box.value;
        const named = buttons.some(b => nameOf(b));
        // Titre, tâche, note : boutons tous lisibles dont l'un enregistre, annule ou supprime, et rien ne parle de message.
        const inlineEdit = !messaging && !unnamed
            && buttons.some(b => /^(save|cancel|delete|remove|done|discard|enregistrer|annuler|supprimer|terminer|termine|ok|speichern|abbrechen|loschen|fertig|guardar|cancelar|eliminar|excluir|salvar|listo|salva|annulla|elimina|fatto|opslaan|annuleren|verwijderen|klaar)\b/i
                .test(nameOf(b).normalize("NFD").replace(/[\u0300-\u036f]/g, "")));
        const free = box.isContentEditable && !inlineEdit;
        composer = {
            filled: !!clip(text),
            enter: buttons.length > 0 && buttons.length <= 20 && height <= 200 && (unnamed || (free && !formatting)),
            chord: free || unnamed || !named,
            readable: named && !unnamed,
            // <textarea> dont chaque bouton est lisible : Entrée y passe à la ligne, elle n'active pas « Comment ».
            newline: tag(box) === "TEXTAREA" && named && !unnamed
        };
    }
    let url = "";
    try { url = String(win.location && win.location.href || ""); } catch (_) {}
    const checked = checkedOf(anchor);
    return {
        success: true,
        tagName: el.tagName || null,
        label: nameOf(clickable || el),
        alsoLabels,
        controls,
        enter,
        ...(twin ? { twin } : {}),
        clickable: !!clickable,
        field: typable,
        ...(typable && activating(el) ? { control: true } : {}),
        ...(spec.typed && isPicker(el) ? { picker: true } : {}),
        form: !!container,
        block,
        ...(shape ? { shape } : {}),
        ...(near ? { near } : {}),
        submits,
        outer: outer.slice(0, 20),
        composer,
        ...shortcutsOf(),
        fields,
        ...(fieldsUnreadable ? { fieldsUnreadable } : {}),
        ...(checked === null ? {} : { checked }),
        ...(clickable && anchor === clickable && (roleOf(clickable) === "combobox" || POPUPS.includes(attr(clickable, "aria-haspopup"))) ? { popup: true } : {}),
        recipients: Array.from(new Set(recipients)).slice(0, 50),
        attachments: Array.from(new Set(attachments)).slice(0, 50),
        tabTitle: clip(doc && doc.title, 200),
        tabUrl: url
    };
}
