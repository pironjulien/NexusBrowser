# NexusBrowserCompare summary

Run 2026-12-18T15:06:03.9878896Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.42.5
- Playwright MCP: 1.67.0-alpha-2026-12-17
- Chrome DevTools MCP: 1.17.0
- agent-browser: 0.45.1

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 48/54 | 3 | 0 | 601 (560–1104) | 4 | 475 | – |
| own | Chrome DevTools MCP | 48/54 | 4 | 2 | 486 (407–669) | 4 | 189 | – |
| own | agent-browser | 46/54 | 2 | 0 | 232 (191–340) | 4 | 83 | – |
| own | NexusBrowser | 50/54 | 4 | 0 | 302 (260–567) | 4 | 236 | – |
| shared | Playwright MCP | 48/54 | 3 | 0 | 613 (559–1289) | 4 | 715 | 3/53 |
| shared | Chrome DevTools MCP | 46/54 | 4 | 2 | 465 (386–626) | 4 | 226 | 3/53 |
| shared | agent-browser | 46/54 | 1 | 0 | 224 (144–273) | 4 | 81 | 2/4 |
| shared | NexusBrowser | 51/54 | 3 | 0 | 310 (253–481) | 4 | 238 | 0/53 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | NexusBrowser |
|---|---|---|---|---|
| click | 2/2 · 1085 ms · 483 tok | 2/2 · 442 ms · 135 tok | 2/2 · 176 ms · 92 tok | 2/2 · 285 ms · 161 tok |
| click-offscreen | 2/2 · 579 ms · 433 tok | 2/2 · 421 ms · 136 tok | 2/2 · 280 ms · 43 tok | 2/2 · 250 ms · 165 tok |
| covered | 2/2 · 6108 ms · 1436 tok | 2/2 · 5633 ms · 380 tok | 2/2 · 323 ms · 153 tok | 2/2 · 417 ms · 427 tok |
| modal-blocking | 2/2 · 6098 ms · 1717 tok | 2/2 · 5642 ms · 851 tok | 0/2 | 1/2 · 420 ms · 427 tok |
| shadow-open | 2/2 · 574 ms · 455 tok | 2/2 · 393 ms · 131 tok | 2/2 · 181 ms · 30 tok | 2/2 · 314 ms · 163 tok |
| shadow-closed | 0/2 | 2/2 · 386 ms · 146 tok | 2/2 · 169 ms · 31 tok | 2/2 · 251 ms · 206 tok |
| iframe-same | 2/2 · 982 ms · 802 tok | 2/2 · 1391 ms · 377 tok | 2/2 · 273 ms · 111 tok | 2/2 · 797 ms · 236 tok |
| iframe-cross | 2/2 · 1226 ms · 771 tok | 2/2 · 645 ms · 354 tok | 2/2 · 303 ms · 110 tok | 2/2 · 921 ms · 274 tok |
| iframe-nested | 2/2 · 639 ms · 566 tok | 2/2 · 424 ms · 250 tok | 2/2 · 201 ms · 57 tok | 2/2 · 395 ms · 194 tok |
| alert | 2/2 · 577 ms · 492 tok | 2/2 · 176 ms · 207 tok | 2/2 · 159 ms · 163 tok | 2/2 · 246 ms · 330 tok |
| confirm | 2/2 · 557 ms · 493 tok | 2/2 · 172 ms · 207 tok | 2/2 · 156 ms · 193 tok | 2/2 · 250 ms · 335 tok |
| prompt | 2/2 · 567 ms · 489 tok | 2/2 · 179 ms · 210 tok | 2/2 · 157 ms · 191 tok | 2/2 · 251 ms · 334 tok |
| popup | 2/2 · 1149 ms · 1004 tok | 2/2 · 666 ms · 411 tok | 2/2 · 364 ms · 441 tok | 2/2 · 526 ms · 505 tok |
| blank-link | 2/2 · 618 ms · 892 tok | 2/2 · 407 ms · 449 tok | 2/2 · 259 ms · 426 tok | 2/2 · 281 ms · 627 tok |
| upload | 2/2 · 1390 ms · 587 tok | 2/2 · 466 ms · 172 tok | 2/2 · 446 ms · 39 tok | 2/2 · 364 ms · 276 tok |
| upload-hidden | 2/2 · 1382 ms · 591 tok | 2/2 · 479 ms · 163 tok | 2/2 · 475 ms · 58 tok | 2/2 · 568 ms · 266 tok |
| download | 2/2 · 1082 ms · 482 tok | 2/2 · 3794 ms · 154 tok | 2/2 · 223 ms · 36 tok | 2/2 · 1086 ms · 361 tok |
| spa-delayed | 2/2 · 1893 ms · 779 tok | 2/2 · 1676 ms · 335 tok | 2/2 · 1734 ms · 47 tok | 2/2 · 1863 ms · 361 tok |
| spa-route | 2/2 · 1103 ms · 819 tok | 2/2 · 634 ms · 390 tok | 2/2 · 263 ms · 91 tok | 2/2 · 293 ms · 228 tok |
| virtual-list | 0/2 | 1/2 · 6548 ms · 6004 tok | 2/2 · 1360 ms · 3147 tok | 2/2 · 2681 ms · 3247 tok |
| scroll-container | 2/2 · 567 ms · 527 tok | 2/2 · 402 ms · 154 tok | 2/2 · 159 ms · 43 tok | 2/2 · 371 ms · 164 tok |
| infinite-scroll | 2/2 · 12669 ms · 11680 tok | 1/2 · 4097 ms · 11989 tok | 2/2 · 1110 ms · 8099 tok | 2/2 · 4248 ms · 3195 tok |
| select | 2/2 · 51 ms · 530 tok | 2/2 · 380 ms · 188 tok | 2/2 · 140 ms · 84 tok | 2/2 · 98 ms · 178 tok |
| combobox | 2/2 · 692 ms · 636 tok | 2/2 · 619 ms · 458 tok | 2/2 · 233 ms · 90 tok | 2/2 · 291 ms · 229 tok |
| date | 2/2 · 44 ms · 316 tok | 2/2 · 379 ms · 267 tok | 2/2 · 126 ms · 223 tok | 2/2 · 48 ms · 192 tok |
| contenteditable | 2/2 · 46 ms · 307 tok | 2/2 · 390 ms · 128 tok | 2/2 · 140 ms · 29 tok | 2/2 · 248 ms · 166 tok |
| checkbox-radio | 2/2 · 1099 ms · 1088 tok | 2/2 · 615 ms · 276 tok | 2/2 · 232 ms · 123 tok | 2/2 · 310 ms · 256 tok |
| form-long | 2/2 · 1909 ms · 4539 tok | 2/2 · 6501 ms · 3497 tok | 2/2 · 768 ms · 2263 tok | 2/2 · 1076 ms · 719 tok |
| textarea-replace | 2/2 · 49 ms · 339 tok | 2/2 · 394 ms · 151 tok | 2/2 · 152 ms · 34 tok | 2/2 · 315 ms · 170 tok |
| placeholder | 2/2 · 557 ms · 431 tok | 2/2 · 607 ms · 131 tok | 2/2 · 207 ms · 32 tok | 2/2 · 253 ms · 186 tok |
| otp | 2/2 · 79 ms · 1648 tok | 2/2 · 3455 ms · 956 tok | 2/2 · 596 ms · 598 tok | 2/2 · 390 ms · 502 tok |
| drag-html5 | 2/2 · 602 ms · 456 tok | 2/2 · 474 ms · 143 tok | 2/2 · 241 ms · 44 tok | 2/2 · 492 ms · 167 tok |
| drag-pointer | 2/2 · 603 ms · 460 tok | 2/2 · 472 ms · 142 tok | 2/2 · 240 ms · 46 tok | 2/2 · 823 ms · 161 tok |
| hover-menu | 2/2 · 593 ms · 867 tok | 2/2 · 628 ms · 282 tok | 2/2 · 190 ms · 80 tok | 2/2 · 268 ms · 218 tok |
| hover-tooltip | 2/2 · 69 ms · 616 tok | 2/2 · 395 ms · 231 tok | 2/2 · 124 ms · 45 tok | 2/2 · 238 ms · 320 tok |
| context-menu | 2/2 · 1099 ms · 715 tok | no tool | 2/2 · 230 ms · 81 tok | 2/2 · 271 ms · 234 tok |
| double-click | 2/2 · 574 ms · 670 tok | 2/2 · 611 ms · 435 tok | 2/2 · 231 ms · 77 tok | 2/2 · 289 ms · 239 tok |
| keyboard-shortcut | 2/2 · 563 ms · 603 tok | 2/2 · 836 ms · 172 tok | 2/2 · 283 ms · 34 tok | 2/2 · 255 ms · 216 tok |
| network-body | 2/2 · 1084 ms · 712 tok | 2/2 · 403 ms · 688 tok | 2/2 · 220 ms · 979 tok | 2/2 · 272 ms · 567 tok |
| console | 2/2 · 582 ms · 517 tok | 2/2 · 396 ms · 200 tok | 2/2 · 167 ms · 252 tok | 2/2 · 263 ms · 236 tok |
| read-article | 2/2 · 37 ms · 3330 tok | 2/2 · 157 ms · 3085 tok | 2/2 · 103 ms · 2755 tok | 2/2 · 33 ms · 3072 tok |
| copy-between-pages | 2/2 · 86 ms · 627 tok | 2/2 · 549 ms · 317 tok | 2/2 · 253 ms · 43 tok | 2/2 · 384 ms · 446 tok |
| pdf | 2/2 · 125 ms · 236 tok | no tool | 2/2 · 186 ms · 56 tok | 2/2 · 134 ms · 175 tok |
| screenshot | 2/2 · 86 ms · 435 tok | 2/2 · 211 ms · 199 tok | 2/2 · 188 ms · 90 tok | 2/2 · 1743 ms · 322 tok |
| delayed-enable | 2/2 · 1868 ms · 430 tok | 2/2 · 1466 ms · 136 tok | 0/2 | 2/2 · 2038 ms · 165 tok |
| rerender | 2/2 · 571 ms · 456 tok | 2/2 · 403 ms · 152 tok | 2/2 · 153 ms · 52 tok | 2/2 · 247 ms · 164 tok |
| animation-appear | 2/2 · 770 ms · 587 tok | 2/2 · 441 ms · 149 tok | 2/2 · 388 ms · 37 tok | 2/2 · 266 ms · 186 tok |
| save-pending | 2/2 · 5000 ms · 1395 tok | 0/2 | 0/2 | 2/2 · 3746 ms · 268 tok |
| save-silent | 0/2 | 0/2 | 0/2 | 0/2 |
| user-tab-session | 0/2 | 2/2 · 500 ms · 173 tok | 0/2 | 2/2 · 369 ms · 237 tok |
| webmail-star | 0/2 | 0/2 | 0/2 | 0/2 |
| webmail-trash | 0/2 | 0/2 | 0/2 | 0/2 |
| webmail-refresh | 2/2 · 2025 ms · 1241 tok | 2/2 · 678 ms · 698 tok | 2/2 · 70391 ms · 419 tok | 2/2 · 1568 ms · 336 tok |
| user-tab-busy | 2/2 · 687 ms · 673 tok | 2/2 · 517 ms · 197 tok | 0/2 | 2/2 · 480 ms · 214 tok |

