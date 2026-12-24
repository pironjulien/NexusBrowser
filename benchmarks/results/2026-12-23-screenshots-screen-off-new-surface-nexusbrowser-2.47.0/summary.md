# NexusBrowserCompare summary

Run 2026-12-24T10:47:24.3690160Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
Chrome flags added for every tool: `--enable-features=CDPScreenshotNewSurface`.
- NexusBrowser: 2.47.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | NexusBrowser | 6/6 | 0 | 0 | 290 (234–352) | 5 | 255 | – |
| shared | NexusBrowser | 6/6 | 0 | 0 | 248 (114–370) | 5 | 256 | 0/6 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | NexusBrowser |
|---|---|
| screenshot | 6/6 · 152 ms · 235 tok |
| screenshot-changed | 6/6 · 366 ms · 276 tok |

## Failures

