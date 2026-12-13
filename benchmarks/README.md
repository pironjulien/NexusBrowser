# NexusBrowserCompare: NexusBrowser, Playwright MCP, Chrome DevTools MCP and agent-browser on the same tasks

A reproducible bench that drives four browser MCP servers through the same 47 agent tasks on local pages, and
measures what really happens in the page, how long it takes, what the agent pays in tool responses, and whether the
person's own tab is disturbed.

| Tool | Version | Started as |
|---|---|---|
| [NexusBrowser](https://github.com/pironjulien/NexusBrowser) | 2.40.11 (installed release) | `NexusBrowser.exe --mcp --agent claude`, with its extension and a bridge of the bench's own |
| [Playwright MCP](https://github.com/microsoft/playwright-mcp) | `@playwright/mcp` 0.0.87 (server 1.66.0-alpha-2026-12-10) | `node cli.js --config <bench config> --output-dir <run> --caps pdf` |
| [Chrome DevTools MCP](https://github.com/ChromeDevTools/chrome-devtools-mcp) | `chrome-devtools-mcp` 1.16.0 | `node chrome-devtools-mcp.js --executablePath <chrome> --userDataDir <run> --usageStatistics=false` |
| [agent-browser](https://github.com/vercel-labs/agent-browser) (Vercel Labs) | `agent-browser` 0.45.0 | `agent-browser.exe mcp --tools all` |

All four drive the same Chrome for Testing (Playwright's pinned `chromium-1234`, Chrome 151), each with a fresh
profile of its own, never the person's Chrome profile.

Latest run: [`results/2026-12-13-nexusbrowser-2.40.11/summary.md`](results/2026-12-13-nexusbrowser-2.40.11/summary.md)
(every trial with each tool's answers in `results.json`; `host.json` for the person's desktop). The first run, with
NexusBrowser 2.40.10, is kept in [`results/2026-12-13-baseline-nexusbrowser-2.40.10`](results/2026-12-13-baseline-nexusbrowser-2.40.10/summary.md):
its failures led to 2.40.11 (see below). Between the two runs the adapters of the other tools were also made fairer
(an agent's usual fallbacks, listed under Adapters), so compare the other tools on the latest run only.

## Results (2026-12-13, 3 rounds, 47 tasks, two modes: 282 trials per tool)

| Tool | Real effect | False success | No tool for it | Median time per task | Median calls | Median response tokens | Person's tab hidden (shared mode) |
|---|---:|---:|---:|---:|---:|---:|---:|
| **NexusBrowser 2.40.11** | **282/282** | **0** | 0 | 352 ms | 4 | **237** | **0/141** |
| Playwright MCP 0.0.87 | 270/282 | 0 | 0 | 594 ms | 4 | 609 | 3/141 |
| agent-browser 0.45.0 | 270/282 | 6 | 0 | **233 ms** | 4 | 286 | 141/141 |
| Chrome DevTools MCP 1.16.0 | 257/282 | 1 | 12 | 828 ms | 4 | 238 | 3/141 |

- **Success**: NexusBrowser is the only tool that succeeded on every task, in both modes, with no false success.
  Playwright MCP failed the closed shadow root (it does not see it) and the virtualized list (its click waits for an
  element the list keeps re-laying out); agent-browser's answer to a network request carries the body only in its
  structured content, not in the text an agent reads (its 6 false successes), and it refuses a button still disabled
  instead of waiting; Chrome DevTools MCP has no right click and no PDF, failed the list re-rendered every 250 ms and,
  in a background tab, the virtualized list and the infinite feed, and once reported a click two frames down that
  never arrived.
- **The person's tab**: in shared mode a "user" tab is the visible tab of the same browser before every trial.
  agent-browser brings its own tab to the front on every task (it has no background option). Playwright MCP
  (`--background`) and Chrome DevTools MCP (`--backgroundNewPages`) hid it only when a `target=_blank` link opened a
  new tab. NexusBrowser never hid it.
- **Time**: agent-browser is the fastest (median 233 ms; the fastest tool on 30 tasks, Playwright MCP on 11,
  NexusBrowser on 5). NexusBrowser is second overall (352 ms). It is slower than the best on: a covered button
  (1.7 s against 0.3 s: it waits its 1.2 s timeout for the cover to leave before saying so), an element screenshot (2.2 s against 0.08 s for Playwright MCP: it waits up to
  1 s for a frame that a background tab does not draw), a cross-origin frame (1.1 s: a fixed 0.6 s for the frame's
  process to take the focus emulation), a pointer drag (1.8 s) and the animation task (2.1 s against 0.8 s).
- **Tokens**: NexusBrowser and Chrome DevTools MCP answer the shortest (median 237 and 238 tokens per task;
  agent-browser 286, Playwright MCP 609). Chrome DevTools MCP is the lightest on 22 tasks, NexusBrowser on 17,
  agent-browser on 8. Over all successful trials NexusBrowser's answers total 131k tokens, the least of the four
  (Chrome DevTools MCP 162k on 25 fewer successes, agent-browser 202k, Playwright MCP 286k): it acts on role and name
  locators without a snapshot. Its dialog answers (about 390 tokens) are longer than Chrome DevTools MCP's (213).
- **The person's desktop**: 0 of 8,489 foreground samples (every 250 ms) showed a window of the bench.

Per task, time and tokens: [summary.md](results/2026-12-13-nexusbrowser-2.40.11/summary.md#by-scenario-both-modes).

### What it found in NexusBrowser (fixed in 2.40.11)

The first run (2.40.10) succeeded on 168 of 188 trials, with 8 false successes and the person's tab hidden twice:

- `browser_wait_for` counted the text of `<script>` and `<style>`: it answered before the awaited text showed.
- `browser_click` on a disabled button sent the click and answered success; it now waits for the button to be enabled.
- A background tab draws no frame: content revealed by a `requestAnimationFrame` animation or an
  `IntersectionObserver` never appeared while waiting; `browser_wait_for` now lets the tab render.
- `browser_scroll` answered before the page had handled the scroll: a virtualized list or an infinite feed was read
  one step late.
- A `target=_blank` link opened its tab in front of the person's tab for a moment; it now opens behind (Ctrl+click).
- `browser_network_response` refused a body whose end-of-load event was still on its way; it now waits up to 3 s.
- `browser_new_tab` returned Chrome's whole Tab object: about 100 tokens fewer per opening now.

### Still to improve in NexusBrowser

- Say a covered element at once when its cover is a modal or a banner (it does not leave by itself) instead of
  waiting the whole timeout (1.7 s per covered click).
- Element screenshots of a background tab: wait for a drawn screencast frame instead of a `requestAnimationFrame`
  that never fires there (2.2 s).
- Cross-origin frames: wait for the frame's process to report the focus emulation instead of a fixed 0.6 s.
- Shorter dialog answers (the dialog is repeated in full).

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
| `delayed-enable` | timing | Click Generate, disabled for the first 1.2 s |
| `rerender` | timing | Click Edit Bob in a list re-rendered every 250 ms |
| `animation-appear` | timing | Click Next step, shown at the end of a `requestAnimationFrame` animation |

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
- Same recovery for all: a click refused because something covers the element closes the cover with its own button
  (Accept all, Close...) and retries once. A snapshot that came back with an action's answer is used as is.
- No tool's script evaluation (`browser_eval`, `browser_evaluate`, `evaluate_script`, `agent_browser_eval`) is ever
  used: an agent can do anything with a script, which would compare nothing.

## Not measured

- **Claude in Chrome**: it cannot be driven from an ordinary MCP client.
- **browser-use** and **Stagehand**: they need a language model (a paid API) inside the tool to act; the bench calls
  no model. **Browserbase MCP** needs Browserbase's cloud browsers.

## Run it

Windows 10/11, the .NET SDK pinned in `../global.json`, Node.js, NexusBrowser installed, a Chrome for Testing (the
run used Chromium 151.0.7922.34, Playwright's `chromium-1234` download; another one with `--chrome <exe>`), and the
competitors pinned:

```powershell
npm install --prefix "$env:LOCALAPPDATA\NexusBench\compare" --ignore-scripts @playwright/mcp@0.0.87 chrome-devtools-mcp@1.16.0 agent-browser@0.45.0
dotnet build benchmarks\Compare -c Release
& "$HOME\.nexus\build\nexus-browser\Compare\bin\Release\net11.0-windows\NexusBrowserCompare.exe" run --rounds 3
```

Options: `--tools nexus,playwright,devtools,agent`, `--chrome <exe>`, `--scenarios a,b`, `--out <folder>` (default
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
