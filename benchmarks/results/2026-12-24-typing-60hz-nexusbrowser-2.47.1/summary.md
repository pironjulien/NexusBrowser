# NexusBrowserCompare summary

Run 2026-12-24T14:17:09.4721221Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
Chrome flags added for every tool: `--disable-gpu`.
- NexusBrowser: 2.47.1
- Playwright MCP: 1.67.0-alpha-2026-12-17

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 15/15 | 0 | 0 | 66 (40–624) | 5 | 503 | – |
| own | NexusBrowser | 15/15 | 0 | 0 | 70 (37–105) | 4 | 128 | – |
| shared | Playwright MCP | 15/15 | 0 | 0 | 76 (45–637) | 5 | 768 | 0/15 |
| shared | NexusBrowser | 15/15 | 0 | 0 | 76 (46–122) | 4 | 128 | 0/15 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | NexusBrowser |
|---|---|---|
| combobox | 6/6 · 624 ms · 636 tok | 6/6 · 81 ms · 128 tok |
| contenteditable | 6/6 · 42 ms · 307 tok | 6/6 · 36 ms · 102 tok |
| form-long | 6/6 · 1956 ms · 4539 tok | 6/6 · 186 ms · 512 tok |
| textarea-replace | 6/6 · 40 ms · 339 tok | 6/6 · 39 ms · 105 tok |
| otp | 6/6 · 71 ms · 1648 tok | 6/6 · 74 ms · 329 tok |

## Failures

