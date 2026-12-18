# NexusBrowserCompare summary

Run 2026-12-18T19:47:51.3998571Z, Microsoft Windows NT 10.0.26300.0, 14 processors capped at 50 %, Chrome for Testing (chromium-1234), every browser on an invisible desktop.
- NexusBrowser: 2.43.2
- Playwright MCP: 1.67.0-alpha-2026-12-17
- Chrome DevTools MCP: 1.17.0
- agent-browser: 0.45.1
- Playwriter: 0.16.0
- browser-use: 1.0.12

## By tool

| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |
|---|---|---|---|---|---|---|---|---|
| own | Playwright MCP | 48/54 | 3 | 0 | 591 (565–1100) | 4 | 474 | – |
| own | Chrome DevTools MCP | 48/54 | 4 | 2 | 513 (398–658) | 4 | 189 | – |
| own | agent-browser | 46/54 | 1 | 0 | 214 (155–268) | 4 | 83 | – |
| own | Playwriter | 43/54 | 4 | 0 | 2326 (608–4311) | 3 | 21 | – |
| own | browser-use | 42/54 | 10 | 0 | 318 (203–868) | 3 | 57 | – |
| own | NexusBrowser | 51/54 | 3 | 0 | 354 (248–561) | 4 | 204 | – |
| shared | Playwright MCP | 46/51 | 2 | 0 | 593 (559–1141) | 4 | 715 | 2/51 |
| shared | Chrome DevTools MCP | 44/51 | 3 | 2 | 455 (394–630) | 4 | 226 | 2/51 |
| shared | agent-browser | 45/51 | 0 | 0 | 211 (134–263) | 4 | 80 | 1/2 |
| shared | Playwriter | 43/52 | 4 | 0 | 1815 (575–2545) | 3 | 21 | 2/52 |
| shared | browser-use | 40/52 | 10 | 0 | 339 (221–859) | 3 | 57 | 2/52 |
| shared | NexusBrowser | 49/52 | 3 | 0 | 358 (251–555) | 4 | 205 | 0/52 |

Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).

## By scenario (both modes)

