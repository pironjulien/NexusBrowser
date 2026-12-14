# NexusBrowserCompare summary

Run 2026-12-14T03:27:25.0895556Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.40.14
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 135/141 | 0 | 0 | 576 (556–1088) | 4 | 463 | – |
| own | Chrome DevTools MCP | 132/141 | 0 | 6 | 826 (583–1174) | 4 | 207 | – |
| own | agent-browser | 135/141 | 3 | 0 | 229 (148–332) | 4 | 286 | – |
| own | NexusBrowser | 141/141 | 0 | 0 | 322 (240–515) | 4 | 236 | – |
| shared | Playwright MCP | 135/141 | 0 | 0 | 587 (550–1099) | 4 | 735 | 3/141 |
| shared | Chrome DevTools MCP | 126/141 | 0 | 6 | 856 (586–1162) | 4 | 240 | 3/141 |
| shared | agent-browser | 135/141 | 3 | 0 | 229 (147–342) | 4 | 287 | 2/2 |
| shared | NexusBrowser | 141/141 | 0 | 0 | 355 (244–546) | 4 | 237 | 0/141 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| click | 6/6 · 563 ms · 492 tok | 6/6 · 643 ms · 138 tok | 6/6 · 133 ms · 159 tok | 6/6 · 244 ms · 161 tok |
| click-offscreen | 6/6 · 573 ms · 442 tok | 6/6 · 852 ms · 139 tok | 6/6 · 225 ms · 151 tok | 6/6 · 247 ms · 165 tok |
| covered | 6/6 · 6116 ms · 1481 tok | 6/6 · 5985 ms · 383 tok | 6/6 · 321 ms · 393 tok | 6/6 · 425 ms · 427 tok |
| modal-blocking | 6/6 · 6119 ms · 1741 tok | 6/6 · 5988 ms · 854 tok | 6/6 · 331 ms · 520 tok | 6/6 · 447 ms · 427 tok |
| shadow-open | 6/6 · 569 ms · 464 tok | 6/6 · 641 ms · 134 tok | 6/6 · 123 ms · 150 tok | 6/6 · 236 ms · 163 tok |
| shadow-closed | 0/6 | 6/6 · 549 ms · 149 tok | 6/6 · 102 ms · 152 tok | 6/6 · 239 ms · 206 tok |
| iframe-same | 6/6 · 721 ms · 814 tok | 6/6 · 969 ms · 380 tok | 6/6 · 221 ms · 355 tok | 6/6 · 445 ms · 236 tok |
| iframe-cross | 6/6 · 712 ms · 783 tok | 6/6 · 961 ms · 357 tok | 6/6 · 232 ms · 354 tok | 6/6 · 534 ms · 274 tok |
| iframe-nested | 6/6 · 648 ms · 575 tok | 6/6 · 610 ms · 253 tok | 6/6 · 142 ms · 179 tok | 6/6 · 388 ms · 193 tok |
| alert | 6/6 · 562 ms · 504 tok | 6/6 · 418 ms · 213 tok | 6/6 · 160 ms · 287 tok | 6/6 · 243 ms · 329 tok |
| confirm | 6/6 · 558 ms · 505 tok | 6/6 · 424 ms · 213 tok | 6/6 · 149 ms · 353 tok | 6/6 · 241 ms · 335 tok |
| prompt | 6/6 · 562 ms · 501 tok | 6/6 · 395 ms · 216 tok | 6/6 · 153 ms · 349 tok | 6/6 · 240 ms · 334 tok |
| popup | 6/6 · 1164 ms · 1025 tok | 6/6 · 1151 ms · 420 tok | 6/6 · 331 ms · 678 tok | 6/6 · 510 ms · 507 tok |
| blank-link | 6/6 · 598 ms · 891 tok | 6/6 · 662 ms · 459 tok | 6/6 · 257 ms · 542 tok | 6/6 · 262 ms · 629 tok |
| upload | 6/6 · 1391 ms · 600 tok | 6/6 · 460 ms · 178 tok | 6/6 · 408 ms · 161 tok | 6/6 · 359 ms · 278 tok |
| upload-hidden | 6/6 · 1383 ms · 604 tok | 6/6 · 719 ms · 169 tok | 6/6 · 437 ms · 180 tok | 6/6 · 548 ms · 266 tok |
| download | 6/6 · 1072 ms · 491 tok | 6/6 · 4050 ms · 157 tok | 6/6 · 257 ms · 158 tok | 6/6 · 969 ms · 362 tok |
| spa-delayed | 6/6 · 1896 ms · 796 tok | 6/6 · 1940 ms · 337 tok | 6/6 · 1711 ms · 168 tok | 6/6 · 1854 ms · 361 tok |
| spa-route | 6/6 · 1091 ms · 834 tok | 6/6 · 1042 ms · 393 tok | 6/6 · 233 ms · 335 tok | 6/6 · 329 ms · 228 tok |
| virtual-list | 0/6 | 3/6 · 11104 ms · 6004 tok | 6/6 · 1025 ms · 5272 tok | 6/6 · 2179 ms · 3247 tok |
| scroll-container | 6/6 · 572 ms · 536 tok | 6/6 · 996 ms · 157 tok | 6/6 · 276 ms · 165 tok | 6/6 · 295 ms · 165 tok |
| infinite-scroll | 6/6 · 12153 ms · 11743 tok | 3/6 · 6762 ms · 11989 tok | 6/6 · 828 ms · 10000 tok | 6/6 · 1923 ms · 3023 tok |
| select | 6/6 · 48 ms · 539 tok | 6/6 · 541 ms · 191 tok | 6/6 · 102 ms · 210 tok | 6/6 · 93 ms · 178 tok |
| combobox | 6/6 · 573 ms · 648 tok | 6/6 · 932 ms · 461 tok | 6/6 · 232 ms · 333 tok | 6/6 · 315 ms · 229 tok |
| date | 6/6 · 42 ms · 322 tok | 6/6 · 539 ms · 270 tok | 6/6 · 127 ms · 354 tok | 6/6 · 40 ms · 191 tok |
| contenteditable | 6/6 · 43 ms · 313 tok | 6/6 · 535 ms · 131 tok | 6/6 · 100 ms · 150 tok | 6/6 · 233 ms · 166 tok |
| checkbox-radio | 6/6 · 1098 ms · 1103 tok | 6/6 · 1042 ms · 279 tok | 6/6 · 245 ms · 367 tok | 6/6 · 341 ms · 255 tok |
| form-long | 6/6 · 1513 ms · 4575 tok | 6/6 · 7434 ms · 3500 tok | 6/6 · 625 ms · 3303 tok | 6/6 · 750 ms · 718 tok |
| textarea-replace | 6/6 · 44 ms · 345 tok | 6/6 · 567 ms · 154 tok | 6/6 · 101 ms · 155 tok | 6/6 · 247 ms · 170 tok |
| placeholder | 6/6 · 554 ms · 440 tok | 6/6 · 769 ms · 134 tok | 6/6 · 129 ms · 274 tok | 6/6 · 239 ms · 186 tok |
| otp | 6/6 · 72 ms · 1669 tok | 6/6 · 3727 ms · 959 tok | 6/6 · 359 ms · 1339 tok | 6/6 · 357 ms · 501 tok |
| drag-html5 | 6/6 · 603 ms · 465 tok | 6/6 · 1047 ms · 146 tok | 6/6 · 244 ms · 177 tok | 6/6 · 511 ms · 167 tok |
| drag-pointer | 6/6 · 610 ms · 469 tok | 6/6 · 1128 ms · 145 tok | 6/6 · 1140 ms · 179 tok | 6/6 · 1529 ms · 161 tok |
| hover-menu | 6/6 · 599 ms · 882 tok | 6/6 · 1255 ms · 285 tok | 6/6 · 231 ms · 324 tok | 6/6 · 324 ms · 217 tok |
| hover-tooltip | 6/6 · 70 ms · 629 tok | 6/6 · 760 ms · 235 tok | 6/6 · 152 ms · 168 tok | 6/6 · 234 ms · 320 tok |
| context-menu | 6/6 · 1093 ms · 730 tok | no tool | 6/6 · 236 ms · 324 tok | 6/6 · 349 ms · 234 tok |
| double-click | 6/6 · 570 ms · 682 tok | 6/6 · 955 ms · 438 tok | 6/6 · 178 ms · 320 tok | 6/6 · 271 ms · 239 tok |
| keyboard-shortcut | 6/6 · 555 ms · 612 tok | 6/6 · 946 ms · 175 tok | 6/6 · 152 ms · 396 tok | 6/6 · 249 ms · 216 tok |
| network-body | 6/6 · 1082 ms · 723 tok | 6/6 · 662 ms · 692 tok | 0/6 | 6/6 · 516 ms · 568 tok |
| console | 6/6 · 568 ms · 528 tok | 6/6 · 656 ms · 200 tok | 6/6 · 155 ms · 496 tok | 6/6 · 246 ms · 236 tok |
| read-article | 6/6 · 30 ms · 3335 tok | 6/6 · 150 ms · 3088 tok | 6/6 · 76 ms · 2754 tok | 6/6 · 27 ms · 3072 tok |
| copy-between-pages | 6/6 · 78 ms · 641 tok | 6/6 · 674 ms · 324 tok | 6/6 · 174 ms · 166 tok | 6/6 · 376 ms · 445 tok |
| pdf | 6/6 · 106 ms · 239 tok | no tool | 6/6 · 177 ms · 59 tok | 6/6 · 111 ms · 176 tok |
| screenshot | 6/6 · 86 ms · 441 tok | 6/6 · 700 ms · 205 tok | 6/6 · 379 ms · 94 tok | 6/6 · 2013 ms · 323 tok |
| delayed-enable | 6/6 · 1887 ms · 439 tok | 6/6 · 1575 ms · 139 tok | 0/6 | 6/6 · 2124 ms · 166 tok |
| rerender | 6/6 · 559 ms · 465 tok | 0/6 | 6/6 · 139 ms · 174 tok | 6/6 · 243 ms · 165 tok |
| animation-appear | 6/6 · 762 ms · 599 tok | 6/6 · 2405 ms · 152 tok | 6/6 · 1985 ms · 158 tok | 6/6 · 2137 ms · 187 tok |

## Failures

- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 network-body / agent-browser: value not in the answer
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e324' is disabled, so the click would not reach it
- own r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 102_3. The element did not become interactive within the configured timeout.
- own r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f76e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r2 network-body / agent-browser: value not in the answer
- own r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e654' is disabled, so the click would not reach it
- own r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 212_3. The element did not become interactive within the configured timeout.
- own r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f128e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visi…
- own r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r3 network-body / agent-browser: value not in the answer
- own r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e979' is disabled, so the click would not reach it
- own r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 322_3. The element did not become interactive within the configured timeout.
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 network-body / agent-browser: value not in the answer
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1309' is disabled, so the click would not reach it
- shared r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 129_3. The element did not become interactive within the configured timeout.
- shared r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f74e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r2 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r2 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r2 network-body / agent-browser: value not in the answer
- shared r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1634' is disabled, so the click would not reach it
- shared r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 266_3. The element did not become interactive within the configured timeout.
- shared r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r3 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f125e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visibl…
- shared r3 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r3 network-body / agent-browser: value not in the answer
- shared r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1964' is disabled, so the click would not reach it
- shared r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 403_3. The element did not become interactive within the configured timeout.
