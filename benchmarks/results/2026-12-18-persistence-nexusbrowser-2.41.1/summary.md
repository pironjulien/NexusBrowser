# NexusBrowserCompare summary

Run 2026-12-18T08:46:09.8761226Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.41.1
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 1/3 | 1 | 0 | 4994 (4994–4994) | 10 | 1065 | – |
| own | Chrome DevTools MCP | 1/3 | 2 | 0 | 507 (507–507) | 3 | 162 | – |
| own | agent-browser | 0/3 | 1 | 0 | – (–––) | – | – | – |
| own | NexusBrowser | 2/3 | 1 | 0 | 2090 (1221–2959) | 5 | 250 | – |
| shared | Playwright MCP | 1/3 | 1 | 0 | 5448 (5448–5448) | 10 | 1725 | 0/3 |
| shared | Chrome DevTools MCP | 1/3 | 2 | 0 | 509 (509–509) | 3 | 183 | 1/3 |
| shared | agent-browser | 0/3 | 2 | 0 | – (–––) | – | – | 2/3 |
| shared | NexusBrowser | 2/3 | 1 | 0 | 2095 (1222–2967) | 5 | 251 | 0/3 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| save-pending | 2/2 · 5221 ms · 1395 tok | 0/2 | 0/2 | 2/2 · 3834 ms · 266 tok |
| save-silent | 0/2 | 0/2 | 0/2 | 0/2 |
| user-tab-session | 0/2 | 2/2 · 508 ms · 173 tok | 0/2 | 2/2 · 351 ms · 235 tok |

## Failures

- own r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- own r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-silent / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- own r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- own r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks
- own r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
- shared r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- shared r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-silent / agent-browser: the change never reached the server (lost by the reload)
- shared r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- shared r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks
- shared r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