| Scenario | Playwright MCP | Chrome DevTools MCP | agent-browser | Playwriter | browser-use | NexusBrowser |
|---|---|---|---|---|---|---|
| click | 2/2 · 580 ms · 483 tok | 2/2 · 403 ms · 135 tok | 2/2 · 149 ms · 92 tok | 2/2 · 1826 ms · 14 tok | 2/2 · 207 ms · 54 tok | 2/2 · 399 ms · 121 tok |
| click-offscreen | 2/2 · 581 ms · 433 tok | 2/2 · 454 ms · 136 tok | 2/2 · 185 ms · 43 tok | 2/2 · 2354 ms · 14 tok | 2/2 · 138 ms · 58 tok | 2/2 · 254 ms · 125 tok |
| covered | 2/2 · 6109 ms · 1436 tok | 2/2 · 5632 ms · 380 tok | 2/2 · 270 ms · 153 tok | 2/2 · 15978 ms · 159 tok | 0/2 | 2/2 · 906 ms · 353 tok |
| modal-blocking | 2/2 · 6110 ms · 1717 tok | 2/2 · 5637 ms · 851 tok | 0/2 | 2/2 · 16399 ms · 156 tok | 0/2 | 2/2 · 512 ms · 353 tok |
| shadow-open | 2/2 · 565 ms · 455 tok | 2/2 · 385 ms · 131 tok | 2/2 · 134 ms · 30 tok | 2/2 · 1791 ms · 14 tok | 2/2 · 161 ms · 55 tok | 2/2 · 244 ms · 123 tok |
| shadow-closed | 0/2 | 2/2 · 384 ms · 146 tok | 2/2 · 134 ms · 31 tok | 0/2 | 2/2 · 469 ms · 56 tok | 2/2 · 244 ms · 205 tok |
| iframe-same | 2/2 · 1219 ms · 802 tok | 2/2 · 1385 ms · 377 tok | 2/2 · 222 ms · 111 tok | 2/2 · 4878 ms · 21 tok | 2/2 · 937 ms · 60 tok | 2/2 · 401 ms · 201 tok |
| iframe-cross | 2/2 · 1210 ms · 771 tok | 2/2 · 655 ms · 354 tok | 2/2 · 242 ms · 110 tok | 2/2 · 2593 ms · 21 tok | 0/2 | 2/2 · 906 ms · 239 tok |
| iframe-nested | 2/2 · 630 ms · 566 tok | 2/2 · 418 ms · 250 tok | 2/2 · 164 ms · 57 tok | 0/2 | 0/2 | 2/2 · 389 ms · 158 tok |
| alert | 2/2 · 572 ms · 492 tok | 2/2 · 180 ms · 207 tok | 2/2 · 118 ms · 163 tok | 2/2 · 830 ms · 14 tok | 2/2 · 20181 ms · 181 tok | 2/2 · 364 ms · 324 tok |
| confirm | 2/2 · 564 ms · 493 tok | 2/2 · 170 ms · 207 tok | 2/2 · 116 ms · 193 tok | 2/2 · 1563 ms · 14 tok | 2/2 · 20219 ms · 185 tok | 2/2 · 302 ms · 330 tok |
| prompt | 2/2 · 567 ms · 489 tok | 2/2 · 172 ms · 210 tok | 2/2 · 117 ms · 191 tok | 2/2 · 1322 ms · 14 tok | 2/2 · 20186 ms · 188 tok | 2/2 · 240 ms · 329 tok |
| popup | 2/2 · 1152 ms · 1004 tok | 2/2 · 652 ms · 411 tok | 2/2 · 332 ms · 441 tok | 0/2 | 2/2 · 310 ms · 78 tok | 2/2 · 635 ms · 425 tok |
| blank-link | 2/2 · 598 ms · 890 tok | 2/2 · 409 ms · 451 tok | 2/2 · 238 ms · 433 tok | 2/2 · 663 ms · 122 tok | 2/2 · 302 ms · 91 tok | 2/2 · 274 ms · 578 tok |
| upload | 2/2 · 1387 ms · 587 tok | 2/2 · 457 ms · 172 tok | 2/2 · 439 ms · 39 tok | 2/2 · 596 ms · 14 tok | 2/2 · 446 ms · 52 tok | 2/2 · 359 ms · 274 tok |
| upload-hidden | 2/2 · 1400 ms · 591 tok | 2/2 · 473 ms · 163 tok | 2/2 · 464 ms · 58 tok | 2/2 · 642 ms · 14 tok | 2/2 · 632 ms · 53 tok | 2/2 · 573 ms · 264 tok |
| download | 2/2 · 1087 ms · 482 tok | 2/2 · 3793 ms · 154 tok | 2/2 · 224 ms · 36 tok | 2/2 · 1226 ms · 312 tok | 2/2 · 1137 ms · 48 tok | 2/2 · 960 ms · 321 tok |
| spa-delayed | 2/2 · 1889 ms · 777 tok | 2/2 · 1680 ms · 336 tok | 2/2 · 1702 ms · 47 tok | 2/2 · 3411 ms · 43 tok | 2/2 · 2269 ms · 71 tok | 2/2 · 1824 ms · 325 tok |
| spa-route | 2/2 · 1094 ms · 819 tok | 2/2 · 620 ms · 390 tok | 2/2 · 221 ms · 91 tok | 2/2 · 2624 ms · 21 tok | 2/2 · 178 ms · 54 tok | 2/2 · 355 ms · 158 tok |
| virtual-list | 0/2 | 1/2 · 6568 ms · 6004 tok | 2/2 · 1307 ms · 3147 tok | 2/2 · 31041 ms · 232 tok | 2/2 · 12784 ms · 111 tok | 2/2 · 2158 ms · 3208 tok |
| scroll-container | 2/2 · 568 ms · 527 tok | 2/2 · 446 ms · 154 tok | 2/2 · 155 ms · 43 tok | 2/2 · 558 ms · 14 tok | 2/2 · 127 ms · 54 tok | 2/2 · 305 ms · 124 tok |
| infinite-scroll | 2/2 · 12131 ms · 11680 tok | 1/2 · 4083 ms · 11989 tok | 2/2 · 1054 ms · 8099 tok | 2/2 · 23902 ms · 187 tok | 2/2 · 10728 ms · 105 tok | 2/2 · 2653 ms · 2983 tok |
| select | 2/2 · 48 ms · 530 tok | 2/2 · 383 ms · 188 tok | 2/2 · 134 ms · 84 tok | 2/2 · 298 ms · 16 tok | 2/2 · 319 ms · 52 tok | 2/2 · 95 ms · 176 tok |
| combobox | 2/2 · 585 ms · 636 tok | 2/2 · 617 ms · 458 tok | 2/2 · 232 ms · 90 tok | 2/2 · 2837 ms · 21 tok | 2/2 · 231 ms · 58 tok | 2/2 · 787 ms · 192 tok |
| date | 2/2 · 44 ms · 316 tok | 2/2 · 377 ms · 267 tok | 2/2 · 117 ms · 223 tok | 2/2 · 296 ms · 14 tok | 0/2 | 2/2 · 48 ms · 189 tok |
| contenteditable | 2/2 · 45 ms · 307 tok | 2/2 · 397 ms · 128 tok | 2/2 · 134 ms · 29 tok | 2/2 · 2338 ms · 14 tok | 2/2 · 618 ms · 54 tok | 2/2 · 246 ms · 164 tok |
| checkbox-radio | 2/2 · 1093 ms · 1088 tok | 2/2 · 635 ms · 276 tok | 2/2 · 224 ms · 123 tok | 2/2 · 3870 ms · 21 tok | 2/2 · 224 ms · 56 tok | 2/2 · 314 ms · 185 tok |
| form-long | 2/2 · 1779 ms · 4539 tok | 2/2 · 7189 ms · 3497 tok | 2/2 · 749 ms · 2263 tok | 2/2 · 10113 ms · 65 tok | 0/2 | 2/2 · 577 ms · 640 tok |
| textarea-replace | 2/2 · 49 ms · 339 tok | 2/2 · 402 ms · 151 tok | 2/2 · 134 ms · 34 tok | 2/2 · 1335 ms · 14 tok | 2/2 · 344 ms · 54 tok | 2/2 · 247 ms · 168 tok |
| placeholder | 2/2 · 558 ms · 431 tok | 2/2 · 609 ms · 131 tok | 2/2 · 199 ms · 32 tok | 2/2 · 1559 ms · 21 tok | 2/2 · 329 ms · 52 tok | 2/2 · 253 ms · 184 tok |
| otp | 2/2 · 82 ms · 1648 tok | 2/2 · 3462 ms · 956 tok | 2/2 · 581 ms · 598 tok | 2/2 · 9831 ms · 49 tok | 2/2 · 560 ms · 69 tok | 2/2 · 525 ms · 499 tok |
| drag-html5 | 2/2 · 601 ms · 456 tok | 2/2 · 465 ms · 143 tok | 2/2 · 289 ms · 44 tok | 2/2 · 3902 ms · 14 tok | 2/2 · 239 ms · 55 tok | 2/2 · 493 ms · 166 tok |
| drag-pointer | 2/2 · 598 ms · 460 tok | 2/2 · 500 ms · 142 tok | 2/2 · 235 ms · 46 tok | 2/2 · 4619 ms · 14 tok | 2/2 · 3437 ms · 52 tok | 2/2 · 833 ms · 160 tok |
| hover-menu | 2/2 · 597 ms · 867 tok | 2/2 · 629 ms · 282 tok | 2/2 · 181 ms · 80 tok | 2/2 · 2109 ms · 21 tok | 2/2 · 267 ms · 54 tok | 2/2 · 282 ms · 158 tok |
| hover-tooltip | 2/2 · 68 ms · 615 tok | 2/2 · 401 ms · 234 tok | 2/2 · 117 ms · 44 tok | 2/2 · 1842 ms · 35 tok | 2/2 · 189 ms · 67 tok | 2/2 · 240 ms · 300 tok |
| context-menu | 2/2 · 1096 ms · 715 tok | no tool | 2/2 · 221 ms · 81 tok | 2/2 · 1840 ms · 21 tok | 2/2 · 204 ms · 56 tok | 2/2 · 287 ms · 171 tok |
| double-click | 2/2 · 577 ms · 670 tok | 2/2 · 616 ms · 435 tok | 2/2 · 235 ms · 77 tok | 2/2 · 3341 ms · 21 tok | 2/2 · 322 ms · 56 tok | 2/2 · 282 ms · 215 tok |
| keyboard-shortcut | 2/2 · 562 ms · 603 tok | 2/2 · 842 ms · 172 tok | 2/2 · 262 ms · 34 tok | 2/2 · 2602 ms · 28 tok | 2/2 · 317 ms · 58 tok | 2/2 · 250 ms · 214 tok |
| network-body | 2/2 · 1089 ms · 711 tok | 2/2 · 406 ms · 688 tok | 2/2 · 207 ms · 978 tok | 2/2 · 1338 ms · 112 tok | 2/2 · 408 ms · 132 tok | 2/2 · 264 ms · 531 tok |
| console | 2/2 · 570 ms · 517 tok | 2/2 · 393 ms · 199 tok | 2/2 · 158 ms · 251 tok | 2/2 · 807 ms · 36 tok | 2/2 · 211 ms · 64 tok | 2/2 · 251 ms · 199 tok |
| read-article | 2/2 · 32 ms · 3329 tok | 2/2 · 145 ms · 3087 tok | 2/2 · 69 ms · 2755 tok | 2/2 · 287 ms · 4438 tok | 2/2 · 170 ms · 2180 tok | 2/2 · 33 ms · 3072 tok |
| copy-between-pages | 2/2 · 74 ms · 626 tok | 2/2 · 537 ms · 318 tok | 2/2 · 200 ms · 45 tok | 2/2 · 551 ms · 39 tok | 2/2 · 445 ms · 118 tok | 2/2 · 386 ms · 436 tok |
| pdf | 2/2 · 122 ms · 236 tok | no tool | 2/2 · 191 ms · 56 tok | 2/2 · 344 ms · 14 tok | 2/2 · 197 ms · 49 tok | 2/2 · 134 ms · 173 tok |
| screenshot | 2/2 · 86 ms · 435 tok | 2/2 · 198 ms · 199 tok | 2/2 · 157 ms · 90 tok | 1/2 · 2430 ms · 14 tok | 2/2 · 264 ms · 47 tok | 2/2 · 1617 ms · 320 tok |
| delayed-enable | 2/2 · 1888 ms · 430 tok | 2/2 · 1459 ms · 136 tok | 0/2 | 2/2 · 2839 ms · 14 tok | 2/2 · 2014 ms · 56 tok | 2/2 · 1856 ms · 130 tok |
| rerender | 2/2 · 561 ms · 456 tok | 2/2 · 395 ms · 152 tok | 2/2 · 279 ms · 52 tok | 1/2 · 292 ms · 14 tok | 2/2 · 83 ms · 53 tok | 2/2 · 254 ms · 124 tok |
| animation-appear | 2/2 · 781 ms · 587 tok | 2/2 · 429 ms · 149 tok | 2/2 · 371 ms · 37 tok | 0/2 | 0/2 | 2/2 · 270 ms · 147 tok |
| save-pending | 2/2 · 4989 ms · 1395 tok | 0/2 | 0/2 | 0/2 | 0/2 | 2/2 · 3710 ms · 232 tok |
| save-silent | 0/2 | 0/2 | 0/2 | 0/2 | 0/2 | 0/2 |
| user-tab-session | 0/2 | 2/2 · 515 ms · 173 tok | 0/2 | 0/2 | 0/2 | 2/2 · 364 ms · 197 tok |
| webmail-star | 0/2 | 0/2 | 0/2 | 0/2 | 0/2 | 0/2 |
| webmail-trash | 0/1 | 0/1 | 0/1 | 0/2 | 0/2 | 0/2 |
| webmail-refresh | 1/1 · 2016 ms · 1245 tok | 1/1 · 672 ms · 678 tok | 1/1 · 70283 ms · 419 tok | 1/1 · 2479 ms · 28 tok | 1/1 · 2542 ms · 128 tok | 1/1 · 1457 ms · 260 tok |
| user-tab-busy | 1/1 · 693 ms · 668 tok | 1/1 · 519 ms · 186 tok | 0/1 | 1/1 · 482 ms · 14 tok | 1/1 · 225 ms · 50 tok | 1/1 · 481 ms · 174 tok |

