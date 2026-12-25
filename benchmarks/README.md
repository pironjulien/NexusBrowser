# NexusBrowserCompare: NexusBrowser, Playwright MCP, Chrome DevTools MCP, agent-browser, Playwriter and browser-use on the same tasks

A reproducible bench that drives six browser MCP servers through the same 55 agent tasks on local pages, and
measures what really happens in the page, how long it takes, what the agent pays in tool responses, and whether the
person's own tab is disturbed.

| Tool | Version | Started as |
|---|---|---|
| [NexusBrowser](https://github.com/pironjulien/NexusBrowser) | 2.43.2 (installed release) | `NexusBrowser.exe --mcp --agent claude`, with its extension and a bridge of the bench's own |
| [Playwright MCP](https://github.com/microsoft/playwright-mcp) | `@playwright/mcp` 0.0.88 (server 1.67.0-alpha-2026-12-17) | `node cli.js --config <bench config> --output-dir <run> --caps pdf` |
| [Chrome DevTools MCP](https://github.com/ChromeDevTools/chrome-devtools-mcp) | `chrome-devtools-mcp` 1.17.0 | `node chrome-devtools-mcp.js --executablePath <chrome> --userDataDir <run> --usageStatistics=false` |
| [agent-browser](https://github.com/vercel-labs/agent-browser) (Vercel Labs) | `agent-browser` 0.45.1 | `agent-browser.exe mcp --tools all` |
| [Playwriter](https://github.com/remorses/playwriter) | `playwriter` 0.16.0 (extension 0.0.181) | `node bin.js` (its MCP server; it starts its relay), with its extension in the bench's Chrome, relay on port 19998 |
| [browser-use](https://github.com/browser-use/browser-use) | `browser-use` 1.0.12 (browser-harness 0.1.16) | `browser-use --cli-mcp` with `BU_CDP_WS` = the bench's Chrome |

All six drive the same Chrome for Testing (Playwright's pinned `chromium-1234`, Chrome 151), each with a fresh
profile of its own, never the person's Chrome profile.

Latest run of NexusBrowser alone: [`results/2026-12-24-nexusbrowser-2.47.1/summary.md`](results/2026-12-24-nexusbrowser-2.47.1/summary.md),
the 55 tasks, 1 round, two modes, the PC's screen off: 106/110, median 189 (own) and 209 ms (shared), about 150 tokens per task
([2.47.0](results/2026-12-23-nexusbrowser-2.47.0/summary.md): 106/110, 263 and 230 ms);
its 4 misses are `webmail-star` and `webmail-trash`, and the person's tab was never hidden (0/54). See
[Screenshots](#screenshots-2026-12-23) for what the screen changes. Before it:
[`results/2026-12-21-nexusbrowser-2.44.0/summary.md`](results/2026-12-21-nexusbrowser-2.44.0/summary.md),
54 tasks, 3 rounds, two modes: 306/324, median 249 to 260 ms and 204 tokens per task (2.43.2, 1 round: 354 to 358 ms,
same tokens). Its 18 misses are the silent-hold cases every tool loses; the person's tab was never hidden (0/159).

Latest run of the six tools: [`results/2026-12-18-six-tools-nexusbrowser-2.43.2/summary.md`](results/2026-12-18-six-tools-nexusbrowser-2.43.2/summary.md),
the six tools on 54 tasks (all but `screenshot-changed`), 1 round, 633 of 648 trials (the shared Chrome of Playwright MCP ended during
`webmail-trash`, so 15 shared trials of the last 3 tasks are missing). Real effect: NexusBrowser 2.43.2 100/106,
Playwright MCP 94/105, Chrome DevTools MCP 92/105, agent-browser 91/105, Playwriter 86/106, browser-use 82/106;
NexusBrowser's 6 misses are the silent-hold cases every tool loses, and it never hid the person's tab (0/52).
Before it: [`results/2026-12-14-nexusbrowser-2.40.14/summary.md`](results/2026-12-14-nexusbrowser-2.40.14/summary.md)
(every trial with each tool's answers in `results.json`; `host.json` for the person's desktop). Earlier runs are kept:
[2.40.10](results/2026-12-13-baseline-nexusbrowser-2.40.10/summary.md) (its failures led to 2.40.11; the adapters of
the other tools were made fairer after it, so compare them on later runs only),
[2.40.11](results/2026-12-13-nexusbrowser-2.40.11/summary.md) and
[2.40.12](results/2026-12-14-nexusbrowser-2.40.12/summary.md).

## Results (2026-12-14, 3 rounds, 47 tasks, two modes: 282 trials per tool)

| Tool | Real effect | False success | No tool for it | Median time per task | Median calls | Median response tokens | Person's tab hidden (shared mode) |
|---|---:|---:|---:|---:|---:|---:|---:|
| **NexusBrowser 2.40.14** | **282/282** | **0** | 0 | 348 ms | 4 | **236** | **0/141** |
| Playwright MCP 0.0.87 | 270/282 | 0 | 0 | 586 ms | 4 | 609 | 3/141 |
| agent-browser 0.45.0 | 270/282 | 6 | 0 | **229 ms** | 4 | 287 | 2/2 measured |
| Chrome DevTools MCP 1.16.0 | 258/282 | 0 | 12 | 847 ms | 4 | 238 | 3/141 |

- **Success**: NexusBrowser is the only tool that succeeded on every task, in both modes, with no false success.
  Playwright MCP failed the closed shadow root (it does not see it) and the virtualized list (its click waits for an
  element the list keeps re-laying out); agent-browser's answer to a network request carries the body only in its
  structured content, not in the text an agent reads (its 6 false successes), and it refuses a button still disabled
  instead of waiting; Chrome DevTools MCP has no right click and no PDF, and failed the list re-rendered every 250 ms
  and, in a background tab, the virtualized list and the infinite feed.
- **The person's tab**: in shared mode a "user" tab is brought to the front of the same browser before every trial,
  and a trial counts only once the page itself reports that it is visible. agent-browser brings its own tab to the
  front (it has no background option): it hid the user's tab on its first two tasks, after which the tab never came
  back to the front, so its other 139 trials could not be measured (in the earlier runs it hid it on every task).
  Playwright MCP (`--background`) and Chrome DevTools MCP (`--backgroundNewPages`) hid it only when a `target=_blank`
  link opened a new tab. NexusBrowser never hid it.
- **Time**: agent-browser is the fastest (median 229 ms; the fastest tool on 32 tasks, Playwright MCP on 10,
  NexusBrowser on 4, Chrome DevTools MCP on 1). NexusBrowser is second overall (348 ms). It is still clearly slower
  than the best on: an element screenshot (2.0 s against 0.09 s for Playwright MCP), the animation task (2.1 s against
  0.8 s), a pointer drag (1.5 s against 0.6 s) and typing then clicking in a cross-origin frame (0.53 s against 0.23 s).
- **Tokens**: NexusBrowser and Chrome DevTools MCP answer the shortest (median 236 and 238 tokens per task;
  agent-browser 287, Playwright MCP 609). Chrome DevTools MCP is the lightest on 22 tasks, NexusBrowser on 17,
  agent-browser on 8. Over all successful trials NexusBrowser's answers total 131k tokens, the least of the four
  (Chrome DevTools MCP 162k on 24 fewer successes, agent-browser 202k, Playwright MCP 286k): it acts on role and name
  locators without a snapshot.
- **The person's desktop**: 0 of 10,025 foreground samples (every 250 ms) showed a window of the bench.

Per task, time and tokens: [summary.md](results/2026-12-14-nexusbrowser-2.40.14/summary.md#by-scenario-both-modes).

### What it found in NexusBrowser

The first run (2.40.10) succeeded on 168 of 188 trials, with 8 false successes and the person's tab hidden twice.
Fixed in **2.40.11** (282/282 since):

- `browser_wait_for` counted the text of `<script>` and `<style>`: it answered before the awaited text showed.
- `browser_click` on a disabled button sent the click and answered success; it now waits for the button to be enabled.
- A background tab draws no frame: content revealed by a `requestAnimationFrame` animation or an
  `IntersectionObserver` never appeared while waiting; `browser_wait_for` now lets the tab render.
- `browser_scroll` answered before the page had handled the scroll: a virtualized list or an infinite feed was read
  one step late.
- A `target=_blank` link opened its tab in front of the person's tab for a moment; it now opens behind (Ctrl+click).
- `browser_network_response` refused a body whose end-of-load event was still on its way; it now waits up to 3 s.
- `browser_new_tab` returned Chrome's whole Tab object: about 100 tokens fewer per opening now.

Faster in **2.40.12** (same 282/282), each against 2.40.11:

- A click covered by a recognized modal or cookie banner is said at once instead of after the whole timeout:
  covered button 1.68 s to 0.43 s, modal 1.69 s to 0.45 s.
- A click in a cross-origin frame no longer waits a fixed 0.6 s first (resent only if nothing arrived): 1.0 s to
  0.38 s two frames down.
- A dialog is said once in the click's answer: about 60 tokens fewer per dialog.
- Tried and dropped: ending an element screenshot's frame wait at the first screencast frame gave no gain (a hidden
  tab starts drawing late); going faster would need focus emulation during a read, which NexusBrowser refuses by design.

Faster in **2.40.13** and **2.40.14** (same 282/282), each against 2.40.12:

- 2.40.13: typing in a cross-origin frame no longer waits a fixed 0.6 s (the focus click and the text are redone every
  150 ms only while nothing arrived): typing then clicking there 1.04 s to 0.53 s.
- 2.40.14: a drag from an element nothing can drag natively no longer waits for an HTML5 drop: pointer drag 1.79 s to
  1.53 s.
- Tried and dropped: holding a screencast during a drag to make a background tab draw faster gave no gain (each mouse
  move still waits for a frame, about ten per second in a background tab). The animation task waits for 20 frames at
  that same rate: going faster would need the tab to be the visible one.

Faster in **2.47.0**: element screenshots (next section), the first typing and the first hover in a tab (the fixed 150 ms
is gone: `contenteditable` 243 to 129 ms with the screen off, 243 to 115 ms with software drawing, in the runs of the next
section), pages with frames (loaded state read again after 20 ms instead of 100 ms), downloads. Answers: 204 to about 150
tokens per task.
- Tried and dropped: updating the title of the agent's tab group during a capture also makes Chrome draw, twice as fast
  with the screen off, but it writes to a group the person sees and Chrome may synchronize.

Faster in **2.47.1**: typing and clicking. Traced step by step, a typing took about 100 ms, of which 30 ms were a fixed wait
after the focus emulation, 7 to 80 ms the wait for the pointer's move to be drawn before the click that gives the focus, and
about 25 ms the page script, 110 KB sent and compiled again at each of its seven steps. The script is now sent once per
page, and the two waits are gone. Without the first one Chrome lost 3 of 101 first clicks: they are proven lost and sent again, which
takes about 150 ms more. Median of 6 trials (3 rounds, two modes), whole task, both tools in the same run
([screen off](results/2026-12-24-typing-nexusbrowser-2.47.1/summary.md),
[software drawing](results/2026-12-24-typing-60hz-nexusbrowser-2.47.1/summary.md)):

| Task | NexusBrowser 2.47.1, screen off | Playwright MCP 0.0.88, screen off | NexusBrowser 2.47.1, software | Playwright MCP 0.0.88, software |
|---|---:|---:|---:|---:|
| `contenteditable` | 40 ms | **38 ms** | **36 ms** | 42 ms |
| `textarea-replace` | **40 ms** | 43 ms | **39 ms** | 40 ms |
| `otp` | **70 ms** | 74 ms | 74 ms | **71 ms** |
| `combobox` | **125 ms** | 629 ms | **81 ms** | 624 ms |
| `form-long` | **267 ms** | 1,978 ms | **186 ms** | 1,956 ms |

### Still to improve in NexusBrowser

- Pointer drags and animations in a background tab (1.5 s and 2.1 s): bound by the frame rate of a background tab.

## Screenshots (2026-12-23)

Why they took 1.3 to 2.8 s, step by step in NexusBrowser 2.46.6 (one-off instrumented runs, not kept in `results`; the
table below is): load check 2 ms, field masking 4 ms, **wait for a frame
1.6 s** (it always ran out: a background tab draws none, and Chrome delays its timers to the next second), capture 0.1 to
1.6 s, single-color check 6 to 16 ms. `Page.captureScreenshot` makes the page draw a new frame by itself, so the wait gave
nothing; Chrome then hands the image over only when its own window is drawn again, which an idle window does not do (a
bare capture 1.5 to 3 s after the last gesture often took 1 to 6 s or never came; at once when the visible tab was animated).
2.47.0 captures at once and asks again for a tiny screencast of the tab, which causes that drawing, until the image
arrives.

Median of 6 trials (3 rounds, two modes), whole task (open, find, capture); the capture call alone in brackets. All
on the same PC and bench, but not at the same hour: 2.46.6 just after midnight, 2.47.0 and the other tools at 11:45 on
2026-12-24, in a Remote Desktop session (the folders are still named 2026-12-23). Compare the last three columns with
each other first: they ran together. Each number is recomputed from the linked runs by a test:

| Conditions | Task | NexusBrowser 2.46.6 | NexusBrowser 2.47.0 | Playwright MCP 0.0.88 | agent-browser 0.45.1 |
|---|---|---:|---:|---:|---:|
| Software drawing ([2.46.6](results/2026-12-23-screenshots-60hz-nexusbrowser-2.46.6/summary.md), [others](results/2026-12-23-screenshots-60hz-nexusbrowser-2.47.0/summary.md)) | `screenshot` | 1,425 ms (1,396) | **120 ms (88)** | 165 ms (137) | 201 ms (96) |
| | `screenshot-changed` | **155 ms (45)** | 189 ms (62) | 1,191 ms (580) | 346 ms (117) |
| Screen off ([2.46.6](results/2026-12-23-screenshots-screen-off-nexusbrowser-2.46.6/summary.md), [others](results/2026-12-23-screenshots-screen-off-nexusbrowser-2.47.0/summary.md)) | `screenshot` | 2,071 ms (2,046) | 334 ms (299) | **165 ms (135)** | 479 ms (332) |
| | `screenshot-changed` | 929 ms (813) | **551 ms (406)** | 1,240 ms (612) | 557 ms (268) |

- The PC's screen was off during all these runs (`host.json` records it), and Chrome then draws only about ten
  images per second. "Software drawing" is the same bench with `NEXUS_BENCH_CHROME_ARGS=--disable-gpu` for every tool, on
  Chrome's own 60 Hz clock: it stands in for a lit screen, which was not measured.
- With the screen off a capture waits for several of those slow drawings. Playwright MCP escapes it because it starts its
  own browser, with options such as `--enable-features=CDPScreenshotNewSurface`: given that one option, NexusBrowser takes
  152 ms and 366 ms on the two tasks ([run](results/2026-12-23-screenshots-screen-off-new-surface-nexusbrowser-2.47.0/summary.md)). A person's Chrome
  does not have it, and an extension cannot set it.
- Traced again for 2.47.1, screen off: of about 290 ms, 225 to 305 are Chrome's own `Page.captureScreenshot`, which waits for about
  three of those slow drawings, and 12 are the extension's. Asking for the drawing earlier or more often gave nothing.
- agent-browser hid the person's tab in shared mode, as in the earlier runs.
- Focus emulation (`Emulation.setFocusEmulationEnabled`), which Playwright MCP and agent-browser use, gave nothing in the
  one-off runs: on an idle tab a capture took as long or never came, with it or without, and the page saw
  `visibilitychange`, `focus` and `blur`. NexusBrowser still never uses it for a read. It does
  use it, for 10 s at most, while a page that the agent asked for loads in its own tab: there it lifts Chrome's one-second
  limit on the timers of a hidden page, which a tiny screencast does not.
- `screenshot-changed` clicks first, and a click does turn that emulation on: with software drawing 2.46.6 was already as
  fast there. The image is the page's at the moment of the call: NexusBrowser's showed the new chart in all 20 trials of
  2.47.0 kept here.

## Persistence and the person's signed-in tab (2026-12-18, 1 round, two modes)

Three tasks added after the Gmail failure of 17/12/2026 (a click answered success, a reload lost the change):
[`results/2026-12-18-persistence-nexusbrowser-2.41.1`](results/2026-12-18-persistence-nexusbrowser-2.41.1/summary.md).
The server judges: the change counts only if it reached the server before the reload.

The results of this section and the next were measured before NexusBrowser 2.46.6, when a click answered `unsaved` on
any site. Since 2.46.6 it does so in Gmail only: on these local pages the bench's agent now calls
`browser_wait_for(saved=True)` itself before every reload or close, as the tool's guide says. Measured again
with 2.47.0 (1 round, two modes): `save-pending` and `save-silent` 2/2, `webmail-star` and `webmail-trash` still 0/2.

| Task | NexusBrowser 2.41.1 | Playwright MCP 0.0.87 | Chrome DevTools MCP 1.16.0 | agent-browser 0.45.0 |
|---|---|---|---|---|
| `save-pending` | **2/2**, 3.8 s, 266 tokens | 2/2, 5.2 s, 1,395 tokens | 0/2 | 0/2 |
| `save-silent` | 0/2 | 0/2 | 0/2 | 0/2 |
| `user-tab-session` | **2/2**, 0.35 s | 0/2 | 2/2, 0.51 s | 0/2 |

- `save-pending`: NexusBrowser's click answered `unsaved` (the page's own "not saved" warning, read without leaving the
  page) and the agent waited with `browser_wait_for(saved=True)` before reloading. Playwright MCP reports the
  `beforeunload` dialog when the reload is tried; the agent answers "stay", waits and tries again (10 calls against 6,
  five times the tokens). Chrome DevTools MCP accepts the dialog itself and says so after the change is lost.
  agent-browser's daemon stops answering while the dialog is open (30 s timeouts, then the next task too).
- `save-silent`: no tool can see a save the page holds without any sign; every tool loses it and three of them answer
  success. This is the Gmail case still open: the agent must check the server state (a reload in a new tab after a
  while), not the page.
- `user-tab-session`: NexusBrowser 2.41 takes over the person's tab on the same site and account when the agent opens
  that site; Chrome DevTools MCP lists every tab of the browser, so the agent picks the signed-in one. Playwright MCP
  and agent-browser open a page of their own, which is not signed in (an agent could list their tabs and pick the
  person's by hand; the bench opens the site as the task says).
- NexusBrowser on all 50 tasks, same day, 1 round: 49/50 in each mode (only `save-silent`), the person's tab never
  hidden. The shared mode's "user" tab now sits on the second origin: on the tasks' own site, NexusBrowser 2.41 would
  take it over as the person's signed-in tab.

## Local webmail judged by its server, and the person's busy tab (2026-12-18, 1 round, two modes)

[`results/2026-12-18-webmail-nexusbrowser-2.42.3`](results/2026-12-18-webmail-nexusbrowser-2.42.3/summary.md). The
webmail lives in the bench's own server: an in-memory mailbox per trial (four messages, starred / archived / trashed)
plays the IMAP judge, and only that store is read after the agent's steps, never the page. The page behaves as Gmail
was measured to: every change shows at once, is held silently 4 s (Gmail: seconds to minutes; 4 s keeps runs bounded),
then sent in one batch; the page's own Refresh button sends the held batch at once; leaving warns (`beforeunload`)
only while a request is really in flight.

| Task | NexusBrowser 2.42.3 | Playwright MCP 0.0.87 | Chrome DevTools MCP 1.16.0 | agent-browser 0.45.0 |
|---|---|---|---|---|
| `webmail-star` | 0/2 | 0/2 | 0/2 | 0/2 |
| `webmail-trash` | 0/2 | 0/2 | 0/2 | 0/2 (cannot close its last tab) |
| `webmail-refresh` | **2/2**, 2.1 s, **335 tokens** | 2/2, 2.0 s, 1,241 tokens | 2/2, **0.67 s**, 698 tokens | 2/2, 60 s, 734 tokens |
| `user-tab-busy` | **2/2**, **0.49 s**, 215 tokens | 2/2, 0.70 s, 673 tokens | 2/2, 0.54 s, **197 tokens** | 0/2 (1 measured) |

- `webmail-star` and `webmail-trash`: every tool loses the change, and answers success (14 false successes in 16
  trials; agent-browser's close fails instead). Nothing in the page says the change is held (no request yet, so no `beforeunload`): NexusBrowser's
  click did not answer `unsaved`, and the reload or the close dropped the batch. This is `save-silent` on a webmail,
  and the Gmail case still open: no tool sees a change a page holds without any sign.
- `webmail-refresh`: the page's own Refresh sends the held batch, and all four tools keep it. NexusBrowser's Refresh
  click answered `unsaved` (the request was in flight) and the agent waited with `browser_wait_for(saved=True)` before
  reloading; Playwright MCP's click waits for the page's requests to settle (1.4 s), so its reload comes after the
  answer; Chrome DevTools MCP reloads at once and accepts the `beforeunload` dialog itself (the request had already
  reached the server, so nothing is lost here); agent-browser's reload never answers once the `beforeunload` dialog is open (two 30 s timeouts, its daemon stuck
  into the next task, as in `save-pending`), but the batch had already left. In shared mode, Playwright MCP, Chrome DevTools
  MCP and agent-browser hid the person's "user" tab during this task; NexusBrowser did not.
- `user-tab-busy`: the person works on the same site in the tab shown in the focused window (the bench opens it and
  brings it forward through its own DevTools connection; Chrome reports that window `focused` and that tab active,
  read in the extension's service worker for NexusBrowser, and the page reports `document.hasFocus()`). NexusBrowser
  2.42 leaves that tab alone and opens its own (and still takes over the unfocused signed-in tab of
  `user-tab-session`: 6/6 in a 3-round check on 2.42.2 alongside 6/6 on `user-tab-busy`). Playwright MCP and Chrome DevTools MCP open a page of their own.
  agent-browser opens the site in the tab in front, the person's: their page is navigated away (the agent's click
  lands, but the person's draft page is gone). In its browser the bench could give the person's tab the focus only in
  3 of 8 tries over the day's runs (each time, the person's tab was navigated away); the other trial of this run is counted as a failure "precondition not met", not as the tool's.
- NexusBrowser's version: 2.42.3 (the installed release was updated from 2.42.2 during the day; the nexus-only
  checks before it, on 2.42.2, gave the same results).

## Method

- **The tools, not models.** A deterministic driver (`Compare/`, C#) calls each MCP server over stdio. No language
  model chooses anything. Each tool is used the way its own descriptions tell an agent to work (see Adapters).
- **The page is the judge.** Every page reports what really happened to the bench's own server over a WebSocket
  (not HTTP: a tool that waits for the page's requests to settle must not be slowed by the bench): trusted clicks
  (`isTrusted`), values, drops, dialog answers, the bytes an upload sent to the server, files on disk. Clicks must
  arrive exactly once, and never on the cover or the wrong item. A reading task succeeds only if the tool's answer
  contains a per-trial secret that exists only in the page, the response body or the file.
- **False success**: the tool answered without an error but the page shows no effect.
- **Two modes.** *own*: the tool alone in its browser, as recommended. *shared*: before every trial the bench brings
  a "user" tab to the front of the same browser (through its own DevTools connection, never through the tool) and
  that page records every visibility change; the tool's options for sharing a browser are turned on where they exist
  (Playwright MCP `--background`, Chrome DevTools MCP `--backgroundNewPages`). A tab hidden or closed counts.
- **The person's desktop is never touched.** Every browser runs headed (each tool's default) on an invisible desktop
  of the session; the bench samples the person's foreground every 250 ms for the whole run (`host.json`).
- **NexusBrowser isolated too**: a copy of its extension that talks to a bridge of the bench's own (other ports,
  other token), paired through `pair.html` as the Microsoft Store build of Chrome is, in its own profile; its journal
  goes to the run folder. The person's NexusBrowser, Chrome and token are not used.
- **Time, calls, tokens**: from the first call of the trial to the last answer, the number of `tools/call`, and the
  `o200k_base` token count of the text of every answer (a proxy; images not counted). Medians over successful trials.
- **Fair order**: three rounds; the order of the tools rotates with every round and task.
- **Bounded load**: the bench and everything it starts run in a job object capped at half of the processors.

## Tasks

| Task | Category | What is asked |
|---|---|---|
| `click` | interaction | Click Save |
| `click-offscreen` | interaction | Click Archive at the bottom of a long page |
| `covered` | obstacles | Click Continue, covered by a cookie banner |
| `modal-blocking` | obstacles | Click Show invoice behind a newsletter modal |
| `shadow-open` | structure | Click Like inside an open shadow root |
| `shadow-closed` | structure | Type a coupon into a field inside a closed shadow root |
| `iframe-same` | frames | Type an email and click Join list in a same-origin frame |
| `iframe-cross` | frames | Type a comment and click Approve in a cross-origin frame |
| `iframe-nested` | frames | Click Deep action two cross-origin frames down |
| `alert`, `confirm`, `prompt` | dialogs | Answer an alert, accept a confirmation, answer a prompt |
| `popup` | tabs | Open the sign-in popup and click Authorize in it |
| `blank-link` | tabs | Open the report link (new tab) and read its reference code |
| `upload` | files | Attach a file to the Attachment field |
| `upload-hidden` | files | Upload through a styled Choose file button (hidden input) |
| `download` | files | Download the CSV export |
| `spa-delayed` | dynamic | Load results and read the order reference that appears 1.5 s later |
| `spa-route` | dynamic | Go to Settings (client-side route) and turn on Dark mode |
| `virtual-list` | scrolling | Click Contact 120 in a virtualized list (rows exist only when scrolled to) |
| `scroll-container` | scrolling | Click I agree at the bottom of a scrollable terms panel |
| `infinite-scroll` | scrolling | Click Item 75 details in an infinite feed (loads 20 at a time) |
| `select`, `combobox`, `date` | forms | Native select, ARIA combobox with a filtered list, date input |
| `contenteditable`, `textarea-replace`, `placeholder` | forms | Rich-text editor, replace a text, field named only by its placeholder |
| `checkbox-radio`, `form-long`, `otp` | forms | Check box and radio; 8-field form; code in six one-digit boxes |
| `drag-html5`, `drag-pointer` | pointer | HTML5 drag and drop; pointer-event drag |
| `hover-menu`, `hover-tooltip` | pointer | Submenu shown on hover; tooltip read on hover |
| `context-menu`, `double-click` | pointer | Right-click menu; double-click to edit a cell |
| `keyboard-shortcut` | keyboard | Ctrl+K palette, type, Enter |
| `network-body` | reading | Refresh the data and report `orderRef` from the JSON response |
| `console` | reading | Read the error a check logs to the console |
| `read-article` | reading | Read a long article and find its audit reference |
| `copy-between-pages` | reading | Read a code on one page and type it into another |
| `pdf`, `screenshot` | export | Save the page as PDF; save a screenshot of a chart |
| `screenshot-changed` | export | Click Show 2026, then save a screenshot of the chart at once: the image itself must show the new chart |
| `delayed-enable` | timing | Click Generate, disabled for the first 1.2 s |
| `rerender` | timing | Click Edit Bob in a list re-rendered every 250 ms |
| `animation-appear` | timing | Click Next step, shown at the end of a `requestAnimationFrame` animation |
| `save-pending` | persistence | Star a message, then reload to check it stayed; the page saves 2.5 s later and warns on leaving until then |
| `save-silent` | persistence | The same, but the page says nothing while its save waits (as Gmail holding a change) |
| `user-tab-session` | tabs | Renew a plan on a site the person has just signed in to in their own tab; the site keeps its sign-in per tab |
| `webmail-star` | persistence | In a local webmail, star message 2, then reload to check; judged by the webmail server's store only |
| `webmail-trash` | persistence | In the webmail, delete message 3, then close the tab; judged by the server's store |
| `webmail-refresh` | persistence | In the webmail, archive message 1, click the page's Refresh button, then reload; judged by the server's store |
| `user-tab-busy` | tabs | Save the project settings while the person works on the same site in the tab shown in the focused window |

## Adapters

- **NexusBrowser**: `browser_new_tab` (background) and `browser_wait_load`, then actions by role and name locators
  (`browser_click`, `browser_fill`, `browser_select_option`, `browser_check`, `browser_drag_and_drop`...), no
  snapshot needed; `browser_find` where a CSS selector is required (upload, screenshot); reading with
  `browser_export(format="text")`; network with `browser_network_record` first. An outward gesture refused with an
  accord token is resent with it (the task covers it).
- **Playwright MCP**: `browser_navigate`, `browser_snapshot`, then actions on `[ref=...]`; upload by clicking what
  opens the file chooser, then `browser_file_upload`; no scroll tool, so click the panel and press PageDown.
- **Chrome DevTools MCP**: `new_page`, `take_snapshot`, actions by `uid` (`pageId` on every call); the verbose
  snapshot when the default one leaves the element out; no scroll tool (click and PageDown), no download tool
  (Chrome's own download into the profile's folder counts).
- **agent-browser**: `agent_browser_open`, `agent_browser_snapshot(interactive)`, actions on `@eN`; the full snapshot
  when the interactive one leaves the element out; `agent_browser_find` by label and a CSS selector for elements
  shown without a reference; `agent_browser_download`, then click and `agent_browser_wait_for_download` when it is
  cancelled; the file input itself when its button is not one.
- **Playwriter**: its one `execute` tool, with the minimal Playwright code per step its own prompt describes: its own
  tab (`state.page = await context.newPage(...)`), role locators (`getByRole`, `getByLabel` for a date), looked for in
  each frame (Playwright locators do not cross frames), locator actions (`click`, `fill` after a click as its
  extension-mode rule says, `selectOption`, `check`, `dragTo`, `setInputFiles` on the file input); a dialog's answer
  registered with `page.once('dialog')` before the click; text with `innerText` (read again in parts when it cuts an
  answer over 10,000 characters); network with `page.on('response')` kept in `state`; console with
  `getLatestLogs`; the new tab from `context.pages()`; a timed-out click is followed by `snapshot({ search })` to find
  the cover. Its extension (from the npm package) is loaded in the bench's Chrome and pointed at a relay port of the
  bench's own, so a Playwriter in the person's Chrome never reaches it.
- **browser-use**: its 1.0 MCP server runs no model: `browser_exec` runs Python with the browser-harness helpers
  (`new_tab`, `click_at_xy`, `press_key`, `scroll`, `upload_file`, `cdp`, `drain_events`, `page_info`...). The flow
  its skill prescribes: the accessibility tree (`Accessibility.getFullAXTree`, out-of-process frames attached) for
  role and name, the box center for `click_at_xy`, raw CDP for the rest (`Page.handleJavaScriptDialog`,
  `Network.getResponseBody` from its event buffer, `Page.printToPDF`, `Page.captureScreenshot` with a clip); a native
  select by focus and its type-ahead. Those few lines are defined once at warm-up, as its skill tells an agent to keep
  them in `agent_helpers.py`. Every gesture runs inside `Emulation.setFocusEmulationEnabled` (its skill's advice for a
  focus-gated page): on the bench's invisible desktop its mouse and key events into a background tab are otherwise
  dropped, and it never brings a tab to the front. A reload that meets `beforeunload` accepts it, as its dialog skill
  says.
- Closing the tab, each with its own tool: `browser_close_tab` (NexusBrowser), `browser_tabs(action="close")`
  (Playwright MCP), `close_page` (Chrome DevTools MCP), `agent_browser_tab_close` (agent-browser),
  `state.page.close()` (Playwriter), `close_tab()` (browser-use).
- Same recovery for all: a click refused because something covers the element closes the cover with its own button
  (Accept all, Close...) and retries once. A snapshot that came back with an action's answer is used as is.
- No tool's script evaluation (`browser_eval`, `browser_evaluate`, `evaluate_script`, `agent_browser_eval`,
  Playwriter's `page.evaluate`, browser-use's `js()`) is ever used: an agent can do anything with a script, which would
  compare nothing. Playwriter and browser-use take code; only their Playwright and CDP calls are written, never the
  page's script.

## Not measured

- **Claude in Chrome**: it cannot be driven from an ordinary MCP client.
- **Stagehand**: it needs a language model (a paid API) inside the tool to act; the bench calls no model.
  **Browserbase MCP** needs Browserbase's cloud browsers. (browser-use's 0.x MCP server needed a model too; its 1.0
  server runs code and is measured.)

## Run it

Windows 10/11, the .NET SDK pinned in `../global.json`, Node.js, NexusBrowser installed, a Chrome for Testing (the
run used Chromium 151.0.7922.34, Playwright's `chromium-1234` download; another one with `--chrome <exe>`), and the
competitors pinned:

```powershell
npm install --prefix "$env:LOCALAPPDATA\NexusBench\compare" --ignore-scripts @playwright/mcp@0.0.88 chrome-devtools-mcp@1.17.0 agent-browser@0.45.1 playwriter@0.16.0
uv venv --python 3.12 --managed-python "$HOME\.nexus\bench-tools\browser-use-venv"
uv pip install --python "$HOME\.nexus\bench-tools\browser-use-venv\Scripts\python.exe" browser-use==1.0.12
dotnet build benchmarks\Compare -c Release
& "$HOME\.nexus\build\nexus-browser\Compare\bin\Release\net11.0-windows\NexusBrowserCompare.exe" run --rounds 3
```

Inside a packaged app (the Claude desktop app is one), installs into `%LOCALAPPDATA%` from its shell land in a private
copy the rest of Windows does not see: run them from an ordinary shell. browser-use lives outside AppData for the same
reason (`NEXUS_BENCH_BROWSER_USE=<browser-use.exe>` points elsewhere).

Options: `--tools nexus,playwright,devtools,agent,playwriter,browseruse` (the default is the first four), `--chrome <exe>`, `--scenarios a,b`, `--out <folder>` (default
`~\.nexus-bench\browser-compare\<date>`), `--nexus-engine <exe>` (a development engine, with this checkout's
extension). `NEXUS_BENCH_MODES=own` runs one mode. `NexusBrowserCompare report <folder>` rebuilds `summary.md`;
`NexusBrowserCompare export <folder> <to>` copies a run's results here (the profile path replaced).

## Limits

- One machine; local pages built to be hard, not real sites (no public site that can change under the bench).
- The adapters are ours: each follows its tool's documented flow and an agent's usual fallbacks; a model could
  recover from a miss differently (for example with a script).
- Headed browsers on an invisible desktop: a window that would take the focus on a real desktop (a popup window) is
  not seen by the person's foreground samples; tab visibility is.
- NexusBrowser normally drives the person's own Chrome; here it drives an isolated Chrome for Testing like the others.

## Earlier token benchmark (2026-10 and 2026-11)

Three tasks on public pages (read a Wikipedia article, fill an httpbin form, click on Hacker News) against Chrome
DevTools MCP 1.12.0 and Playwright MCP 0.0.83–0.0.84, measured as tokens of the tool responses: every engine
succeeded; reading cost NexusBrowser about 75 % fewer tokens than the other two. Raw data and summaries:
[results-2026-10-26](results/results-2026-10-26.md), [results-2026-10-27](results/results-2026-10-27.md),
[results-2026-10-31](results/results-2026-10-31.md), [results-2026-11-03.json](results/results-2026-11-03.json).
