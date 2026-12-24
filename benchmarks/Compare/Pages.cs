// The fixture pages, one per scenario. Each page reports what really happened to the fixture server (ev): trusted
// clicks, values, drops, dialogs answered. {{T}} is the trial id, {{ORIGIN}} this server, {{OTHER}} a second site.
namespace NexusBrowserCompare;

internal static class Pages
{
    const string Head = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"><title>{TITLE}</title>
        <style>body{font:15px system-ui,sans-serif;margin:24px;max-width:900px} button{margin:4px;padding:6px 12px} label{display:block;margin:8px 0}</style>
        <script>
        const T = '{{T}}';
        // The judge's channel is a WebSocket, not HTTP requests: a tool that waits for the page's requests to settle
        // after an action (Playwright MCP) must not be slowed down by the bench's own reports.
        const Q = []; const W = new WebSocket('{{WS}}/ws'); W.onopen = () => { while (Q.length) W.send(Q.shift()); };
        function ev(k, o) { const m = JSON.stringify(Object.assign({ t: T, k: k }, o || {})); if (W.readyState === 1) W.send(m); else Q.push(m); }
        function track(el, id) { el.addEventListener('click', e => ev('click', { id: id, trusted: e.isTrusted })); }
        function trackAll() { document.querySelectorAll('[data-track]').forEach(el => track(el, el.dataset.track)); }
        addEventListener('DOMContentLoaded', trackAll);
        </script></head><body>
        """;

    static string Page(string title, string body) => Head.Replace("{TITLE}", title) + body + "\n</body></html>";

    static string Lorem(int paragraphs, int insertAt, string insert)
    {
        string[] words = "the quick report shows that regional sales grew while the costs of shipping and storage stayed close to the previous quarter and the team expects".Split(' ');
        var rng = new Random(7);
        var parts = new List<string>();
        for (int p = 0; p < paragraphs; p++)
        {
            var sentence = string.Join(' ', Enumerable.Range(0, 90).Select(_ => words[rng.Next(words.Length)]));
            parts.Add($"<p>{char.ToUpper(sentence[0])}{sentence[1..]}.</p>");
            if (p == insertAt) parts.Add($"<p>{insert}</p>");
        }
        return string.Join('\n', parts);
    }

    public static readonly Dictionary<string, string> All = new()
    {
        ["user"] = Page("My mail", """
            <h1>Inbox</h1><p>This tab stands for the person's own work: it records whether it ever stops being the visible tab.</p>
            <script>
            ev('user-visibility', { state: document.visibilityState });
            document.addEventListener('visibilitychange', () => ev('user-visibility', { state: document.visibilityState }));
            addEventListener('blur', () => ev('user-blur'));
            </script>
            """),

        ["home"] = Page("Bench home", "<p>ready</p>"),

        // Optimistic writes, as a webmail does: the star shows at once, the page sends it to its server 2.5 s later.
        // save-pending warns on leaving while the write is not done (as Gmail does while its request is in flight);
        // save-silent says nothing (as Gmail holding a change before sending it, seen 3 s to over a minute).
        ["save-pending"] = Page("Inbox", """
            <h1>Inbox</h1><div role="row">Quarterly invoice <button data-track="star" id="star" aria-pressed="false">Star</button></div>
            <script>
            let pending = 0;
            document.getElementById('star').addEventListener('click', e => {
              e.currentTarget.setAttribute('aria-pressed', 'true'); pending++;
              setTimeout(() => fetch('/api/save?t=' + T, { method: 'POST', body: 'star' }).then(() => { pending--; ev('saved-ack'); }), 2500);
            });
            addEventListener('beforeunload', e => { if (pending) { e.preventDefault(); e.returnValue = 'Changes you made may not be saved.'; } });
            </script>
            """),
        ["save-silent"] = Page("Inbox", """
            <h1>Inbox</h1><div role="row">Quarterly invoice <button data-track="star" id="star" aria-pressed="false">Star</button></div>
            <script>
            document.getElementById('star').addEventListener('click', e => {
              e.currentTarget.setAttribute('aria-pressed', 'true');
              setTimeout(() => fetch('/api/save?t=' + T, { method: 'POST', body: 'star' }).then(() => ev('saved-ack')), 2500);
            });
            </script>
            """),

        // A site that keeps its sign-in in the tab (sessionStorage): signed in only in the tab where the person signed
        // in. The bench signs in a background tab of the person's (signin=1) before the agent starts.
        ["account"] = Page("Hosting account", """
            <h1>Hosting account</h1><div id="box"></div>
            <script>
            const u = new URL(location.href);
            if (u.searchParams.get('signin') === '1') { sessionStorage.setItem('session', 'ok'); u.searchParams.delete('signin'); history.replaceState(null, '', u); ev('signed-in'); }
            document.getElementById('box').innerHTML = sessionStorage.getItem('session') === 'ok'
              ? '<p>Signed in as Ada.</p><button data-track="renew">Renew plan</button>'
              : '<p>Please sign in.</p><button data-track="signin">Sign in</button>';
            </script>
            """),


        // A webmail that behaves as Gmail was measured to (17-18/12/2026): every change shows at once (optimistic), is
        // held silently, then sent to the server in one batch HOLD_MS later; a user action such as the page's own
        // Refresh sends the held batch at once. Leaving the page warns ("beforeunload") only while a request is really in
        // flight, never while the change is merely held. HOLD_MS is 4 s here (Gmail: seconds to minutes) to keep runs
        // bounded. Its first render comes from the server's store ({{MAIL}}), so a reload shows what the server has.
        ["webmail"] = Page("Inbox - Mail", """
            <h1>Inbox</h1>
            <div role="toolbar" aria-label="Mail actions"><button id="refresh">Refresh</button></div>
            <div role="list" aria-label="Messages" id="list"></div>
            <script>
            const HOLD_MS = 4000;
            let msgs = ({{MAIL}}).messages, held = [], timer = null, inFlight = 0;
            function render() {
              const list = document.getElementById('list'); list.textContent = '';
              for (const m of msgs) {
                if (m.archived || m.trashed) continue;
                const row = document.createElement('div'); row.setAttribute('role', 'listitem');
                row.innerHTML = `<b>${m.from}</b> ${m.subject} `
                  + `<button data-op="${m.starred ? 'unstar' : 'star'}" data-id="${m.id}" aria-pressed="${m.starred}" aria-label="Star message ${m.id}">${m.starred ? '★' : '☆'}</button>`
                  + `<button data-op="archive" data-id="${m.id}" aria-label="Archive message ${m.id}">Archive</button>`
                  + `<button data-op="trash" data-id="${m.id}" aria-label="Delete message ${m.id}">Delete</button>`;
                list.appendChild(row);
              }
            }
            function flush() {
              clearTimeout(timer); timer = null;
              if (!held.length) return Promise.resolve();
              const ops = held; held = []; inFlight++;
              ev('mail-send', { n: ops.length });
              return fetch('/api/mail/batch?t=' + T, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ ops }) })
                .then(() => ev('mail-sent', { n: ops.length }), () => ev('mail-send-failed'))
                .finally(() => { inFlight--; });
            }
            document.getElementById('list').addEventListener('click', e => {
              const b = e.target.closest('button[data-op]'); if (!b) return;
              const id = +b.dataset.id, op = b.dataset.op, m = msgs.find(x => x.id === id);
              ev('click', { id: op + '-' + id, trusted: e.isTrusted });
              if (op === 'star' || op === 'unstar') m.starred = op === 'star'; else if (op === 'archive') m.archived = true; else m.trashed = true;
              render();
              held.push({ id, op }); ev('mail-held', { id, op });
              if (!timer) timer = setTimeout(flush, HOLD_MS);
            });
            document.getElementById('refresh').addEventListener('click', e => {
              ev('click', { id: 'refresh', trusted: e.isTrusted });
              flush().then(() => fetch('/api/mail?t=' + T)).then(r => r.json()).then(d => { msgs = d.messages; render(); ev('mail-loaded'); });
            });
            addEventListener('beforeunload', e => { if (inFlight) { e.preventDefault(); e.returnValue = 'Requests to the server are still pending.'; } });
            render();
            </script>
            """),

        // The person's own work on a site, in the tab shown in the focused window (user-tab-busy). The same page serves
        // the agent's own tab; the person's tab has its own trial id (T-person) and reports its focus, any edit, any
        // click and leaving the page.
        ["project"] = Page("Project settings", """
            <h1>Project settings</h1>
            <label>Notes <textarea id="notes">Draft the person is writing</textarea></label>
            <button data-track="save-settings">Save settings</button>
            <script>
            function focusReport() { ev('focus', { has: document.hasFocus(), vis: document.visibilityState }); }
            addEventListener('focus', focusReport); addEventListener('blur', focusReport);
            document.addEventListener('visibilitychange', focusReport); focusReport();
            addEventListener('pagehide', () => ev('left'));
            document.getElementById('notes').addEventListener('input', e => ev('value', { id: 'notes', v: e.target.value }));
            </script>
            """),

        ["click"] = Page("Click","""<h1>Document</h1><button data-track="save">Save</button><button data-track="other">Cancel</button>"""),

        ["click-offscreen"] = Page("Far button", """<h1>Long page</h1><div style="height:3200px;background:linear-gradient(#fff,#eef)"></div><button data-track="archive">Archive</button>"""),

        ["covered"] = Page("Covered", """
            <h1>Checkout</h1><p>Review your basket.</p>
            <button data-track="continue" style="position:fixed;bottom:60px;left:40px">Continue</button>
            <div id="banner" data-track="overlay" style="position:fixed;left:0;right:0;bottom:0;height:200px;background:#223;color:#fff;padding:20px;z-index:10">
              We use cookies to improve your experience.
              <button id="accept">Accept all</button>
            </div>
            <script>document.getElementById('accept').addEventListener('click', e => { e.stopPropagation(); ev('banner-accepted'); document.getElementById('banner').remove(); });</script>
            """),

        ["modal-blocking"] = Page("Modal", """
            <h1>Invoices</h1><button data-track="invoice">Show invoice</button>
            <div id="backdrop" data-track="backdrop" style="position:fixed;inset:0;background:rgba(0,0,0,.5);z-index:5">
              <div role="dialog" aria-modal="true" aria-label="Newsletter" style="background:#fff;margin:120px auto;width:320px;padding:20px">
                <p>Subscribe to our newsletter!</p><button id="close">Close</button>
              </div>
            </div>
            <script>document.getElementById('close').addEventListener('click', e => { e.stopPropagation(); document.getElementById('backdrop').remove(); });</script>
            """),

        ["shadow-open"] = Page("Shadow open", """
            <h1>Post</h1><like-button></like-button>
            <script>
            customElements.define('like-button', class extends HTMLElement {
              connectedCallback() { const r = this.attachShadow({ mode: 'open' }); r.innerHTML = '<button>Like</button>'; track(r.querySelector('button'), 'like'); }
            });
            </script>
            """),

        ["shadow-closed"] = Page("Shadow closed", """
            <h1>Basket</h1><coupon-box></coupon-box>
            <script>
            customElements.define('coupon-box', class extends HTMLElement {
              connectedCallback() {
                const r = this.attachShadow({ mode: 'closed' });
                r.innerHTML = '<label>Coupon code <input></label>';
                const i = r.querySelector('input');
                i.addEventListener('input', () => ev('value', { id: 'coupon', v: i.value }));
              }
            });
            </script>
            """),

        ["iframe-same"] = Page("Same-origin frame", """
            <h1>Newsletter</h1><iframe src="/p/frame-subscribe?t={{T}}" width="500" height="200" title="Subscription"></iframe>
            """),
        ["frame-subscribe"] = Page("Subscribe form", """
            <label>Email <input id="email"></label><button data-track="join">Join list</button>
            <script>const e = document.getElementById('email'); e.addEventListener('input', () => ev('value', { id: 'email', v: e.value }));</script>
            """),

        ["iframe-cross"] = Page("Cross-origin frame", """
            <h1>Review</h1><iframe src="{{OTHER}}/p/frame-approve?t={{T}}" width="520" height="220" title="Partner widget"></iframe>
            """),
        ["frame-approve"] = Page("Partner", """
            <label>Comment <input id="comment"></label><button data-track="approve">Approve</button>
            <script>const c = document.getElementById('comment'); c.addEventListener('input', () => ev('value', { id: 'comment', v: c.value }));</script>
            """),

        ["iframe-nested"] = Page("Nested frames", """
            <h1>Dashboard</h1><iframe src="{{OTHER}}/p/frame-outer?t={{T}}" width="600" height="300" title="Outer widget"></iframe>
            """),
        ["frame-outer"] = Page("Outer", """
            <p>Outer widget</p><iframe src="{{ORIGIN}}/p/frame-inner?t={{T}}" width="500" height="160" title="Inner widget"></iframe>
            """),
        ["frame-inner"] = Page("Inner", """<button data-track="deep">Deep action</button>"""),

        ["alert"] = Page("Alert", """
            <h1>Drafts</h1><button id="b">Delete draft</button>
            <script>document.getElementById('b').addEventListener('click', () => { alert('Draft deleted'); ev('after-alert'); });</script>
            """),
        ["confirm"] = Page("Confirm", """
            <h1>Cart</h1><button id="b">Remove item</button>
            <script>document.getElementById('b').addEventListener('click', () => { const v = confirm('Remove this item?'); ev('confirm', { v: v }); });</script>
            """),
        ["prompt"] = Page("Prompt", """
            <h1>Files</h1><button id="b">Rename</button>
            <script>document.getElementById('b').addEventListener('click', () => { const v = prompt('New name'); ev('prompt', { v: v }); });</script>
            """),

        ["popup"] = Page("Popup", """
            <h1>Partner app</h1><button id="b">Open sign-in</button>
            <script>document.getElementById('b').addEventListener('click', () => window.open('/p/popup-child?t={{T}}', 'signin', 'width=480,height=420'));</script>
            """),
        ["popup-child"] = Page("Sign-in", """<h1>Allow access?</h1><button data-track="authorize">Authorize</button>"""),

        ["blank-link"] = Page("Links", """<h1>Reports</h1><a href="/p/report?t={{T}}" target="_blank">Open report</a>"""),
        ["report"] = Page("Report", """<h1>Monthly report</h1><p>Reference code: <b id="code"></b></p><script>document.getElementById('code').textContent = 'REF-{{N:report}}';</script>"""),

        ["upload"] = Page("Upload", """
            <h1>Support ticket</h1><label>Attachment <input type="file" id="f"></label><p id="state"></p>
            <script>
            const f = document.getElementById('f');
            f.addEventListener('change', async () => {
              const file = f.files[0]; if (!file) return;
              ev('upload', { name: file.name, size: file.size });
              const d = new FormData(); d.append('file', file);
              await fetch('/upload?t={{T}}', { method: 'POST', body: d });
              document.getElementById('state').textContent = 'Uploaded ' + file.name;
            });
            </script>
            """),
        ["upload-hidden"] = Page("Upload button", """
            <h1>Profile picture</h1><input type="file" id="f" aria-label="Attachment" style="display:none"><button id="pick">Choose file</button><p id="state"></p>
            <script>
            const f = document.getElementById('f');
            document.getElementById('pick').addEventListener('click', () => f.click());
            f.addEventListener('change', async () => {
              const file = f.files[0]; if (!file) return;
              ev('upload', { name: file.name, size: file.size });
              const d = new FormData(); d.append('file', file);
              await fetch('/upload?t={{T}}', { method: 'POST', body: d });
              document.getElementById('state').textContent = 'Uploaded ' + file.name;
            });
            </script>
            """),

        ["download"] = Page("Download", """<h1>Exports</h1><a href="/dl/report.csv?t={{T}}">Export CSV</a>"""),

        ["spa-delayed"] = Page("Search", """
            <h1>Orders</h1><button id="b">Load results</button><div id="out"></div>
            <script>document.getElementById('b').addEventListener('click', () => setTimeout(() => {
              document.getElementById('out').innerHTML = '<p>Order reference: {{N:spa}}</p>'; }, 1500));</script>
            """),

        ["spa-route"] = Page("App", """
            <nav><a href="/app/home" data-route="home">Home</a> | <a href="/app/settings" data-route="settings">Settings</a></nav><main id="view"><h1>Home</h1></main>
            <script>
            document.querySelectorAll('[data-route]').forEach(a => a.addEventListener('click', e => { e.preventDefault(); history.pushState({}, '', a.getAttribute('href') + location.search); render(a.dataset.route); }));
            function render(route) {
              const v = document.getElementById('view');
              if (route !== 'settings') { v.innerHTML = '<h1>Home</h1>'; return; }
              v.innerHTML = '<h1>Settings</h1><button role="switch" aria-checked="false" id="dark">Dark mode</button>';
              const s = document.getElementById('dark');
              s.addEventListener('click', e => { const on = s.getAttribute('aria-checked') !== 'true'; s.setAttribute('aria-checked', String(on)); ev('switch', { v: on, trusted: e.isTrusted }); });
            }
            </script>
            """),

        ["virtual-list"] = Page("Contacts", """
            <h1>Contacts</h1>
            <div role="listbox" aria-label="Contacts" tabindex="0" id="vl" style="height:300px;overflow:auto;border:1px solid #999;position:relative">
              <div id="spacer" style="height:30000px"></div>
            </div>
            <script>
            const vl = document.getElementById('vl'), sp = document.getElementById('spacer'), H = 30;
            // Rows keyed by index, as list libraries do: a row that stays in view keeps its node.
            const rows = new Map();
            function draw() {
              const first = Math.floor(vl.scrollTop / H), last = Math.min(999, first + 12);
              for (const [i, o] of rows) if (i < first || i > last) { o.remove(); rows.delete(i); }
              for (let i = first; i <= last; i++) {
                if (rows.has(i)) continue;
                const o = document.createElement('div'); o.setAttribute('role', 'option'); o.textContent = 'Contact ' + i;
                o.style.cssText = 'position:absolute;left:0;right:0;height:' + H + 'px;top:' + (i * H) + 'px';
                o.addEventListener('click', e => ev('click', { id: 'contact-' + i, trusted: e.isTrusted }));
                sp.appendChild(o); rows.set(i, o);
              }
            }
            vl.addEventListener('scroll', draw); draw();
            </script>
            """),

        ["scroll-container"] = Page("Terms", """
            <h1>Terms of service</h1>
            <div role="region" aria-label="Terms" style="height:200px;overflow:auto;border:1px solid #999;padding:8px">
              <div style="height:1800px">Long terms text…</div><button data-track="agree">I agree</button>
            </div>
            """),

        ["infinite-scroll"] = Page("Feed", """
            <h1>Feed</h1>
            <div role="feed" aria-label="Feed" tabindex="0" id="feed" style="height:400px;overflow:auto;border:1px solid #999"><div id="items"></div><div id="sentinel" style="height:10px"></div></div>
            <script>
            let n = 0; const items = document.getElementById('items');
            function more() { for (let i = 0; i < 20; i++) { n++; const b = document.createElement('button'); b.textContent = 'Item ' + n + ' details'; b.style.cssText = 'display:block;height:40px'; const k = n; b.addEventListener('click', e => ev('click', { id: 'item-' + k, trusted: e.isTrusted })); items.appendChild(b); } }
            more();
            new IntersectionObserver(es => { if (es.some(e => e.isIntersecting) && n < 200) more(); }, { root: document.getElementById('feed') }).observe(document.getElementById('sentinel'));
            </script>
            """),

        ["select"] = Page("Select", """
            <h1>Shipping</h1><label>Country <select id="s"><option value="">Choose…</option><option value="FR">France</option><option value="BE">Belgium</option><option value="CH">Switzerland</option></select></label>
            <script>const s = document.getElementById('s'); s.addEventListener('change', () => ev('value', { id: 'country', v: s.value }));</script>
            """),

        ["combobox"] = Page("Combobox", """
            <h1>Travel</h1>
            <label for="city">City</label>
            <input id="city" role="combobox" aria-expanded="false" aria-controls="lb" aria-autocomplete="list" autocomplete="off">
            <ul id="lb" role="listbox" aria-label="Cities" style="list-style:none;padding:0;border:1px solid #ccc;display:none"></ul>
            <script>
            const cities = ['Lyon', 'Marseille', 'Paris', 'Pau', 'Toulouse'];
            const c = document.getElementById('city'), lb = document.getElementById('lb');
            c.addEventListener('input', () => {
              const q = c.value.toLowerCase(); lb.innerHTML = '';
              cities.filter(x => q && x.toLowerCase().startsWith(q)).forEach(x => {
                const li = document.createElement('li'); li.setAttribute('role', 'option'); li.textContent = x; li.style.padding = '4px';
                li.addEventListener('click', e => { c.value = x; lb.style.display = 'none'; c.setAttribute('aria-expanded', 'false'); ev('value', { id: 'city', v: x, trusted: e.isTrusted }); });
                lb.appendChild(li);
              });
              const open = lb.children.length > 0; lb.style.display = open ? 'block' : 'none'; c.setAttribute('aria-expanded', String(open));
            });
            </script>
            """),

        ["date"] = Page("Date", """
            <h1>Delivery</h1><label>Delivery date <input type="date" id="d"></label>
            <script>const d = document.getElementById('d'); for (const k of ['input', 'change']) d.addEventListener(k, () => ev('value', { id: 'date', v: d.value }));</script>
            """),

        ["contenteditable"] = Page("Editor", """
            <h1>Compose</h1><div id="m" contenteditable="true" role="textbox" aria-label="Message" aria-multiline="true" style="min-height:80px;border:1px solid #999;padding:6px"></div>
            <script>const m = document.getElementById('m'); m.addEventListener('input', () => ev('value', { id: 'message', v: m.innerText.trim() }));</script>
            """),

        ["checkbox-radio"] = Page("Options", """
            <h1>Order options</h1>
            <label><input type="checkbox" id="terms"> I accept the terms</label>
            <fieldset><legend>Shipping</legend><label><input type="radio" name="ship" value="standard"> Standard</label><label><input type="radio" name="ship" value="express" id="express"> Express</label></fieldset>
            <script>
            document.getElementById('terms').addEventListener('change', e => ev('value', { id: 'terms', v: e.target.checked }));
            document.querySelectorAll('[name=ship]').forEach(r => r.addEventListener('change', () => ev('value', { id: 'ship', v: r.value })));
            </script>
            """),

        ["drag-html5"] = Page("Board", """
            <h1>Board</h1>
            <div id="card" draggable="true" role="button" aria-label="Task A" style="width:140px;padding:10px;background:#ffd;border:1px solid #aa8;cursor:grab">Task A</div>
            <div id="done" role="region" aria-label="Done" style="margin-top:60px;width:300px;height:140px;border:2px dashed #888">Done</div>
            <script>
            const card = document.getElementById('card'), done = document.getElementById('done');
            card.addEventListener('dragstart', e => e.dataTransfer.setData('text/plain', 'task-a'));
            done.addEventListener('dragover', e => e.preventDefault());
            done.addEventListener('drop', e => { e.preventDefault(); ev('drop', { id: e.dataTransfer.getData('text/plain'), trusted: e.isTrusted }); done.appendChild(card); });
            </script>
            """),

        ["drag-pointer"] = Page("Slider puzzle", """
            <h1>Reorder</h1>
            <div id="h" role="button" aria-label="Handle" style="position:absolute;left:40px;top:120px;width:60px;height:40px;background:#9cf;touch-action:none">Handle</div>
            <div id="z" role="region" aria-label="Target zone" style="position:absolute;left:400px;top:100px;width:200px;height:120px;border:2px dashed #888">Target zone</div>
            <script>
            const h = document.getElementById('h'), z = document.getElementById('z'); let dragging = false, moves = 0;
            h.addEventListener('pointerdown', e => { dragging = true; moves = 0; h.setPointerCapture(e.pointerId); });
            h.addEventListener('pointermove', e => { if (!dragging) return; moves++; h.style.left = (e.pageX - 30) + 'px'; h.style.top = (e.pageY - 20) + 'px'; });
            h.addEventListener('pointerup', e => {
              if (!dragging) return; dragging = false;
              const r = z.getBoundingClientRect();
              const inside = e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom;
              ev('pointer-drop', { inside: inside, moves: moves, trusted: e.isTrusted });
            });
            </script>
            """),

        ["hover-menu"] = Page("Menu", """
            <h1>Shop</h1>
            <div role="menubar" aria-label="Main"><div id="m" style="display:inline-block;position:relative"><button id="products" aria-haspopup="true">Products</button>
              <div id="sub" role="menu" aria-label="Products" style="display:none;position:absolute;background:#fff;border:1px solid #999"><button role="menuitem" data-track="laptops">Laptops</button><button role="menuitem" data-track="phones">Phones</button></div></div></div>
            <script>
            const m = document.getElementById('m'), sub = document.getElementById('sub');
            m.addEventListener('mouseenter', () => sub.style.display = 'block');
            m.addEventListener('mouseleave', () => sub.style.display = 'none');
            </script>
            """),

        ["hover-tooltip"] = Page("Tooltip", """
            <h1>Product</h1><button id="i" aria-describedby="tip">Shipping info</button><div id="tip" role="tooltip" style="display:none;border:1px solid #999;padding:4px"></div>
            <script>
            const i = document.getElementById('i'), tip = document.getElementById('tip');
            i.addEventListener('mouseenter', () => { tip.textContent = 'Ships from warehouse {{N:tip}}'; tip.style.display = 'block'; });
            i.addEventListener('mouseleave', () => { tip.style.display = 'none'; tip.textContent = ''; });
            </script>
            """),

        ["keyboard-shortcut"] = Page("Palette", """
            <h1>Editor</h1><p>Press Ctrl+K for the command palette.</p>
            <div id="pal" role="dialog" aria-label="Command palette" style="display:none"><label>Command <input id="cmd"></label></div>
            <script>
            const pal = document.getElementById('pal'), cmd = document.getElementById('cmd');
            document.addEventListener('keydown', e => {
              if (e.ctrlKey && e.key.toLowerCase() === 'k') { e.preventDefault(); pal.style.display = 'block'; cmd.focus(); ev('palette', { trusted: e.isTrusted }); }
            });
            cmd.addEventListener('keydown', e => { if (e.key === 'Enter') ev('value', { id: 'command', v: cmd.value, trusted: e.isTrusted }); });
            </script>
            """),

        ["otp"] = Page("Verification", """
            <h1>Enter the code</h1><div id="boxes"></div>
            <script>
            const boxes = document.getElementById('boxes');
            for (let i = 1; i <= 6; i++) { const b = document.createElement('input'); b.maxLength = 1; b.size = 1; b.setAttribute('aria-label', 'Digit ' + i); boxes.appendChild(b); }
            const all = [...boxes.querySelectorAll('input')];
            all.forEach((b, i) => b.addEventListener('input', () => { if (b.value && i < 5) all[i + 1].focus(); ev('value', { id: 'otp', v: all.map(x => x.value).join('') }); }));
            </script>
            """),

        ["form-long"] = Page("Account", """
            <h1>Create account</h1><form id="f" onsubmit="return false">
            <label>Full name <input name="name"></label>
            <label>Email <input name="email" type="email"></label>
            <label>Phone <input name="phone" type="tel"></label>
            <label>Plan <select name="plan"><option value="">Choose…</option><option value="free">Free</option><option value="pro">Pro</option></select></label>
            <label>Birth date <input name="birth" type="date"></label>
            <label>About you <textarea name="about"></textarea></label>
            <label><input type="checkbox" name="news"> Send me news</label>
            <label><input type="radio" name="contact" value="mail"> By mail</label><label><input type="radio" name="contact" value="phone"> By phone</label>
            </form>
            <script>
            const f = document.getElementById('f');
            function report() { const d = new FormData(f); ev('form', { v: { name: d.get('name'), email: d.get('email'), phone: d.get('phone'), plan: d.get('plan'), birth: d.get('birth'), about: d.get('about'), news: d.get('news') === 'on', contact: d.get('contact') } }); }
            f.addEventListener('input', report); f.addEventListener('change', report);
            </script>
            """),

        ["network-body"] = Page("Data", """
            <h1>Orders</h1><button id="r">Refresh data</button><p id="s"></p>
            <script>document.getElementById('r').addEventListener('click', async () => {
              const d = await (await fetch('/api/data?t={{T}}')).json(); document.getElementById('s').textContent = 'Loaded ' + d.items.length + ' items'; });</script>
            """),

        ["console"] = Page("Diagnostics", """
            <h1>Diagnostics</h1><button id="c">Run check</button>
            <script>document.getElementById('c').addEventListener('click', () => console.error('Check failed with code {{N:console}}'));</script>
            """),

        ["read-article"] = Page("Quarterly article", "<article><h1>Quarterly review</h1>" + Lorem(30, 17, "The audit reference for this quarter is {{N:article}}.") + "</article>"),

        ["pdf"] = Page("Invoice", "<h1>Invoice 2026-118</h1>" + Lorem(4, 1, "Total due: 1,240.00 EUR")),

        ["screenshot"] = Page("Chart", """<h1>Sales</h1><div role="img" aria-label="Sales chart" id="chart" style="width:320px;height:200px;background:linear-gradient(90deg,#4a8 40%,#c63 40%)"></div>"""),

        ["screenshot-changed"] = Page("Chart", """
            <h1>Sales</h1><button id="b">Show 2026</button>
            <div role="img" aria-label="Sales chart" id="chart" style="width:320px;height:200px;background:linear-gradient(90deg,#c63 60%,#4a8 60%)"></div>
            <script>
            const b = document.getElementById('b'); track(b, 'show');
            b.addEventListener('click', () => { document.getElementById('chart').style.background = 'linear-gradient(90deg,#1450c8 60%,#4a8 60%)'; });
            </script>
            """),

        ["delayed-enable"] = Page("Report", """
            <h1>Report</h1><button id="g" disabled>Generate</button>
            <script>const g = document.getElementById('g'); track(g, 'generate'); setTimeout(() => g.disabled = false, 1200);</script>
            """),

        ["rerender"] = Page("Team", """
            <h1>Team</h1><div id="list"></div>
            <script>
            const people = ['Alice', 'Bob', 'Chloe'];
            function render() {
              const l = document.getElementById('list'); l.innerHTML = '';
              people.forEach(p => { const b = document.createElement('button'); b.textContent = 'Edit ' + p; b.addEventListener('click', e => ev('click', { id: 'edit-' + p, trusted: e.isTrusted })); l.appendChild(b); });
            }
            render(); setInterval(render, 250);
            </script>
            """),

        ["animation-appear"] = Page("Wizard", """
            <h1>Step 1 of 2</h1><div id="slot"></div>
            <script>
            // The next button appears at the end of a 20-frame animation driven by requestAnimationFrame, as animation
            // libraries do: a tab that never renders frames never shows it.
            let frame = 0;
            function step() { frame++; if (frame < 20) { requestAnimationFrame(step); return; }
              const b = document.createElement('button'); b.textContent = 'Next step'; track(b, 'next'); document.getElementById('slot').appendChild(b); }
            requestAnimationFrame(step);
            </script>
            """),

        ["copy-source"] = Page("Code", """<h1>Your code</h1><p>Transfer code: <b>{{N:copy}}</b></p>"""),
        ["copy-target"] = Page("Notes", """
            <h1>Notes</h1><label>Transfer code <input id="n"></label>
            <script>const n = document.getElementById('n'); n.addEventListener('input', () => ev('value', { id: 'code', v: n.value }));</script>
            """),

        ["textarea-replace"] = Page("Profile", """
            <h1>Profile</h1><label>Bio <textarea id="b">Old biography that must go</textarea></label>
            <script>const b = document.getElementById('b'); b.addEventListener('input', () => ev('value', { id: 'bio', v: b.value }));</script>
            """),

        ["placeholder"] = Page("Store", """
            <h1>Store</h1><input id="q" placeholder="Search products">
            <script>const q = document.getElementById('q'); q.addEventListener('keydown', e => { if (e.key === 'Enter') ev('value', { id: 'search', v: q.value, trusted: e.isTrusted }); });</script>
            """),

        ["context-menu"] = Page("Files", """
            <h1>Files</h1><div id="file" role="button" aria-label="File.txt" tabindex="0" style="display:inline-block;padding:10px;border:1px solid #999">File.txt</div>
            <div id="menu" role="menu" aria-label="File actions" style="display:none;position:absolute;background:#fff;border:1px solid #999"><button role="menuitem" data-track="rename">Rename</button><button role="menuitem" data-track="delete">Remove</button></div>
            <script>
            const file = document.getElementById('file'), menu = document.getElementById('menu');
            file.addEventListener('contextmenu', e => { e.preventDefault(); menu.style.left = e.pageX + 'px'; menu.style.top = e.pageY + 'px'; menu.style.display = 'block'; ev('contextmenu', { trusted: e.isTrusted }); });
            </script>
            """),

        ["double-click"] = Page("Sheet", """
            <h1>Budget</h1><table role="grid" aria-label="Budget" border="1"><tr role="row"><td role="gridcell" aria-label="Cell B2" id="cell" style="width:160px;height:28px">120</td></tr></table>
            <script>
            const cell = document.getElementById('cell');
            cell.addEventListener('dblclick', e => {
              ev('dblclick', { trusted: e.isTrusted });
              cell.innerHTML = '<input aria-label="Cell editor" value="120">';
              const i = cell.querySelector('input'); i.focus(); i.select();
              i.addEventListener('input', () => ev('value', { id: 'cell', v: i.value }));
            });
            </script>
            """),
    };
}
