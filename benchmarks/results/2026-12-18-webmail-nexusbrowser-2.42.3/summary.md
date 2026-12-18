# NexusBrowserCompare summary

Run 2026-12-18T12:24:03.6005500Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.42.3
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 2/4 | 2 | 0 | 1357 (1028–1687) | 5 | 957 | – |
| own | Chrome DevTools MCP | 2/4 | 2 | 0 | 586 (553–619) | 5 | 432 | – |
| own | agent-browser | 1/4 | 2 | 0 | 60261 (60261–60261) | 7 | 734 | – |
| own | NexusBrowser | 2/4 | 2 | 0 | 1031 (756–1305) | 5 | 274 | – |
| shared | Playwright MCP | 2/4 | 2 | 0 | 1359 (1027–1691) | 5 | 958 | 1/3 |
| shared | Chrome DevTools MCP | 2/4 | 2 | 0 | 617 (585–649) | 5 | 463 | 1/3 |
| shared | agent-browser | 1/4 | 2 | 0 | 60227 (60227–60227) | 7 | 734 | 2/2 |
| shared | NexusBrowser | 2/4 | 2 | 0 | 1550 (1021–2079) | 5 | 276 | 0/3 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| webmail-star | 0/2 | 0/2 | 0/2 | 0/2 |
| webmail-trash | 0/2 | 0/2 | 0/2 | 0/2 |
| webmail-refresh | 2/2 · 2020 ms · 1241 tok | 2/2 · 667 ms · 698 tok | 2/2 · 60244 ms · 734 tok | 2/2 · 2093 ms · 335 tok |
| user-tab-busy | 2/2 · 696 ms · 673 tok | 2/2 · 536 ms · 197 tok | 0/2 | 2/2 · 487 ms · 215 tok |

## Failures

- own r1 webmail-star / Playwright MCP: no change on the server
- own r1 webmail-star / Chrome DevTools MCP: no change on the server
- own r1 webmail-star / agent-browser: no change on the server
- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-trash / Chrome DevTools MCP: no change on the server
- own r1 webmail-trash / agent-browser: no change on the server — ToolError: Cannot close the last tab
- own r1 webmail-trash / NexusBrowser: no change on the server
- own r1 webmail-trash / Playwright MCP: no change on the server
- own r1 user-tab-busy / agent-browser: agent's tab: save-settings: 1 trusted / 1 clicks; person's tab: 0 clicks, left, now at http://127.0.0.1:18931/p/project?t=user-tab-busy-agent-own-1-16; chrome: no extension
- shared r1 webmail-star / Playwright MCP: no change on the server
- shared r1 webmail-star / Chrome DevTools MCP: no change on the server
- shared r1 webmail-star / agent-browser: no change on the server
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-trash / Chrome DevTools MCP: no change on the server
- shared r1 webmail-trash / agent-browser: no change on the server — ToolError: Cannot close the last tab
- shared r1 webmail-trash / NexusBrowser: no change on the server
- shared r1 webmail-trash / Playwright MCP: no change on the server
- shared r1 user-tab-busy / agent-browser: precondition not met: the person's tab never had the focus (page: false/visible; chrome: no extension)
