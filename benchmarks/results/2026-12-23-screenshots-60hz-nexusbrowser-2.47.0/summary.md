# NexusBrowserCompare summary

Run 2026-12-24T10:46:40.2043291Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
Chrome flags added for every tool: `--disable-gpu`.
- NexusBrowser: 2.47.0
- Playwright MCP: 1.67.0-alpha-2026-12-17
- agent-browser: 0.45.1

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 9/9 | 0 | 0 | 154 (74–684) | 3 | 368 | – |
| own | agent-browser | 9/9 | 0 | 0 | 279 (198–311) | 4 | 79 | – |
| own | NexusBrowser | 9/9 | 0 | 0 | 123 (109–167) | 4 | 234 | – |
| shared | Playwright MCP | 9/9 | 0 | 0 | 167 (58–1663) | 3 | 501 | 0/9 |
| shared | agent-browser | 9/9 | 0 | 0 | 179 (155–322) | 4 | 81 | 1/2 |
| shared | NexusBrowser | 9/9 | 0 | 0 | 133 (121–171) | 4 | 234 | 0/9 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | agent-browser | NexusBrowser |
|---|---|---|---|
| contenteditable | 6/6 · 49 ms · 307 tok | 6/6 · 155 ms · 29 tok | 6/6 · 115 ms · 102 tok |
| screenshot | 6/6 · 165 ms · 435 tok | 6/6 · 201 ms · 80 tok | 6/6 · 120 ms · 234 tok |
| screenshot-changed | 6/6 · 1191 ms · 765 tok | 6/6 · 346 ms · 141 tok | 6/6 · 189 ms · 275 tok |

## Failures

