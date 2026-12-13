# NexusBrowserCompare summary

Run 2026-12-13T22:01:52.0877192Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.40.10
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 90/94 | 0 | 0 | 590 (557–1087) | 4 | 464 | – |
| own | Chrome DevTools MCP | 82/94 | 0 | 4 | 754 (561–1127) | 4 | 190 | – |
| own | agent-browser | 78/94 | 2 | 0 | 230 (150–304) | 4 | 273 | – |
| own | NexusBrowser | 84/94 | 4 | 0 | 313 (242–522) | 4 | 316 | – |
| shared | Playwright MCP | 90/94 | 0 | 0 | 600 (553–1118) | 4 | 736 | 2 |
| shared | Chrome DevTools MCP | 80/94 | 0 | 4 | 802 (586–1172) | 4 | 238 | 2 |
| shared | agent-browser | 80/94 | 2 | 0 | 226 (163–307) | 4 | 281 | 94 |
| shared | NexusBrowser | 84/94 | 4 | 0 | 313 (243–554) | 4 | 315 | 2 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| click | 4/4 · 621 ms · 492 tok | 4/4 · 642 ms · 138 tok | 4/4 · 172 ms · 159 tok | 4/4 · 301 ms · 241 tok |
| click-offscreen | 4/4 · 559 ms · 442 tok | 4/4 · 844 ms · 139 tok | 4/4 · 254 ms · 151 tok | 4/4 · 251 ms · 245 tok |
| covered | 4/4 · 6124 ms · 1454 tok | 4/4 · 5985 ms · 383 tok | 4/4 · 335 ms · 393 tok | 4/4 · 1687 ms · 466 tok |
| modal-blocking | 4/4 · 6120 ms · 1741 tok | 4/4 · 5987 ms · 592 tok | 4/4 · 345 ms · 465 tok | 4/4 · 1744 ms · 507 tok |
| shadow-open | 4/4 · 577 ms · 464 tok | 4/4 · 646 ms · 134 tok | 4/4 · 148 ms · 150 tok | 4/4 · 242 ms · 243 tok |
| shadow-closed | 0/4 | 4/4 · 538 ms · 149 tok | 4/4 · 102 ms · 151 tok | 4/4 · 242 ms · 287 tok |
| iframe-same | 4/4 · 1215 ms · 814 tok | 4/4 · 972 ms · 380 tok | 4/4 · 232 ms · 351 tok | 4/4 · 470 ms · 316 tok |
| iframe-cross | 4/4 · 1231 ms · 783 tok | 4/4 · 956 ms · 357 tok | 4/4 · 236 ms · 350 tok | 4/4 · 1091 ms · 355 tok |
| iframe-nested | 4/4 · 656 ms · 575 tok | 4/4 · 594 ms · 253 tok | 4/4 · 192 ms · 177 tok | 4/4 · 998 ms · 273 tok |
| alert | 4/4 · 573 ms · 504 tok | 4/4 · 411 ms · 213 tok | 4/4 · 166 ms · 286 tok | 4/4 · 243 ms · 468 tok |
| confirm | 4/4 · 577 ms · 505 tok | 4/4 · 429 ms · 213 tok | 4/4 · 196 ms · 352 tok | 4/4 · 252 ms · 475 tok |
| prompt | 4/4 · 568 ms · 501 tok | 4/4 · 442 ms · 216 tok | 4/4 · 165 ms · 348 tok | 4/4 · 247 ms · 466 tok |
| popup | 4/4 · 1155 ms · 1025 tok | 4/4 · 1129 ms · 420 tok | 4/4 · 375 ms · 735 tok | 4/4 · 512 ms · 584 tok |
| blank-link | 4/4 · 603 ms · 891 tok | 4/4 · 666 ms · 460 tok | 4/4 · 274 ms · 600 tok | 4/4 · 276 ms · 691 tok |
| upload | 4/4 · 1384 ms · 601 tok | 4/4 · 467 ms · 179 tok | 4/4 · 407 ms · 160 tok | 4/4 · 361 ms · 358 tok |
| upload-hidden | 4/4 · 1393 ms · 605 tok | 4/4 · 752 ms · 170 tok | 4/4 · 438 ms · 179 tok | 4/4 · 567 ms · 347 tok |
| download | 4/4 · 1084 ms · 491 tok | 4/4 · 4037 ms · 157 tok | 0/4 | 4/4 · 961 ms · 443 tok |
| spa-delayed | 4/4 · 1896 ms · 797 tok | 4/4 · 1937 ms · 338 tok | 4/4 · 1729 ms · 168 tok | 0/4 |
| spa-route | 4/4 · 1105 ms · 834 tok | 4/4 · 1022 ms · 393 tok | 4/4 · 248 ms · 331 tok | 4/4 · 312 ms · 308 tok |
| virtual-list | 0/4 | 0/4 | 2/4 · 465 ms · 2261 tok | 0/4 |
| scroll-container | 4/4 · 569 ms · 536 tok | 4/4 · 1000 ms · 157 tok | 4/4 · 282 ms · 163 tok | 4/4 · 316 ms · 244 tok |
| infinite-scroll | 4/4 · 12149 ms · 11743 tok | 2/4 · 6754 ms · 6259 tok | 0/4 | 0/4 |
| select | 4/4 · 50 ms · 539 tok | 4/4 · 513 ms · 191 tok | 4/4 · 100 ms · 207 tok | 4/4 · 33 ms · 258 tok |
| combobox | 4/4 · 580 ms · 648 tok | 0/4 | 4/4 · 241 ms · 330 tok | 4/4 · 315 ms · 309 tok |
| date | 4/4 · 45 ms · 322 tok | 4/4 · 506 ms · 270 tok | 0/4 | 4/4 · 46 ms · 271 tok |
| contenteditable | 4/4 · 45 ms · 313 tok | 4/4 · 564 ms · 131 tok | 4/4 · 100 ms · 149 tok | 4/4 · 235 ms · 246 tok |
| checkbox-radio | 4/4 · 1106 ms · 1103 tok | 4/4 · 1066 ms · 279 tok | 4/4 · 236 ms · 363 tok | 4/4 · 339 ms · 335 tok |
| form-long | 4/4 · 1516 ms · 4575 tok | 4/4 · 7684 ms · 3500 tok | 0/4 | 4/4 · 730 ms · 799 tok |
| textarea-replace | 4/4 · 46 ms · 345 tok | 4/4 · 562 ms · 154 tok | 4/4 · 101 ms · 154 tok | 4/4 · 240 ms · 250 tok |
| placeholder | 4/4 · 562 ms · 440 tok | 4/4 · 773 ms · 134 tok | 4/4 · 127 ms · 273 tok | 4/4 · 243 ms · 266 tok |
| otp | 4/4 · 75 ms · 1669 tok | 4/4 · 3763 ms · 959 tok | 4/4 · 363 ms · 1318 tok | 4/4 · 352 ms · 581 tok |
| drag-html5 | 4/4 · 615 ms · 465 tok | 4/4 · 1046 ms · 146 tok | 4/4 · 267 ms · 175 tok | 4/4 · 533 ms · 247 tok |
| drag-pointer | 4/4 · 615 ms · 469 tok | 4/4 · 1124 ms · 145 tok | 4/4 · 1152 ms · 177 tok | 4/4 · 1806 ms · 242 tok |
| hover-menu | 4/4 · 596 ms · 882 tok | 4/4 · 1250 ms · 285 tok | 4/4 · 230 ms · 321 tok | 4/4 · 325 ms · 297 tok |
| hover-tooltip | 4/4 · 76 ms · 629 tok | 4/4 · 728 ms · 235 tok | 4/4 · 157 ms · 166 tok | 4/4 · 237 ms · 401 tok |
| context-menu | 4/4 · 1094 ms · 730 tok | no tool | 4/4 · 250 ms · 321 tok | 4/4 · 320 ms · 314 tok |
| double-click | 4/4 · 576 ms · 682 tok | 0/4 | 4/4 · 190 ms · 317 tok | 4/4 · 266 ms · 319 tok |
| keyboard-shortcut | 4/4 · 557 ms · 612 tok | 4/4 · 967 ms · 175 tok | 4/4 · 151 ms · 396 tok | 4/4 · 244 ms · 297 tok |
| network-body | 4/4 · 1087 ms · 723 tok | 4/4 · 655 ms · 691 tok | 0/4 | 4/4 · 636 ms · 696 tok |
| console | 4/4 · 571 ms · 527 tok | 4/4 · 643 ms · 202 tok | 4/4 · 176 ms · 437 tok | 4/4 · 246 ms · 315 tok |
| read-article | 4/4 · 33 ms · 3335 tok | 4/4 · 148 ms · 3088 tok | 4/4 · 72 ms · 2754 tok | 4/4 · 29 ms · 3153 tok |
| copy-between-pages | 4/4 · 83 ms · 642 tok | 4/4 · 690 ms · 323 tok | 4/4 · 172 ms · 164 tok | 4/4 · 379 ms · 601 tok |
| pdf | 4/4 · 115 ms · 239 tok | no tool | 4/4 · 175 ms · 60 tok | 4/4 · 115 ms · 257 tok |
| screenshot | 4/4 · 80 ms · 441 tok | 4/4 · 709 ms · 206 tok | 0/4 | 4/4 · 2170 ms · 404 tok |
| delayed-enable | 4/4 · 1889 ms · 439 tok | 4/4 · 1621 ms · 139 tok | 0/4 | 0/4 |
| rerender | 4/4 · 569 ms · 465 tok | 0/4 | 4/4 · 149 ms · 172 tok | 4/4 · 244 ms · 245 tok |
| animation-appear | 4/4 · 762 ms · 599 tok | 4/4 · 2407 ms · 152 tok | 4/4 · 2112 ms · 157 tok | 0/4 |