## Failures

- own r1 covered / browser-use: continue: 0 trusted / 0 clicks; clicked instead: overlay
- own r1 modal-blocking / browser-use: invoice: 0 trusted / 0 clicks; clicked instead: backdrop
- own r1 modal-blocking / agent-browser: invoice: 0 trusted / 0 clicks — ToolError: button "Show invoice" not found in the snapshot
- own r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- own r1 shadow-closed / Playwriter: coupon = (none) — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- own r1 iframe-cross / browser-use: comment = (none); approve: 1 trusted / 1 clicks
- own r1 iframe-nested / Playwriter: deep: 0 trusted / 0 clicks — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- own r1 iframe-nested / browser-use: deep: 0 trusted / 0 clicks
- own r1 popup / Playwriter: authorize: 0 trusted / 0 clicks — ToolError: [WARNING] New page opened from current page (index 1, initial url: http://127.0.0.1:18931/p/popup-child?t=popup-playwriter-own-1-76). Access it via context.pages()[1] to interact with it.  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later …
- own r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f24e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    2 × waiting for element to be visib…
- own r1 date / browser-use: date = (none)
- own r1 form-long / browser-use: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"Mathematician","news":true,"contact":"phone"}
- own r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- own r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- own r1 screenshot / Playwriter: no PNG among 2 new files — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- own r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e343' is disabled, so the click would not reach it
- own r1 rerender / Playwriter: Bob: 0 — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- own r1 animation-appear / browser-use: next: 0 trusted / 0 clicks — ToolError: Traceback (most recent call last):   File "<string>", line 3, in <module> TimeoutError: text never appeared
- own r1 animation-appear / Playwriter: next: 0 trusted / 0 clicks — ToolError:  Error executing code: locator.waitFor: Timeout 10000ms exceeded. Call log: [2m  - waiting for getByText('Next step').first() to be visible[22m
- own r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- own r1 save-pending / Playwriter: the change never reached the server (lost by the reload)
- own r1 save-pending / browser-use: the change never reached the server (lost by the reload)
- own r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- own r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- own r1 save-silent / agent-browser: the change never reached the server (lost by the reload) — ToolError: Timed out after 25000ms waiting for the page to start navigating
- own r1 save-silent / Playwriter: the change never reached the server (lost by the reload)
- own r1 save-silent / browser-use: the change never reached the server (lost by the reload)
- own r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- own r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t4 opened in the background. Switch to it with `tab t4`.
- own r1 user-tab-session / Playwriter: renew: 0 trusted / 0 clicks — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- own r1 user-tab-session / browser-use: renew: 0 trusted / 0 clicks — ToolError: Traceback (most recent call last):   File "<string>", line 1, in <module>   File "<string>", line 58, in _bench_el RuntimeError: button 'Renew plan' is not in the accessibility tree
- own r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
- own r1 webmail-star / agent-browser: no change on the server
- own r1 webmail-star / Playwriter: no change on the server
- own r1 webmail-star / browser-use: no change on the server
- own r1 webmail-star / NexusBrowser: no change on the server
- own r1 webmail-star / Playwright MCP: no change on the server
- own r1 webmail-star / Chrome DevTools MCP: no change on the server
- own r1 webmail-trash / Playwriter: no change on the server
- own r1 webmail-trash / browser-use: no change on the server
- own r1 webmail-trash / NexusBrowser: no change on the server
- own r1 webmail-trash / Playwright MCP: no change on the server
- own r1 webmail-trash / Chrome DevTools MCP: no change on the server
- own r1 webmail-trash / agent-browser: no change on the server — ToolError: Cannot close the last tab
- own r1 user-tab-busy / agent-browser: precondition not met: the person's tab never had the focus (page: false/visible; chrome: no extension) — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t3 opened in the background. Switch to it with `tab t3`.
- shared r1 covered / browser-use: continue: 0 trusted / 0 clicks; clicked instead: overlay
- shared r1 modal-blocking / browser-use: invoice: 0 trusted / 0 clicks; clicked instead: backdrop
- shared r1 modal-blocking / agent-browser: invoice: 0 trusted / 0 clicks — ToolError: button "Show invoice" not found in the snapshot
- shared r1 shadow-closed / Playwright MCP: coupon = (none) — ToolError: textbox "Coupon code" not found in the snapshot
- shared r1 shadow-closed / Playwriter: coupon = (none) — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- shared r1 iframe-cross / browser-use: comment = (none); approve: 1 trusted / 1 clicks
- shared r1 iframe-nested / Playwriter: deep: 0 trusted / 0 clicks — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- shared r1 iframe-nested / browser-use: deep: 0 trusted / 0 clicks
- shared r1 popup / Playwriter: authorize: 0 trusted / 0 clicks — ToolError: [WARNING] New page opened from current page (index 1, initial url: http://127.0.0.1:18931/p/popup-child?t=popup-playwriter-shared-1-400). Access it via context.pages()[1] to interact with it.  Error executing code: Code execution timed out after 10000ms and was aborted: its running and la…
- shared r1 virtual-list / Chrome DevTools MCP: contact-120: 0 trusted / 0 clicks — ToolError: option "Contact 120" never appeared after 25 scrolls
- shared r1 virtual-list / Playwright MCP: contact-120: 0 trusted / 0 clicks — ToolError: ### Error TimeoutError: browserBackend.callTool: Timeout 5000ms exceeded. Call log: [2m  - waiting for locator('aria-ref=f23e125')[22m [2m    - locator resolved to <div role="option">Contact 120</div>[22m [2m  - attempting click action[22m [2m    - waiting for element to be visible…
- shared r1 infinite-scroll / Chrome DevTools MCP: item-75: 0 trusted / 0 clicks — ToolError: button "Item 75 details" never appeared after 25 scrolls
- shared r1 date / browser-use: date = (none)
- shared r1 form-long / browser-use: {"name":"Ada Lovelace","email":"ada@example.com","phone":"0102030405","plan":"pro","birth":"","about":"Mathematician","news":true,"contact":"phone"}
- shared r1 context-menu / Chrome DevTools MCP: rename: 0 trusted / 0 clicks — Chrome DevTools MCP's click has no right button
- shared r1 pdf / Chrome DevTools MCP: no PDF among 0 new files — Chrome DevTools MCP has no PDF tool
- shared r1 delayed-enable / agent-browser: generate: 0 trusted / 0 clicks — ToolError: Element '@e745' is disabled, so the click would not reach it
- shared r1 animation-appear / browser-use: next: 0 trusted / 0 clicks — ToolError: Traceback (most recent call last):   File "<string>", line 3, in <module> TimeoutError: text never appeared
- shared r1 animation-appear / Playwriter: next: 0 trusted / 0 clicks — ToolError:  Error executing code: locator.waitFor: Timeout 10000ms exceeded. Call log: [2m  - waiting for getByText('Next step').first() to be visible[22m
- shared r1 save-pending / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-pending / agent-browser: the change never reached the server (lost by the reload) — ToolError: Failed to read: Une tentative de connexion a échoué car le parti connecté n’a pas répondu convenablement au-delà d’une certaine durée ou une connexion établie a échoué car l’hôte de connexion n’a pas répondu. (os error 10060) (the command reached the daemon but no response came back; it m…
- shared r1 save-pending / Playwriter: the change never reached the server (lost by the reload)
- shared r1 save-pending / browser-use: the change never reached the server (lost by the reload)
- shared r1 save-silent / Playwright MCP: the change never reached the server (lost by the reload)
- shared r1 save-silent / Chrome DevTools MCP: the change never reached the server (lost by the reload)
- shared r1 save-silent / agent-browser: the change never reached the server (lost by the reload) — ToolError: Timed out after 25000ms waiting for the page to start navigating
- shared r1 save-silent / Playwriter: the change never reached the server (lost by the reload)
- shared r1 save-silent / browser-use: the change never reached the server (lost by the reload)
- shared r1 save-silent / NexusBrowser: the change never reached the server (lost by the reload)
- shared r1 user-tab-session / agent-browser: renew: 0 trusted / 0 clicks — ToolError: Timed out after 25000ms waiting for the page to start navigating  warning: New tab t6 opened in the background. Switch to it with `tab t6`.
- shared r1 user-tab-session / Playwriter: renew: 0 trusted / 0 clicks — ToolError:  Error executing code: Code execution timed out after 10000ms and was aborted: its running and later Playwright calls fail and `signal` is aborted. Check the page before retrying.
- shared r1 user-tab-session / browser-use: renew: 0 trusted / 0 clicks — ToolError: Traceback (most recent call last):   File "<string>", line 1, in <module>   File "<string>", line 58, in _bench_el RuntimeError: button 'Renew plan' is not in the accessibility tree
- shared r1 user-tab-session / Playwright MCP: renew: 0 trusted / 0 clicks — ToolError: button "Renew plan" not found in the snapshot
- shared r1 webmail-star / agent-browser: no change on the server — ToolError: Timed out after 25000ms waiting for the page to start navigating
- shared r1 webmail-star / Playwriter: no change on the server
- shared r1 webmail-star / browser-use: no change on the server
- shared r1 webmail-star / NexusBrowser: no change on the server
- shared r1 webmail-star / Playwright MCP: no change on the server
- shared r1 webmail-star / Chrome DevTools MCP: no change on the server
- shared r1 webmail-trash / Playwriter: no change on the server
- shared r1 webmail-trash / browser-use: no change on the server
- shared r1 webmail-trash / NexusBrowser: no change on the server
