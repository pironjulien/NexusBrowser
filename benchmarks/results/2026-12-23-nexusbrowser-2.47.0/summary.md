# NexusBrowserCompare summary

Run 2026-12-24T10:49:53.7637384Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.47.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | NexusBrowser | 53/55 | 2 | 0 | 263 (178–467) | 4 | 150 | – |
| shared | NexusBrowser | 53/55 | 2 | 0 | 230 (122–456) | 4 | 148 | 0/54 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | NexusBrowser |
|---|---|
| click | 2/2 · 238 ms · 77 tok |
| click-offscreen | 2/2 · 129 ms · 77 tok |
| covered | 2/2 · 396 ms · 309 tok |
| modal-blocking | 2/2 · 398 ms · 306 tok |
| shadow-open | 2/2 · 155 ms · 77 tok |
| shadow-closed | 2/2 · 115 ms · 156 tok |
| iframe-same | 2/2 · 275 ms · 136 tok |
| iframe-cross | 2/2 · 406 ms · 177 tok |
| iframe-nested | 2/2 · 343 ms · 110 tok |
| alert | 2/2 · 157 ms · 281 tok |
| confirm | 2/2 · 144 ms · 287 tok |
| prompt | 2/2 · 142 ms · 286 tok |
| popup | 2/2 · 347 ms · 383 tok |
| blank-link | 2/2 · 166 ms · 538 tok |
| upload | 2/2 · 386 ms · 190 tok |
| upload-hidden | 2/2 · 440 ms · 177 tok |
| download | 2/2 · 823 ms · 265 tok |
| spa-delayed | 2/2 · 1768 ms · 276 tok |
| spa-route | 2/2 · 234 ms · 112 tok |
| virtual-list | 2/2 · 2116 ms · 2871 tok |
| scroll-container | 2/2 · 153 ms · 78 tok |
| infinite-scroll | 2/2 · 1905 ms · 2676 tok |
| select | 2/2 · 36 ms · 134 tok |
| combobox | 2/2 · 212 ms · 128 tok |
| date | 2/2 · 55 ms · 147 tok |
| contenteditable | 2/2 · 103 ms · 103 tok |
| checkbox-radio | 2/2 · 247 ms · 139 tok |
| form-long | 2/2 · 702 ms · 513 tok |
| textarea-replace | 2/2 · 146 ms · 105 tok |
| placeholder | 2/2 · 142 ms · 124 tok |
| otp | 2/2 · 263 ms · 329 tok |
| drag-html5 | 2/2 · 560 ms · 117 tok |
| drag-pointer | 2/2 · 1546 ms · 113 tok |
| hover-menu | 2/2 · 211 ms · 112 tok |
| hover-tooltip | 2/2 · 151 ms · 252 tok |
| context-menu | 2/2 · 208 ms · 126 tok |
| double-click | 2/2 · 179 ms · 149 tok |
| keyboard-shortcut | 2/2 · 261 ms · 149 tok |
| network-body | 2/2 · 454 ms · 488 tok |
| console | 2/2 · 158 ms · 158 tok |
| read-article | 2/2 · 25 ms · 3024 tok |
| copy-between-pages | 2/2 · 198 ms · 325 tok |
| pdf | 2/2 · 118 ms · 119 tok |
| screenshot | 2/2 · 378 ms · 235 tok |
| screenshot-changed | 2/2 · 669 ms · 277 tok |
| delayed-enable | 2/2 · 1862 ms · 81 tok |
| rerender | 2/2 · 136 ms · 78 tok |
| animation-appear | 2/2 · 2224 ms · 100 tok |
| save-pending | 2/2 · 3594 ms · 127 tok |
| save-silent | 2/2 · 3608 ms · 127 tok |
| user-tab-session | 2/2 · 275 ms · 187 tok |
| webmail-star | 0/2 |
| webmail-trash | 0/2 |
| webmail-refresh | 2/2 · 1362 ms · 157 tok |
| user-tab-busy | 2/2 · 314 ms · 129 tok |

## Failures

- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-trash / NexusBrowser: no change on the server
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-trash / NexusBrowser: no change on the server
