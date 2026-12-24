# NexusBrowserCompare summary

Run 2026-12-24T14:19:25.1358249Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.47.1

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | NexusBrowser | 53/55 | 2 | 0 | 189 (83–399) | 4 | 148 | – |
| shared | NexusBrowser | 53/55 | 2 | 0 | 209 (120–375) | 4 | 150 | 0/54 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | NexusBrowser |
|---|---|
| click | 2/2 · 118 ms · 77 tok |
| click-offscreen | 2/2 · 99 ms · 77 tok |
| covered | 2/2 · 295 ms · 309 tok |
| modal-blocking | 2/2 · 307 ms · 306 tok |
| shadow-open | 2/2 · 107 ms · 77 tok |
| shadow-closed | 2/2 · 44 ms · 157 tok |
| iframe-same | 2/2 · 148 ms · 137 tok |
| iframe-cross | 2/2 · 347 ms · 177 tok |
| iframe-nested | 2/2 · 319 ms · 110 tok |
| alert | 2/2 · 133 ms · 282 tok |
| confirm | 2/2 · 102 ms · 288 tok |
| prompt | 2/2 · 108 ms · 286 tok |
| popup | 2/2 · 197 ms · 384 tok |
| blank-link | 2/2 · 154 ms · 549 tok |
| upload | 2/2 · 373 ms · 189 tok |
| upload-hidden | 2/2 · 413 ms · 176 tok |
| download | 2/2 · 759 ms · 265 tok |
| spa-delayed | 2/2 · 1716 ms · 277 tok |
| spa-route | 2/2 · 212 ms · 112 tok |
| virtual-list | 2/2 · 2108 ms · 2871 tok |
| scroll-container | 2/2 · 102 ms · 78 tok |
| infinite-scroll | 2/2 · 1912 ms · 2676 tok |
| select | 2/2 · 35 ms · 133 tok |
| combobox | 2/2 · 105 ms · 128 tok |
| date | 2/2 · 33 ms · 148 tok |
| contenteditable | 2/2 · 40 ms · 103 tok |
| checkbox-radio | 2/2 · 214 ms · 139 tok |
| form-long | 2/2 · 303 ms · 512 tok |
| textarea-replace | 2/2 · 39 ms · 105 tok |
| placeholder | 2/2 · 134 ms · 123 tok |
| otp | 2/2 · 69 ms · 329 tok |
| drag-html5 | 2/2 · 502 ms · 117 tok |
| drag-pointer | 2/2 · 1497 ms · 114 tok |
| hover-menu | 2/2 · 209 ms · 113 tok |
| hover-tooltip | 2/2 · 90 ms · 253 tok |
| context-menu | 2/2 · 198 ms · 126 tok |
| double-click | 2/2 · 108 ms · 149 tok |
| keyboard-shortcut | 2/2 · 255 ms · 149 tok |
| network-body | 2/2 · 370 ms · 489 tok |
| console | 2/2 · 126 ms · 157 tok |
| read-article | 2/2 · 26 ms · 3025 tok |
| copy-between-pages | 2/2 · 88 ms · 326 tok |
| pdf | 2/2 · 119 ms · 117 tok |
| screenshot | 2/2 · 463 ms · 234 tok |
| screenshot-changed | 2/2 · 628 ms · 275 tok |
| delayed-enable | 2/2 · 1805 ms · 82 tok |
| rerender | 2/2 · 102 ms · 79 tok |
| animation-appear | 2/2 · 2157 ms · 100 tok |
| save-pending | 2/2 · 3544 ms · 127 tok |
| save-silent | 2/2 · 3508 ms · 128 tok |
| user-tab-session | 2/2 · 181 ms · 187 tok |
| webmail-star | 0/2 |
| webmail-trash | 0/2 |
| webmail-refresh | 2/2 · 1290 ms · 157 tok |
| user-tab-busy | 2/2 · 222 ms · 129 tok |

## Failures

- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-trash / NexusBrowser: no change on the server
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-trash / NexusBrowser: no change on the server
