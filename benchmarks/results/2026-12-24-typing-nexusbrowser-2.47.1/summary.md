# NexusBrowserCompare summary

Run 2026-12-24T14:16:08.3467483Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.47.1
- Playwright MCP: 1.67.0-alpha-2026-12-17

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 15/15 | 0 | 0 | 70 (39–660) | 5 | 503 | – |
| own | NexusBrowser | 15/15 | 0 | 0 | 69 (38–147) | 4 | 128 | – |
| shared | Playwright MCP | 15/15 | 0 | 0 | 80 (49–653) | 5 | 768 | 0/15 |
| shared | NexusBrowser | 15/15 | 0 | 0 | 70 (45–174) | 4 | 127 | 0/15 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | NexusBrowser |
|---|---|---|
| combobox | 6/6 · 629 ms · 636 tok | 6/6 · 125 ms · 128 tok |
| contenteditable | 6/6 · 38 ms · 307 tok | 6/6 · 40 ms · 102 tok |
| form-long | 6/6 · 1978 ms · 4539 tok | 6/6 · 267 ms · 512 tok |
| textarea-replace | 6/6 · 43 ms · 339 tok | 6/6 · 40 ms · 104 tok |
| otp | 6/6 · 74 ms · 1648 tok | 6/6 · 70 ms · 329 tok |

## Failures

