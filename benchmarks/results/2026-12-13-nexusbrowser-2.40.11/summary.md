# NexusBrowserCompare summary

Run 2026-12-13T23:00:18.4238393Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.40.11
- Playwright MCP: 1.66.0-alpha-2026-12-10
- Chrome DevTools MCP: 1.16.0
- agent-browser: 0.45.0

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 135/141 | 0 | 0 | 589 (558–1094) | 4 | 463 | – |
| own | Chrome DevTools MCP | 131/141 | 1 | 6 | 826 (599–1199) | 4 | 191 | – |
| own | agent-browser | 135/141 | 3 | 0 | 226 (150–341) | 4 | 286 | – |
| own | NexusBrowser | 141/141 | 0 | 0 | 313 (245–951) | 4 | 233 | – |
| shared | Playwright MCP | 135/141 | 0 | 0 | 601 (557–1114) | 4 | 735 | 3 |
| shared | Chrome DevTools MCP | 126/141 | 0 | 6 | 831 (584–1159) | 4 | 240 | 3 |
| shared | agent-browser | 135/141 | 3 | 0 | 263 (168–368) | 4 | 289 | 141 |
| shared | NexusBrowser | 141/141 | 0 | 0 | 358 (247–961) | 4 | 237 | 0 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| click | 6/6 · 571 ms · 492 tok | 6/6 · 655 ms · 138 tok | 6/6 · 144 ms · 159 tok | 6/6 · 248 ms · 161 tok |
| click-offscreen | 6/6 · 569 ms · 442 tok | 6/6 · 820 ms · 139 tok | 6/6 · 262 ms · 151 tok | 6/6 · 251 ms · 165 tok |
| covered | 6/6 · 6111 ms · 1454 tok | 6/6 · 5980 ms · 383 tok | 6/6 · 336 ms · 393 tok | 6/6 · 1680 ms · 385 tok |
| modal-blocking | 6/6 · 6125 ms · 1741 tok | 6/6 · 5991 ms · 854 tok | 6/6 · 347 ms · 520 tok | 6/6 · 1687 ms · 426 tok |
| shadow-open | 6/6 · 568 ms · 464 tok | 6/6 · 646 ms · 134 tok | 6/6 · 150 ms · 150 tok | 6/6 · 246 ms · 162 tok |
| shadow-closed | 0/6 | 6/6 · 541 ms · 149 tok | 6/6 · 102 ms · 151 tok | 6/6 · 239 ms · 205 tok |
| iframe-same | 6/6 · 714 ms · 814 tok | 6/6 · 968 ms · 380 tok | 6/6 · 233 ms · 351 tok | 6/6 · 433 ms · 235 tok |
| iframe-cross | 6/6 · 1228 ms · 783 tok | 6/6 · 932 ms · 357 tok | 6/6 · 249 ms · 350 tok | 6/6 · 1114 ms · 273 tok |
| iframe-nested | 6/6 · 663 ms · 575 tok | 5/6 · 627 ms · 267 tok | 6/6 · 226 ms · 177 tok | 6/6 · 995 ms · 192 tok |
| alert | 6/6 · 575 ms · 504 tok | 6/6 · 384 ms · 213 tok | 6/6 · 178 ms · 286 tok | 6/6 · 245 ms · 386 tok |
| confirm | 6/6 · 575 ms · 505 tok | 6/6 · 418 ms · 213 tok | 6/6 · 160 ms · 352 tok | 6/6 · 246 ms · 394 tok |
| prompt | 6/6 · 569 ms · 501 tok | 6/6 · 411 ms · 216 tok | 6/6 · 167 ms · 348 tok | 6/6 · 248 ms · 385 tok |
| popup | 6/6 · 1165 ms · 1025 tok | 6/6 · 1144 ms · 420 tok | 6/6 · 419 ms · 737 tok | 6/6 · 522 ms · 504 tok |
| blank-link | 6/6 · 607 ms · 891 tok | 6/6 · 665 ms · 459 tok | 6/6 · 284 ms · 602 tok | 6/6 · 266 ms · 627 tok |
| upload | 6/6 · 1398 ms · 600 tok | 6/6 · 463 ms · 178 tok | 6/6 · 408 ms · 161 tok | 6/6 · 378 ms · 277 tok |
| upload-hidden | 6/6 · 1402 ms · 604 tok | 6/6 · 719 ms · 169 tok | 6/6 · 440 ms · 181 tok | 6/6 · 565 ms · 265 tok |
| download | 6/6 · 1094 ms · 491 tok | 6/6 · 4051 ms · 157 tok | 6/6 · 327 ms · 159 tok | 6/6 · 970 ms · 361 tok |
| spa-delayed | 6/6 · 1889 ms · 796 tok | 6/6 · 1925 ms · 337 tok | 6/6 · 1725 ms · 169 tok | 6/6 · 1855 ms · 360 tok |
| spa-route | 6/6 · 1103 ms · 834 tok | 6/6 · 1033 ms · 393 tok | 6/6 · 254 ms · 336 tok | 6/6 · 333 ms · 227 tok |
| virtual-list | 0/6 | 3/6 · 11082 ms · 6004 tok | 6/6 · 926 ms · 4910 tok | 6/6 · 2175 ms · 3246 tok |
| scroll-container | 6/6 · 573 ms · 536 tok | 6/6 · 993 ms · 157 tok | 6/6 · 244 ms · 165 tok | 6/6 · 311 ms · 164 tok |
| infinite-scroll | 6/6 · 12136 ms · 11743 tok | 3/6 · 6755 ms · 11989 tok | 6/6 · 865 ms · 10377 tok | 6/6 · 1921 ms · 3022 tok |
| select | 6/6 · 48 ms · 539 tok | 6/6 · 526 ms · 191 tok | 6/6 · 101 ms · 210 tok | 6/6 · 84 ms · 177 tok |
| combobox | 6/6 · 588 ms · 648 tok | 6/6 · 928 ms · 461 tok | 6/6 · 236 ms · 334 tok | 6/6 · 314 ms · 228 tok |
| date | 6/6 · 48 ms · 322 tok | 6/6 · 532 ms · 270 tok | 6/6 · 126 ms · 354 tok | 6/6 · 39 ms · 191 tok |
| contenteditable | 6/6 · 44 ms · 313 tok | 6/6 · 553 ms · 131 tok | 6/6 · 100 ms · 151 tok | 6/6 · 235 ms · 165 tok |
| checkbox-radio | 6/6 · 1114 ms · 1103 tok | 6/6 · 1040 ms · 279 tok | 6/6 · 236 ms · 368 tok | 6/6 · 346 ms · 254 tok |
| form-long | 6/6 · 1523 ms · 4575 tok | 6/6 · 7210 ms · 3500 tok | 6/6 · 597 ms · 3307 tok | 6/6 · 731 ms · 717 tok |
| textarea-replace | 6/6 · 47 ms · 345 tok | 6/6 · 568 ms · 154 tok | 6/6 · 100 ms · 156 tok | 6/6 · 240 ms · 170 tok |
| placeholder | 6/6 · 558 ms · 440 tok | 6/6 · 767 ms · 134 tok | 6/6 · 127 ms · 275 tok | 6/6 · 241 ms · 185 tok |
| otp | 6/6 · 81 ms · 1669 tok | 6/6 · 3734 ms · 959 tok | 6/6 · 363 ms · 1342 tok | 6/6 · 360 ms · 500 tok |
| drag-html5 | 6/6 · 610 ms · 465 tok | 6/6 · 1043 ms · 146 tok | 6/6 · 235 ms · 178 tok | 6/6 · 530 ms · 166 tok |
| drag-pointer | 6/6 · 605 ms · 469 tok | 6/6 · 1132 ms · 145 tok | 6/6 · 1151 ms · 180 tok | 6/6 · 1774 ms · 160 tok |
| hover-menu | 6/6 · 602 ms · 882 tok | 6/6 · 1231 ms · 285 tok | 6/6 · 256 ms · 325 tok | 6/6 · 320 ms · 216 tok |
| hover-tooltip | 6/6 · 71 ms · 629 tok | 6/6 · 724 ms · 235 tok | 6/6 · 156 ms · 168 tok | 6/6 · 234 ms · 319 tok |
| context-menu | 6/6 · 1103 ms · 730 tok | no tool | 6/6 · 254 ms · 325 tok | 6/6 · 347 ms · 233 tok |
| double-click | 6/6 · 574 ms · 682 tok | 6/6 · 945 ms · 438 tok | 6/6 · 182 ms · 321 tok | 6/6 · 274 ms · 238 tok |
| keyboard-shortcut | 6/6 · 561 ms · 612 tok | 6/6 · 953 ms · 175 tok | 6/6 · 155 ms · 398 tok | 6/6 · 243 ms · 215 tok |
| network-body | 6/6 · 1076 ms · 723 tok | 6/6 · 655 ms · 692 tok | 0/6 | 6/6 · 520 ms · 567 tok |
| console | 6/6 · 564 ms · 528 tok | 6/6 · 652 ms · 200 tok | 6/6 · 177 ms · 497 tok | 6/6 · 249 ms · 234 tok |
| read-article | 6/6 · 34 ms · 3335 tok | 6/6 · 148 ms · 3088 tok | 6/6 · 74 ms · 2754 tok | 6/6 · 34 ms · 3071 tok |
| copy-between-pages | 6/6 · 82 ms · 641 tok | 6/6 · 677 ms · 324 tok | 6/6 · 174 ms · 167 tok | 6/6 · 379 ms · 443 tok |
| pdf | 6/6 · 115 ms · 239 tok | no tool | 6/6 · 177 ms · 59 tok | 6/6 · 119 ms · 176 tok |
| screenshot | 6/6 · 78 ms · 441 tok | 6/6 · 723 ms · 205 tok | 6/6 · 443 ms · 94 tok | 6/6 · 2206 ms · 323 tok |
| delayed-enable | 6/6 · 1896 ms · 439 tok | 6/6 · 1626 ms · 139 tok | 0/6 | 6/6 · 1883 ms · 165 tok |
| rerender | 6/6 · 569 ms · 465 tok | 0/6 | 6/6 · 144 ms · 175 tok | 6/6 · 244 ms · 163 tok |
| animation-appear | 6/6 · 773 ms · 599 tok | 6/6 · 2407 ms · 152 tok | 6/6 · 2087 ms · 159 tok | 6/6 · 2145 ms · 186 tok |