## Failures

- own r1 modal-blocking / NexusBrowser: invoice: 0 trusted / 0 clicks
- own r1 modal-blocking / agent-browser: invoice: 0 trusted / 0 clicks — ToolError: button "Show invoice" not found in the snapshot
- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e343' is disabled, so the click would not reach it
- own r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- own r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- own r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-silent / agent-browser: the change never reached the server (lost by the reload) — ToolError: Timed out after 25000ms waiting for the page to start navigating
- own r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t17 opened in the background. Switch to it with `tab t17`.
- own r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
- own r1 webmail-star / agent-browser: no change on the server
- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-star / Playwright MCP: no change on the server
- own r1 webmail-star / Chrome DevTools MCP: no change on the server
- shared r1 modal-blocking / agent-browser: invoice: 0 trusted / 0 clicks — ToolError: button "Show invoice" not found in the snapshot
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e748' is disabled, so the click would not reach it
- shared r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- shared r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- shared r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-silent / agent-browser: the change never reached the server (lost by the reload) — ToolError: Timed out after 25000ms waiting for the page to start navigating
- shared r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t6 opened in the background. Switch to it with `tab t6`.
- shared r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
- shared r1 webmail-star / agent-browser: no change on the server — ToolError: Timed out after 25000ms waiting for the page to start navigating
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-star / Playwright MCP: no change on the server
- shared r1 webmail-star / Chrome DevTools MCP: no change on the server
- own r1 webmail-trash / Playwright MCP: no change on the server
- own r1 webmail-trash / Chrome DevTools MCP: no change on the server
- own r1 webmail-trash / agent-browser: no change on the server — ToolError: Cannot close the last tab
- own r1 webmail-trash / NexusBrowser: no change on the server
- own r1 user-tab-busy / agent-browser: agent's tab: save-settings: 1 trusted / 1 clicks; person's tab: 0 clicks, left, now at http://127.0.0.1:18931/p/project?t=user-tab-busy-agent-own-1-9; chrome: no extension
- shared r1 webmail-trash / Playwright MCP: no change on the server
- shared r1 webmail-trash / Chrome DevTools MCP: no change on the server
- shared r1 webmail-trash / agent-browser: no change on the server
- shared r1 webmail-trash / NexusBrowser: no change on the server
- shared r1 user-tab-busy / agent-browser: precondition not met: the person's tab never had the focus (page: false/visible; chrome: no extension) — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t3 opened in the background. Switch to it with `tab t3`.
