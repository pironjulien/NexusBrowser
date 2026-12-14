# NexusBrowserCompare summary

Run 2026-12-14T00:27:15.8961326Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.40.12
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 135/141 | 0 | 0 | 581 (554–1095) | 4 | 463 | – |
| own | Chrome DevTools MCP | 132/141 | 0 | 6 | 826 (586–1204) | 4 | 207 | – |
| own | agent-browser | 135/141 | 3 | 0 | 230 (147–336) | 4 | 286 | – |
| own | NexusBrowser | 141/141 | 0 | 0 | 319 (241–522) | 4 | 235 | – |
| shared | Playwright MCP | 135/141 | 0 | 0 | 585 (554–1130) | 4 | 735 | 3 |
| shared | Chrome DevTools MCP | 126/141 | 0 | 6 | 810 (585–1161) | 4 | 240 | 3 |
| shared | agent-browser | 135/141 | 3 | 0 | 235 (162–358) | 4 | 289 | 141 |
| shared | NexusBrowser | 141/141 | 0 | 0 | 350 (247–551) | 4 | 237 | 0 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| click | 6/6 · 579 ms · 492 tok | 6/6 · 644 ms · 138 tok | 6/6 · 151 ms · 159 tok | 6/6 · 240 ms · 161 tok |
| click-offscreen | 6/6 · 567 ms · 442 tok | 6/6 · 815 ms · 139 tok | 6/6 · 244 ms · 151 tok | 6/6 · 246 ms · 165 tok |
| covered | 6/6 · 6111 ms · 1464 tok | 6/6 · 5984 ms · 383 tok | 6/6 · 342 ms · 393 tok | 6/6 · 431 ms · 427 tok |
| modal-blocking | 6/6 · 6125 ms · 1741 tok | 6/6 · 5990 ms · 854 tok | 6/6 · 345 ms · 520 tok | 6/6 · 452 ms · 427 tok |
| shadow-open | 6/6 · 568 ms · 464 tok | 6/6 · 643 ms · 134 tok | 6/6 · 151 ms · 150 tok | 6/6 · 245 ms · 164 tok |
| shadow-closed | 0/6 | 6/6 · 517 ms · 149 tok | 6/6 · 100 ms · 153 tok | 6/6 · 235 ms · 206 tok |
| iframe-same | 6/6 · 1244 ms · 814 tok | 6/6 · 936 ms · 380 tok | 6/6 · 236 ms · 356 tok | 6/6 · 441 ms · 236 tok |
| iframe-cross | 6/6 · 1230 ms · 783 tok | 6/6 · 953 ms · 357 tok | 6/6 · 236 ms · 355 tok | 6/6 · 1040 ms · 274 tok |
| iframe-nested | 6/6 · 662 ms · 575 tok | 6/6 · 607 ms · 253 tok | 6/6 · 161 ms · 180 tok | 6/6 · 382 ms · 193 tok |
| alert | 6/6 · 568 ms · 504 tok | 6/6 · 411 ms · 213 tok | 6/6 · 168 ms · 288 tok | 6/6 · 238 ms · 329 tok |
| confirm | 6/6 · 570 ms · 505 tok | 6/6 · 410 ms · 213 tok | 6/6 · 169 ms · 354 tok | 6/6 · 243 ms · 335 tok |
| prompt | 6/6 · 559 ms · 501 tok | 6/6 · 382 ms · 216 tok | 6/6 · 159 ms · 350 tok | 6/6 · 241 ms · 334 tok |
| popup | 6/6 · 1147 ms · 1025 tok | 6/6 · 1151 ms · 420 tok | 6/6 · 342 ms · 739 tok | 6/6 · 517 ms · 508 tok |
| blank-link | 6/6 · 599 ms · 891 tok | 6/6 · 647 ms · 459 tok | 6/6 · 271 ms · 597 tok | 6/6 · 264 ms · 631 tok |
| upload | 6/6 · 1392 ms · 600 tok | 6/6 · 455 ms · 178 tok | 6/6 · 408 ms · 162 tok | 6/6 · 361 ms · 277 tok |
| upload-hidden | 6/6 · 1387 ms · 604 tok | 6/6 · 722 ms · 169 tok | 6/6 · 438 ms · 181 tok | 6/6 · 561 ms · 266 tok |
| download | 6/6 · 1085 ms · 491 tok | 6/6 · 4043 ms · 157 tok | 6/6 · 266 ms · 159 tok | 6/6 · 951 ms · 362 tok |
| spa-delayed | 6/6 · 1915 ms · 796 tok | 6/6 · 1932 ms · 337 tok | 6/6 · 1738 ms · 169 tok | 6/6 · 1855 ms · 361 tok |
| spa-route | 6/6 · 1102 ms · 834 tok | 6/6 · 1030 ms · 393 tok | 6/6 · 236 ms · 336 tok | 6/6 · 326 ms · 228 tok |
| virtual-list | 0/6 | 3/6 · 11101 ms · 6004 tok | 6/6 · 967 ms · 5030 tok | 6/6 · 2146 ms · 3248 tok |
| scroll-container | 6/6 · 569 ms · 536 tok | 6/6 · 999 ms · 157 tok | 6/6 · 243 ms · 165 tok | 6/6 · 308 ms · 165 tok |
| infinite-scroll | 6/6 · 12154 ms · 11743 tok | 3/6 · 6761 ms · 11989 tok | 6/6 · 838 ms · 10006 tok | 6/6 · 1923 ms · 3023 tok |
| select | 6/6 · 46 ms · 539 tok | 6/6 · 545 ms · 191 tok | 6/6 · 101 ms · 210 tok | 6/6 · 34 ms · 178 tok |
| combobox | 6/6 · 571 ms · 648 tok | 6/6 · 916 ms · 461 tok | 6/6 · 231 ms · 334 tok | 6/6 · 316 ms · 229 tok |
| date | 6/6 · 45 ms · 322 tok | 6/6 · 527 ms · 270 tok | 6/6 · 126 ms · 354 tok | 6/6 · 43 ms · 191 tok |
| contenteditable | 6/6 · 46 ms · 313 tok | 6/6 · 537 ms · 131 tok | 6/6 · 104 ms · 151 tok | 6/6 · 236 ms · 167 tok |
| checkbox-radio | 6/6 · 1101 ms · 1103 tok | 6/6 · 1028 ms · 279 tok | 6/6 · 259 ms · 368 tok | 6/6 · 366 ms · 255 tok |
| form-long | 6/6 · 1520 ms · 4575 tok | 6/6 · 7236 ms · 3500 tok | 6/6 · 632 ms · 3307 tok | 6/6 · 747 ms · 718 tok |
| textarea-replace | 6/6 · 46 ms · 345 tok | 6/6 · 581 ms · 154 tok | 6/6 · 112 ms · 156 tok | 6/6 · 247 ms · 170 tok |
| placeholder | 6/6 · 555 ms · 440 tok | 6/6 · 765 ms · 134 tok | 6/6 · 124 ms · 275 tok | 6/6 · 243 ms · 186 tok |
| otp | 6/6 · 80 ms · 1669 tok | 6/6 · 3731 ms · 959 tok | 6/6 · 360 ms · 1342 tok | 6/6 · 352 ms · 501 tok |
| drag-html5 | 6/6 · 614 ms · 465 tok | 6/6 · 1033 ms · 146 tok | 6/6 · 264 ms · 178 tok | 6/6 · 514 ms · 167 tok |
| drag-pointer | 6/6 · 617 ms · 469 tok | 6/6 · 1130 ms · 145 tok | 6/6 · 1148 ms · 180 tok | 6/6 · 1792 ms · 161 tok |
| hover-menu | 6/6 · 600 ms · 882 tok | 6/6 · 1255 ms · 285 tok | 6/6 · 235 ms · 325 tok | 6/6 · 316 ms · 217 tok |
| hover-tooltip | 6/6 · 71 ms · 629 tok | 6/6 · 748 ms · 235 tok | 6/6 · 154 ms · 168 tok | 6/6 · 235 ms · 319 tok |
| context-menu | 6/6 · 1102 ms · 730 tok | no tool | 6/6 · 237 ms · 325 tok | 6/6 · 337 ms · 234 tok |
| double-click | 6/6 · 576 ms · 682 tok | 6/6 · 948 ms · 438 tok | 6/6 · 192 ms · 321 tok | 6/6 · 271 ms · 240 tok |
| keyboard-shortcut | 6/6 · 559 ms · 612 tok | 6/6 · 955 ms · 175 tok | 6/6 · 154 ms · 398 tok | 6/6 · 252 ms · 216 tok |
| network-body | 6/6 · 1087 ms · 723 tok | 6/6 · 664 ms · 692 tok | 0/6 | 6/6 · 525 ms · 568 tok |
| console | 6/6 · 570 ms · 528 tok | 6/6 · 650 ms · 200 tok | 6/6 · 176 ms · 497 tok | 6/6 · 245 ms · 236 tok |
| read-article | 6/6 · 33 ms · 3335 tok | 6/6 · 150 ms · 3088 tok | 6/6 · 95 ms · 2754 tok | 6/6 · 32 ms · 3072 tok |
| copy-between-pages | 6/6 · 79 ms · 641 tok | 6/6 · 675 ms · 324 tok | 6/6 · 178 ms · 167 tok | 6/6 · 379 ms · 445 tok |
| pdf | 6/6 · 107 ms · 239 tok | no tool | 6/6 · 176 ms · 59 tok | 6/6 · 117 ms · 176 tok |
| screenshot | 6/6 · 81 ms · 441 tok | 6/6 · 656 ms · 205 tok | 6/6 · 424 ms · 94 tok | 6/6 · 2122 ms · 323 tok |
| delayed-enable | 6/6 · 1882 ms · 439 tok | 6/6 · 1627 ms · 139 tok | 0/6 | 6/6 · 2042 ms · 165 tok |
| rerender | 6/6 · 564 ms · 465 tok | 0/6 | 6/6 · 134 ms · 175 tok | 6/6 · 241 ms · 164 tok |
| animation-appear | 6/6 · 770 ms · 599 tok | 6/6 · 2404 ms · 152 tok | 6/6 · 2019 ms · 159 tok | 6/6 · 2124 ms · 187 tok |

## Failures

- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 network-body / agent-browser: value not in the answer
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e327' is disabled, so the click would not reach it
- own r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 102_3. The element did not become interactive within the configured timeout.
- own r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f76e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r2 network-body / agent-browser: value not in the answer
- own r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e647' is disabled, so the click would not reach it
- own r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 212_3. The element did not become interactive within the configured timeout.
- own r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f128e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visi…
- own r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r3 network-body / agent-browser: value not in the answer
- own r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e980' is disabled, so the click would not reach it
- own r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 322_3. The element did not become interactive within the configured timeout.
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 network-body / agent-browser: value not in the answer
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1305' is disabled, so the click would not reach it
- shared r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 129_3. The element did not become interactive within the configured timeout.
- shared r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f74e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r2 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r2 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r2 network-body / agent-browser: value not in the answer
- shared r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1630' is disabled, so the click would not reach it
- shared r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 266_3. The element did not become interactive within the configured timeout.
- shared r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r3 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f125e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visibl…
- shared r3 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r3 network-body / agent-browser: value not in the answer
- shared r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1955' is disabled, so the click would not reach it
- shared r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 403_3. The element did not become interactive within the configured timeout.