## Failures

- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 download / agent-browser: no downloaded CSV among 0 new files — ToolError: Download was canceled
- own r1 spa-delayed / NexusBrowser: value not in the answer
- own r1 virtual-list / NexusBrowser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r1 virtual-list / agent-browser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r1 infinite-scroll / agent-browser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- own r1 infinite-scroll / NexusBrowser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- own r1 combobox / Chrome DevTools MCP: city = (none) — ToolError: option "Paris" not found in the snapshot
- own r1 date / agent-browser: date = (none) — ToolError: textbox "Delivery date" not found in the snapshot
- own r1 form-long / agent-browser: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"","news":false,"contact":null} — ToolError: textbox "Birth date" not found in the snapshot
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 double-click / Chrome DevTools MCP: cell = (none) — ToolError: gridcell "Cell B2" not found in the snapshot
- own r1 network-body / agent-browser: value not in the answer
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 screenshot / agent-browser: no PNG among 0 new files — ToolError: img "Sales chart" not found in the snapshot
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e346' is disabled, so the click would not reach it
- own r1 delayed-enable / NexusBrowser: generate: 0 trusted / 0 clicks
- own r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 107_3. The element did not become interactive within the configured timeout.
- own r1 animation-appear / NexusBrowser: next: 0 trusted / 0 clicks — ToolError: {"status":"error","error":"No element matches the locator {\"role\":\"button\",\"name\":\"Next step\",\"exact\":true}. browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers. Nothing was done.","outcome":"not_done","retry_safe":true}
- own r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r2 download / agent-browser: no downloaded CSV among 0 new files — ToolError: Download was canceled
- own r2 spa-delayed / NexusBrowser: value not in the answer
- own r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f76e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r2 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r2 virtual-list / agent-browser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r2 virtual-list / NexusBrowser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- own r2 infinite-scroll / agent-browser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- own r2 infinite-scroll / NexusBrowser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- own r2 combobox / Chrome DevTools MCP: city = (none) — ToolError: option "Paris" not found in the snapshot
- own r2 date / agent-browser: date = (none) — ToolError: textbox "Delivery date" not found in the snapshot
- own r2 form-long / agent-browser: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"","news":false,"contact":null} — ToolError: textbox "Birth date" not found in the snapshot
- own r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r2 double-click / Chrome DevTools MCP: cell = (none) — ToolError: gridcell "Cell B2" not found in the snapshot
- own r2 network-body / agent-browser: value not in the answer
- own r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r2 screenshot / agent-browser: no PNG among 0 new files — ToolError: img "Sales chart" not found in the snapshot
- own r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e698' is disabled, so the click would not reach it
- own r2 delayed-enable / NexusBrowser: generate: 0 trusted / 0 clicks
- own r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 221_3. The element did not become interactive within the configured timeout.
- own r2 animation-appear / NexusBrowser: next: 0 trusted / 0 clicks — ToolError: {"status":"error","error":"No element matches the locator {\"role\":\"button\",\"name\":\"Next step\",\"exact\":true}. browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers. Nothing was done.","outcome":"not_done","retry_safe":true}
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 download / agent-browser: no downloaded CSV among 0 new files — ToolError: Download was canceled
- shared r1 spa-delayed / NexusBrowser: value not in the answer
- shared r1 virtual-list / NexusBrowser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 infinite-scroll / agent-browser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 infinite-scroll / NexusBrowser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 combobox / Chrome DevTools MCP: city = (none) — ToolError: option "Paris" not found in the snapshot
- shared r1 date / agent-browser: date = (none) — ToolError: textbox "Delivery date" not found in the snapshot
- shared r1 form-long / agent-browser: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"","news":false,"contact":null} — ToolError: textbox "Birth date" not found in the snapshot
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 double-click / Chrome DevTools MCP: cell = (none) — ToolError: gridcell "Cell B2" not found in the snapshot
- shared r1 network-body / agent-browser: value not in the answer
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 screenshot / agent-browser: no PNG among 0 new files — ToolError: img "Sales chart" not found in the snapshot
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e933' is disabled, so the click would not reach it
- shared r1 delayed-enable / NexusBrowser: generate: 0 trusted / 0 clicks
- shared r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 123_3. The element did not become interactive within the configured timeout.
- shared r1 animation-appear / NexusBrowser: next: 0 trusted / 0 clicks — ToolError: {"status":"error","error":"No element matches the locator {\"role\":\"button\",\"name\":\"Next step\",\"exact\":true}. browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers. Nothing was done.","outcome":"not_done","retry_safe":true}
- shared r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r2 download / agent-browser: no downloaded CSV among 0 new files — ToolError: Download was canceled
- shared r2 spa-delayed / NexusBrowser: value not in the answer
- shared r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f74e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r2 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r2 virtual-list / NexusBrowser: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r2 infinite-scroll / agent-browser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 infinite-scroll / NexusBrowser: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 combobox / Chrome DevTools MCP: city = (none) — ToolError: option "Paris" not found in the snapshot
- shared r2 date / agent-browser: date = (none) — ToolError: textbox "Delivery date" not found in the snapshot
- shared r2 form-long / agent-browser: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"","news":false,"contact":null} — ToolError: textbox "Birth date" not found in the snapshot
- shared r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r2 double-click / Chrome DevTools MCP: cell = (none) — ToolError: gridcell "Cell B2" not found in the snapshot
- shared r2 network-body / agent-browser: value not in the answer
- shared r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r2 screenshot / agent-browser: no PNG among 0 new files — ToolError: img "Sales chart" not found in the snapshot
- shared r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1168' is disabled, so the click would not reach it
- shared r2 delayed-enable / NexusBrowser: generate: 0 trusted / 0 clicks
- shared r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 253_3. The element did not become interactive within the configured timeout.
- shared r2 animation-appear / NexusBrowser: next: 0 trusted / 0 clicks — ToolError: {"status":"error","error":"No element matches the locator {\"role\":\"button\",\"name\":\"Next step\",\"exact\":true}. browser_find with a looser locator (role only) or browser_interactive_map lists what the page offers. Nothing was done.","outcome":"not_done","retry_safe":true}
