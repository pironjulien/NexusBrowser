# NexusBrowserCompare summary

Run 2026-12-21T22:46:31.7179618Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.44.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | NexusBrowser | 153/162 | 9 | 0 | 260 (135–506) | 4 | 204 | – |
| shared | NexusBrowser | 153/162 | 9 | 0 | 249 (127–401) | 4 | 204 | 0/159 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | NexusBrowser |
|---|---|
| click | 6/6 · 120 ms · 121 tok |
| click-offscreen | 6/6 · 101 ms · 125 tok |
| covered | 6/6 · 299 ms · 353 tok |
| modal-blocking | 6/6 · 288 ms · 353 tok |
| shadow-open | 6/6 · 104 ms · 123 tok |
| shadow-closed | 6/6 · 250 ms · 204 tok |
| iframe-same | 6/6 · 331 ms · 202 tok |
| iframe-cross | 6/6 · 449 ms · 239 tok |
| iframe-nested | 6/6 · 403 ms · 158 tok |
| alert | 6/6 · 111 ms · 323 tok |
| confirm | 6/6 · 108 ms · 330 tok |
| prompt | 6/6 · 103 ms · 328 tok |
| popup | 6/6 · 220 ms · 424 tok |
| blank-link | 6/6 · 130 ms · 578 tok |
| upload | 6/6 · 371 ms · 265 tok |
| upload-hidden | 6/6 · 415 ms · 254 tok |
| download | 6/6 · 822 ms · 312 tok |
| spa-delayed | 6/6 · 1707 ms · 325 tok |
| spa-route | 6/6 · 158 ms · 158 tok |
| virtual-list | 6/6 · 1503 ms · 3207 tok |
| scroll-container | 6/6 · 101 ms · 124 tok |
| infinite-scroll | 6/6 · 1464 ms · 2983 tok |
| select | 6/6 · 50 ms · 176 tok |
| combobox | 6/6 · 314 ms · 191 tok |
| date | 6/6 · 48 ms · 189 tok |
| contenteditable | 6/6 · 251 ms · 164 tok |
| checkbox-radio | 6/6 · 175 ms · 185 tok |
| form-long | 6/6 · 873 ms · 641 tok |
| textarea-replace | 6/6 · 262 ms · 168 tok |
| placeholder | 6/6 · 264 ms · 184 tok |
| otp | 6/6 · 407 ms · 499 tok |
| drag-html5 | 6/6 · 510 ms · 165 tok |
| drag-pointer | 6/6 · 878 ms · 159 tok |
| hover-menu | 6/6 · 283 ms · 158 tok |
| hover-tooltip | 6/6 · 238 ms · 298 tok |
| context-menu | 6/6 · 138 ms · 170 tok |
| double-click | 6/6 · 141 ms · 215 tok |
| keyboard-shortcut | 6/6 · 260 ms · 214 tok |
| network-body | 6/6 · 121 ms · 532 tok |
| console | 6/6 · 106 ms · 201 tok |
| read-article | 6/6 · 33 ms · 3071 tok |
| copy-between-pages | 6/6 · 396 ms · 438 tok |
| pdf | 6/6 · 159 ms · 165 tok |
| screenshot | 6/6 · 1780 ms · 311 tok |
| delayed-enable | 6/6 · 1822 ms · 129 tok |
| rerender | 6/6 · 102 ms · 124 tok |
| animation-appear | 6/6 · 275 ms · 146 tok |
| save-pending | 6/6 · 3604 ms · 232 tok |
| save-silent | 0/6 |
| user-tab-session | 6/6 · 206 ms · 197 tok |
| webmail-star | 0/6 |
| webmail-trash | 0/6 |
| webmail-refresh | 6/6 · 1302 ms · 261 tok |
| user-tab-busy | 6/6 · 225 ms · 174 tok |

## Failures

- own r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-trash / NexusBrowser: no change on the server
- own r2 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r2 webmail-star / NexusBrowser: no change on the server
- own r2 webmail-trash / NexusBrowser: no change on the server
- own r3 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r3 webmail-star / NexusBrowser: no change on the server
- own r3 webmail-trash / NexusBrowser: no change on the server
- shared r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-trash / NexusBrowser: no change on the server
- shared r2 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r2 webmail-star / NexusBrowser: no change on the server
- shared r2 webmail-trash / NexusBrowser: no change on the server
- shared r3 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r3 webmail-star / NexusBrowser: no change on the server
- shared r3 webmail-trash / NexusBrowser: no change on the server
