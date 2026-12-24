# NexusBrowserCompare summary

Run 2026-12-24T10:44:54.5199981Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.47.0
- Playwright MCP: 1.67.0-alpha-2026-12-17
- agent-browser: 0.45.1

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 9/9 | 0 | 0 | 172 (69–738) | 3 | 368 | – |
| own | agent-browser | 9/9 | 0 | 0 | 488 (242–628) | 4 | 79 | – |
| own | NexusBrowser | 9/9 | 0 | 0 | 339 (177–545) | 4 | 234 | – |
| shared | Playwright MCP | 9/9 | 0 | 0 | 164 (53–1727) | 3 | 501 | 0/9 |
| shared | agent-browser | 9/9 | 0 | 0 | 452 (203–539) | 4 | 81 | 1/2 |
| shared | NexusBrowser | 9/9 | 0 | 0 | 330 (174–526) | 4 | 237 | 0/9 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | agent-browser | NexusBrowser |
|---|---|---|---|
| contenteditable | 6/6 · 48 ms · 307 tok | 6/6 · 199 ms · 29 tok | 6/6 · 129 ms · 102 tok |
| screenshot | 6/6 · 165 ms · 435 tok | 6/6 · 479 ms · 80 tok | 6/6 · 334 ms · 235 tok |
| screenshot-changed | 6/6 · 1240 ms · 765 tok | 6/6 · 557 ms · 141 tok | 6/6 · 551 ms · 278 tok |

## Failures

