/**
 * Nexus Browser Bridge - localisateurs par rôle et libellé (inspirés de Playwright getByRole, getByLabel,
 * getByText, getByPlaceholder, getByTestId), côté page.
 *
 * Vraie fonction autonome : sérialisée pour Runtime.evaluate (monde principal ou monde isolé d'un cadre), ou injectée
 * telle quelle par chrome.scripting. Aucune dépendance : elle ne fait que définir des fonctions.
 *
 * Localisateur : { role, name, label, text, placeholder, testId, altText, title, hasText, exact, nth, includeHidden,
 * checked, disabled, expanded, pressed, selected, level, testIdAttribute }. Plusieurs critères = ET. Comparaison
 * insensible à la casse et aux espaces multiples (inclusion), ou exacte et sensible à la casse avec exact:true ;
 * une chaîne "/motif/drapeaux" est une expression régulière.
 */
function agyLocatorKit(install) {
    const SKIP = new Set(["HEAD", "SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "META", "LINK", "TITLE", "BASE"]);
    // ARIA 1.2 : rôles dont le nom peut venir du contenu.
    const NAME_FROM_CONTENT = new Set(["button", "cell", "checkbox", "columnheader", "gridcell", "heading", "link",
        "menuitem", "menuitemcheckbox", "menuitemradio", "option", "radio", "row", "rowheader", "switch", "tab",
        "tooltip", "treeitem"]);
    const LABELABLE = new Set(["INPUT", "SELECT", "TEXTAREA", "BUTTON", "METER", "OUTPUT", "PROGRESS"]);
    const KNOWN_KEYS = ["role", "name", "label", "text", "placeholder", "testId", "altText", "title"];
    // Tout ce qu'un localisateur peut porter ; une autre clé est refusée au lieu d'être ignorée (elle élargissait la cible).
    const LOCATOR_KEYS = new Set([...KNOWN_KEYS, "hasText", "exact", "nth", "includeHidden", "checked", "disabled",
        "expanded", "pressed", "selected", "level", "testIdAttribute", "engine", "testid", "alt"]);

    function tagOf(el) { return String((el && el.tagName) || "").toUpperCase(); }
    function attr(el, name) {
        try { return el && typeof el.getAttribute === "function" ? el.getAttribute(name) : null; } catch (_) { return null; }
    }
    function has(el, name) { const v = attr(el, name); return v !== null && v !== undefined; }
    // Champ dont la valeur ne sort jamais de la page (mot de passe, code à usage unique, carte bancaire) : type
    // password, jeton autocomplete correspondant, ou champ nommé comme un mot de passe (un bouton « afficher » le
    // passe en type=text, souvent sans autocomplete ; revue d'Antigravity du 18/10).
    const SENSITIVE_AUTOCOMPLETE = new Set(["current-password", "new-password", "one-time-code", "cc-number", "cc-csc",
        "cc-exp", "cc-exp-month", "cc-exp-year"]);
    const SENSITIVE_NAME = /passw|pwd|passcode|mot.?de.?passe|mdp/i;
    // Mots d'un nom (camelCase, _, -, espaces) : un mot seul (otp, pin, iban, cvc...) ou deux mots accolés
    // (card + number, cc + number, security + code) ; « cc » seul (copie d'un courriel) n'est pas un secret.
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
    function sensitiveName(text, label) {
        const raw = String(text || "").normalize("NFD").replace(/[\u0300-\u036f]/g, "");
        if (SENSITIVE_NAME.test(raw)) return true;
        const words = raw.replace(/([a-z0-9])([A-Z])/g, "$1 $2").replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
            .toLowerCase().split(/[^a-z0-9]+/).filter(w => w && !SENSITIVE_FILLERS.has(w));
        // Libellé : « Pin title », « API key name » nomment autre chose qu'un secret ; « pin » seul est aussi une épingle.
        if (label && SENSITIVE_LABEL_ENDS.has(words[words.length - 1])) return false;
        const pin = (i) => !label || words.length === 1 || [words[i - 1], words[i + 1]].some(w => /^\d+$/.test(w || "") || SENSITIVE_PIN_WORDS.has(w));
        return words.some((w, i) => (SENSITIVE_WORDS.has(w) && (w !== "pin" || pin(i))) || (i > 0 && SENSITIVE_WORDS.has(words[i - 1] + w)));
    }
    const MASKED_VALUE = "[masked value]";
    let readingLabel = false;
    function sensitiveField(el) {
        if (!el || typeof el !== "object") return false;
        let type = "";
        try { type = String(el.type || attr(el, "type") || "").toLowerCase(); } catch (_) { /* élément détaché ou propriété piégée par la page : pas de type */ }
        if (type === "password") return true;
        let auto = "";
        try { auto = String(attr(el, "autocomplete") || el.autocomplete || ""); } catch (_) { /* élément détaché ou propriété piégée par la page : pas d'autocomplete */ }
        if (auto.toLowerCase().split(/\s+/).some(t => SENSITIVE_AUTOCOMPLETE.has(t))) return true;
        const tag = tagOf(el);
        if (tag && tag !== "INPUT" && tag !== "TEXTAREA") return false;
        if (sensitiveName(String(attr(el, "name") || "") + " " + String(attr(el, "id") || ""))) return true;
        // Libellé affiché (« Numéro de carte ») d'un champ au nom neutre ; un long texte n'est pas le nom d'un secret.
        if (SENSITIVE_LABEL_FREE.has(type)) return false;
        // Le texte du libellé contient les autres champs qu'il entoure, jugés ici à leur tour : sans leur libellé, sinon
        // deux champs d'un même <label> se liraient l'un l'autre sans fin.
        if (readingLabel) return false;
        readingLabel = true;
        try {
            return [norm(attr(el, "aria-label")), labelText(el)].some(t => t.length <= 60 && sensitiveName(t, true));
        } finally { readingLabel = false; }
    }
    function norm(value) {
        return String(value === undefined || value === null ? "" : value).replace(/[\s ]+/g, " ").trim();
    }
    function viewOf(el) {
        const d = (el && el.ownerDocument) || (typeof document !== "undefined" ? document : null);
        return (d && d.defaultView) || (typeof window !== "undefined" ? window : null);
    }
    function style(el) {
        try {
            const v = viewOf(el);
            return v && typeof v.getComputedStyle === "function" ? v.getComputedStyle(el) : null;
        } catch (_) { return null; }
    }
    function up(node) {
        if (!node) return null;
        if (node.parentElement) return node.parentElement;
        const p = node.parentNode;
        if (p && p.host) return p.host;  // sortie d'un shadow root
        return p && p.tagName ? p : null;
    }

    // --- Place dans la page -------------------------------------------------------------------------------------
    function boxOf(el) {
        const r = el.getBoundingClientRect();
        return { x: r.left !== undefined ? r.left : r.x, y: r.top !== undefined ? r.top : r.y, width: r.width, height: r.height };
    }
    /** Origine et échelle du contenu d'un <iframe>, dans le repère du document qui le contient. */
    function frameOffset(fe) {
        const r = boxOf(fe);
        const cs = style(fe);
        const padL = (cs && parseFloat(cs.paddingLeft)) || 0;
        const padT = (cs && parseFloat(cs.paddingTop)) || 0;
        // Cadre agrandi ou réduit (transform) : sa boîte l'est déjà, pas les mesures internes. Moins d'1 px : arrondi d'offsetWidth.
        const scale = (shown, laid) => shown > 0 && laid > 0 && Math.abs(shown - laid) >= 1 ? shown / laid : 1;
        const sx = scale(r.width, fe.offsetWidth);
        const sy = scale(r.height, fe.offsetHeight);
        return { x: r.x + ((fe.clientLeft || 0) + padL) * sx, y: r.y + ((fe.clientTop || 0) + padT) * sy, sx, sy };
    }
    /**
     * Boîte d'un élément dans le repère de la page, cadres de même origine remontés (getBoundingClientRect s'arrête à son
     * cadre). inView : dans la vue de la page et de chaque cadre traversé.
     */
    function pageBox(el) {
        const b = boxOf(el);
        let inView = true;
        let w = viewOf(el);
        for (let i = 0; w && i < 32; i++) {
            const root = w.document && w.document.documentElement;
            const vw = w.innerWidth || (root && root.clientWidth) || 1;
            const vh = w.innerHeight || (root && root.clientHeight) || 1;
            if (b.y + b.height < 0 || b.y > vh || b.x + b.width < 0 || b.x > vw) inView = false;
            let fe = null;
            try { fe = w.frameElement; } catch (_) { /* cadre parent d'une autre origine : l'appelant ajoute sa place */ }
            if (!fe) break;
            const off = frameOffset(fe);
            b.x = off.x + b.x * off.sx;
            b.y = off.y + b.y * off.sy;
            b.width *= off.sx;
            b.height *= off.sy;
            w = viewOf(fe);
        }
        return { ...b, left: b.x, top: b.y, right: b.x + b.width, bottom: b.y + b.height, inView };
    }

    // --- Correspondance de texte -------------------------------------------------------------------------------
    function pattern(value, exact) {
        if (value instanceof RegExp) return { re: value };
        const raw = String(value === undefined || value === null ? "" : value);
        const m = /^\/(.+)\/([dgimsuy]*)$/.exec(raw);
        if (m) {
            try { return { re: new RegExp(m[1], m[2].replace(/[gy]/g, "")) }; } catch (_) { /* expression invalide : comparée comme texte */ }
        }
        return { text: norm(raw), exact: !!exact };
    }
    function matches(value, pat) {
        const v = norm(value);
        if (pat.re) { pat.re.lastIndex = 0; return pat.re.test(v); }
        if (pat.exact) return v === pat.text;
        return v.toLowerCase().includes(pat.text.toLowerCase());
    }

    // --- Visibilité ---------------------------------------------------------------------------------------------
    // Comme Playwright : boîte non vide et visibility différente de hidden/collapse (opacity 0 reste visible).
    function isVisible(el) {
        try {
            const r = el.getBoundingClientRect ? el.getBoundingClientRect() : null;
            if (!r || !(r.width > 0) || !(r.height > 0)) return false;
            const st = style(el);
            if (st && (st.visibility === "hidden" || st.visibility === "collapse" || st.display === "none")) return false;
            return true;
        } catch (_) { return false; }
    }
    function ariaHidden(el) {
        for (let n = el, i = 0; n && i < 1000; n = up(n), i++) if (attr(n, "aria-hidden") === "true") return true;
        return false;
    }

    // --- Rôle -----------------------------------------------------------------------------------------------------
    function inputRole(el) {
        const t = String(attr(el, "type") || "text").toLowerCase();
        if (t === "button" || t === "submit" || t === "reset" || t === "image") return "button";
        if (t === "checkbox") return "checkbox";
        if (t === "radio") return "radio";
        if (t === "range") return "slider";
        if (t === "number") return "spinbutton";
        if (["hidden", "file", "color", "password", "date", "datetime-local", "month", "time", "week"].includes(t)) return null;
        if (has(el, "list")) return "combobox";
        if (t === "search") return "searchbox";
        return "textbox";
    }
    function inSectioning(el) {
        for (let n = up(el); n; n = up(n)) {
            if (["ARTICLE", "ASIDE", "MAIN", "NAV", "SECTION"].includes(tagOf(n))) return true;
        }
        return false;
    }
    function isEditableRoot(el) {
        if (!el || !el.isContentEditable) return false;
        const p = el.parentElement;
        return !(p && p.isContentEditable);
    }
    function implicitRole(el) {
        const tag = tagOf(el);
        switch (tag) {
            case "A": case "AREA": return has(el, "href") ? "link" : null;
            case "BUTTON": return "button";
            case "INPUT": return inputRole(el);
            case "TEXTAREA": return "textbox";
            case "SELECT": return (el.multiple || Number(attr(el, "size")) > 1) ? "listbox" : "combobox";
            case "OPTION": return "option";
            case "OPTGROUP": return "group";
            case "DATALIST": return "listbox";
            case "H1": case "H2": case "H3": case "H4": case "H5": case "H6": return "heading";
            case "UL": case "OL": case "MENU": return "list";
            case "LI": return "listitem";
            case "NAV": return "navigation";
            case "MAIN": return "main";
            case "ASIDE": return "complementary";
            case "HEADER": return inSectioning(el) ? null : "banner";
            case "FOOTER": return inSectioning(el) ? null : "contentinfo";
            case "FORM": return "form";
            case "SECTION": return (has(el, "aria-label") || has(el, "aria-labelledby")) ? "region" : null;
            case "ARTICLE": return "article";
            case "DIALOG": return "dialog";
            case "TABLE": return "table";
            case "THEAD": case "TBODY": case "TFOOT": return "rowgroup";
            case "TR": return "row";
            case "TD": return "cell";
            case "TH": return String(attr(el, "scope") || "").toLowerCase() === "row" ? "rowheader" : "columnheader";
            case "IMG": return attr(el, "alt") === "" ? "presentation" : "img";
            case "PROGRESS": return "progressbar";
            case "METER": return "meter";
            case "HR": return "separator";
            case "FIELDSET": case "DETAILS": return "group";
            case "OUTPUT": return "status";
            case "DT": return "term";
            case "DD": return "definition";
            case "FIGURE": return "figure";
        }
        // Éditeur riche (Gmail, Notion...) : racine contenteditable sans rôle explicite.
        if (isEditableRoot(el)) return "textbox";
        return null;
    }
    function roleOf(el) {
        const explicit = norm(attr(el, "role")).toLowerCase().split(" ")[0];
        if (explicit && explicit !== "none" && explicit !== "presentation") return explicit;
        if (explicit === "none" || explicit === "presentation") return null;
        return implicitRole(el);
    }

    // --- Nom accessible (sous-ensemble de accname 1.2) -----------------------------------------------------------
    function byIdIn(el, id) {
        try {
            const root = el.getRootNode ? el.getRootNode() : el.ownerDocument;
            if (root && typeof root.getElementById === "function") return root.getElementById(id);
            return el.ownerDocument ? el.ownerDocument.getElementById(id) : null;
        } catch (_) { return null; }
    }
    function labelledByText(el, skip) {
        const ids = norm(attr(el, "aria-labelledby"));
        if (!ids) return "";
        return norm(ids.split(" ").map(id => {
            const ref = byIdIn(el, id);
            return ref ? (norm(attr(ref, "aria-label")) || contentText(ref, skip, true)) : "";
        }).join(" "));
    }
    function hiddenForName(node, inLabelledBy) {
        if (attr(node, "aria-hidden") === "true") return true;
        if (inLabelledBy) return false;  // un élément référencé par aria-labelledby compte même masqué
        const st = style(node);
        return !!(st && (st.display === "none" || st.visibility === "hidden"));
    }
    function controlText(el) {
        const role = roleOf(el);
        if (["textbox", "searchbox", "spinbutton", "combobox", "listbox"].includes(role) && sensitiveField(el)) return "";
        if (role === "textbox" || role === "searchbox" || role === "spinbutton") {
            return el.isContentEditable ? norm(el.textContent) : norm(el.value);
        }
        if (role === "combobox" || role === "listbox") {
            if (tagOf(el) === "SELECT") {
                const opt = el.selectedOptions && el.selectedOptions[0];
                return opt ? norm(opt.textContent) : "";
            }
            return norm(el.value);
        }
        if (role === "slider" || role === "progressbar" || role === "meter") return norm(attr(el, "aria-valuetext") || attr(el, "aria-valuenow") || el.value);
        return null;
    }
    // Texte rendu d'un sous-arbre : alt des images, aria-label des descendants, valeur des contrôles imbriqués,
    // shadow roots et slots compris. Les éléments non « inline » sont séparés par une espace.
    function contentText(node, skip, inLabelledBy, depth) {
        depth = depth || 0;
        if (!node || depth > 60) return "";
        let out = "";
        const kids = (node.shadowRoot && node.shadowRoot.childNodes) ? node.shadowRoot.childNodes
            : (tagOf(node) === "SLOT" && typeof node.assignedNodes === "function" && node.assignedNodes({ flatten: true }).length)
                ? node.assignedNodes({ flatten: true }) : (node.childNodes || []);
        for (const child of Array.from(kids)) {
            if (child === skip) continue;
            if (child.nodeType === 3) { out += child.data || child.textContent || ""; continue; }
            if (child.nodeType !== 1 || SKIP.has(tagOf(child))) continue;
            if (hiddenForName(child, inLabelledBy)) continue;
            const st = style(child);
            const sep = st && st.display && !String(st.display).startsWith("inline") ? " " : "";
            let piece;
            const ctl = LABELABLE.has(tagOf(child)) || child.isContentEditable ? controlText(child) : null;
            if (ctl !== null && ctl !== undefined && child !== skip) piece = ctl;
            else if (norm(attr(child, "aria-label"))) piece = norm(attr(child, "aria-label"));
            else if (tagOf(child) === "IMG" || tagOf(child) === "AREA") piece = attr(child, "alt") || "";
            else if (tagOf(child) === "BR") piece = " ";
            else piece = contentText(child, skip, inLabelledBy, depth + 1);
            out += sep + piece + sep;
        }
        return norm(out);
    }
    function labelsOf(el) {
        const out = [];
        try {
            if (el.labels && el.labels.length !== undefined) for (const l of Array.from(el.labels)) out.push(l);
        } catch (_) { /* labels illisibles (élément détaché) : recherche par for= ci-dessous */ }
        if (!out.length) {
            // Repli (labels absent) : <label for=id> du même arbre, puis <label> englobant.
            const id = attr(el, "id");
            if (id) {
                try {
                    const root = el.getRootNode ? el.getRootNode() : el.ownerDocument;
                    const all = root && root.querySelectorAll ? Array.from(root.querySelectorAll("label")) : [];
                    for (const l of all) if (attr(l, "for") === id) out.push(l);
                } catch (_) { /* racine non interrogeable : pas de label par for= */ }
            }
            for (let n = up(el); n; n = up(n)) if (tagOf(n) === "LABEL") { if (!out.includes(n)) out.push(n); break; }
        }
        return out;
    }
    function labelText(el) {
        return norm(labelsOf(el).map(l => contentText(l, el, false)).join(" "));
    }
    function accessibleName(el) {
        const by = labelledByText(el, el);
        if (by) return by;
        const aria = norm(attr(el, "aria-label"));
        if (aria) return aria;
        const tag = tagOf(el);
        const role = roleOf(el);
        if (tag === "INPUT") {
            const t = String(attr(el, "type") || "text").toLowerCase();
            if (t === "submit" || t === "reset" || t === "button") {
                const v = norm(el.value !== undefined ? el.value : attr(el, "value"));
                if (v) return v;
                if (t === "submit") return "Submit";
                if (t === "reset") return "Reset";
            }
            if (t === "image") return norm(attr(el, "alt") || attr(el, "value") || attr(el, "title") || "Submit");
        }
        if (LABELABLE.has(tag)) {
            const lt = labelText(el);
            if (lt) return lt;
        }
        if (tag === "IMG" || tag === "AREA") {
            const alt = norm(attr(el, "alt"));
            if (alt) return alt;
        }
        if (tag === "FIELDSET") {
            const legend = Array.from(el.children || []).find(c => tagOf(c) === "LEGEND");
            if (legend) return contentText(legend);
        }
        if (tag === "FIGURE") {
            const cap = Array.from(el.children || []).find(c => tagOf(c) === "FIGCAPTION");
            if (cap) return contentText(cap);
        }
        if (tag === "TABLE" && el.caption) return contentText(el.caption);
        if (role && NAME_FROM_CONTENT.has(role)) {
            const t = contentText(el);
            if (t) return t;
        }
        return norm(attr(el, "title") || attr(el, "placeholder") || attr(el, "aria-placeholder"));
    }
    /** Nom calculé par Chrome (axPool), sauf s'il peut reprendre la valeur d'un champ sensible contenu dans l'élément. */
    function nameOf(item) {
        const el = item.el;
        if (item.name === undefined || item.name === null) return accessibleName(el);
        const secret = el.querySelectorAll && Array.from(el.querySelectorAll("input,select,textarea")).some(sensitiveField);
        return secret ? accessibleName(el) : item.name;
    }

    // --- États ----------------------------------------------------------------------------------------------------
    function checkedOf(el) {
        const a = attr(el, "aria-checked");
        if (a === "mixed") return "mixed";
        if (a === "true") return true;
        if (a === "false") return false;
        const t = String(attr(el, "type") || "").toLowerCase();
        if (tagOf(el) === "INPUT" && (t === "checkbox" || t === "radio")) return el.indeterminate ? "mixed" : !!el.checked;
        return null;
    }
    function disabledOf(el) {
        for (let n = el, i = 0; n && i < 1000; n = up(n), i++) {
            if (attr(n, "aria-disabled") === "true") return true;
            if (n === el && el.disabled === true) return true;
            if (tagOf(n) === "FIELDSET" && n.disabled === true && n !== el) {
                const legend = Array.from(n.children || []).find(c => tagOf(c) === "LEGEND");
                if (!legend || !(legend.contains && legend.contains(el))) return true;
            }
        }
        return false;
    }
    function boolAttr(el, name) {
        const v = attr(el, name);
        return v === "true" ? true : (v === "false" ? false : (v === "mixed" ? "mixed" : null));
    }
    function selectedOf(el) {
        const a = boolAttr(el, "aria-selected");
        if (a !== null) return a;
        return tagOf(el) === "OPTION" ? !!el.selected : null;
    }
    function levelOf(el) {
        const a = parseInt(attr(el, "aria-level"), 10);
        if (Number.isFinite(a)) return a;
        const m = /^H([1-6])$/.exec(tagOf(el));
        return m ? Number(m[1]) : null;
    }

    // --- Parcours : shadow roots ouverts et iframes same-origin -------------------------------------------------
    function frameLabel(fe) {
        const id = attr(fe, "id");
        const name = attr(fe, "name");
        return "iframe" + (id ? "#" + id : (name ? "[name=" + name + "]" : ""));
    }
    function walk(doc, visit) {
        const seen = new Set();
        function each(root, frame) {
            if (!root || !root.querySelectorAll || seen.has(root)) return;
            seen.add(root);
            let list = [];
            try { list = Array.from(root.querySelectorAll("*")); } catch (_) { /* racine non interrogeable (détachée ou d'un autre document) : aucun élément */ }
            for (const el of list) {
                visit(el, frame);
                if (el.shadowRoot) each(el.shadowRoot, frame);
                if (tagOf(el) === "IFRAME" || tagOf(el) === "FRAME") {
                    let inner = null;
                    try { inner = el.contentDocument; } catch (_) { /* cadre d'une autre origine : document illisible, ignoré */ }
                    if (inner) each(inner, (frame ? frame + " > " : "") + frameLabel(el));
                }
            }
        }
        each(doc, "");
    }
    function frameOfEl(el) {
        const parts = [];
        let d = el.ownerDocument;
        for (let i = 0; d && i < 32; i++) {
            let fe = null;
            try { fe = d.defaultView && d.defaultView.frameElement; } catch (_) { /* cadre parent d'une autre origine : chemin arrêté ici */ }
            if (!fe) break;
            parts.unshift(frameLabel(fe));
            d = fe.ownerDocument;
        }
        return parts.join(" > ");
    }

    // --- Recherche par texte : l'élément le plus profond dont le texte correspond --------------------------------
    // Texte que la page montre : sans le contenu de <script>, <style>, <template>... (le corps d'une page dont un script
    // contient « Order reference » répondait à l'attente de ce texte avant qu'il ne s'affiche, banc du 13/12).
    function shownText(el) {
        let out = "";
        const walk = (n, depth) => {
            if (depth > 200) return;
            if (!n.childNodes) { out += n.textContent || ""; return; }
            for (const c of Array.from(n.childNodes)) {
                if (c.nodeType === 3) out += c.data || "";
                else if (c.nodeType === 1 && !SKIP.has(tagOf(c))) walk(c, depth + 1);
            }
        };
        walk(el, 0);
        return norm(out);
    }
    function ownText(el) {
        const tag = tagOf(el);
        if (tag === "INPUT") {
            const t = String(attr(el, "type") || "").toLowerCase();
            return (t === "button" || t === "submit" || t === "reset") ? norm(el.value) : null;
        }
        return shownText(el);
    }
    function byText(doc, pat) {
        const out = [];
        const prune = pat.re ? null : pat.text.toLowerCase();
        // Ce que textContent ne dit pas (shadow root, cadre, bouton <input>), avec ses ancêtres : jamais écarté sur son texte.
        const untold = new Set();
        function note(root) {
            if (prune === null || !root || !root.querySelectorAll) return;
            for (const el of Array.from(root.querySelectorAll("*"))) {
                if (!el.shadowRoot && !["IFRAME", "FRAME", "INPUT"].includes(tagOf(el))) continue;
                for (let n = el; n && !untold.has(n); n = n.parentElement) untold.add(n);
            }
        }
        function test(el) {
            const t = ownText(el);
            return t !== null && matches(t, pat);
        }
        function maybe(el) {
            return prune === null || untold.has(el) || norm(el.textContent).toLowerCase().includes(prune);
        }
        function visit(el, frame) {
            if (SKIP.has(tagOf(el))) return false;
            let childHit = false;
            const kids = Array.from(el.children || []);
            for (const c of kids) if (maybe(c) && visit(c, frame)) childHit = true;
            if (el.shadowRoot) {
                note(el.shadowRoot);
                for (const c of Array.from(el.shadowRoot.children || [])) if (visit(c, frame)) childHit = true;
            }
            if (tagOf(el) === "IFRAME" || tagOf(el) === "FRAME") {
                let inner = null;
                try { inner = el.contentDocument; } catch (_) { /* cadre d'une autre origine : document illisible, ignoré */ }
                if (inner && inner.body) {
                    note(inner);
                    visit(inner.body, (frame ? frame + " > " : "") + frameLabel(el));
                }
                return false;
            }
            if (!childHit && test(el)) { out.push({ el, frame }); return true; }
            return childHit;
        }
        const body = doc.body || doc.documentElement;
        note(doc);
        if (body) visit(body, "");
        return out;
    }

    // --- Moteur ----------------------------------------------------------------------------------------------------
    function normalize(locator) {
        if (!locator || typeof locator !== "object") throw new Error("Invalid locator: object expected, e.g. {\"role\":\"button\",\"name\":\"Submit\"}");
        const loc = Object.assign({}, locator);
        if (loc.testid !== undefined && loc.testId === undefined) loc.testId = loc.testid;
        if (loc.alt !== undefined && loc.altText === undefined) loc.altText = loc.alt;
        // hasText seul (filtre Playwright employé comme critère, 7 refus relevés) : l'élément le plus profond qui
        // contient ce texte, comme text.
        const given = (v) => v !== undefined && v !== null && v !== "";
        // Noms de clés seulement, jamais leur valeur.
        const unknown = Object.keys(loc).filter(k => given(loc[k]) && !LOCATOR_KEYS.has(k)).slice(0, 5).map(k => k.slice(0, 40));
        if (unknown.length) {
            throw new Error("Unknown locator key: " + unknown.join(", ") + ". A locator takes role, name, label, text, placeholder, " +
                "testId, altText, title, hasText, exact, nth, includeHidden, checked, disabled, expanded, pressed, selected, level" +
                (unknown.some(k => /^(css|selector)$/i.test(k)) ? "; a CSS selector goes in the tool's own selector argument, where it has one" : ""));
        }
        if (given(loc.hasText) && !KNOWN_KEYS.some(k => given(loc[k]))) {
            loc.text = loc.hasText;
            delete loc.hasText;
        }
        if (!KNOWN_KEYS.some(k => loc[k] !== undefined && loc[k] !== null && loc[k] !== "")) {
            throw new Error("Locator without criterion: role, label, text, placeholder, testId, altText or title required");
        }
        if (loc.name !== undefined && loc.name !== null && !loc.role) {
            // name sans rôle : tout élément dont le nom accessible correspond.
            loc.anyRole = true;
        }
        return loc;
    }
    function stateOk(el, loc) {
        if (loc.checked !== undefined && loc.checked !== null && checkedOf(el) !== loc.checked) return false;
        if (loc.disabled !== undefined && loc.disabled !== null && disabledOf(el) !== !!loc.disabled) return false;
        if (loc.expanded !== undefined && loc.expanded !== null && boolAttr(el, "aria-expanded") !== !!loc.expanded) return false;
        if (loc.pressed !== undefined && loc.pressed !== null && boolAttr(el, "aria-pressed") !== loc.pressed) return false;
        if (loc.selected !== undefined && loc.selected !== null && selectedOf(el) !== !!loc.selected) return false;
        if (loc.level !== undefined && loc.level !== null && levelOf(el) !== Number(loc.level)) return false;
        return true;
    }
    function labelTexts(el) {
        const out = [];
        const lt = LABELABLE.has(tagOf(el)) ? labelText(el) : "";
        if (lt) out.push(lt);
        const by = labelledByText(el, el);
        if (by) out.push(by);
        const aria = norm(attr(el, "aria-label"));
        if (aria) out.push(aria);
        return out;
    }
    /**
     * Toutes les correspondances (dans l'ordre du document), visibles ou non, avec leur nom.
     * axPool : éléments déjà trouvés par Accessibility.queryAXTree (rôle et nom calculés par Chrome).
     */
    function collect(doc, locator, axPool) {
        const loc = normalize(locator);
        const ex = !!loc.exact;
        const pats = {};
        for (const k of ["name", "label", "text", "placeholder", "altText", "title", "hasText"]) {
            if (loc[k] !== undefined && loc[k] !== null && loc[k] !== "") pats[k] = pattern(loc[k], ex);
        }
        const role = loc.role ? String(loc.role).toLowerCase() : null;
        const testIdAttr = loc.testIdAttribute || "data-testid";
        let pool;
        if (pats.text) {
            pool = byText(doc, pats.text);
        } else {
            // Arbre d'accessibilité de Chrome d'abord (rôle et nom calculés par Chrome), puis le DOM pour ce qu'il
            // ne couvre pas (ex. contenteditable sans rôle, que Chrome n'expose pas comme textbox). Ordre du parcours du DOM :
            // nth vise le même élément que l'arbre ait répondu ou non. À la fin, ce que le parcours n'atteint pas.
            pool = [];
            const known = new Map((axPool || []).map(item => [item.el, item]));
            walk(doc, (el, frame) => {
                if (SKIP.has(tagOf(el))) return;
                pool.push(known.get(el) || { el, frame });
                known.delete(el);
            });
            pool.push(...known.values());
        }
        const out = [];
        for (const item of pool) {
            const el = item.el;
            if (!el || SKIP.has(tagOf(el))) continue;
            let elRole = null;
            if (role) {
                elRole = item.role || roleOf(el);
                if (elRole !== role) continue;
            }
            if (loc.testId !== undefined && loc.testId !== null && loc.testId !== "") {
                const v = attr(el, testIdAttr);
                if (v === null || v === undefined || !matches(v, pattern(loc.testId, true))) continue;
            }
            if (pats.placeholder) {
                const ph = attr(el, "placeholder") !== null ? attr(el, "placeholder") : attr(el, "aria-placeholder");
                if (ph === null || ph === undefined || !matches(ph, pats.placeholder)) continue;
            }
            if (pats.altText) {
                const alt = attr(el, "alt");
                if (alt === null || !matches(alt, pats.altText)) continue;
            }
            if (pats.title) {
                const title = attr(el, "title");
                if (title === null || !matches(title, pats.title)) continue;
            }
            if (pats.label) {
                const texts = labelTexts(el);
                if (!texts.length || !texts.some(t => matches(t, pats.label))) continue;
            }
            let name = null;
            if (pats.name) {
                if (loc.anyRole && !role && !roleOf(el)) continue;  // name seul : seulement les éléments qui ont un rôle
                name = nameOf(item);
                if (!matches(name, pats.name)) continue;
            }
            if (pats.hasText && !matches(shownText(el), pats.hasText)) continue;
            if (!stateOk(el, loc)) continue;
            out.push({ el, frame: item.frame !== undefined ? item.frame : frameOfEl(el), role: elRole, name });
        }
        // Un même élément ne compte qu'une fois (pool AX + DOM, label englobant...).
        const seen = new Set();
        return out.filter(m => (seen.has(m.el) ? false : (seen.add(m.el), true)));
    }
    function round(v) { return Math.round(v * 10) / 10; }
    // Contrôle qui reçoit le clic fait sur el (l'icône d'un bouton) : rôle et nom, null sans ancêtre interactif.
    const CONTROL_ROLES = new Set(["button", "link", "menuitem", "menuitemcheckbox", "menuitemradio", "tab", "option", "switch",
        "checkbox", "radio", "treeitem"]);
    function controlAround(el) {
        for (let n = up(el), i = 0; n && i < 8; n = up(n), i++) {
            const role = roleOf(n);
            if (CONTROL_ROLES.has(role)) return { role, name: String(accessibleName(n) || "").slice(0, 120) };
        }
        return null;
    }
    /** Start of the text of an element without an accessible name (a span, a paragraph), the only thing that says what matched.
     * Fields and what is not rendered are left out; masked inside a sensitive one. */
    const FIELDS = new Set(["INPUT", "SELECT", "TEXTAREA"]);
    /** What the user types in: a native field, an editable zone or a text box by its role. */
    function typedIn(el) {
        const edit = attr(el, "contenteditable");
        return FIELDS.has(tagOf(el)) || (edit !== null && edit !== undefined && String(edit).toLowerCase() !== "false")
            || /^(textbox|searchbox)$/i.test(String(attr(el, "role") || "").trim());
    }
    function rendered(el, st) {
        if (st && st.display === "none") return false;
        // No box of its own, but its content has one.
        if (st && st.display === "contents") return true;
        // Closed <details>, content-visibility: hidden. (visibility is inherited and read for each text.)
        return typeof el.checkVisibility !== "function" || el.checkVisibility();
    }
    function plainText(el, max) {
        for (let n = el, i = 0; n && i < 200; n = up(n), i++) if (sensitiveField(n)) return MASKED_VALUE;
        let out = "", cut = false, left = 2000;
        const unseen = (st) => !!st && (st.visibility === "hidden" || st.visibility === "collapse");
        const whole = unseen(style(el)) || !rendered(el, style(el));  // itself hidden (includeHidden): its text all the same
        const read = (node, depth, shown) => {
            if (depth > 200) return;
            // A text written straight in a closed <details> has no element to ask.
            if (!whole && tagOf(node) === "DETAILS" && attr(node, "open") === null) shown = false;
            for (const c of Array.from(node.childNodes || [])) {
                if (out.length > max * 4 || left-- <= 0) { cut = true; return; }
                if (c.nodeType === 3) { if (shown) out += c.data || ""; continue; }
                if (c.nodeType !== 1 || SKIP.has(tagOf(c))) continue;
                const st = style(c);
                if (!whole && !rendered(c, st)) continue;
                const sep = tagOf(c) === "BR" || (st && st.display && !/^(inline|contents)/.test(st.display)) ? " " : "";
                out += sep;
                if (!typedIn(c) && !sensitiveField(c)) read(c, depth + 1, whole || !unseen(st));
                out += sep;
            }
        };
        read(el, 0, true);
        const text = norm(out);
        return cut || text.length > max ? text.slice(0, max - 1) + "…" : text;
    }
    function describe(m, around) {
        const el = m.el;
        let box = null;
        try {
            const r = el.getBoundingClientRect();
            box = { x: round(r.left !== undefined ? r.left : r.x), y: round(r.top !== undefined ? r.top : r.y), width: round(r.width), height: round(r.height) };
        } catch (_) { /* boîte non mesurable (élément détaché) : sans boîte */ }
        const role = m.role || roleOf(el);
        const name = m.name !== null && m.name !== undefined ? m.name : accessibleName(el);
        const out = {
            role: role || null,
            name: String(name || "").slice(0, 120),
            tag: tagOf(el).toLowerCase(),
            id: attr(el, "id") || null,
            frame: m.frame || "",
            visible: isVisible(el),
            enabled: !disabledOf(el),
            box
        };
        const checked = checkedOf(el);
        if (checked !== null) out.checked = checked;
        const expanded = boolAttr(el, "aria-expanded");
        if (expanded !== null) out.expanded = expanded;
        const selected = selectedOf(el);
        if (selected !== null) out.selected = selected;
        if (role === "heading") out.level = levelOf(el);
        if (sensitiveField(el)) out.value = MASKED_VALUE;
        else if (typeof el.value === "string" && tagOf(el) !== "BUTTON" && tagOf(el) !== "OPTION") out.value = el.value.slice(0, 120);
        else if (el.isContentEditable) out.value = norm(el.innerText !== undefined ? el.innerText : el.textContent).slice(0, 120);
        if (!out.name && !out.value && !typedIn(el)) {
            const text = plainText(el, 120);
            if (text) out.text = text;
        }
        const testId = attr(el, "data-testid");
        if (testId) out.testId = testId;
        if (around) out.around = controlAround(el);
        return out;
    }
    /**
     * Correspondances d'un document (ce cadre et ses cadres same-origin) : visibles seulement sauf includeHidden.
     */
    function query(doc, locator, axPool) {
        const all = collect(doc, locator, axPool);
        const includeHidden = !!(locator && locator.includeHidden);
        const visible = [];
        let hidden = 0;
        for (const m of all) {
            const shown = isVisible(m.el) && !(locator.role && ariaHidden(m.el));
            if (shown || includeHidden) visible.push(m);
            else hidden++;
        }
        return { matches: visible, hidden };
    }

    // --- Locator that matched nothing: the closest accessible names -------------------------------------------------
    function folded(value) {
        return norm(value).toLowerCase().normalize("NFD").replace(/[̀-ͯ]/g, "");
    }
    function pairs(text) {
        const out = new Map();
        for (let i = 0; i < text.length - 1; i++) {
            const p = text.slice(i, i + 2);
            out.set(p, (out.get(p) || 0) + 1);
        }
        return out;
    }
    // 1 for the same text (case and accents aside), 0.6 to 1 when one holds the other, else the Dice coefficient of
    // their letter pairs (typos, word order, a word added or missing).
    function likeness(a, b) {
        if (!a || !b) return 0;
        if (a === b) return 1;
        if (a.includes(b) || b.includes(a)) return 0.6 + 0.4 * Math.min(a.length, b.length) / Math.max(a.length, b.length);
        const pa = pairs(a), pb = pairs(b);
        let common = 0, sizeA = 0, sizeB = 0;
        for (const n of pa.values()) sizeA += n;
        for (const [p, n] of pb) { sizeB += n; common += Math.min(n, pa.get(p) || 0); }
        return sizeA + sizeB ? 2 * common / (sizeA + sizeB) : 0;
    }
    const NEAREST_MIN = 0.45;
    const NEAREST_SCAN = 5000;
    /**
     * Visible elements with a role whose accessible name is closest to the text the locator looked for (name, label,
     * text, placeholder, title or altText), the same role first: at most `max`, each with a locator matching it by
     * its exact name. Empty for a regular expression or a locator without text.
     */
    function nearest(doc, locator, axPool, max) {
        const loc = normalize(locator);
        let wanted = null;
        for (const k of ["name", "label", "text", "placeholder", "title", "altText"]) {
            if (loc[k] !== undefined && loc[k] !== null && loc[k] !== "") { wanted = loc[k]; break; }
        }
        if (wanted === null || wanted instanceof RegExp || pattern(wanted, false).re) return [];
        const target = folded(wanted);
        const role = loc.role ? String(loc.role).toLowerCase() : null;
        const pool = axPool ? axPool.slice() : [];
        const known = new Set(pool.map(item => item.el));
        walk(doc, (el, frame) => { if (pool.length < NEAREST_SCAN && !SKIP.has(tagOf(el)) && !known.has(el)) pool.push({ el, frame }); });
        const best = new Map();
        for (const item of pool) {
            const el = item.el;
            const elRole = item.role || roleOf(el);
            if (!elRole || !isVisible(el) || ariaHidden(el)) continue;
            const name = norm(nameOf(item));
            if (!name || name.length > 200) continue;
            const score = likeness(target, folded(name)) + (role && elRole === role ? 0.1 : 0);
            if (score < NEAREST_MIN) continue;
            const key = elRole + "\u0000" + name;
            if (!best.has(key) || best.get(key).score < score) {
                best.set(key, { role: elRole, name, score: Math.round(score * 100) / 100, locator: { role: elRole, name, exact: true } });
            }
        }
        return Array.from(best.values()).sort((a, b) => b.score - a.score).slice(0, max || 3);
    }

    const api = { norm, pattern, matches, isVisible, roleOf, implicitRole, accessibleName, labelTexts, checkedOf, disabledOf,
        collect, query, describe, frameOfEl, walk, contentText, sensitiveField, sensitiveName, nearest, frameOffset, pageBox, MASKED_VALUE };
    // install=true (repli chrome.scripting sans débogueur) : rangé dans la page, renvoie true (sérialisable).
    if (!install) return api;
    try { (typeof window !== "undefined" ? window : globalThis).__nexusBrowserLocatorKit = api; } catch (_) { /* fenêtre figée par la page : kit non rangé, l'appelant le voit absent (null) */ }
    return true;
}
