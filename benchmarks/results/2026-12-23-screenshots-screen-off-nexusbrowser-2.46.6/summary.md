# NexusBrowserCompare summary

Run 2026-12-23T23:07:04.2633952Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.46.6

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | NexusBrowser | 9/9 | 0 | 0 | 1075 (268–1879) | 4 | 304 | – |
| shared | NexusBrowser | 9/9 | 0 | 0 | 897 (253–1733) | 4 | 310 | 0/9 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | NexusBrowser |
|---|---|
| contenteditable | 6/6 · 243 ms · 165 tok |
| screenshot | 6/6 · 2071 ms · 307 tok |
| screenshot-changed | 6/6 · 929 ms · 352 tok |

## Failures