## Failures

- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 network-body / agent-browser: value not in the answer
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e319' is disabled, so the click would not reach it
- own r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 102_3. The element did not become interactive within the configured timeout.
- own r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r2 iframe-nested / Chrome DevTools MCP: deep: 0 trusted / 0 clicks
- own r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f76e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r2 network-body / agent-browser: value not in the answer
- own r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e636' is disabled, so the click would not reach it
- own r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 212_3. The element did not become interactive within the configured timeout.
- own r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f128e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visi…
- own r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r3 network-body / agent-browser: value not in the answer
- own r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e953' is disabled, so the click would not reach it
- own r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 322_3. The element did not become interactive within the configured timeout.
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 network-body / agent-browser: value not in the answer
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1278' is disabled, so the click would not reach it
- shared r1 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 129_3. The element did not become interactive within the configured timeout.
- shared r2 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r2 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f74e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r2 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r2 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r2 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r2 network-body / agent-browser: value not in the answer
- shared r2 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r2 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1603' is disabled, so the click would not reach it
- shared r2 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 266_3. The element did not become interactive within the configured timeout.
- shared r3 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r3 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r3 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f125e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visibl…
- shared r3 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r3 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r3 network-body / agent-browser: value not in the answer
- shared r3 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r3 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e1928' is disabled, so the click would not reach it
- shared r3 rerender / Chrome DevTools MCP: Bob: 0 — ToolError: Error: Failed to interact with the element with uid 403_3. The element did not become interactive within the configured timeout.
