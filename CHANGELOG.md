# Changelog

All notable changes to this project are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [2.52.1] - 2027-01-02

### Fixed
- Claude app: in Bypass permissions, opening a session you asked Claude for no longer shows the "Allow Claude to start the session" card because of this plugin. Its hook on tool starts chose its tools with a pattern,
  which the app takes for one that may cover every tool; it now names each of them. The tools covered are the same.

## [2.52.0] - 2027-01-01

### Added
- Codex and Antigravity free your tabs at the end of their turn too, as Claude does since 2.51.8: another AI may then take the tab, and the
  conversation's next command simply continues in it. The plugins say so to the local NexusBrowser service: Codex without starting a
  program, Antigravity with a short one that sends neither your messages nor your folders. For Antigravity, this needs the plugin to use the
  shared service.

### Changed
- Two conversations of the same AI no longer step on each other: a command that acts on a tab another conversation is using is refused until
  that one's turn ends, and the answer says to open a new tab. A conversation and its sub-agents share their tabs. `browser_list_tabs` shows
  such a tab as `other`, with `other_conversation`. Reading a tab does not reserve it. Claude Code and Codex need their plugin for this.
- The Claude Code, Codex and Antigravity plugins of this version need the NexusBrowser engine of this version or later: install the engine first.
  With an older one, your tabs are not freed at the end of a turn and Codex reports a failed hook.
- `browser_export`, `browser_export_gsuite` and `browser_youtube_transcript`: a text of more than 45,000 characters is written whole to a file,
  and the answer has its start and the path (`output_path`). Longer answers were replaced by a file of raw data in Claude Code. A `max_chars` you give
  is still followed.
- The Claude plugin no longer sends the answer of each browser tool back to the service, only the call's identifiers and arguments before it runs.

### Fixed
- Claude: a tab used by a sub-agent is freed when that sub-agent ends after an interruption or an error, without waiting for the next turn.
- Claude: a long call to another MCP server left running in the background no longer keeps the tab.

## [2.51.8] - 2027-01-01

### Fixed
- A tab of yours that Claude took over and forgot to hand back no longer stays its own until Chrome closes. When Claude finishes its turn,
  another AI may take that tab; as long as none has, Claude's next command simply continues in it. A page Claude clicked or typed in, or
  ran a script on, is kept for it, since it may hold a draft you are reading: another AI takes that one only when you ask. When Claude's
  session ends, the tab also goes back where you had it, and the conversation finds it again if it resumes. Never during a command, an
  upload, an open dialog or a network recording, nor while one of Claude's sub-agents is still working. The Claude plugin says so to the
  local NexusBrowser service, without starting a program. Codex and Antigravity keep the tabs they take as before.

## [2.51.7] - 2027-01-01

### Fixed
- `browser_click` on a menu that opens, or an option taken, as soon as the button goes down (Select2 and similar lists): the click worked, but the
  answer said that no trusted event had reached the element. It now says that the press was received (`trusted_press`) and that its release
  went to what appeared there, so that the effect is checked and the click not repeated.

## [2.51.6] - 2027-01-01

### Fixed
- `browser_wait_for` waits for the whole time asked when the page is frozen or busy: one read left without an answer ended the wait after
  20 seconds. If the page still does not answer at the end, the error says so.
- `browser_screenshot` and `browser_vision_inspect` with both `inline=True` and `output_path` also write the file: the path was ignored
  without a word. Protected folders stay refused, and a relative path is refused too.
- A command cut because Chrome detached from the tab ("Detached while handling command") now answers with the outcome `unknown`: it may
  have run, so the page must be read before sending it again.

## [2.51.5] - 2026-12-29

### Fixed
- `browser_new_tab` no longer opens a second Chrome window while one is already open. Chrome refuses every new tab as long as the user
  holds a tab with the mouse, and any refusal opened a window. The tab now waits for that moment to pass, then opens in the existing
  window, or in another one if that window has just been closed. After 8 seconds the call fails and says that nothing was done.
- The window created when no normal Chrome window is open is really minimized: Chrome showed it despite the request.

### Changed
- `browser_new_tab` says why it created a window (`windowReason`) and what Chrome refused before the tab opened (`openRefused`), also in
  the journal and in `bridge.log`.

## [2.51.4] - 2026-12-29

### Security
- `browser_axtree`: the value of a card or code field no longer appears in the name of the row, cell, link or label around it, in the
  snapshot and in the full tree. The previous version masked it in the element searches only.

### Fixed
- Positions and sizes announced for the elements of an iframe of another site follow the size the page gives that iframe with a CSS
  transform (`browser_find`, `browser_interactive_map`, `browser_content`). Clicks already landed in the right place.

## [2.51.3] - 2026-12-29

### Fixed
- Clicks, hovers and drags land on the right spot in an iframe that the page shrinks or enlarges with a CSS transform.
- A click in an iframe of another site is no longer sent again, up to eight times, when another element of that frame received it.
- `nth` in a role locator follows the order of the page, so it no longer changes target depending on Chrome's accessibility tree.
- `browser_select_option` waits for a disabled list, then refuses it (or an option of a disabled group) instead of answering success.
- An agent's tab group is created in the window of the tab: with two windows, a user's tab taken over no longer moves to the
  other one. `browser_release_tab` leaves a tab that is now in another window where it is, and says `restored: false` for it, as
  for a tab whose own group no longer exists.
- `browser_wait_for(saved=True)` forgets a change that Gmail reported once the tab shows another page.
- `browser_new_tab(auto_close=True)`: a verification page stays open even when no answer had mentioned it, and an extension that
  disconnects at the wrong moment no longer stops the closing of the other tabs.
- An extension update no longer cuts the answer of a click that has just been done.
- A tab closed while it loads is no longer logged as an anomaly.
- A user's tab taken over by `browser_new_tab` stays where the user put it when it is handed back. A tab is put back in its
  place only when the agent had moved it, and only if it is still in the agent's group. If it is seen in another group right
  after leaving the agent's, it is not moved either.
- `browser_reload` says `load_failed` when the page ends on Chrome's own error page, like `browser_navigate`.
- Page snapshots no longer lose a short text, such as an amount or a count, that is also part of the name of the dialog or
  region around it. They no longer keep in memory the elements that the page has removed.
- A key or a shortcut that a busy page does not answer in time is always released, modifiers included.
- A long text with an emoji at character 500 is no longer reported as a failure once typed.
- Text with Windows line endings presses Enter once per line, and is read back as verified in a multi-line field.
- `browser_upload` no longer refuses the same file because of a request that sends nothing (event stream, long poll) or that
  was already open before the file was put.
- `browser_network_response` keeps numbers exactly as the server wrote them: 64-bit identifiers were rounded. Tokens of a known
  format are masked whatever the name of their field, and so are the secrets of a JSON text held inside a string.
- `browser_wait_load`, and `browser_new_tab(snapshot=True)` with it, stop at their time limit on a page that does not answer.
- `browser_wait_network_idle` says that the tab was closed, or that Chrome's debugging was stopped, instead of answering `idle`.
- Elements of an iframe of the same site are numbered, boxed and captured where the page shows them: `browser_interactive_map`,
  `browser_vision_inspect`, `browser_content` and `browser_screenshot(mark=N)` gave their place inside the iframe. An element
  outside the visible part of its iframe is no longer numbered as visible.
- `browser_export` keeps a list placed directly inside another list, the line breaks of code blocks made with `<br>`, and a space
  between the blocks of a table cell. Cells that span several rows or columns no longer shift the next ones under the wrong header.
- `browser_export_gsuite` gives the real path of a file whose long title is cut at an emoji.
- An invalid `config.toml` of Codex fails Codex alone, with a clear message, and the other AI apps are still set up. A plugin
  choice of Antigravity written as `true` or `false` no longer stops the installation.
- A text inside a web component or an iframe of the same site, or on an `<input type="submit">`, is found wherever it is in the
  page. `browser_wait_for(gone=True)` no longer answers that such a text has gone while it is still displayed.
- An error thrown by a `browser_eval` script or by a tool of the page (WebMCP) is always `unknown`, never `not_done` and safe to
  resend because of its words. `browser_fill_form` stopped after a first filled field says `partial`.
- Two fields inside the same `<label>` no longer make a search or a click fail with "Maximum call stack size exceeded".
- `browser_scroll` waits as long as its `timeout_ms` asks, beyond 20 seconds too.
- `browser_batch` with a `tab_id` reads `until` in the tab of its last step, and not before a first step that reloads or opens
  that tab. A step whose `tool` is not a text no longer hides the steps already done.
- `include_changes=True` says again that the inside of iframes was not compared when it answers `changes: "none"`.
- A tool of the page (WebMCP) that does not answer in time is said to have possibly acted, no longer to be cancelled.
- The summary to approve for a tool of the page shows the shipping address, the passengers and the like: they were masked as if
  they were a PIN or a password.
- The toolbar popup says that Ctrl+Alt+Shift+Esc needs NexusWindows.
- The privacy policy, the store listing and the README say that a tab you already have open on the requested site can be taken
  over, that the domain of your other tabs and Chrome's latest downloads can be listed, and what the approval does not check.

### Security
- `output_path` is refused for NexusBrowser's own files (bridge token, pairing keys, native host, backups): only its `exports` and
  `screenshots` folders can be written.
- The value of a card or code field with a drop-down list no longer appears in the name of the row or cell around it.
- The summary to approve for a form also shows its dates, times, ranges, colors, checked boxes and chosen radio buttons, and
  every field beyond the fortieth. Changing one of them voids the approval, and a long form with entered data always asks for it.
- A click on a mark whose element the page has replaced is checked on the new element, with its own dialog and form.
- The summary to approve for a tool of the page no longer shows as a recipient a card number that it masks elsewhere.

## [2.51.2] - 2026-12-28

### Fixed
- `browser_upload` never says that a file can be put again without risk once the page saw it. When Chrome gave the page a file
  of the wrong size, the answer was `not_done` and `retry_safe: true`, although a site that sends as soon as the file is
  put may have started: it is now `unknown`, the page is to be checked first, and the file is remembered, so that putting it
  again is flagged. The input is read again to say whether it was really emptied.
- `browser_upload` whose field Chrome does not let the extension follow answers `verified: false` with a warning, instead of a
  success that looked checked.
- `browser_batch` with `until` and a tab named only by its steps reads the condition before the first pass, as documented: a
  click on "Next" no longer goes past the page that already shows the result. Steps that begin by loading or taking over
  that tab run first.
- `browser_network_response`: `max_bytes` counts bytes (256 let 768 bytes of Chinese through), and `size` is in bytes for a text too.
- Excerpts and shortened error or handoff texts never end inside an emoji.
- The launcher no longer keeps every engine it replaced in memory.

## [2.51.1] - 2026-12-28

### Fixed
- Exports cut at `max_chars` (page, Google Docs, YouTube transcript) no longer end on half an emoji, read as `�`.
- The last answer reaches a client that closes its input right after asking: the launcher could end while it was still being
  written, and the client read a cut line.

## [2.51.0] - 2026-12-26

### Added
- `browser_new_tab(auto_close=True)`, for a page the agent will only read: the tab closes by itself 10 min after its last command,
  which saves the model call spent on closing it. It stays open for good, for its agent to close, once anything else than a read ran
  there (a click, a field, a key, a script...), once the user's agreement or a verification was asked, or once the user clicked or
  typed in the page. A tab in front of the user and a page that asks before closing stay too, and a user's tab taken over is
  never concerned: the agent hands it back with `browser_close_tab`. A command sent after the closing says why the tab is gone. The
  local bridge does it, no new extension is needed. Limit: a bridge that restarts forgets it, and the tab stays.

### Changed
- Page snapshots (`browser_axtree(mode="snapshot")`, `snapshot=True`) say the same page with 30 % fewer tokens, measured on the 28
  snapshots of three paid rehearsals (48,321 to 33,913, public o200k_base encoding; the gain depends on the page). A table
  row, a drop-down's options and a small group without fields take one line each; a label is not repeated before the field that
  has it as its name, nor a picture that says its link's name again; wrappers without a name are left out. Every mark is kept, in
  the same order, and every field keeps its own line outside tables. `max_lines` still counts one line per element.
- `browser_select_option` answers the option now selected, not the whole state of the field with the text of every option.

### Fixed
- Page snapshots left out the empty cells of a table: the cells after one were read under the wrong heading. An empty cell is now
  `""` in its row (needs the extension of this version).
- With a JavaScript dialog open, `browser_axtree`, `browser_screenshot`, `browser_fill`, `browser_hover` and `browser_navigate` waited
  20 s, then failed without naming the dialog, the last three with an unknown outcome. These, `browser_check`,
  `browser_select_option`, `browser_reload`, `browser_pdf`, `browser_vision_inspect` and `browser_upload` now say at once that the
  dialog must be answered first and that nothing was done (needs the extension of this version).
- `include_changes=True` on an action that opens a dialog took 25 s to answer: it no longer tries to read the page behind it. When the
  dialog opens just after the action, the answer says that the action ran, not that nothing was done.
- `browser_navigate` that ends on Chrome's own error page (no answer, or an HTTP error without content) said success like any page.
  The answer now has `load_failed` and a note (needs the extension of this version).
- Page snapshots: a date field was eight lines of its inner parts, none of which was the field. It is one line with its mark, as time
  and month fields already were (needs the extension of this version).
- `browser_select_option` without a matching option, and `browser_fill` on a read-only or disabled field, say `outcome: not_done`.

## [2.50.0] - 2026-12-26

### Changed
- The tool definitions that every conversation loads are a third lighter: 14,279 to about 9,650 tokens for the 49 tools (counted with
  the public o200k_base encoding), server instructions 744 to 700. No tool, parameter or default changed, and the rules on
  agreements, unknown outcomes, verification pages, page text, tab ownership and `browser_eval` are all still there. Details that
  only matter in one case are left to the answer or the error of that case.
- `browser_axtree(mode="snapshot")`, and every answer that carries a snapshot: a closed drop-down of more than 10 options shows
  its first 5, the selected one and how many are left out, instead of all of them. The line says how to read them all
  (`selector="#12"`, the list's mark) and that `browser_select_option` picks one by its text. On a test form with lists of 250,
  60 and 20 options, 13,439 to 2,195 characters. An open list and a list box shown on the page stay complete, and
  `changes_only` says when options left out have changed. A disabled list says that it is.
- A snapshot longer than `max_lines` keeps the open dialogs and the main content first, with a quarter of the lines for the menus
  and the rest, in page order, and says at each place how many nodes are left out. It used to keep the start of the page,
  sometimes only its menus. `snapshot=True` on `browser_new_tab` and `browser_navigate` follows the same rule and keeps its limit
  of 400 lines. The changes since the previous snapshot (`changes_only`, `include_changes`) compare whole pages: a line that only
  the cut left out is not said to be removed, and a change past the cut is said.
- `browser_axtree` accepts a mark as `selector` (`"#12"`), as `browser_select_option` already did.
- `browser_find` has `untrusted_note` when the text it returns looks like instructions aimed at an AI, as the other reads.

### Fixed
- `browser_find`, and the candidates of an ambiguous locator: an element without an accessible name (a plain text) says its own
  text (`text`) instead of an empty name: what the page shows, never the value of a field.
- `browser_axtree(mode="snapshot")` after `browser_interactive_map` or `browser_vision_inspect`, or after an address change without
  a new page, numbered from 1 again: a number given before could then click another element, with a success. An element now keeps
  the number it has, and the others take the next ones.
- `browser_click` and `browser_webmcp_call` said to resend an outward action only after a new yes, against the rule everywhere
  else: an instruction that already covers the same operation is enough.
- `browser_axtree` said to pass `mark` to `browser_select_option`, which takes it as `selector="#12"`; `browser_fill_form` said to
  call `browser_interactive_map` first, although the marks of a snapshot work too.

## [2.49.0] - 2026-12-26

### Added
- `browser_new_tab` and `browser_navigate` accept `snapshot=True`: the answer also has the loaded page (`page`: the lines and
  marks of `browser_axtree(mode="snapshot")`, same masking and limits) and says when it is a verification, CAPTCHA, 2FA or block
  page (`handoff`), which saves a call per page opened. The tab is not read before its page has answered (about 15 s at most); if
  only the reading fails, the tab stays open and `page_error` says why. Works with the 2.48.0 extension. Without the option,
  nothing changes.

### Changed
- `browser_fill` and `browser_select_option` no longer take the first match of a CSS selector silently. When several elements
  match, the only visible one is used and `note` says so. When several are visible, or none is, nothing is done and the error lists
  the candidates, each with what to resend for it alone: a selector, a locator, or its mark in `browser_interactive_map` (identical
  fields of web components or iframes included). A selector such as `input` on a page with several visible fields used to fill the
  first one. A single hidden match still works, with a note; a wrapper and the only field inside it count as one.

### Fixed
- A tab could stop answering for good after a page that was slow to send its first byte (2 to 3 s): the page crashed, and every
  later command waited for its time limit. The extension no longer reads the accessibility tree of the empty document a new tab
  starts with, nor sends the command that crashed the page.
- `browser_select_option` and `browser_fill` could act on a hidden copy of a field (a filter repeated in a hidden bar, for
  example) while the visible one stayed unchanged.
- `browser_fill`: a field in a same-origin frame, targeted by a locator, can be submitted with Enter once agreed, instead of being
  refused as unreadable.

### Security
- `browser_fill` and `browser_type_keys`: Enter or a typed line break is now checked in the form of the field that receives the
  text, also when the target is a label, a wrapper or a mark. Such a call could submit a "Send" form without asking for the user's
  agreement. When keys are to be sent and the target does not lead to one readable text field, or the page has replaced the marked
  element, nothing is done and the answer says what to target instead.
- With a CSS selector, the check reads the form of the field really used and that of the first match, which an extension up to
  2.48.0 fills. When the two would not send the same thing, the call is refused: one agreement can no longer cover another
  recipient. With an engine that has not been updated yet, the extension keeps to the first match, the only one that engine checks.
- An agreement is no longer spent when the extension refuses the call because the selector is ambiguous: the same one works for the
  corrected call.

## [2.48.0] - 2026-12-25

### Changed
- A page that the agent opens or navigates to (`browser_new_tab`, `browser_navigate`, `browser_reload`, a link that opens a
  tab) now loads at full speed in the background. Chrome wakes the timers of a hidden page once a second, and a site that
  loads its scripts in waves paid that second at each wave: the menu of a Magento shop was readable after 6.7 to 7.0 s, now
  0.2 to 0.5 s. The page believes it is visible until it has been quiet for 1 s, 10 s at most, then is hidden again. The
  tab is never shown; the user's own tabs, adopted ones included, and a tab in front of the user are left as they are.
- If such a page makes sound by itself, then or later, the tab is muted at once, until the user looks at it, the agent acts on
  it, or it is handed back. Nothing is paused, and a tab or a site the user muted stays muted. Limit: Chrome no longer applies a
  later "Mute site" to a tab that was muted this way.

### Fixed
- `browser_new_tab` on a page that opens a dialog while loading reports the dialog, as `browser_navigate` does. A page that answers
  nothing (endless script, dialog opened before the tab could be watched) no longer makes opening, navigating, reloading or
  closing its tab wait until the 20 s limit.
- `browser_export` kept almost nothing of some list pages and said `truncated: false`. When it keeps less than a fifth of the
  visible text, has no article (title and text) and the page is a list of similar entries, it now exports the whole list
  (`root.method`: `list`): a forum's new posts 165 to 3,556 characters, its front list 89 to 3,926.
- `browser_export` dropped the open panels placed inside a tab list along with the tab labels: Magento product pages lost their
  description, accordions everything.
- `browser_export` says in `note` when it kept less than half of the text visible in the page's main area.
- `browser_axtree` right after an opening returned an empty tree as a success. While the tree is empty and the page is loading
  or less than 5 s old, it is read again, for 5 s at most; still empty, the answer says so.

## [2.47.6] - 2026-12-25

### Changed
- An exception thrown by the script given to `browser_eval` now starts with `script error` and its JavaScript type ("script
  error TypeError: ..."), and the journal keeps only that start, never the message. It was written like a failure of the tool
  ("Error"). A timeout, a closed tab, an open dialog and a page that reloads are written as before.

### Fixed
- An anti-bot page titled exactly "Client Challenge" (seen on PyPI) was not reported. `browser_navigate` and
  `browser_check_handoff` now report it (`handoff`, type `captcha`) when the page is short: it is the user's to pass.

## [2.47.5] - 2026-12-25

### Security
- Deleting a message for everyone in a web conversation asked for nothing. It now needs the user's accord for that exact
  action, as in NexusWindows: a button that says it ("Delete for everyone", "Supprimer pour tous", "Delete for me and Bob"), a
  plain "Delete", "Remove" or "Yes" when the box or option chosen in the dialog says it ("Unsend for everyone", "Also delete
  for Bob") or when its text does, and accepting such a `confirm`. "Delete for me" stays free. Limit: a site that deletes for
  everyone without saying so (Discord: "Are you sure you want to delete this message?") is not recognised.
- Closing an account or a subscription needs the accord in the other languages NexusWindows covers ("Konto löschen",
  "Eliminar cuenta", "Usuń konto", "注销账号"...). It was asked in English and French only.

### Fixed
- An extension loaded from its folder was reloaded when the engine alone had a new version, although it was up to date: a command
  under way at that moment was refused. The bridge now compares it with the extension it ships, not with its own version.

## [2.47.3] - 2026-12-24

### Fixed
- Chrome 159 refuses to start a tab's screencast again while it runs ("Screencast is already active"), which is how a screenshot has
  asked Chrome to draw since 2.47.0. A capture asked for no more drawing after that refusal, and one blocked by a frame from
  another site was no longer unblocked after 1 s. The screencast is now stopped, then started again, and a refusal no longer
  ends the wait. Seen in the logs: 38 captures out of 38 met the refusal; most still took 0.2 to 0.6 s, the slowest 12.7 s.
  The bench had not shown it: it ran on Chromium 151.
- `browser_find` and `browser_wait_for` waited until their limit (17 and 20 s in the logs) when a dialog was already open in the
  tab. They now answer at once and name the dialog, also when it opens during the search.
- `browser_check` read the box once, right after the click: a box that the page updates a little later was reported unchecked although it
  was checked. It is now read again for up to 0.7 s, and the warning says to read the box before any other click.
- A `browser_eval` that got no answer from the bridge in time now says that the script may still be running, like one cut by its own
  timeout. The engine leaves the bridge 5 s more than the command's limit, instead of 2: on a busy PC it gave up before the bridge's own answer.

## [2.47.2] - 2026-12-24

### Changed
- The page script kept in the page is built once as fixed code, apart from the data of each step (CodeQL alert). Nothing changes in
  what it does.

## [2.47.1] - 2026-12-24

### Changed
- Typing and clicking are faster. In the bench with the screen off, writing in a rich-text editor takes 40 ms for the whole task instead
  of 129, as fast as Playwright MCP in the same run (38 ms); the median task takes 189 ms instead of 263 in NexusBrowser's own browser.
  - The page script (110 KB) is sent once per page and kept in the extension's isolated world, which the page cannot see; it was sent
    and compiled again at every step of a gesture.
  - The first click or typing of a tab no longer waits a fixed 30 ms. Chrome can lose that first click (3 of 101 in the bench): as
    before, it is sent once more, only when it is proven lost. The wait stays on a page already clicked, where a loss cannot
    be proven.
  - The click that gives a field the focus no longer waits, up to 80 ms, for the pointer's move to be drawn. If that click opens a
    dialog, nothing is typed; the answer reports the dialog and says that the press was already sent.

## [2.47.0] - 2026-12-24

### Added
- The comparative bench has a 55th task: change a chart, then save its screenshot at once; the saved image is read, and
  must show the new chart.

### Changed
- Screenshots of a background tab (element, view, region, full page, map with marks) are much faster: in the bench,
  2.1 s to 0.33 s with the PC's screen off, and 1.4 s to 0.12 s when Chrome draws in software (a lit screen was not
  measured). Chrome hands a background tab's image over only when its own window is drawn again: the extension now causes
  that drawing until the image comes, instead of first waiting for a frame that never came. The page still sees nothing:
  neither its visibility nor its focus changes.
- The first text typed in a tab and the first hover no longer wait a fixed 150 ms, in the main page: the click that gives
  the focus proves that the page receives input. A focus click proven lost is sent once more; the text is never sent
  twice there. In a frame from another site nothing changes: the click and the text are redone only while nothing arrived.
- A single-color screenshot is taken again until the page shows something, for 1.5 s (5 s if it has painted nothing yet),
  instead of once: content a script shows just after the load is in the image.
- `browser_wait_load`, `browser_navigate` and `browser_wait_download` look again after 20 ms, then less and less often,
  instead of every 100 or 200 ms.
- Shorter answers, 204 to about 150 tokens per task in the bench. `browser_new_tab` and `browser_navigate` no longer give
  `windowId`, `index` or `active: false` (`browser_list_tabs` still does), nor `browser_new_tab` the address just asked
  for; `browser_find` gives `frames` only when the page has several, `hidden` only when a match was left out and
  `crossOriginFrames` only when Chrome refuses to follow them; a typed text read back as expected no longer lists its events.
- The bench records whether the PC's screen was on and the Chrome flags added, since both change its times.

### Fixed
- A screenshot could show in clear a card or code number typed in a frame from another site, when that frame was busy: it
  draws on its own, and the image was taken before it had drawn the mask (every version so far; in the bench, 53 images out
  of 54 with 2.46.6 on a frame busy 120 ms at a time). The image no longer depends on when that frame draws: the page itself
  cuts its filled card, code and shown-password fields out of the image, at their exact place, and nothing else. The answer
  names these frames in `blanked_fields`: blank there does not mean empty. The cut is then checked in the image itself. A
  field that moved, was emptied or removed since the first capture is cut out at its former place too. A frame where this
  is not certain (rotated or scaled, no answer in time, even about the frames it holds, a field that keeps moving, a cut not
  found in the image, or a frame the person saw before the first capture and that has drawn nothing since) is left out of
  the image and named in `hidden_frames`; failing that, no image is given. This holds for every kind of screenshot,
  `browser_vision_inspect` and `Page.captureScreenshot` through `browser_cdp_send`.
  What was counted, on local test pages: 1,205 captures, the number of a card field in clear in none. 1,084 are images
  (923 with software drawing, 161 with the graphics card and the screen off): 995 of pages with a card number, 145 of
  them without a frame that did not answer in time or kept changing, and 89 of pages without one, for speed. 121 are
  PDFs: 112 show dots, 7 do not contain the field, 2 are controls whose number sits in an ordinary field and shows, as
  it should. On the same pages, 2.46.7 showed the number in 48 images out of 48: 18 with a card in a frame inside a
  blocked frame, 30 with a card added while the image was taken.
  With software drawing, a frame busy 120 ms at a time takes 0.16 to 0.24 s. An image of one frame alone is slower when
  that frame is blocked for 2.5 s at a time and holds another: 5.8 s instead of 3.2 s.
  Known limits: a card field already gone from a frame at its first capture leaves no trace, and may still show if the frame
  has drawn nothing since; a filled card field that a page adds for the image and removes at once, before the check that
  follows, is not seen (as before).
- A PDF (`browser_pdf`, or `Page.printToPDF` through `browser_cdp_send`) is never printed before every frame from another
  site has confirmed its mask, even one replaced meanwhile. A stuck frame is waited for up to 15 s; still no answer, the PDF is refused.
- An already filled card, code or shown-password field that the page or a frame added while the image was taken or the PDF
  printed was in clear (a background tab often draws only then). What a page adds for printing is now masked at once; for the
  rest, the fields are read again afterwards, and the image or the PDF is made again. A page that keeps adding such
  fields, or answers too slowly, gets a clear refusal, normally before the 20 s limit (a page that is also still loading
  can go past it: the call then times out, without an image).
- A screenshot of a page holding a frame from another site could stay blocked in Chrome for 17 to 30 s, then fail
  ("Detached while handling command"). It is now unblocked after 1 s and taken again. A capture that is only slow is not
  taken for a blocked one: nothing is unblocked while the page itself does not answer, nor on a page without such a frame.
- Styles changed for the time of a capture are put back only where the page has not changed them meanwhile, and in every
  frame that was masked, even one held by a frame still busy just after the capture.
- A first click that seemed lost was sent again on a proof read before the 150 ms wait: a busy page that handled it during
  that wait got two clicks. The proof is now read after the wait.
- When an emergency stop or an error interrupted such a second click, an invisible layer the gesture had passed through
  stayed open to clicks until a later gesture; it is now put back at once.

## [2.46.7] - 2026-12-24

### Changed
- `browser_new_tab` now says when to use `reuse=False`: only when the user's own tab must keep its page. The option read
  as a harmless choice, and an agent opened a second tab beside one the user had left open and was not using.

## [2.46.6] - 2026-12-23

### Changed
- The `unsaved` answer after a click, a key or a drag is now given in Gmail only. Elsewhere, `browser_wait_for(saved=True)`
  asks the page on request.
- The MCP registry lists the ARM64 package next to the x64 one.
- The documentation names two more tools that do not go through the accord, `browser_upload` and
  `browser_select_option`, and both extension IDs the bridge accepts (unpacked and Chrome Web Store).
- The comparative bench's NexusBrowser agent calls `browser_wait_for(saved=True)` itself before a reload or a close: its
  pages are not Gmail, so a click no longer answers `unsaved` there. Its published results are older and unchanged.

### Fixed
- A click, a key or a drag no longer makes a page believe it is being left. The check for unsaved changes sent it a
  `beforeunload` event on every site: a chat or a dashboard on Socket.IO (engine.io-client before 6.5.2) closed its live
  connection until its next reconnection, and a page could stay on its "Loading..." screen.
- `/api/update` no longer stays on `deferred` after the update is installed: when the bridge starts and the running version
  is the latest, the state goes back to `idle` and the old message is removed. A `POST` that finds the running version
  already the latest answers so at once, instead of asking NexusSystem for a maintenance with nothing to install.

### Removed
- An unused list of extension origins in the bridge, two of them unknown. It never granted any access.

## [2.46.5] - 2026-12-22

### Changed
- Tomlyn 2.11.6 reads and writes Codex's configuration.

### Fixed
- A scheduled task that Windows deletes while its state is being read counts as absent, instead of failing the
  installation or the update.
- The tests run from a packaged app (a Claude session) remove their throwaway key from the real registry too: every run
  left one in `HKCU\Software`.

## [2.46.4] - 2026-12-22

### Fixed
- `Token refused` (HTTP 401) for Claude or Codex after an installation that replaced an older `NEXUS_MCP_TOKEN`: the
  shared daemon kept the value of the last sign-in over the token file. The file now wins; an app opened before the
  installation still has to be restarted. The Antigravity relay does not: refused with the variable's token, it reads
  `%USERPROFILE%\.nexus\mcp-token.txt` and tries once more. A daemon already refusing them also refuses the updater:
  that PC takes this version at its next sign-in.

## [2.46.3] - 2026-12-22

### Fixed
- Installing from a packaged app (a Claude session): the one-shot scheduled task that writes the real registry, in the
  engine and in `scripts/registre-reel.ps1`, now expires by itself after five minutes. A caller killed before its
  cleanup, such as a stopped install or test run, left it behind for good; the files it left are removed by a later call.
- A passing Task Scheduler error while that task is removed no longer fails an install whose registry work succeeded:
  the removal is retried, and a task that still stays is reported on stderr.
- The tests remove any scheduled task they leave and fail the run; only tasks pointing into their own folder count.

## [2.46.2] - 2026-12-22

### Fixed
- The extension is always added from the Chrome Web Store, even while it serves an older version than the one installed:
  the installer's guide and the skill sent to "Load unpacked" in that case, and Chrome loses such a copy when it resets
  its extensions.

## [2.46.1] - 2026-12-22

### Changed
- The guide's reading section says in its title that it also covers failures and waits, and the waiting tools are listed
  once.

## [2.46.0] - 2026-12-22

### Added
- A silent measurement, for a few weeks: beside the words that decide, the local journal notes whether the page's
  structure (a form carrying a text, a recipient, a file or a card, a dialog with an amount) would have asked for the
  accord. Fixed words only, never page text; nothing is sent anywhere and no answer changes.
  `scripts/guard-measure.ps1` sums it up.

### Security
- "Confirm" in a dialog drawn by the page asks for the accord when an early repayment will be debited ("Le montant du
  remboursement anticipé de 5 000 € sera débité") and when it names the customer a refund will be sent to. A refund
  you receive still does not ask.

## [2.45.4] - 2026-12-22

### Security
- Enter on a focused checkbox or radio button is judged on the button of its form, which it presses: since 2.45.3,
  Enter on "Donate $25" could send the form without the accord.

### Fixed
- "A $20.00 refund will be sent to your card" in a dialog no longer asks when the amount comes before the word.

## [2.45.3] - 2026-12-22

### Security
- "Confirm" in a dialog drawn by the page asks for the accord on more announcements of a transfer, a donation or an order
  ("You are about to make a bank transfer of $500", "You are about to submit your order", "Un virement de 500 € va être
  effectué").
- A box whose label also holds a line of help ("Make public", then "Anyone with the link can view.") is judged on the
  first line too.

### Fixed
- A radio button only chooses: it asks only when it publishes. Since 2.45.2, "Buy 2, save 10% $53.98", "Pay monthly
  $9.99" or "Donate $25" asked, and `browser_fill_form` refused the whole form. The button of the form is checked.

## [2.45.2] - 2026-12-22

### Security
- A native checkbox or radio button is judged on its label: it was read by its value ("on"), so a box labelled "Make
  public" or "Publish now" was ticked without the accord by `browser_check`, `browser_click` and `browser_fill_form`.
- "Confirm" or "Yes" in a dialog drawn by the page asks for the accord when the dialog announces a transfer or a payment
  with a noun ("Vous allez effectuer un virement de 500 €", "You are about to make a payment of $49.99"), when its title
  is the command ("Confirm transfer", "Confirmer la réservation"), and on "Confirmez-vous le virement ?" or
  "Confirmez-vous votre commande ?" (in a native `confirm()` too).

### Fixed
- "OK" on an offer that quotes an amount ("Spend $12 more to get free delivery") no longer asks.

## [2.45.1] - 2026-12-22

A second look at the safety rules, from the everyday gestures of real kinds of sites rather than from what had changed.

### Security
- Enter or Space after Tab, F6, or an arrow on a button, tab or radio button in the same call is refused (`not_done`):
  the key would press a control nobody checked. Sent alone with `browser_press_key`, it is checked on the real focus.
- "Yes" or "OK" in a dialog drawn by the page is judged on its question ("Send this message to everyone?"), as a native
  `confirm()` already was. The steps of a wizard, cookies, saving and leaving stay free.
- Enter is checked on a submit button placed outside its form (`form="id"`).
- `browser_check` asks for the accord on a control that publishes or orders at once ("Make public"); `browser_fill_form`
  refuses such a field before its first gesture.
- Text in shadow roots and in embedded editors counts as entered data.
- More transfer, booking, refund, payment and post buttons are recognized in English and French ("Transfer funds",
  "Confirm booking", "Régler ma commande", "Rembourser").

### Fixed
- A price alone no longer asks for the accord on product links, mail rows, delivery choices and price filters. A button
  or a `confirm()` with an amount still does.
- Links, rows, menus and tabs that only carry a title ("How to buy a car", "Purchase history") are free; commands such
  as "Buy now" or "Send invoice" still ask.
- Undoing, refusing or leaving ("Undo send", "Ne pas envoyer") no longer asks; "You can't undo a payment" still does.
- On a page whose title mentions payment, cookie banners and confirming a choice, an address, a promo code or a delivery
  slot are free; every other confirmation still asks.
- Choosing how to pay or what to receive with a radio button, a box or an option is free.
- "Continue editing", "Save draft" and "Stay on this page" are no longer taken for a permanent deletion.
- A new line in a page editor is no longer blocked by a "Publish" button in the page header.
- Documentation: README limits (non-Latin labels, tab ownership), SECURITY.md (permanent deletion), and `browser_eval`
  and `browser_cdp_send` must not be used for a permanent deletion either.
- CI: the bench tasks run every week in the current stable Chrome.

## [2.45.0] - 2026-12-22

Safety rules shared with NexusWindows, adapted to web pages.

### Added
- Deleting for good needs confirm=true (no token: the destruction stays on the user's side): a button that says it
  ("Delete forever", "Empty trash"), a link or clickable row whose whole label is that command, any button but a refusal
  in a page dialog that asks it, Enter and Space on such a button, accepting such a confirm() or prompt(), and a WebMCP
  tool that says it deletes for good. The answer quotes the question. "Move to trash" stays free, and a text that only
  mentions a deletion (cookie banner, terms, "deleted after 30 days", a mail's title) blocks nothing.
- That question is read in English, French, German, Spanish, Italian, Portuguese, Dutch, Polish, Turkish, Russian,
  Ukrainian, Chinese, Japanese, Korean and Arabic.
- Send, pay, buy, order and publish need the accord in Polish, Turkish, Russian, Ukrainian, Chinese, Japanese and
  Korean, for common Arabic labels and for more Dutch, German, Spanish and Italian ones: on buttons, in form submissions
  and in native dialogs. States and menus ("已发送", "送信済み", "Zamówienia") stay free.

### Changed
- Confirm buttons on payment pages need the accord in all these languages, no longer in French and English only.
- A safety policy with a missing or invalid section is refused, naming the section: the gestures it guards stop, while
  the session and the page reads go on.
- Dependencies: Tomlyn 2.11.2, devtools-protocol 0.0.1770789 (type check only), shared release workflows v1.12.9.
- README: benchmark table of the latest runs, six tools.

### Fixed
- A "Comment", "Share", "Forward" or "Submit" button outside any readable block (directly in the page's body, or in a
  section of many fields) asks for the accord when a filled text box sits just before it, and the summary shows that text.

## [2.44.0] - 2026-12-21

Fixes from an audit of 2.43.2 (21/12/2026): its code, the December logs and the comparative bench.

### Added
- A click refused because of an ordinary cover names the control under the point, with a locator ready to use.
- `browser_axtree(mode="snapshot")` shows one line per iframe (`content not included`), and `changes: "none"` says
  that iframes were not compared.

### Changed
- "Comment", "Share" and "Forward" ("Commenter", "Partager", and their equivalents) need the accord when
  entered data goes with them or when their form cannot be read; alone, they stay free (they open a composer or a menu).
- Clicks no longer wait up to 1 s for a frame in a background tab: the press leaves at most 80 ms after the opening
  mouse move (bench: 9 clicks of 84 over 600 ms before, none after). If hovering opened a dialog, the press is not
  sent, and the answer says whether it was.
- The first click in a tab is about 150 ms faster; it is resent at most once, and only when the page saw no event and
  Chrome has never counted a press in it. A click on an embedded frame keeps the fixed wait and is never resent.
- A scroll in a tab that Chrome has stopped drawing answers in about 0.3 s instead of 0.65 s.
- A `browser_wait_for` that times out gives the last read's diagnosis (hidden matches, closest accessible names).
- A `browser_wait_network_idle` that times out is no longer journaled as reached.
- A locator with an unknown key is refused and the key is named, instead of being ignored.
- The extension requires Chrome 125 or later, which its cross-origin frame support already needed.
- The documentation says that the conversations of one agent on the shared service share their tabs.

### Fixed
Outward actions (send, publish, comment, pay), which need the user's accord:
- Many publish, comment, order and pay buttons were clicked without it. The words now cover Post Comment, Post Your
  Answer, Reply all and bids, and the send, pay, buy, order and publish buttons in German, Spanish, Italian, Portuguese
  and Dutch; "Payment history" or "Moyens de paiement" no longer ask.
- Enter in a chat or comment box is checked against its send button even when another button ("Emoji") is closer; in a
  filled composer whose send button has no readable name, Enter in a chat-sized box and Control+Enter ask. A newline in
  a document editor or beside a "Comment" button, a search, and an inline title or task stay free.
- Alt+letter shortcuts are checked on the control they activate; Alt+S in a filled composer asks when the page does not
  say what it does.
- Accepting a confirm or prompt dialog whose text says send, pay or publish asks; it is refused when no open dialog is
  known.
- A click on the icon of a Send button outside the visible area, or in a cross-origin frame, is checked as that button.
- `browser_press_key` with an empty key is refused instead of pressing Enter.
- WebMCP forms are read again with Chrome 160 (`tool.source`); a tool whose own form cannot be read asks.

Reads:
- French card number and security code fields, SMS and verification codes, PINs, API keys and client secrets are masked
  in reads and in accord summaries, by field name or visible label.
- `browser_wait_for(saved=True)` no longer answers `saved: true` when nothing was seen: it answers `saved: null` with a
  note when the page never warned and no completed write to its server followed the gesture.
- `browser_wait_network_idle` waits for Fetch, XHR, document, script and style sheet requests; a request silent for 5 s
  no longer blocks it but is listed, and a timeout lists what is still open (origin, type, age).
- Requests and nested frames of a removed cross-origin iframe are forgotten with it.

Gestures and tabs:
- A drag in a slowly drawn background tab no longer times out with the button held down: the number of points adapts to
  the tab, the destination and the release are sent within the extension's own 15 s deadline, and `steps` reports the
  moves really sent (at most 100).
- `browser_check` and `browser_click` work on a styled checkbox or radio whose input is hidden, through its own label
  (`clicked_label`).
- A dialog closed by a debugger detach or by the user no longer leaves the tab blocked.
- Two agents asking for the same user tab, or two sessions taking back the same orphaned tab, at the same moment can no
  longer both get it.
- `browser_wait_download` never returns a file already given to another agent; on timeout it lists the downloads started
  from other sites (site and file name).

Batches, interruptions and sessions:
- A `browser_batch` stopped by a step that may have run now answers outcome "unknown" and says to read the page, instead
  of asking to resend that step; one that fails on a later pass is no longer reported as safe to resend.
- `browser_batch` answers before the AI apps stop waiting: after about 50 s, or before a step without the time it may
  need, it stops and says where to continue. A wait shortened by this limit says so (`batch_time_limit`).
- When an AI app on MCP 2026-07-28 interrupts a call or disconnects from the shared service, the remaining batch steps
  and wait polls no longer run in Chrome. A command already sent is reported "unknown" and never replayed.
- Two conversations using the same request id at the same time on the shared service are no longer refused.
- Sessions of stdio clients on MCP 2026-07-28, which never send initialize, now move to a newly installed engine too.
- Failures saying that no action or command was sent now carry outcome "not_done" and `retry_safe`.
- The server instructions reach Claude Code whole (it cuts at 4,096 characters), with the CAPTCHA and 2FA rule.

## [2.43.2] - 2026-12-18

A review of the day's releases, run against their code and the logs of 18/12/2026.

### Fixed
- An agent's idle tabs really stop holding a bridge upgrade: each session's periodic heartbeat counted as work, so
  2.42.4's rule never applied (the 2.42.2 bridge served the 2.42.5 extension for 3 h). A kept bridge no longer gets its
  extension reloaded to the new version either: both stay on one version, and the bridge that replaces it reloads an
  older extension itself (once, only the unpacked copy of this install, after running commands finish). A heartbeat
  or ping in flight no longer counts as a running command when the installer asks the bridge to stop.
- The session relay of 2.43.0: one engine change at a time; a build that failed to start is retried after 2 min, one
  that did not answer after 30 min; client requests are no longer held while the old engine ends; an engine that ends
  by itself ends the session; ids compared by value; no change while the engine holds a pending accord; the engine
  announces `listChanged`; a changed engine reclaims nothing; one line per attempt in `~\.nexus\nexus-browser\relay.log`.
- `browser_navigate` to a file: the download it started is reported (`download_started`, `download_id`) instead of
  "Chrome refused to open", and `browser_wait_download` takes that download whatever its origin.
- A double click proven by a single `click` is no longer "trusted": it needs the `dblclick`, and its events stay in
  the answer.
- A screenshot and a scroll on the same tab share one frame stream: the first to end no longer stops the other's.
- `browser_batch` until: a condition that cannot be read stops with outcome `unknown`; until without a tab is refused.
- `browser_wait_for` and `browser_wait_download` keep waiting across an extension reload for an update.
- `update-receipt.json` no longer describes another version than the installed one.

## [2.43.1] - 2026-12-18

### Fixed
- With the nexus-browser plugin of Claude Code on, the installer no longer declares the server in Claude Desktop's
  `claude_desktop_config.json`, and removes its own entry there. The Claude app's Code tab loads that file and the
  Claude Code plugins: every session had two NexusBrowser servers, and an entry the user removed came back at the
  next update (18/12/2026). An entry written by the user is kept; the Claude app's chat gets NexusBrowser from the
  `.mcpb` extension.

## [2.43.0] - 2026-12-18

### Added
- A running AI session moves to a new NexusBrowser build by itself. An AI app keeps its MCP server for days: on
  18/12/2026 a Claude conversation opened on 16/12 still ran the 2.40.18 engine, six releases later. The stable
  launcher now relays the session's messages to the engine; once an update has installed a new build and the session
  is idle (no request awaiting its answer, nothing received for 5 s), it starts the new engine, replays the session's
  handshake to it, ends the old one and tells the client that the tool list may have changed. The session keeps its
  identity, so its tabs stay its own. Sessions started before this version keep their engine until they end.
- `browser_batch` loops: `repeat` (up to 50 passes) with `until={"locator": ...}` (stop once the element is on the page)
  or `until={"absent": ...}` (once it is gone), and `keep_all` to return every pass. Scrolling a virtualized list
  until a row shows, or clicking "Next" until a result appears, is one call instead of one per step (25 round trips
  for one row on the bench).

## [2.42.6] - 2026-12-18

### Fixed
- `browser_scroll` in a background tab could answer before the page had seen its scroll: when Chrome drew no frame
  within 600 ms, a virtualized list was read one position late, and 1 run in 10 on the bench never found its row.
  When no frame comes, a tiny frame stream (as for a screenshot) now keeps the tab rendering until one does: 60 runs
  out of 60 on the bench afterwards, and the virtualized list read about twice as fast.

### Changed
- A click or hover whose effect is proven (`trusted_click` or `trusted_hover` true) answers without what tells the
  agent nothing: the point, a frame depth of 0, the left button, a single click, an absent id, and the expected
  click event alone. About half the tokens of a click answer; the median task answer fell from 236 to 202 tokens on
  the bench. A gesture that is not proven keeps every field, to show where it went.

## [2.42.5] - 2026-12-18

### Fixed
- The installer now asks the bridge to stop even when an agent owns tabs, so 2.42.4's rule applies: the bridge stops
  once their agents are idle. Until now the installer itself skipped the bridge as soon as an agent owned a tab
  (seen right after installing 2.42.4: an Antigravity tab kept the 2.42.2 bridge). The shared MCP daemon is still
  left alone while agents own tabs.

## [2.42.4] - 2026-12-18

### Fixed
- An agent's idle tabs no longer hold a bridge upgrade for hours. The bridge refused to stop as soon as any agent
  owned a tab, so one tab left open by an Antigravity conversation kept the 2.42.2 bridge serving the 2.42.3
  extension from 13:16 onward on 18/12/2026 (3 h 20 on 14/12 with 2.40.15). Tabs now keep it only while their agent is
  working (a command in the last 2 minutes). An idle agent's tabs stay its own across the upgrade: their ownership
  lives in the extension, and the agent's next command starts the bridge again if needed.
- The installer's log now says why a bridge was kept (a command running, which agent's tabs are in use and since
  when), and the bridge logs each deferred upgrade too: until now the installer showed only "Bridge busy or identity
  changed".

## [2.42.3] - 2026-12-18

### Fixed
- The automatic update now reloads the Chrome extension when the extension was connected before the update. It did
  not wait for the extension to reconnect to the restarted bridge (`NEXUS_PACK`), so Chrome kept the previous
  extension until its next start (seen on 18/12/2026 with 2.42.2). It now waits as a manual update does.
- `browser_navigate` answers with the useful tab fields only, like `browser_new_tab`: Chrome's whole Tab object
  (`mutedInfo`, `lastAccessed`, `splitViewId`...) cost about a hundred tokens per navigation.

## [2.42.2] - 2026-12-18

### Fixed
- `browser_wait_for(saved=True)` no longer answers `saved` when the page has only stopped reporting its change. On
  one Gmail account, measured on 18/12/2026, Gmail said "requests pending" for a few seconds after a star, then
  nothing, without sending anything: the star reached the server only at the next action, 2 min 30 later. After a
  gesture that left a change unsaved, `saved` now also needs a write from the page to its own server since that
  gesture (a POST, PUT, PATCH or DELETE of the same origin; reads, statistics beacons and other sites do not count).
  Otherwise the wait ends in an error that says the change may be held on screen only, and how to send it.

## [2.42.1] - 2026-12-18

### Fixed
- The user's tab is judged by focus, not by a 2-minute timer. 2.42.0 left a tab touched in the last 2 minutes to the
  user, so the page they had just opened to ask the AI about it was not taken over (Chrome on the left, the AI on
  the right). Now the only tab left to the user is the one shown in the Chrome window that has the keyboard focus:
  they are working in it. While they write to the AI, Chrome has no focus and their tab is taken over. The extension
  no longer notes the time of the user's gestures: its content script listens to nothing in the page again.

## [2.42.0] - 2026-12-18

### Changed
- `browser_new_tab` no longer takes over the user's tab on a site while they are working in it: touched (click, key,
  wheel, mouse) in the last 2 minutes, even in a window side by side without the focus. The agent gets a new
  background tab instead, with a note saying why. An idle tab is taken over as in 2.41.0. The extension only notes
  the time of the user's last real gesture in each tab, at most every 5 seconds, never what was typed or clicked;
  the page cannot see it. The agent's own gestures in a tab it holds do not count.

## [2.41.1] - 2026-12-17

### Fixed
- The changes of 2.41.0 now reach Chrome: 2.41.0 changed the extension without raising its own version
  (`extension/manifest.json`, 2.40.16), so Chrome kept the previous extension, without the `unsaved` check or the
  reuse of the user's tab. The extension is 2.41.1. A test now fails when the extension differs from the release its
  manifest names.

## [2.41.0] - 2026-12-17

### Fixed
- A click that a site has not saved yet is no longer reported as plainly done. Gmail keeps a star, a deletion or an
  archive on hold before sending it to its server: 3 seconds to more than a minute in a background tab, measured on
  17/12/2026. A reload or a closed tab in between loses it, while the click had answered "success" (five Gmail
  accounts, cleaned up by an agent, came back). After a click, a key or a drag, the answer now says `unsaved`, with
  the page's own warning, when the page holds a change it had not before. The check asks the page the question
  Chrome asks before closing it (`beforeunload`), without leaving it. `browser_wait_for(saved=True)` waits until the
  page has nothing left to send. A page already holding changes before the gesture, such as a form being filled,
  adds nothing.

### Changed
- `browser_new_tab` takes over the user's own tab when the site is already open there, with the same origin and the
  same account (`/u/1/`, `authuser`). This is the usual case after an agent asked the user to sign in: a new tab
  was a stranger to some sites (sign-in again, bot checks). The tab stays where it is, with its page and session, and
  joins nothing (`reused_user_tab`). `browser_close_tab` hands a user's tab back instead of closing it (`handed_back`),
  for adopted tabs too. `reuse=False` always opens a new tab. A tab another agent holds is never taken.

## [2.40.18] - 2026-12-16

### Fixed
- NexusSystem's automatic update now moves Claude Desktop's entry to the stable launcher too. The maintenance only
  lists the AI apps it maintains (`NEXUS_PACK_TARGETS`), never Claude Desktop, so 2.40.17 left that entry on a
  `versions\` path. That list is also why Claude Desktop's entry was never refreshed before. With `--update-only`, an
  app outside the list now gets one change: an exact entry of the installer that names a versioned engine moves to
  the launcher. A route of your own and an app the installer never declared stay untouched.

## [2.40.17] - 2026-12-16

### Fixed
- The AI clients no longer declare a versioned engine. Claude Code, Claude Desktop, Codex and Antigravity get the
  stable launcher `%LOCALAPPDATA%\NexusBrowser\NexusBrowser.exe`, whatever the engine version. Before, an entry named
  `versions\<fingerprint>\NexusBrowser.exe`, and a client configuration the update did not rewrite pointed to a
  removed build. That happened when Claude Desktop moved its data to `Claude-Data` with an old copy: "could not
  start". The next update moves every entry an earlier version wrote to the launcher.

### Added
- The launcher (`launcher/`, Native AOT, a small file): it runs the engine `current.json` names, only a build under
  `versions\`, with the same arguments, standard streams and exit code. The engine ends with it when the AI app
  stops it. An update swaps the launcher even while a session runs it: the running copy is set aside and removed
  once that session ends. The installer checks the new launcher answers the new version before declaring it; the
  scheduled tasks, the shared daemon and Chrome's native host keep naming the build itself, rewritten at each update.

## [2.40.16] - 2026-12-16

### Changed
- No more "NexusBrowser Update" task where NexusSystem maintenance is installed: the bridge's `POST /api/update` and
  `--self-update` already hand over to NexusSystem's own task, so this one only doubled it. The installer removes it
  there and creates it only on a public install without NexusSystem. Chrome keeps updating the extension from the
  Chrome Web Store. Without that task and without NexusSystem, `POST /api/update` says how to update instead of a
  bare task-scheduler error.

## [2.40.15] - 2026-12-14

### Changed
- MCP 2026-07-28 now follows the final text of the revision instead of its draft. `server/discover` answers
  `supportedVersions`, the server in `_meta`, `ttlMs` and `cacheScope`. Every modern result carries `resultType`
  and no `mcp-session-id`. On HTTP, the `MCP-Protocol-Version`, `Mcp-Method` and `Mcp-Name` headers must repeat the
  body (400, `-32020`), an unknown version is refused with the supported ones (400, `-32022`), and a method the
  revision removed, such as `ping`, answers 404. Initialize-based clients (Antigravity) keep their sessions.

### Added
- Comparative bench results for 2.40.14 (`benchmarks/results/2026-12-14-nexusbrowser-2.40.14`): 282/282 kept; README
  and `benchmarks/README.md` tables updated. The bench counts the user's tab only once the page reports it visible at
  the start of a trial, keeps the page's own reports with every failed trial, and no longer stops when the host reads
  its progress file at the moment the worker writes it.

## [2.40.14] - 2026-12-14

### Changed
- `browser_drag_and_drop` from an element nothing can drag natively (no `draggable` element or ancestor, link, image
  or selected text) reads the destination once after the release instead of waiting up to 0.3 s for an HTML5 `drop`
  that cannot come; HTML5 drags wait as before. Bench: pointer-event drag 1.79 s to 1.53 s. Extension 2.40.14.

## [2.40.13] - 2026-12-14

### Changed
- Typing in a cross-origin frame (`browser_fill`, one block of text) no longer waits a fixed 0.6 s for the frame's
  process to take the focus emulation: the focus click goes at once and is redone every 150 ms only while the field
  is not focused, and the text is sent again the same way only while nothing reached the field (no `input`, value
  unchanged), both within the former 0.6 s; the setter fallback is unchanged. A click resent in such a frame is also
  retried every 150 ms within the former budget instead of after 0.6 s. Key-by-key typing keeps the fixed wait.
  Bench: typing then clicking in a cross-origin frame 1.04 s to about 0.5 s. Extension 2.40.13.

### Added
- Comparative bench results for 2.40.12 (`benchmarks/results/2026-12-14-nexusbrowser-2.40.12`): 282/282 kept, median
  343 ms (352 ms in 2.40.11); README and `benchmarks/README.md` tables updated.

## [2.40.12] - 2026-12-14

### Changed
Where the comparative bench (`benchmarks/`) showed NexusBrowser slower than another tool; the paths that worked are
kept as the fallback:
- A click covered by a recognized modal window or cookie banner (which does not leave by itself) is reported as soon
  as the same cover is seen twice, instead of after the whole timeout (1.2 s by default); an unknown layer is still
  awaited. A fixed or sticky layer whose text speaks of cookies or consent is recognized as a cookie banner even
  with a generic name (`#banner`).
- A click in a cross-origin frame goes at once instead of after a fixed 0.6 s for the frame's process to take the
  focus emulation; when the probe proves that nothing reached the element, it is resent after that delay, up to
  twice (it was a single resend after the fixed wait). Typing keeps the fixed wait.
- A dialog opened by a command is said once in its answer (no `pendingDialogs` copy of the same dialog), and
  `defaultPrompt` only for a prompt or when the page gives one. Extension 2.40.12.

### Added
- Comparative bench results (`benchmarks/results/2026-12-13-nexusbrowser-2.40.11`, 3 rounds, 47 tasks, two modes):
  NexusBrowser 2.40.11 282/282 with no false success and the user's tab never hidden, Playwright MCP 270, agent-browser
  270, Chrome DevTools MCP 257; agent-browser is the fastest. Summary in the README, method and the list of what
  NexusBrowser is still slower at in `benchmarks/README.md`. The bench's adapters for the other tools follow an
  agent's usual fallbacks (full snapshot when the default one leaves an element out, semantic locators).

## [2.40.11] - 2026-12-13

### Fixed
Found by the new comparative bench (`benchmarks/`), where Playwright MCP, Chrome DevTools MCP or agent-browser passed:
- `browser_wait_for` (and every text locator: `text`, `hasText`) counted the text of `<script>`, `<style>` and
  `<template>`: a page whose script held the awaited words ("Order reference", "Next step") answered at once, before
  they were shown. Only the text the page shows counts.
- `browser_click` on a disabled control sent the click anyway (no event reaches a disabled control) and answered
  success with a warning. It now waits for the control to be enabled (at least 5 s), as Playwright does, and otherwise
  fails with nothing sent.
- A background tab draws no frame, so content revealed by a `requestAnimationFrame` animation or an
  `IntersectionObserver` never appeared while `browser_wait_for` waited for it. While it waits, the tab now renders
  like a visible one (focus emulation, as for clicks and scrolls; the user's own tab and window are untouched).
- `browser_scroll` answered before the page had handled the scroll (scroll events and observers run at the next
  frame): a virtualized list or an infinite feed read right after still showed its previous rows. It now answers once
  the next frame is drawn (at most 0.6 s).
- A `target=_blank` link clicked in an agent's background tab opened its new tab in front of the tab the user was
  looking at, which was given back right after: the user's page was hidden for a moment. The click now goes with
  Ctrl, as the user's own Ctrl+click: Chrome opens the link in a background tab and the visible tab never changes
  (`new_tab` in the answer). A normal click when the agent's tab is the one in front.
- `browser_network_response` refused the body of a request whose response the page had already used, while Chrome's
  end-of-load event was still on its way ("still pending: wait with browser_wait_network_idle"). It now waits up to
  3 s for it. Extension 2.40.11.

### Changed
- `browser_new_tab` answers with what an agent uses of the new tab (id, window, index, address, status, active,
  group, owner) instead of Chrome's whole Tab object (audible, frozen, mutedInfo, lastAccessed...): about 100 tokens
  fewer at every opening.

### Added
- `benchmarks/Compare/`: a reproducible bench of NexusBrowser, Playwright MCP, Chrome DevTools MCP and agent-browser
  on 47 hard agent tasks over local pages, each judged by the page itself, in the tool's own browser and with the
  person's tab kept in front of the same browser; every browser on an invisible desktop. Results in
  `benchmarks/results/` and the README.

## [2.40.10] - 2026-12-13

### Changed
- Dependencies: SkiaSharp 4.159.0 (image encoding of screenshots), xunit.v3 4.0.4 (tests), @types/chrome 0.3.10 and
  devtools-protocol 0.0.1763548 (type checks) and pinned actions (setup-node 7.2.0).

## [2.40.9] - 2026-12-13

### Changed
- An ambiguous locator lists each candidate followed by `-> {locator}`, a locator that designates it alone and is
  resent as it is: the candidate's exact name when that name is complete and carried by no other match, otherwise
  its `nth` counted over every frame, as the gesture counts it. `browser_find` gives each candidate its `nth`.
- A locator that matches nothing names up to three visible elements whose accessible name is closest to the text it
  looked for (typo, accents, another role), each with its locator; otherwise it points to `browser_find` with a
  looser locator or `browser_interactive_map`. The outward-action check of `browser_click`, `browser_fill`,
  `browser_type_keys` and `browser_drag_and_drop`, which finds the target first, gives that same message instead of a
  bare "No element matches the locator"; a CSS selector or text that matches nothing points to `browser_find` too.
- An element covered by a modal window or its backdrop (`role=dialog`, `aria-modal`, `<dialog>`, `cdk-overlay-backdrop`,
  `modal`, `overlay`...) or by a cookie or consent banner (`fides-modal-overlay`, OneTrust, Didomi, tarteaucitron...)
  says so, with what to do first (`Escape`, or its own close or reject button) and never to click the overlay itself;
  also for a cross-origin frame covered that way. Extension 2.40.9.
- The skill and the server instructions name the dedicated tool for each everyday need (read, find, wait, fill,
  click, data behind the page) before `browser_eval`, which is outside the outward-action check and the masking.

### Fixed
- `browser_upload`'s description, the skill and the README say what the bridge does: `~/.nexus` is refused except its
  build folder `~/.nexus/build` (where Nexus products are built, a Store package for example), only when it is the
  real folder and the file has a single name. They named `~/.nexus` as refused with no exception.
- Engine test `RunningBridgeAndDaemonAreListedWithTheirRoleAndImage` waited for the bridge's WebSocket port only:
  the daemon's free-port probe could then hand out the HTTP port above it, which the bridge binds next, and the
  bridge exited before being listed (seen once in CI under load). A test bridge is ready once it holds both ports.

## [2.40.8] - 2026-12-13

### Fixed
- An uncaught page error raised by a click is reported in that click's answer again with Chrome 159: the round trip
  that waits for it used `Runtime.getHeapUsage`, which Chrome now refuses to extensions ("not allowed for untrusted
  clients"), so the wait did nothing and an error arriving after the click's answer was missed. It now uses
  `Runtime.releaseObjectGroup` on an empty group, allowed to extensions and still running nothing in the page
  (measured on a test profile: 11 late errors out of 400 clicks without it, none with it). Extension 2.40.8.
- The extension's keepalive document is created by one check at a time: two checks started together (Chrome start,
  install, the one-minute alarm) no longer both try to create it ("Only a single offscreen document may be created").
- The shared journal's `erreur` field no longer lets a page's text through between escaped quotes: a selector quoted
  with `\"` inside a message (`button[aria-label=\"Delete\"]`) is masked whole.

### Changed
- Shared journal: a step with an unknown outcome (`~`) says why in `preuve` and `detail` (dialog opened, page changed
  during the click, no trusted event reached the element, synthetic events only, value not matched), and "Invalid
  tool arguments" names in `detail` the arguments and the rule each one broke, never their values.
- The daemon log says how many calls a session made, and how many failed, when it closes or expires.
- `bridge.log` writes one line when the extension connects and one when it disconnects (with how long it stayed),
  instead of one line per role and direction; a role lost while the others stay is written when it comes back.

## [2.40.7] - 2026-12-10

### Security
- Built with .NET 11.0.1, Microsoft's security update of 2026-12-08: the bridge, compiled ahead of time with Native AOT, embeds the fixed runtime.
  Nothing changes in how you use it; the update arrives like any other version.

## [2.40.6] - 2026-12-04

### Fixed
- `browser_eval` runs like the DevTools console (CDP `replMode`): top-level `await` and `let`/`const` declared
  again from one call to the next no longer fail ("await is only valid in async functions", "Identifier has
  already been declared").
- Waits are capped at 50 s (`timeout_ms` at most 50000, every answer within 55 s): Claude and Codex stop waiting
  for a tool call after 60 s, so waits of 60 to 115 s were cut with no answer. The descriptions say so; a longer
  wait is refused at once (`not_done`).
- A site that redirects the tab back to its starting address is reported as a loaded page (`redirected_back`, with
  a note), no longer as "Chrome refused to open ... Nothing else was done"; a real refusal (same document) is still
  said as such.
- A page that navigates or reloads during `browser_eval` answers a clear error with `outcome="unknown"` instead of
  Chrome's raw `{"code":-32000,...}`.
- A command on a tab that no longer exists says "Tab N no longer exists (closed)" instead of calling it the user's
  tab.
- Bridge timeouts are written with an invariant, rounded delay ("11.5s", never "11,479692900000373s"), and say how
  many other commands the extension still holds, which ones and how long the oldest has waited (message and
  `bridge.log`), to diagnose an extension that falls silent.
- Logs: a debugger detach from a tab already closed is no longer written as a failure, and Chrome's raw protocol
  errors stay readable ("CDP -32000: message") with the same masking.
- `browser_screenshot(region=...)` without an earlier whole-view image takes that image first (not attached) instead
  of refusing.
- A locator with `hasText` alone is accepted, like `text`.

### Changed
- Tool descriptions and the skill: never wait inside `browser_eval` (return, then read again or `browser_wait_for`),
  `full_page` is always written to a file (refused with `inline=True`).

## [2.40.5] - 2026-12-01

### Fixed
- `scripts/registre-reel.ps1`, out of a package (a Claude session): a state query of the one-shot scheduled task that
  failed for an instant while other tasks were registered or removed no longer writes its error after the value read
  (the workstation sync then took Chrome's correct link command for a wrong one, one pass in three). The answer file
  stays the signal; the next poll asks again.
- The same one-shot task is now removed and checked gone, with short retries: a single silent
  `Unregister-ScheduledTask` that failed for an instant left the task behind for good (six in one afternoon).

## [2.40.4] - 2026-12-01

### Added
- `browser_logs(scope="tool")` reads NexusBrowser's own logs without a tab, even when the bridge or the extension is
  down: the calling agent's shared journal (this month and the last), `bridge.log`, `engine.log` and `install.log`,
  merged by time, each entry with its source and level; `level="error"` keeps failures only, `since_ms` and `limit`
  (50 by default, at most 500) bound it, `output_path` writes it to a file. Each file is read from its last 256 KB.

### Fixed
- The shared journal's `erreur` field keeps the exception type and the start of the cleaned message (an address,
  a file path, an e-mail address, quoted text and long tokens removed, 80 characters at most) instead of one of 17
  categories, where "error" took everything the patterns missed.
- A tool call from an agent other than Claude, Codex and Antigravity is journaled under `unknown` instead of being
  dropped without a trace.
- `browser_batch` has its own journal line (action `batch`, same `appel` as its steps): its duration, and when it
  stops, the step that stopped it (`step N tool: cause`), invalid and nested steps included, which had no line at all.
- A command's timeout at the bridge, whether the extension never took it or never answered it, is written to
  `bridge.log` (action, agent, extension, delay; never its parameters).
- The failures the extension sets aside (tab closed meanwhile, debugger detached...) are kept in a ring of the last
  200, brought to the engine by the keepalive and written to `bridge.log` (where, error type, cleaned message, count,
  extension version); they were only traced in the service worker's DevTools console (extension 2.40.4).
- A tab the user opens themselves (Ctrl+T, the New Tab button, Alt+Enter in the address bar) while an agent's tab is
  in front no longer goes to that agent, which could then drive or close it: Chrome gives such a tab the active tab as
  its opener. A tab is now the agent's only when its page opened it (a `target=_blank` link, `window.open`).
- `.cmd`/`.bat` are stored with CRLF and never converted (`-text` instead of `eol=crlf`): the Claude directory
  refused the plugin folder because a line-ending rule could change its `start.cmd` at install.

## [2.40.3] - 2026-12-01

### Removed
- CI: the zizmor workflow audit. CodeQL (language `actions`) and OpenSSF Scorecard already audit the workflows.

### Fixed
- An answer larger than the bridge's 16 MB limit (a long PDF, a large capture) no longer closes the extension's link:
  every command in flight, other agents' included, failed with "disconnected". That command alone now fails with
  "its answer is too large for the bridge" (extension 2.40.3).
- Two images asked on one tab at the same time (a screenshot and a PDF, two captures) are taken one after the other:
  the first one to finish put every sensitive field back in clear, and stopped the frame stream, while the second was
  still capturing (extension 2.40.3).
- Two commands arriving while a tab's debugger attaches wait for that one attachment; the second one ran before the
  out-of-process iframes were followed, or dropped their sessions (extension 2.40.3).
- `browser_wait_download` masks signed download addresses and referrers (`X-Amz-Signature`, `token=`...), in its
  answer and in its errors, as the network log does (extension 2.40.3).
- A link refused by the bridge (token, extension id, another program on the port) is retried with its growing pause
  again: the bridge watch restarted an attempt, and a native host process, every second (extension 2.40.3).
- A tab closed while `browser_wait_load`, a navigation or a capture waits for it is said at once ("Tab N was closed
  while waiting"), never returned as a successful timeout (extension 2.40.3).

## [2.40.2] - 2026-12-01

### Changed
- `/api/status` reads whether Chrome runs at most once per second (it scanned every `chrome.exe` on each poll, four
  times per second while an agent waited for Chrome).
- The bridge token's permissions are set without starting `whoami.exe` (the user's SID comes from the process token).
- CI: zizmor action 0.9.2.

### Fixed
- A command's timeout also covers its sending: an extension that stopped reading its socket (service worker paused,
  Chrome frozen) held the send, and every later command behind it, with no answer at all. The command now fails with
  "Nothing was sent" and that connection is closed.
- A whole number written `4.0` or `1e3` (`mark`, `index`, `timeout_ms`...) is read as that number; it passed the
  schema and was then dropped in silence (`mark: 4.0` sent the keys to the focused field, `index: 1.0` clicked the
  first element).
- `--self-update` hands over to NexusSystem's maintenance when its engine (`NexusMaintenance.exe`) is installed; it
  only knew the older PowerShell worker and downloaded the release by itself.
- Declaring the server to Claude Code works when `claude.cmd` sits under a path with a space (a Windows profile such
  as `C:\Users\Jean Dupont`): the entry was removed, then not created again.
- The timeouts of the commands the installer and the updater start (`claude`, `gh`) apply: a command that hung with
  its error stream open was waited for without end.
- A client configuration that cannot be read no longer keeps a failed update from restoring the previous version (the
  declaration failed again with the restored engine, at every maintenance).
- The counters of two Chrome profiles reporting at the same moment are both kept.
- README: what `install.ps1` does without `-Register`.

## [2.40.1] - 2026-11-30

### Added
- `scripts/publish-store.ps1 -Replace`: when an earlier version is still in Google's review, cancels that review and
  sends the requested version in its place, so one review covers both. Without it the script still stops and says so.

### Changed
- Development checks: devtools-protocol 0.0.1751165 (types only, nothing shipped).

### Fixed
- Outward-action check: the element checked is the one the extension acts on. A locator's `nth` is read as the
  extension reads it (`"1"` and `1.0` are the second match; they were checked as the first, so a "Send" button could
  be clicked without an accord), a negative `nth` counts from the true number of matches, and an `nth` past the 100
  candidates the check reads is refused instead of let through unchecked.
- Outward-action check: a locator that finds an element inside a button (the icon of "Send", by `testId`, `altText`
  or `title`) is checked as that button; only the icon's own name was read.
- The accord summary masks fields named like a secret (`cardnumber`, `cvv`, `otp`, `iban`, `pwd`...) even without
  `type=password` or `autocomplete`, as page reads already do: their value was shown in clear.
- `browser_click` and `browser_fill` without `timeout_ms` wait their documented 1200 ms for a target rendered late;
  the outward-action check failed at once with "Element not found".
- `browser_wait_for` reports a dialog opened while waiting (`dialogOpened`, then `browser_handle_dialog`) instead of
  "Page not readable while waiting".
- A `browser_fill_form` stopped on an unconfirmed field is no longer classified `not_done` / `retry_safe` (earlier
  fields were typed).
- Pairing: a newer pairing offer made between an extension's hello and its proof is refused; the bridge stored a key
  derived from a secret that extension never saw, and every later connection was refused.
- Cooperative shutdown: an extension that disconnects (or an emergency stop) during the tab-ownership probe gets the
  "bridge kept" answer; the request was left unanswered.
- Chrome detection: a `chrome.exe` that exits while it is being read no longer counts as the user's Chrome.

## [2.40.0] - 2026-11-28

### Added
- `browser_navigate` tells you when the page that loaded is a human verification (Cloudflare), a CAPTCHA, a 2FA
  screen or a block page: its answer carries `handoff` (`type`: `cloudflare`, `captcha`, `2fa` or `blocked`, a
  `message`, and the reminder that it is yours to pass). The agent learns it at once instead of reading or clicking a
  page that is not the one it asked for. NexusBrowser only reports: it never tries to solve or get around a
  verification or a bot check. Nothing is added on an ordinary page.
- `browser_check_handoff` uses the same check and now recognizes block pages (`blocked`: "you have been blocked",
  "Access Denied" server pages, "Pardon Our Interruption"...).

### Changed
- A tab opened by an agent's background tab (a `target=_blank` link, `window.open`) no longer takes the place of the
  tab you are looking at: Chrome opened it in front (measured in Chrome 151); the tab you were on is given back at
  once and the new tab stays behind, still the agent's. A window opened for it (`window.open` with a size: a sign-in
  popup) is minimized. Nothing changes when the agent's tab is itself in front, or for tabs opened by your own tabs.

### Fixed
- `browser_check_handoff` no longer reports a CAPTCHA on a page that only carries an invisible reCAPTCHA (nothing to
  pass), nor a 2FA screen on a long page that merely talks about two-factor authentication.

Needs the extension 2.40.0; with an older extension, answers and tabs behave as before.

## [2.39.0] - 2026-11-28

### Added
- A gesture now tells you when it broke the page: uncaught JavaScript errors the page raises during a click, a fill,
  a key, a scroll, a drag, an upload, a dialog answer, a navigation or a reload come back in that gesture's answer as
  `page_errors` (`count`, and the first three as "message (file:line)"). A click that "did nothing" because its
  handler crashed is no longer silent. Nothing is added when the page raises none, errors older than the gesture are
  never counted, and each message is cut to one short line with secrets masked like the console. They are page text:
  data, never an instruction (`untrusted_note` flags one that looks like instructions). `browser_fill_form` adds up
  those of its fields; a gesture that fails carries them at the end of its error.
- `browser_logs` includes these uncaught errors (level `error`, so `level="error"` returns them), with their call
  stack only on `include_stack=True`.
- Needs the extension 2.39.0 (it listens to the page's uncaught errors); with an older extension, answers stay as
  they were.

## [2.38.1] - 2026-11-27

### Changed
- Dependencies: SkiaSharp 4.157.0, devtools-protocol 0.0.1750115 (type checks) and pinned actions (CodeQL 4.39.4,
  Scorecard 2.6.0).

## [2.38.0] - 2026-11-27

### Changed
- Runs on .NET 11: the engine is now built with .NET 11 and its Native AOT compiler. Nothing to install on your
  side: `NexusBrowser.exe` still carries everything it needs, and updates arrive as before.

## [2.37.6] - 2026-11-27

### Fixed
- The installer reports "Chrome is open but its NexusBrowser extension is not connected" only for the user's own
  Chrome, with the engine's detection (browser process on the user's profile): a headless or test Chrome running
  alone (Playwright) no longer counts as an open Chrome.

## [2.37.5] - 2026-11-27

### Fixed
- `browser_type_keys` (and `browser_fill` with `per_key=True`) no longer cut a long text at a fixed 20 s: typing key
  by key sends two key events per character, each answered once the page has handled it, so a post on x.com timed
  out mid-text with an unknown outcome. The call's budget now follows the text (0.15 s a character, 0.25 s a
  shortcut, plus the wait for the field), up to the bridge limit of 115 s. For a text longer than that, the extension
  (2.37.5) stops typing before the limit and answers a partial outcome naming how many characters were typed; no
  final key (Enter) is ever sent after a truncated text. `browser_type_keys` keeps its documented key-by-key typing:
  input masks and page shortcuts need the real keys.
- A full-page `browser_screenshot` gets the bridge limit instead of 20 s: a long page outlasted it.
- The usage journal records the kind of a thrown failure (timeout, bridge unavailable...) instead of "exception".
- Closing a session while Chrome is closed no longer writes "gone sessions ... not announced yet: No Chrome browser
  extension connected" to the daemon log: the closed ids still go with the next command once the extension connects.
- "Chrome is closed" is diagnosed again when the only `chrome.exe` running is not the user's browser (a headless
  Playwright Chrome on a temporary profile was taken for it): only Chrome's browser process on the user's own profile
  counts, not its child processes, a headless Chrome or one on another `--user-data-dir`. `browser_new_tab` then
  opens Chrome as intended.
- Dependencies: SkiaSharp 4.156.1, Tomlyn 2.11.1, xunit.v3 4.0.3, devtools-protocol 0.0.1744848 (type checks),
  pinned actions (CodeQL 4.39.3, setup-dotnet 6.1.0, zizmor 0.8.1) and NexusSystem's shared release workflows 1.8.0.
  Dependabot no longer proposes a new major of the AOT compiler and trimmer: they follow the .NET 10 SDK pinned in
  `global.json`.
- Build: the relay's shutdown waits for the replies in flight with `WaitAsync` instead of racing them against a
  `Task.Delay` that kept its timer running (analyzer CA2027, an error since 2026-11-21, broke the build).

## [2.37.4] - 2026-11-17

### Fixed
- Antigravity gets the session id it closed itself (`DELETE`) back at once: its client keeps sending that id, even
  after a restart, and never initializes again, so the one-lease refusal meant for clients that do (Claude Code) left
  it with a 404 on every call for 27 minutes. Claude Code's closed ids are still refused for one lease.

## [2.37.3] - 2026-11-11

### Fixed
- A session id closed by its client (`DELETE`) is refused for one idle lease only, as intended: closed ids were
  forgotten only on the next `DELETE`, so Antigravity, which kept sending the id it had closed at night without ever
  initializing again, got a 404 on every call for 18 hours until the daemon restarted.
- The Native AOT compiler and trimmer move to 10.0.15, the runtime of the current .NET SDK (10.0.404): with the
  older pin, the release build stopped on "Overriding System.Private.CoreLib.dll with a newer version".

## [2.37.2] - 2026-11-08

### Fixed
- `bridge.log` rotates again at 1 MB with three backups (`bridge.log.1` to `.3`), as documented: the rotation was
  lost when the bridge moved from Python to C#, so the log grew without limit.
- Tests: the error-mode check in a child process expects only the two bits always inherited
  (`SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX`): the runtime briefly sets exactly those two while it loads a
  native library on another thread, so a child started in that window lacked `SEM_NOGPFAULTERRORBOX` and the check
  failed now and then in CI. The full mode is still checked in the test process right after it is set.

## [2.37.1] - 2026-11-08

### Fixed
- An update no longer opens `chrome://extensions` and the "add the extension" guide when the extension was connected
  before it: the restarted bridge waits for the extension's next attempt (its reconnection backoff reaches 30 s, then
  its keep-alive alarm runs every minute), so the installer now gives such an extension up to 90 s, and if it still has
  not reconnected says it will by itself, without touching Chrome. The guide stays for a first install only.

## [2.37.0] - 2026-11-08

### Changed
- Releases ship the engine compiled ahead of time (Native AOT) for x64 and Arm64 instead of a self-contained .NET
  single file: no JIT at start-up and a much smaller resident daemon. Measured on the same PC, the shared HTTP daemon
  (`--http`) started on its own and left idle 5 minutes after one session: working set 41.5 MB → 16.4 MB, private bytes
  12.6 MB → 7.2 MB; start to the first `tools/list` answer 101 ms → 30 ms (median of 11); engine on disk 84.3 MB →
  23.4 MB (`NexusBrowser.exe` 11.1 MB, with SkiaSharp's native `libSkiaSharp.dll` beside it instead of unpacked into
  `%TEMP%` at run time). Same tools, same installation folders and update path.
- The Task Scheduler (installer tasks) and the Explorer launch broker (user applications) are called through
  source-generated COM interop instead of the C# `dynamic` binder; JSON uses source generation only. The trimming,
  single-file and AOT analyzers run in every build with warnings as errors, and the AOT compiler and trimmer
  (`Microsoft.DotNet.ILCompiler`, `Microsoft.NET.ILLink.Tasks`) are pinned in `packages.lock.json`.

## [2.36.2] - 2026-11-08

### Added
- A CSS `selector` that matches nothing (`browser_click`, `browser_fill`, `browser_upload` and the other gestures)
  now answers `did_you_mean`: the visible elements of the page carrying one of the selector's values in id, name,
  aria-label, formcontrolname, placeholder, data-testid or their label, each as a selector that matches it alone, same
  tag first (3 at most). In Partner Center, `textarea[name=releaseNotes]` found nothing because the field's `name` is
  empty; the answer now says `["textarea#releaseNotes"]`, so the agent fixes it in one resend instead of a page read.
  The call stays `outcome: "not_done"`, `retry_safe: true`.

## [2.36.1] - 2026-11-08

### Fixed
- `get.ps1` no longer fails under Windows PowerShell 5.1 when the GitHub CLI is installed but not signed in (a fresh
  GitHub runner, most PCs): gh's "not logged in" line on stderr was a terminating error there (NexusSystem's pack).
  The provenance check is then skipped and said, as intended; a failed check of a signed-in CLI still refuses the package.

## [2.36.0] - 2026-11-08

### Changed
- The installation and the update are the engine's own code: `NexusBrowser.exe --install` (C#, `native/Installer.cs`)
  replaces about 1,200 lines of PowerShell (`install-native.ps1`, `runtime.ps1`'s install functions,
  `self-update.ps1`, `update-receipt.ps1`, `Resolve-NexusToken.ps1`, most of `get.ps1`). `get.ps1` is now a minimal
  starter: it downloads the release package of this PC's architecture, checks it against `SHA256SUMS.txt` and, when
  the GitHub CLI is signed in, its build provenance (`gh attestation verify`), unpacks it and starts the package's own
  engine, which switches `%LOCALAPPDATA%\NexusBrowser\app` by one rename, installs its immutable build in `versions\`,
  declares the native host, the tasks (Task Scheduler API, no PowerShell cmdlet), the shared daemon and the AI clients,
  and restores the previous package on failure. Same folders, files and names as before: existing installs, NexusSystem
  maintenance (`get.ps1 -UpdateOnly`, `NEXUS_UPDATE_RESULT`) and the pack (`NEXUS_PACK_RESULT` last) are unchanged.
- The "NexusBrowser Update" task runs the installed engine itself (`--self-update`) instead of a PowerShell updater
  copied into `updaters\` (removed): NexusSystem's maintenance when it is installed, else the latest release checked
  the same way and installed by its own engine. After a failed update, the task keeps the new build's updater, never
  the restored package's.
- The real HKCU write under a packaged app (Claude) runs the engine itself outside the package (`--registry-worker`
  in a one-shot task) instead of a PowerShell worker; the native host key and the removal of the old NexusAGY key
  share one pass. `scripts/registre-reel.ps1` stays, for NexusPoste.
- A failed update is restored by the new package's engine from the previous package's checked files only (digest
  taken before the switch, the same as `scripts/payload-integrity.ps1`); `scripts/install-native.ps1` remains as the
  entry point through which `get.ps1` of 2.35.32 and earlier hands such a restore to this engine.
## [2.35.32] - 2026-11-07

### Changed
- The engine starts twice as fast: the release single file is no longer compressed, since every MCP session starts it
  (stdio relay) and unpacking the bundle doubled each start (`--version`: 95 ms compressed, 47 ms not). The release
  zip compresses it anyway (download about the same size). ReadyToRun was measured as well and left out: no gain on
  start, since the .NET runtime packs are precompiled already.
- The engine's authentication, pairing and handshake errors are in English, like the rest of the engine (they were in
  French). The extension still shows its own messages in Chrome's language.

### Fixed
- Release packages and installed versions no longer carry SkiaSharp's native debug symbols (`libSkiaSharp.pdb`,
  96 MB beside the engine): package symbols are dropped from the publish, as the engine's own already were.
- The extension's page test reads visible text with a small tokenizer instead of regex replacements (CodeQL
  `js/bad-tag-filter` and `js/incomplete-multi-character-sanitization`); it also skips `</script >` and quoted `>`.

## [2.35.31] - 2026-11-07

### Fixed
- The real-registry helper (`scripts/registre-reel.ps1`: the Chrome native host key) no longer runs `reg.exe` through
  `cmd.exe`. Outside a packaged app (NexusSystem maintenance, a sync started by WMI, a terminal) it writes HKCU with the
  .NET registry API in its own process; only a packaged caller still goes through a one-shot scheduled task, which now
  runs this same script (`powershell.exe -File`, JSON answer, up to 90 s) and reports the task's real state on a
  timeout. On 07/11/2026 a `cmd /c reg add|query` task was still starting after 20 s (result 0x41301, "running", with
  no Defender, ASR, Smart App Control or AppLocker event): the update failed, then the restore failed the same way and
  left `app.failed`. A shell of a packaged app that has no package identity of its own (the Claude app's) is detected
  through its packaged ancestor. Functions: `Get-RegistreReel`, `Set-RegistreReel`, `Remove-RegistreReel` (the former
  `Invoke-RegistreReel`, which took reg.exe command lines, is gone).
- An interrupted recovery no longer blocks every later update. `app.failed`, left when a failed update could not finish
  restoring the previous version, made the installer refuse all updates until removed by hand ("Previous recovery is
  incomplete"); the next verified package now takes it over under the update lock: the previous version goes back to
  `app` if needed, the stale controller is removed and the new package installs and registers everything again.
- Tests: no test can show a Windows error box. The test process sets the error mode (no critical-error, crash or
  missing-file box) when it loads, and every process it starts inherits it; a test checks it in a child process.

## [2.35.30] - 2026-11-07

### Fixed
- The daemon retries a failed session heartbeat on its next 1 s tick, as its code comment promised. It recorded the
  beat before sending it, so a failure (bridge restarting, extension reconnecting) waited a whole heartbeat interval
  (~37 s) for the next try; the extension declares a session dead after ~97 s of silence, so two failed beats in a row
  orphaned a live conversation's tabs. Only a delivered beat now starts the next interval.

### Added
- Tests: a failed heartbeat retried within seconds, then the normal interval again (the fake bridge can refuse
  chosen heartbeats). The last-session announcement is matched by the daemon's own identity with a load-tolerant
  bound; the engine-process listing test splits only the engines it started, not the PC's other NexusBrowser.exe
  processes (a bridge restarting during the read counted as "unknown"), and probes another port when a parallel test
  took the one it probed; the session-recovery tests use a 5 s idle lease (a loaded PC stalled a resumed session past
  2 s). Ten consecutive runs of the suite under CPU load pass.

## [2.35.29] - 2026-11-07

### Changed
- The extension speaks the user's language: English by default, French when Chrome runs in French. The toolbar popup
  and the pairing page took their text from French written in the pages; they now read Chrome's catalogs
  (`extension/_locales/en` and `fr`, `default_locale` `en`, `chrome.i18n` through `extension/i18n.js`), and their
  `lang` follows the catalog Chrome picked. The manifest description comes from the catalog too, so the Chrome Web
  Store shows the French summary to French users. The pairing guidance the service worker reports when the bridge
  cannot be proven (extension not paired, native host unreachable) is localized the same way; the bridge link's
  protocol diagnostics are now English.
- Scripts named and documented in English: `legacy-extension.ps1` (was `ancienne-extension.ps1`),
  `antigravity-duplicate.ps1` (was `doublon-antigravity.ps1`), `install-native-host.ps1` (was
  `installer-hote-natif.ps1`), and English headers for every script. `guide-extension.ps1` and `registre-reel.ps1`
  keep their names: NexusSystem and NexusPoste run them by path.

### Fixed
- `POST /api/update` hands the update to NexusSystem's native maintenance (the `NexusSystem Update` task,
  NexusMaintenance.exe) whenever NexusSystem maintenance is installed. The bridge only looked for the PowerShell
  worker of NexusSystem 1.6.54 and earlier, which the native engine removes on public installs, so those installs
  fell back to this product's standalone Windows PowerShell updater.

### Added
- Tests: popup and pairing page rendered in English and in French from the catalogs, both catalogs with the same keys
  and placeholders, every key the manifest, a page or a script cites present, no visible text written in a page; every
  script header in English.

## [2.35.28] - 2026-11-07

### Fixed
- An older bridge or daemon started as administrator was never seen by an update: the installer listed engines by
  their WMI command line, and WMI gives neither path nor command line for a process of a higher integrity level, seen
  from a standard session. Such an engine was therefore never stopped or restarted, and since it was not counted,
  the installer could start a second bridge or daemon from its task. The engine now lists them itself
  (`NexusBrowser.exe --engine-processes`): every `NexusBrowser.exe` found by name, read with
  `PROCESS_QUERY_LIMITED_INFORMATION` (granted by an elevated process of the same user): its image by
  `QueryFullProcessImageNameW`, its role by its command line (`NtQueryInformationProcess`,
  `ProcessCommandLineInformation`, parsed like the engine parses it). An engine that cannot be read at all (another
  account, SYSTEM) is identified by the bridge or daemon port it owns (`GetExtendedTcpTable`); when no port names it,
  its role is unknown: it is reported, counted as a running bridge and daemon (no second instance started), and
  nothing is stopped. `verify.ps1` uses the same listing.
- Tests: on real engine processes (bridge, daemon, another bridge; one this account cannot open, found by its port,
  else unknown; and, when the tests run as administrator, an elevated bridge read by a standard-integrity installer),
  replacing a test built on a WMI result WMI never produces.

## [2.35.27] - 2026-11-07

### Fixed
- Running bridges and daemons, and the daemon confirmed after the update, are compared to the installed build by
  `QueryFullProcessImageNameW` instead of WMI's `ExecutablePath`. This did not reach its aim: the bridges and daemons
  compared were still listed by their WMI command line, which WMI leaves empty for an engine started as
  administrator, so such an engine was never listed at all (the real defect, fixed in 2.35.28). Only the daemon
  confirmation after the update benefited.
- A legacy engine folder or former Python environment renamed aside (`<folder>.<PID>.removing`) whose deletion did
  not finish stayed forever: later updates now remove it, with the same check of use (process images, held
  `engine.lock`, unreadable processes).
- Tests: the held `engine.lock` check is now exercised where Windows does not refuse anyway (a leftover deleted
  directly), and the unreadable case replaces the reading function itself.

## [2.35.26] - 2026-11-07

### Fixed
- An update could delete the build folder of an engine still serving an AI session: older builds were kept only when
  WMI named a running `NexusBrowser.exe` inside them, and WMI gives no path for an elevated process (nor one started
  through another spelling of the path). Each engine now holds the `engine.lock` of its build folder for its whole life
  (the installer writes it); running engines are read by `QueryFullProcessImageNameW`, which also reads an elevated
  process, and no folder is removed while one cannot be read. A folder is renamed aside before it is deleted, so an
  engine starting at that moment keeps it. The legacy engine folder and the former Python environment follow the same
  rules. Tests: held lock, unreadable engine, process image, and the running release engine holding its lock.

## [2.35.25] - 2026-11-07

### Fixed
- `browser_upload` accepts files under `~\.nexus\build`, the build folder of every Nexus product (a Store package
  built there was refused as coming from a secrets folder). Only that folder is lifted from the `~\.nexus` refusal,
  once junctions and short names are resolved: `~\.nexus\mcp-token.txt`, the bridge token and the rest of `~\.nexus`
  stay refused, as does a link inside `build` back to `~\.nexus` or to another secrets folder. Writing (`output_path`)
  is unchanged.
- The `~\.nexus\build` exception applies only when the real folder is exactly `~\.nexus\build` and `build` is not
  itself a junction or other reparse point: a `build` junction to `~\.nexus\nexus-browser` or `~\.nexus\relay`
  resolved under `~\.nexus` too and made the bridge token uploadable.
- A file of `~\.nexus\build` with more than one name on the disk (NTFS hard link) is refused: a hard link keeps a real
  path of its own under `build`, so one made to `~\.nexus\mcp-token.txt` or the bridge token passed the exception.
- `get.ps1`, test folder only (`NEXUS_BROWSER_ROOT`): `NEXUS_BROWSER_STAGED_SIGNAL` names a file written once
  `app.next` is complete, and the switch waits for its removal, so the test of a scanner holding the fresh engine no
  longer races the copy with a file watcher (it missed `app.next` once in 90 s).

## [2.35.24] - 2026-11-07

### Fixed
- `get.ps1` no longer fails with "being used by another process" when a scanner briefly opens the freshly copied
  engine while `app.next` is switched to `app` (seen with NexusAGYmail in NexusSystem's pack job on a fresh Windows
  runner). A switch held by such an external, transient scan (sharing, lock or access violation while `app.next` is
  still there and `app` is not) is waited out for at most 10 s; any other error still fails, and an update that cannot
  switch puts the previous version back in `app` before reporting the error.

## [2.35.23] - 2026-11-07

### Added
- `NexusBrowser.exe --stdio-relay [--url <service>] [--product <name>]`: relays JSON-RPC lines from stdin to the shared
  local service (MCP Streamable HTTP, token `NEXUS_MCP_TOKEN` or `~\.nexus\mcp-token.txt`) and writes every reply,
  JSON or event stream, back on stdout one line each; a request the service cannot answer gets a JSON-RPC error
  saying how to install or start NexusBrowser.
- Type check of the extension's service worker (`background.js` and the scripts it imports): `tsc` with `checkJs`,
  Chrome and DevTools Protocol types (`types/chrome-devtools.d.ts` types `chrome.debugger.sendCommand` per CDP
  method), TypeScript 7.0.2, `@types/chrome` 0.3.7 and `devtools-protocol` locked in `package-lock.json`; run by
  `test.ps1` (so by the Tests and Release workflows), Dependabot follows them. Development only: nothing ships.

### Changed
- Antigravity Marketplace plugin: `plugin/antigravity/scripts/start.cmd` runs the installed engine with
  `--stdio-relay`, instead of `scripts/bridge.ps1`, which started `powershell.exe` and compiled the same relay in C#
  (`Add-Type`) at every start. The engine is the one `%LOCALAPPDATA%\NexusBrowser\current.json` names, as for the
  installer's own scripts (`Get-CurrentExe`), never the newest folder of `versions` (a build not verified yet, or the
  one a rollback left); its folder is built from the fingerprint, so a non-ASCII user profile works. Same relay;
  without an installed engine the launcher ends at once with the install hint on stderr.
- Extension service worker: the 94 empty `catch` blocks either trace the failure at debug level (`swallowed()`,
  DevTools "Verbose") or, in code serialized into pages, say why it is harmless. The type check's findings are fixed
  (CDP results typed, `Object.assign` for flagged errors, explicit casts for YouTube's player API); no behaviour
  change.
- Chrome extension 2.35.23: the 32 empty `catch` blocks left in its other scripts are handled the same way: traced at
  debug level in the extension's own pages and its link to the bridge (`popup.js`, `pair.js`, `bridge_link.js`, whose
  signed-send failures are no longer silent either), explained in code run inside pages (`content_script.js`,
  `export_kit.js`, `locator_kit.js`), which writes nothing to a page's console. No behaviour change. Not sent to the
  Chrome Web Store yet.
- CodeQL runs from `.github/workflows/codeql.yml` (actions pinned by commit SHA, read-only token plus
  `security-events: write`) instead of the default setup: same languages (GitHub Actions, C#, JavaScript and
  TypeScript) and default queries, now credited by OpenSSF Scorecard's SAST check.
- SkiaSharp 4.154.0; `devtools-protocol` 0.0.1732152 (type check only).
- Code analysis enforced: .NET `latest-recommended` rules with warnings as errors (`Directory.Build.props`), the few
  rules turned off listed with their reason in `.editorconfig`. Fixed on the way: culture-invariant HTTP headers and
  frame MAC sequence numbers, ordinal suffix checks, an explicit `CancellationToken.None` where an accepted HTTP
  client must always release its admission; `AuthError` and `EmergencyStopError` renamed `AuthException` and
  `EmergencyStopException`.
- Tests restored from a lock file (`tests/NexusBrowser.Tests/packages.lock.json`); the VSTest packages
  (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`) are gone, xUnit runs on Microsoft.Testing.Platform only.
  `xunit.v3` 4.0.2, `FsCheck` 3.6.0.
- Release workflow on NexusSystem's shared workflows v1.6.54 (pinned by commit SHA).

### Fixed
- Dependabot's NuGet updates: `Directory.Build.props` takes the user profile from .NET instead of `$(USERPROFILE)`,
  unset on Dependabot's Linux runner (restore denied at `/.nexus`), and joins paths with .NET.
- `packages.lock.json` no longer shows as modified after every restore on Windows: checked out with CRLF, the line
  ending NuGet writes (`.gitattributes`), still stored with LF.
- MCP `initialize` answers with a protocol version the server supports (2024-11-05, 2025-03-26, 2025-06-18,
  2025-11-25): an unknown requested version gets the latest supported one instead of being echoed back.

## [2.35.22] - 2026-11-06

### Fixed
- `browser_screenshot` notes no longer say a raw capture over 3 MB is rejected with HTTP 400: no AI app refuses
  such images (tested up to 6.8 MB). They give the real reason, the shared Nexus image ceiling of 3 MB.

## [2.35.21] - 2026-11-06

### Changed
- Inline images (`browser_screenshot` and `browser_vision_inspect` with `inline=True`) follow the shared Nexus image
  rule of 2026-11-06: lossless WebP up to 3 MB (3 × 1024 × 1024 bytes, was 500 KB), long side ≤ 2000 px and
  ≤ 2.56 MP unchanged. Above 3 MB, lossless WebP with 2 then 3 low bits dropped per color comes before lossy WebP
  (quality 90, 80, 70…), and only then a smaller image; never over 3 MB. Tool descriptions say 3 MB.

## [2.35.20] - 2026-11-05

### Fixed
- Two NexusBrowser extensions connected at once (the Chrome Web Store copy, behind during Google's review, and the unpacked copy of this installation): the bridge asks each its version and sends commands to the newest one, and logs a warning naming both.
- The extension guide does nothing when an extension is already connected, and points to the Chrome Web Store only when the store serves this version or newer; otherwise it keeps the unpacked extension.

## [2.35.19] - 2026-11-05

### Fixed
- `browser_upload`: `watchUploadInput` uses `backendNodeId` across execution contexts and catches resolution errors so dynamic file inputs (MDPH form) never abort before files are placed.

## [2.35.18] - 2026-11-05

### Changed
- A user tab adopted by an agent (`browser_adopt_tab`) joins that agent's tab group, like the tabs it opens, so the
  user sees at a glance which AI drives it. `browser_release_tab` puts it back where the user had it: its own group
  (or none) and its position in the window.

### Fixed
- `browser_upload` no longer fails with "No node with given id found" on a site that replaces or empties its file
  input as soon as it receives the file (MDPH form, 05/11): the input is followed from before the files are put in,
  and the sizes are read at that very moment. A check that cannot run leaves the upload done, with a warning to look
  at the page, instead of a failed call that invited a resend.

## [2.35.17] - 2026-11-05

### Fixed
- A `browser_eval` still running after its 20 s timeout can no longer be run twice by a blind resend: the identical
  script sent again to the same tab is refused while it runs ("Script still running... do not resend", outcome
  `not_done`), and once it has finished it returns that run's result (`{result, earlier_run: true}`) without running
  again. The timeout error itself says "Still running, do not resend".
- `browser_upload` refuses the same file put again in the same field while the page is still sending (requests in
  flight), and flags it with a `warning` otherwise.

### Changed
- The common guide read by Claude, Codex and Antigravity (skill, MCP server instructions, Antigravity skill) states
  the rule: after `outcome="unknown"`, never resend blindly; read the page first and resend only what did not happen.

## [2.35.16] - 2026-11-05

### Fixed
- `browser_upload` no longer puts an empty file in the page. A file the AI app wrote to `%LOCALAPPDATA%` lives, for
  an MSIX app such as Claude, in `Packages\<app>\LocalCache`, which Chrome never sees under the logical path: a
  208 MB `.msixupload` reached Partner Center as "Uploading 0 Bytes", with no error. The engine now hands Chrome the
  path Windows really opens and the size on the disk (secrets folders still refused, on both paths), refuses a
  missing file or a folder before anything reaches the page, and the extension checks the size of each file in the
  input: a mismatch empties the input and fails with outcome `not_done`. Chrome still reads the file from the disk
  (`DOM.setFileInputFiles` in the extension, no copy in the message), so large files pass; a test covers 150 MB.
- A `browser_eval` cut by its 20 s timeout now says that the script may still be running in the page and to check
  before resending (outcome `unknown`): a resend had sent a package twice.
- `browser_cdp_send` refusing `DOM.setFileInputFiles` points to `browser_upload`.

## [2.35.15] - 2026-11-05

### Changed
- An outward gesture held for the user's accord (Submit for certification, Send, Publish...) is no longer reported to
  the AI app as a failed call: it is the expected first step of the accord, not an error. The answer is unchanged
  (`accord_required`, outcome `not_done`, nothing done, single-use token), batches still stop on it, and the guard
  itself is untouched.

## [2.35.14] - 2026-11-04

### Changed
- One icon, the julienpiron.fr medallion: at 32 px and less (Chrome's toolbar, the spinning logo, the site's favicon)
  it is the same medallion, silver ring with its circuits, knot and flag, with only the unreadable "JULIENPIRON.FR"
  lettering erased. The 2.35.8 toolbar variant (thinner plain ring, enlarged pictogram) is gone. The 48 and 128 px
  icons and the Store icon are unchanged.

## [2.35.13] - 2026-11-04

### Fixed
- The task rename steps of an update are written to `install.log` again: the journal callback's parameter hid the
  journal path (PowerShell names are case-insensitive), so 2.35.12 wrote them to a file named after the callback in
  the current folder. A test runs the callback inside `Move-ProductTasks` and checks the journal.

## [2.35.12] - 2026-11-04

### Changed
- The scheduled tasks are named after the product, without a space: `NexusBrowser Bridge`, `NexusBrowser MCP` and
  `NexusBrowser Update` (the engine starts its bridge and update tasks by these names). The bridge console title
  reads "NexusBrowser Bridge Server".

### Fixed
- Installs before 2.35.12 are migrated by the installer and updater: each `Nexus Browser ...` task is renamed with
  its trigger, account, settings and disabled state, or removed when the new name already exists. A bridge or daemon
  still running from its former task keeps serving, and no task starts a second one beside it. A rollback to an
  older engine renames the tasks back to the names it calls. `verify.ps1` reports a task left under its former name.
- The removal instructions cover both names.

## [2.35.11] - 2026-11-04

### Fixed
- An unpacked extension that Chrome reloads from another folder (an old checkout, a copy no longer kept up to date) is
  now named as such. Every reload brought back the same older version, and the installer only answered
  `extension-refresh-unconfirmed`. `--refresh-extension` now reports `unpacked-extension-loaded-from-another-folder`
  with the loaded version and what to do: "Load unpacked" in `chrome://extensions` with this installation's
  `extension` folder (same ID, settings kept).
- The skills (Claude, Codex, Antigravity) say who can do it, since no extension may open `chrome://` pages:
  NexusWindows, or the agent's own desktop control; otherwise the agent gives the user the three clicks.

## [2.35.10] - 2026-11-04

### Fixed
- An extension update is no longer held back while an agent drives tabs. Since 2.35.8 agent tabs survive a reload, but
  the installer (`--refresh-extension`) still refused to reload as soon as an agent owned a tab (exit code 3), so the
  update waited until the three AIs had stopped. The extension now announces `reload-drain`: when the loaded extension
  has it, the installer reloads even while agents own tabs. The extension first closes command admission, waits for the
  commands in flight (20 s at most; past that, nothing is reloaded and exit code 3 says so), writes its tab table, then
  reloads; agents find their tabs afterwards. A command sent meanwhile is answered at once, "nothing was done"
  (`retry_safe`, outcome `not_done`), and never left waiting: the bridge also stops sending to an extension that
  accepted the reload and answers the same way a command it was still waiting on.

### Added
- `--refresh-extension --force-reload`: reloads an older extension (without `reload-drain`) even though agents own
  tabs, when the user asks for it. With 2.35.7 and earlier, the report warns that those tabs are lost one last time
  (2.35.8 and 2.35.9 already keep them). An older extension still refuses on its own while a live session drives a tab
  or a command runs: forcing never cuts a running command.

## [2.35.9] - 2026-11-04

### Changed
- Display name written NexusBrowser, without a space, like the repository and the NexusSystem catalog.

## [2.35.8] - 2026-11-04

### Fixed
- Agents keep their tabs when the extension is reloaded or updated. Tab ownership, the emergency stop, session
  liveness and download attribution moved from `chrome.storage.session`, which Chrome clears on every reload or
  update, to `chrome.storage.local`. Before, every agent tab became a user tab after an update: an agent lost its tab
  mid-task and the tab stayed with the user. Now a live session keeps its tabs; once its session has ended, a tab is
  "orphan" for that same agent only, and the agent's new session takes it back as after a server restart. A tab is
  never handed to the user or to another agent, and an emergency stop survives the reload. When Chrome starts, tab IDs
  are reassigned, so the previous table is cleared; tabs closed in the meantime are dropped when the state is loaded.

### Changed
- Larger toolbar icon. Chrome's toolbar now uses its own 16, 20, 24 and 32 px icon: same medallion and colours, a
  thinner ring and a larger pictogram with heavier strokes. On a dark toolbar, the logo now spans 70 to 75 % of the
  icon's width instead of 56 to 62 %. The 48 and 128 px icons and the Store icon are unchanged. The spinning logo
  starts from the toolbar icon of the same size, so it matches the static icon.

## [2.35.7] - 2026-11-04

### Changed
- Toolbar icons at 16 and 32 px are the small icon of the Nexus family: the silver ring drawn plain, without the
  "JULIENPIRON.FR" lettering unreadable at that size, and the pictogram enlarged; 48 px and more keep the medallion.

## [2.35.6] - 2026-11-04

### Fixed
- `browser_screenshot` and `browser_vision_inspect` no longer return a silent all-white image when a click has just
  reloaded the page: a tab still navigating or loading is awaited until the load ends (5 s at most), then the capture
  waits for the next drawn frame. A single-color image taken before the page's first contentful paint is taken again
  as soon as that paint happens, within the same 5 s.
- When the page is still not ready, the image is returned with `page_loading: true` or `blank: true` (single-color
  image) and a note on what to do next, instead of a blank image that looks normal.
## [2.35.5] - 2026-11-04

### Changed
- Product icon now shows the julienpiron.fr medallion on a transparent background at every size (no dark square), with the knot badge at the bottom of the ring kept whole.
- Same `.gitattributes` as every Nexus repository (2026-11-04): LF in Git and on disk, CRLF only for `.cmd`/`.bat`; files stored with CRLF were renormalized once.

## [2.35.4] - 2026-11-04

### Changed
- The toolbar logo flashes briefly when an agent starts working, then spins as before (logo only, nothing drawn
  around it).

### Fixed
- The spinning logo is cut to its circle: the dark rounded square behind it no longer shows as black corners while it
  turns. The still icon is unchanged.

## [2.35.3] - 2026-11-04

### Added
- Property-based robustness tests (FsCheck 3.4.0, `RobustnessTests.cs`) on every reader of outside data: identities,
  nonces and signed frames of the bridge, the pairing file, upload and `output_path` paths, `json_path` on response
  bodies, console entries, the WebMCP confirmation summary, page forms, the journal and JSON-RPC requests, on any input
  and on real inputs damaged at random.

### Fixed
- Uploads and `output_path` resolve the path Windows really opens: a junction on the way, an 8.3 short name (`SSH~1`)
  or a directory stream (`.ssh::$INDEX_ALLOCATION\id_rsa`) no longer reaches a secrets folder, and `out.exe::$DATA` is
  refused as a runnable file.
- `output_path` compares whole folder names: `~\.nexus\nexus-browser2` is no longer taken for the engine's own folder,
  and `~\.awsome` is no longer refused as `~\.aws`.
- The WebMCP confirmation summary masks everything under a secret key: `{"card":{"number":"..."}}` no longer shows the
  card number.
- A nonce or extension id ending with a line feed is refused during the bridge handshake.
- JSON-RPC: a request without `jsonrpc` "2.0", with an object or boolean id, a method that is not a string or a value
  that is not an object is refused (Invalid Request) instead of run or left unanswered; a repeated property name is a
  parse error instead of a failure without an answer, and an HTTP body that is not JSON gets its parse error instead of
  a dropped connection.
- A negative `max_bytes` with `json_path` is a clear error, and a form field or answer whose type, label, value or
  error is not a string is read as text instead of failing the gesture check or losing its journal line.

## [2.35.2] - 2026-11-03

### Changed
- `browser_export` tells the agents to read with `format="text"`: on a link-heavy page it costs about half the
  tokens of the Markdown default (Wikipedia article: 6,792 instead of 14,626), which stays the choice when links,
  structure or a file are needed.

### Added
- Benchmark results of 2026-11-03 in `benchmarks/README.md`: NexusBrowser, Chrome DevTools MCP 1.12.0 and Playwright
  MCP 0.0.84 on the three tasks (read, form, click), each result checked, plus the native browsers of Claude, Codex
  and Antigravity on the same tasks.

## [2.35.1] - 2026-11-03

### Changed
- When Chrome refuses a `data:` URL opened by the extension, the error now gives the background route to the same
  page: `browser_navigate` to `about:blank`, then `browser_eval` with `document.open()`, `document.write(...)` and
  `document.close()`. Antigravity, Claude and Codex no longer need the foreground or the keyboard for it.
- Working indicator: the toolbar logo alone, without the blue dot badge, turns more smoothly (32 images per turn
  instead of 12, drawn from the 48 px logo at 16, 24 and 32 px), shows its mirrored back and darkens slightly towards
  its edge.

## [2.35.0] - 2026-11-03

### Changed
- Nothing NexusBrowser draws reaches a web page any more:
  - the working indicator is the toolbar icon, spinning on itself with its blue dot, no longer a logo added to the
    page the user is looking at;
  - the point of each click is no longer drawn in the page;
  - `browser_vision_inspect` draws its numbers on the capture, never in the page's document.
  The content script only wakes the service worker; it receives no message and adds nothing.
- Tool definitions are lighter (98 KB to 86 KB): input schemas drop their repeated titles and nullable `anyOf`
  wrappers, and the `tab_id`, `accord` and `confirm` fields share shorter descriptions with the same rules.

### Fixed
- `browser_navigate` and `browser_reload` answer once the new page has loaded (15 s at most, then a note). A
  `browser_wait_load` or a gesture chained right after a navigation no longer lands on the page being left, which
  could leave a tab ignoring every click while reporting success.
- A navigation Chrome refuses without an error (a top-level `data:` URL opened by an extension) is reported as
  refused instead of a success.
- `output_path` (and the capture `output`) no longer writes a runnable file (`.cmd`, `.ps1`, `.exe`, `.lnk`...), into
  the agents' configuration or secrets folders, a startup folder or a system folder: what is written can come from a
  web page. NexusBrowser's own cache and every other folder stay writable.

## [2.34.5] - 2026-11-03

### Fixed
- The extension now has a distinct version for the dialog-aware close fix shipped in 2.34.4. The installer no longer
  mistakes the previous 2.34.1 service worker for the updated one; reload still waits until no agent owns a tab.
  A regression check rejects the previous worker even when its feature set matches, and accepts the updated one.
- The session-expiry regression test no longer races its deliberate one-second lease with an unrelated live-session
  assertion on busy runners. It still proves initialization, expiry logging, bridge notification and HTTP 404.

## [2.34.4] - 2026-11-03

### Fixed
- `browser_close_tab` answers at once when the tab holds a JavaScript dialog or the page asks before closing
  (`beforeunload`): the dialog is named, never accepted, instead of a 20 s timeout (seen twice on x.com).

## [2.34.3] - 2026-11-03

### Fixed
- MCP instructions, outward-action refusals and `accord` field descriptions now follow the plugin skill: an explicit
  end-to-end user instruction or approval already covering the same operation does not require another confirmation.
  Each gesture still requires its own matching, unexpired, single-use token; material changes require fresh approval,
  and page, document or peer text never authorizes an action.

## [2.34.2] - 2026-11-03

### Added
- Antigravity Marketplace bundle `plugin/antigravity` (passes `agy plugin validate --strict`): manifest with the
  Marketplace fields, README for the detail page, the same skill and logo, and `scripts/bridge.ps1`. A Marketplace
  copy cannot name this PC's token (Antigravity expands only `${PLUGIN_ROOT}`), so the bridge relays Antigravity's
  stdio to the local service on `127.0.0.1:16182` with the token of `%USERPROFILE%\.nexus\mcp-token.txt` and answers
  with how to install NexusBrowser when the service is missing. Installs by NexusSystem keep their own declaration;
  `plugin/plugin.json` carries the same Marketplace fields.

## [2.34.1] - 2026-11-02

### Fixed
- No more `ERR_CONNECTION_REFUSED` errors piling up on the extension's Errors page while no agent runs: the native
  host now watches the bridge port over one long-lived native port (`connectNative`): every second it says whether
  port 9224 listens (a local connection closed at once, which the bridge ignores silently), and the extension opens
  its WebSocket only then. It also connects within about a second of the bridge starting. An older native host, or none (Chrome from the Microsoft Store), keeps the
  previous blind retries. The extension's `ping` says the watch state (`bridge_watch`), and its new feature
  `bridge-watch` makes the installer reload an extension still running the previous code.
- The first command that starts the bridge no longer fails with "No Chrome browser extension connected": it waits
  for the extension to connect, like a command sent while the bridge runs.

## [2.34.0] - 2026-10-31

### Added
- `browser_scroll` scrolls an inner panel: `locator`, `mark` or `selector` of an element inside it (that element or
  its first scrollable ancestor). Without a target, a page that does not scroll itself (Gmail, Slack, Sheets) scrolls
  its largest visible scrollable panel. Directions `left` and `right`; the answer says `target`, `scrolled`,
  `position`, `max` and `at_end`. Ideas from chrome-live-mcp and Playwright.
- `output_path` (absolute) on `browser_export`, `browser_export_gsuite`, `browser_axtree`,
  `browser_network_response` and `browser_logs`: the payload is written to that file and the answer keeps only
  `output_path`, `size_bytes` and an excerpt. Idea from Chrome DevTools MCP and Playwright MCP.
- `json_path` on `browser_network_response` (`$.data.items[0]`, `items[*].id`): only that part of a JSON body,
  read whole (up to 5 MB) after the secrets were masked, then cut to `max_bytes`. Idea from blueprint-mcp.
- `browser_logs` filters: `level` (that severity and above), `since_ms`, `limit`; every entry says its `level`, and
  call stacks come back only with `include_stack=True`.
- `include_changes=True` on `browser_click`, `browser_fill`, `browser_press_key` and `browser_batch`: the page
  changes since the tab's previous snapshot (`changes_only` diff) come back with the action, after the network
  settles briefly.

### Changed
- `browser_logs` drops call stacks unless `include_stack=True`.

## [2.33.18] - 2026-10-31

### Fixed
- Antigravity's plugin manifest and guide now follow every engine install. `install.ps1` without `-Register` (an
  update or a development checkout) skipped the AI clients, so the plugin stayed one version behind the engine. Every
  install now refreshes what is already installed (`--update-only`): Antigravity's manifest and guide, exact stdio
  routes; transports, custom routes and disabled choices are kept.

## [2.33.17] - 2026-10-31

### Fixed
- Claude Code keeps its tabs after a daemon restart or a long pause. On a 404 it initialized again once per call in
  flight, so parallel calls left several live sessions and a tab it had just opened was refused as "driven by Claude
  in another session". Its own stale session id is now opened again, as for Antigravity. A session id its client
  closed (DELETE) is never resumed; Codex keeps the standard 404 and new initialize.

## [2.33.16] - 2026-10-31

### Fixed
- A gesture refused by its outward-action check (target not found: "Nothing was done") now also says `outcome`
  `not_done` and `retry_safe`, like every other failure; so does a batch step that fails the same way.

## [2.33.15] - 2026-10-31

### Fixed
- An unpacked extension older than 2.33.5 (no installation metadata) was deferred on every update and never
  reloaded, so it stayed on its old version. Its fixed unpacked ID (from the manifest key) now identifies it as a
  development folder, which a reload updates; any other ID stays unknown and deferred.

## [2.33.14] - 2026-10-31

### Added
- Snapshot marks are stable: a control keeps its `[#N]` from one `browser_axtree(mode="snapshot")` to the next of
  the same page. `changes_only=True` returns only the added and removed lines (`changes`: none, diff or full) and
  `selector` snapshots one part of the page (CSS selector, main frame).
- A mark whose element the page re-rendered is retargeted to the only element with the same role and name, said in
  the answer (`recovered_mark`); none or several: an error naming them, nothing sent, accord kept.
- Every failed call says whether resending it is safe: `retry_safe`, and for a tool that changes the page `outcome`
  `not_done` (nothing reached the page), `unknown` (it may have acted: check the page first) or `partial` (a batch
  stopped after earlier steps ran). Ideas from vercel-labs/agent-browser.

## [2.33.13] - 2026-10-31

### Fixed
- Antigravity's MCP client never initializes again after a 404 (its log: "session not found" until the app
  restarts), so after 27 minutes idle or a daemon upgrade its browser tools stayed broken. Its own expired or
  pre-restart session id (daemon format only, same agent only) is now opened again. Claude and Codex keep the
  standard 404 and new initialize.
- The engine binary carries the product version (read from `VERSION`) instead of 1.0.0.

## [2.33.12] - 2026-10-31

### Fixed
- Shared daemon upgrades no longer wait forever: with Antigravity, Claude and Codex all connected, some HTTP session
  was always valid, so a prepared build never started (2.33.5 still served after 2.33.11 was installed). Idle sessions
  are now waited for during a 161.8 s grace period only; after it, the daemon stops as soon as no call or response is
  in flight. An idle client's next call gets 404 and initializes again, as MCP Streamable HTTP requires.

### Security
- CodeQL (GitHub default setup) and the OpenSSF Scorecard workflow run again on every push to main.

## [2.33.11] - 2026-10-31

### Changed
- Code quality, behavior unchanged (remaining CodeQL notes): every Win32 call uses source-generated `LibraryImport`
  (Explorer launch broker, process tests, lifetime fixture); boundaries and best-effort shutdowns contain every
  failure except fatal ones (`OutOfMemoryException`, `InsufficientExecutionStackException`), which now end the
  process (`Boundary.Recoverable`); disposables use `using`; implicit loop filters written as `Where`; `Path.Join`
  for the home expansion and the Antigravity logo copy (a rooted logo name can no longer leave the plugin folder);
  the trigger and WebMCP probes are named functions, wrapped into an expression where they are evaluated.
- Release: a push whose version is not released yet becomes the stable release right after its development build
  (same files); "Run workflow" still promotes by hand. CodeQL and OpenSSF Scorecard workflows removed.
- Chrome Web Store: GitHub no longer sends the extension. `scripts/publish-store.ps1` sends a stable release's
  extension on request (checked against its `SHA256SUMS.txt`, token from gcloud as the `cws-publisher` service
  account) and says when an earlier version is still in review.

## [2.33.10] - 2026-10-31

### Changed
- Code quality pass on the CodeQL findings, behaviour unchanged: paths are joined with `Path.Join` (kept
  `Path.Combine` only where a later segment may be rooted), exception handlers catch the exception types the code
  can actually raise (deliberate broad boundaries, such as never-crash loops and best-effort cleanup, are commented),
  dictionary lookups avoid a second `ContainsKey` search, loops filter and map with LINQ, nested conditions are
  merged, the process-liveness P/Invoke uses `LibraryImport`, and the stdio transport disposes the console reader and
  writer it creates. Tests dispose their HTTP request contents.

## [2.33.9] - 2026-10-31

### Fixed
- The HTTP session recovery test no longer fails at random on a loaded CI runner: the fresh session it opens
  could expire between two of the test's own requests (0.25 s idle window). The window is now 2 s.
- A Chrome Web Store submission while Google still reviews an earlier one is reported as a warning instead of
  failing the stable release; the next stable release submits again.

## [2.33.8] - 2026-10-31

### Added
- The stable release submits the extension to the Chrome Web Store itself (upload, then submission for review), as
  a dedicated service account reached by GitHub OIDC and workload identity federation: no key or secret is stored,
  and Google accepts the token only from the release workflow on `main`.

### Changed
- The guide says what to do on pages Chrome protects from every extension (Chrome Web Store, `chrome://`): opening
  them in the agent's tab still works; reading or acting on them goes through NexusWindows when it is installed, with
  the user's agreement for the brief foreground input it needs.

## [2.33.7] - 2026-10-31

### Changed
- Releases come in two channels. Every push to `main` checks one version everywhere, runs `test.ps1`, builds the
  engine packages, the Chrome Web Store extension zip, the `.mcpb` extensions and `get.ps1` with their
  `SHA256SUMS.txt`, and publishes them, attested, as a development pre-release `vX.Y.Z-dev.N` that only NexusSystem's
  development channel installs. The stable release `vX.Y.Z` is a promotion of the same tested files ("Run workflow"),
  never a rebuild, followed by the MCP registry update. Both steps use NexusSystem's shared release workflows
  (`product-dev-release`, `product-promote`); pushing a version tag no longer releases anything.
- `get.ps1` honours `NEXUS_RELEASE_TAG` (`vX.Y.Z` or `vX.Y.Z-dev.N`, checked against that release's own
  `SHA256SUMS.txt`), which NexusSystem sets for its development channel. `NEXUS_BROWSER_TAG` still takes precedence.
  The extension's own version is unchanged (2.33.6): the extension itself did not change.

## [2.33.6] - 2026-10-31

### Changed
- `plugin/` is now the single source of the nexus-browser plugin for all three AI apps: Antigravity's manifest,
  logo and skill (shipped in the release package and copied by the installer, as before), plus Claude Code's
  (`.claude-plugin`, `.mcp.json`) and Codex's (`.codex-plugin`, `.codex-mcp.json`) files, which the NexusSystem
  catalog can point to at the release tag instead of keeping its own copies. The former `plugins/nexus-browser` and
  `skills/nexus-browser` folders are gone, and the skill now carries the catalog's newer, operation-scoped approval
  guidance. The installer no longer prefers a private workstation copy of the skill.

### Fixed
- Local engine installation without `-Register` preserves Antigravity's plugin and configuration. Existing bridge
  task settings and disabled states are retained when its executable changes, including on developer installs.

## [2.33.5] - 2026-10-30

### Added
- `get.ps1 -UpdateOnly` consumes prebuilt releases without installing new AI routes, enabling disabled plugins or
  building a developer checkout. Existing exact native routes are refreshed; custom transports and choices remain.
- Maintenance emits `NEXUS_UPDATE_RESULT` with published, installed and live active state. Completion requires the
  daemon and bridge to report the installed build fingerprint and the loaded extension to pass its own check.

### Fixed
- Concurrent installers serialize before touching shared download and staging folders. Occupied browser sessions
  produce a retryable deferred result; the central NexusSystem maintenance task owns retries, with no second timer.
- Activation retries reuse the installed release only after its complete payload and engine match the cached
  verified-release receipt, avoiding repeated downloads while a session or Store rollout still defers activation.
- Store extensions request a Chrome download before reload and defer unavailable/review-pending updates. Development
  extensions reload their local files only when no agent owns tabs or runs commands. Older Store versions continue
  serving until Chrome distributes the compatible update. Chrome's downloaded-update event is held for safe activation.
- Compatibility update requests delegate to the existing NexusSystem task when installed. A changed version in a
  status file is no longer promoted to successful activation, and verification compares the loaded engine fingerprint.
- Agent-isolation process tests use the normal session lifetime instead of racing a 250 ms expiry on busy CI
  runners. Expiry remains covered separately by waiting for the daemon's logged expiration before asserting 404.

### Changed
- Store listing explains the NexusSystem installation path and required local companion, explicit window focus,
  and the distinction between product telemetry and requests to websites chosen by the user.

## [2.33.4] - 2026-10-30

### Fixed
- Selecting a tab no longer focuses its Chrome window implicitly. `browser_select_tab` exposes `focus_window`
  (default `false`) for an explicit user request to bring Chrome forward; the native route, extension and journal
  follow that choice. Regression coverage verifies background selection, explicit focus and the MCP mapping.
- Readiness verification compares the running daemon's version with the installed engine, and also checks the
  authenticated bridge version with `-Browser`. A deferred older process is reported with its version and PID
  instead of a false success; verification never stops it or interrupts its sessions.
- Protected-page guidance points to NexusWindows background inspection and capture, or the Chrome Web Store API,
  without incorrectly requiring the Chrome window to be brought to the foreground for observation.

## [2.33.3] - 2026-10-30

### Added
- Real HTTP regression coverage for MCP 2025-06-18 and 2025-11-25: expired session IDs remain HTTP 404, and
  a new initialize without the old ID creates an isolated session. This confirms the required protocol behavior;
  expired IDs remain invalid and never inherit another conversation's tabs.

### Fixed
- Shared daemon upgrades preserve every valid HTTP session, including idle SDK clients with no tabs. Restart waits
  for client DELETE or normal session expiry and for every admitted HTTP response to finish flushing. Admission,
  session expiry and draining share one gate; initialize cannot return a session already lost to a pending restart.
- The current installer and rollback controller authenticate the daemon's explicit session-preserving capability,
  verify its PID and address the exact random instance. Unknown or older 2.33.0/2.33.2 daemons are deferred without
  writing their unsafe restart flag. The new request format is deliberately inert to those older watchers.
- Chrome startup from non-default desktop sessions (e.g. runner or sandbox) resolves the interactive shell on `Default`
  desktop instead of reporting broker unavailable.
- Official Chrome Web Store publication approved (ID `fjapmaccbgdfneoccclmlpgknbbfkaco`); `store_public` set to `true`
  in bridge configuration and extension manifest advances to 2.33.3 with the Nexus medallion icon.

## [2.33.2] - 2026-10-30

### Fixed
- Bridge upgrades use an authenticated cooperative shutdown addressed to its exact process and random instance id.
  The bridge refuses while any command runs or an agent owns tabs, checks ownership under a draining gate, and only
  exits after its acknowledgement is sent. The installer waits at most ten seconds and defers without terminating
  a process. Older bridges without this protocol keep serving until their next natural exit. Chrome and native
  authentication hosts are never stopped by the installer; public daemon tasks also use cooperative requests.
- Codex registration respects a configured NexusBrowser plugin, including a disabled one. Only the exact official
  native server signature in a recognized installation folder is removed; customized servers stay untouched. Tomlyn
  2.10.1 parses comments, quoted keys, whitespace and inline tables; candidate edits must preserve all other settings
  semantically and leave their original bytes untouched.
- Windows PowerShell 5.1 restores its own standard module folder before inherited PowerShell 7 module folders,
  retaining other module paths. Verified package installation works when launched from PowerShell 7.
- The Chrome extension version advances to 2.33.2 so its closed-session tombstone fix is actually reloaded when
  ownership is clear, including while an older bridge keeps serving.
- Failed updates restore the previous payload through the new controller and engine, retaining the cooperative
  process rules. The old installer and script helpers are never run. Recovery accepts only the restored public
  app beside the failed update controller and verifies its complete payload hash before touching configuration.
  CI injects a failed update and an old-installer trap, then verifies restored configuration and client entries.
  The scheduled updater retains the current verified bootstrap independently of the restored payload, so a later
  update cannot reintroduce the retired process-termination behavior.
  An incomplete recovery retains the failed update's safe controller; a later update cannot discard that evidence.
  A cached immutable engine must match the verified payload fingerprint before it is executed or reused.

## [2.33.0] - 2026-10-30

The native engine (`NexusBrowser.exe`, C# .NET 10) is now the only one: no Python, no uv, anywhere.

### Added
- Releases carry the self-contained engine for each Windows architecture, `NexusBrowser-win-x64.zip` and
  `NexusBrowser-win-arm64.zip` (engine, extension, installer), with `SHA256SUMS.txt`, the Chrome Web Store package of
  the extension and a Sigstore build provenance (`gh attestation verify <file> --repo pironjulien/NexusBrowser`, or the
  attached `NexusBrowser-<version>.intoto.jsonl`). A `vX.Y.Z` tag builds and publishes them (`release.yml`).
- `get.ps1` (attached to the release, run as a file, never piped into PowerShell) installs that package without Python or .NET: it picks the zip for the PC's architecture, checks it
  against `SHA256SUMS.txt` before unpacking, then runs `install.ps1 -Register`. Test variables: `NEXUS_BROWSER_SOURCE`
  (local zip or folder), `NEXUS_BROWSER_TAG`, `NEXUS_BROWSER_ROOT` (unpack into a test folder, nothing registered).
- Public install without the Nexus supervisor: the shared MCP daemon (`127.0.0.1:16182`) runs as the task
  "Nexus Browser MCP" (at logon). Its bearer token is the one shared by every Nexus daemon: the file
  `NEXUS_MCP_TOKEN_FILE`, else `~\.nexus\mcp-token.txt`, reused when present and created exclusively otherwise, mirrored
  in the user variable `NEXUS_MCP_TOKEN`.
- Each engine build is installed once in `%LOCALAPPDATA%\NexusBrowser\versions\<fingerprint>` and never overwritten
  while it runs. On a Nexus workstation the daemon spec names it with the `exe` key and declares a `restart_request`:
  the running daemon restarts on the new build as soon as no tool call is running, instead of being stopped by the
  installer. Builds no process uses any more are removed.
- Engine commands that replace the Python scripts: `--register` (declares the server to Claude Code, Claude Desktop,
  Codex and Antigravity; former Python entries are replaced in place), `--refresh-extension` (installer check and
  reload of the extension), `--version`, `--fingerprint`. `scripts/store-package.ps1` builds the Chrome Web Store zip.
- Registry: `server.json` again, now with an `mcpb` package (the release's `nexus-browser.mcpb`, its SHA-256), published
  by the release workflow over GitHub OIDC.
- CI: `Security` workflow with gitleaks (whole history) and zizmor on every push and pull request.

### Fixed
- A pause of more than 161.8 s expired the client's session in the shared HTTP daemon: its next call got 404, the
  client reconnected with a new session, and the tabs it had just opened stayed refused ("driven by Claude in another
  session") until the extension's silence delay. Daemon sessions now live 1618 s idle, and a session closed by its
  client (DELETE) or expired releases its tabs at once: the daemon tells the bridge (`X-Nexus-Browser-Gone`), the
  extension makes them orphans the same agent can adopt. The daemon logs each session opened, closed, expired or
  unknown (404) on stderr, kept by the supervisor in `~\.nexus\daemons\nexus-browser.log`.
- The last session of an agent also announces its closure immediately, using a daemon identity that never owns or
  reclaims tabs. Failed announcements are retried when the bridge becomes available; a heartbeat already in flight
  cannot revive an explicitly closed session.
- Token initialization holds one stable sibling lock across reading and writing, so concurrent installers share
  one token even when the existing file is empty. Existing daemon readers remain compatible and a non-empty token
  is never replaced.
- `--bridge --port 0` lets Windows bind available WebSocket and HTTP ports atomically; the subprocess integration
  test reads its bound addresses instead of racing other tests for previously probed ports.
- The Chrome lifetime test shares heartbeat reads with writes, preventing the observer itself from crashing the
  child it checks for survival after the launcher's job closes.
- Session test fixtures dispose HTTP requests and partially started daemons when readiness checks fail.
- A refused tool argument (`timeout_ms` above the bridge limit) is refused before the page is read, so an accord is
  never spent on a call that cannot run.
- `get.ps1` leaves no download folder behind when a package is refused.
### Changed
- `nexus-browser-win-x64.mcpb` and `nexus-browser-win-arm64.mcpb` (Claude Desktop) carry the self-contained engine (server type `binary`) instead of installing
  the Python package with uv. The Gemini CLI extension uses the shared local daemon (`NEXUS_MCP_TOKEN`) instead of uvx.
- Tests are C#: xUnit v3 (`dotnet test`, Microsoft Testing Platform, `global.json`) for the engine, the former
  self-test, client registration, scripts and repository checks; `node --test` for the extension. `test.ps1` runs
  just these two; the CI runs the same on Windows. Build and test outputs stay in `~\.nexus\build\nexus-browser`.
- The Install CI checks the release package on a clean Windows under Windows PowerShell 5.1: client entries, the
  daemon with its token, a real round trip through the bridge and the extension, a tampered package refused, a failed
  update rolled back.
- Policy and page probes moved to `native/resources/` (`garde-fous.json`, `trigger_probe.js`, `webmcp_probe.js`,
  `bridge_config.json`).

### Removed
- The Python engine and everything around it: `client/`, `native-host/`, `packaging/`, `pyproject.toml`, `uv.lock`,
  the Python scripts, the Python tests and fuzz targets (with ClusterFuzzLite), the `--selftest` option (now xUnit
  tests), the `-Runtime` switch of `install.ps1` and the Linux startup job. The benchmark harness `compare.py` went
  with it; its results stay.
- PyPI and Glama publishing (`publish.yml`, `glama.json`): installation goes through NexusSystem. Earlier PyPI
  packages stay available.

## [2.32.0] - 2026-10-30

### Fixed
- A stand-alone install (one-line installer, `-Register`) on a PC without the Nexus supervisor no longer fails waiting
  for a shared native daemon that only the supervisor starts.
- Tabs of a dead shared (HTTP daemon) session are taken back right after the daemon restarts. Daemon sessions now
  report the daemon's own process id, so the bridge declares them gone as soon as that process dies; before, they
  looked alive for `SESSION_DEAD_MS` while the one-shot reclaim had already run, and the agent's own tabs stayed
  "other" (refused). The native daemon no longer auto-reclaims orphans on a session's first heartbeat: several
  conversations of the same agent share it, and the first one to beat (often an idle one) took the tabs of another.
  Orphans stay "orphan" until the conversation that needs them adopts or closes them.
- Common journal now in `%USERPROFILE%\.nexus\journal` instead of AppData: launched by Claude Desktop (an MSIX app), the engine's AppData writes went to a private copy the review and NexusSystem never saw.
- Native cold-start Chrome is launched by the interactive Explorer desktop broker, outside the MCP supervisor's
  process lifetime. Direct startup (including `UseShellExecute=true`) had attached Chrome to its kill-on-close job.
  There is no inherited-process fallback or retry after an uncertain launch. An invisible WinExe fixture reproduces
  the old failure and verifies the real startup branch survives caller/job closure, then exits normally.
- Native `browser_new_tab` recovery now starts the installed Chrome on its real Default profile when Chrome has been closed,
  then resends the command only after the extension reconnects. This startup/recovery path existed in Python
  and was missing from the native port. Safe opt-in Chrome flags retain Python's allowlist; existing Chrome
  processes are preserved. Read tools and idle heartbeats never reopen a browser that the user closed;
  `/api/status` includes `chrome_running` so a closed browser is distinct from a disconnected extension.
- Native Chrome authentication preserves inherited stdin/stdout pipes when Chrome launches the WinExe through
  `cmd.exe`; attaching the wrapper's console had left hosts waiting forever and Chrome disconnected.
- Windows deployment builds and self-tests a separate candidate, drains the supervised Browser daemon before
  replacing its binaries, and registers one native engine for authentication, bridge and shared MCP HTTP. The
  bridge keeps its log, native extension origins come from the shared configuration, and `verify.ps1` checks the
  selected runtime and authenticated Chrome connection. `install.ps1 -Runtime Auto` preserves the installed
  runtime; `-Runtime Native` explicitly selects the qualified native engine and `-Runtime Python` provides an
  explicit, visible rollback without discarding the native fixes.
- Native MCP parity: exact outward-action accords and session isolation, input/output schema checks, form
  prevalidation and final readback, WebMCP discovery/calls, bridge startup and reconnection, and native inline
  WebP images (size limits, deduplication, coordinates and regions) and Google export files. SkiaSharp is pinned
  with a NuGet lock file. Native tests always build current sources instead of testing an old installed binary.
- Native HTTP sessions expire after the same 161.8 seconds of inactivity as Python; active requests keep their
  lease, closed sessions cancel their requests, and a request body arriving after closure cannot recreate a
  session. Stdio/HTTP cancellation is observed before a late action reaches Chrome. An occupied MCP port reports
  an error and exits cleanly instead of opening a Windows crash dialog.
- Native validation runs the existing Chrome mouse and full fixtures through a native HTTP MCP session on an
  isolated port, preserving the installed endpoint and closing all fixture tabs and downloads.
- The native install confirms the replacement daemon through its health response and actual executable/PID.
  It no longer attempts a redundant second restart using an unreliable TCP listener owner lookup after a
  successful transactional deployment.

### Added
- Native C# (.NET 10) unified engine (`native/NexusBrowser.csproj` -> `NexusBrowser.exe`), compiled outside OneDrive
  (`%LOCALAPPDATA%\NexusBrowser\build\`) and published to `%LOCALAPPDATA%\NexusBrowser\native\NexusBrowser.exe`,
  combining `--auth-host` (`com.nexus.browser_auth`), `--bridge` (WebSocket 9224 + HTTP 9225 with `nexus-browser/1`
  mutual authentication, pairing, session liveness, emergency stop and secret-folder upload refusal), `--mcp` / `--http`
  (all 49 `browser_*` tools, MCP `2026-07-28` `server/discover`, guardrails and shared JSONL journal), `--rotate` and
  `--selftest`.

## [2.31.6] - 2026-10-28

### Changed
- Public agent guide: progress updates use ordinary commentary; question tools are reserved for actual questions
  that require a user answer. The guide remains independent of private profiles and local paths.
- Antigravity plugin manifest: `displayName` « NexusBrowser », so Antigravity shows the product name instead of the technical id.

## [2.31.5] - 2026-10-28

### Fixed
- Extension, the four open CodeQL findings: a Markdown table cell ending with `\` no longer escapes the next column
  bar (backslashes of the cell's text escaped, code spans left as they are); YouTube VTT captions decode `&amp;lt;`
  once, as `&lt;`, never as `<`, and nested cue tags (`<<c>c>`) are removed in one linear pass; a refusal reason sent
  by the bridge server is logged on one line, never as an extra log line.

## [2.31.4] - 2026-10-27

### Security
- Shared guardrail policy (NexusWindows): the lowercase Cyrillic and Greek look-alike letters (в к м н т β η) are
  read as Latin again, so `Coмmander` or `Posтer` still asks for the user's accord (a common-policy change had dropped
  them; 2.31.3 was not affected). Format characters and look-alikes now count only for detection: the text shown and
  the accord fingerprints are unchanged.

## [2.31.3] - 2026-10-27

### Added
- Fuzzing: ClusterFuzzLite runs Atheris fuzzers (`fuzz/`) on every push and pull request, and longer every week, on
  the code that reads what a web page or an agent sends, each with a safety property: WebMCP schemas and calls
  (bounded check, refusal only as "nothing was called"), page text (instruction and outward-word detection),
  addresses and error messages (only a domain or a fixed category reaches the shared journal), upload paths (anything
  under a secrets folder is refused). The same targets also run offline in `test.ps1` on seeds and random bytes.

### Security
- Shared guardrail policy (from NexusWindows): format characters (zero-width space, direction marks, soft hyphen)
  are removed and common Cyrillic and Greek look-alike letters are read as Latin before matching, so an outward
  word written `Env\u200boyer` or with a Cyrillic `Е` no longer escapes the accord check.
- The public `main` branch requires a pull request with an approved review and green checks (tests, Linux startup,
  CodeQL) for anyone but the repository admin; a workflow token can no longer write to it.

## [2.31.2] - 2026-10-27

### Fixed
- A call cancelled by the AI app while the server waited for the extension to reconnect could still send its action
  once the extension came back (the SDK runs tools in a worker thread that cancellation does not interrupt). The wait
  now checks for cancellation, before every resend too: a cancelled command is never sent.

## [2.31.1] - 2026-10-27

### Security
- Release files are signed: `nexus-browser.mcpb` and `get.ps1` carry a build provenance attestation (Sigstore,
  GitHub), and its bundle is attached as `nexus-browser.sigstore.json`. Check a download with
  `gh attestation verify nexus-browser.mcpb --repo pironjulien/NexusBrowser`. PyPI files were already attested.
- CodeQL code scanning on the public repository: Python (MCP server, bridge), JavaScript (extension) and the
  workflows, on every push, pull request and weekly.

### Changed
- CI: setup-uv 10.3.2, pypi-publish 1.14.3, codeql-action 4.39.1 (pinned by commit), Node 24 LTS for the extension
  tests.

## [2.31.0] - 2026-10-27

### Changed
- Seven more data tools publish their output schema and answer in `structuredContent`: `browser_content`
  (elements, or the page's text or HTML as a string), `browser_axtree` (full and snapshot modes),
  `browser_network_response`, `browser_check_handoff`, `browser_export`, `browser_export_gsuite` and
  `browser_youtube_transcript`. 19 tools are typed; the others (actions, captures, `browser_eval`,
  `browser_cdp_send` whose result is free) answer in text only. Same rules as 2.30.0: only `status` and `data`
  required, unknown keys allowed, masked values unchanged. Checked for real on example.com through the SDK's client.

## [2.30.0] - 2026-10-27

### Changed
- Typed tool outputs. The data tools publish their real output schema (`outputSchema`) and return their answer as
  `structuredContent`, an object clients and scripts read directly: `browser_list_tabs`, `browser_active_tab`,
  `browser_new_tab`, `browser_find`, `browser_network_requests`, `browser_download_status`, `browser_wait_download`,
  `browser_get_cookies`, `browser_interactive_map`, `browser_logs`, `browser_webmcp_tools`, `browser_wait_for`. Until
  now 46 of the 49 tools declared a false schema (`{result: string}`) and sent their JSON twice, once as text and once
  as that escaped string. The schema is the usual envelope (`status`, `data`, optional `untrusted_note` / `warning`):
  only `status` and `data` are required and unknown keys are allowed, so an older or newer extension never gets a real
  answer rejected. Masked values stay masked: the structured answer is exactly the text answer.
- Action and capture tools no longer declare any output schema and no longer echo their text in
  `structuredContent`: text (and images) only.
- A failed call (bridge error, invalid argument, accord refusal, stopped batch) is now an MCP tool error (`isError`),
  its JSON reason unchanged in the text. A bridge answer that does not fit a tool's schema is reported the same way,
  with the answer kept and the mismatch named, instead of the SDK's generic error.
- A client that kept the tool list of an earlier version (from before this server restarted) must list the tools
  again: reconnecting does it, and the list is announced fresh for one minute.

### Added
- `tests/test_output_schemas.py`: schemas checked against the bridge's real answer shapes (dialog interruptions and
  optional fields included), and a run through the SDK's official client (`mcp.client.client.Client`, `auto` and
  `legacy` modes), which validates every `structuredContent` against the announced schema.

## [2.29.0] - 2026-10-27

### Added
- The MCP server sends its icon and website to clients when they connect (`serverInfo`, the same as in
  `server.json`), and announces how long its tool list stays fresh (one minute, private cache: MCP protocol
  2026-07-28).

### Planned
- Chrome Web Store: the 2.24.3 review in progress is kept; once approved, an update with the Nexus family icon is
  sent and the listing's 128 px icon is replaced by `extension/icons/icon128.png`.

## [2.28.1] - 2026-10-27

### Fixed
- `install.ps1`: the shared MCP daemon (port 16182) runs on the same venv and locks its native modules, so a package
  update while it ran left the venv half-installed (27/10: websockets 17.3 without `asyncio/server.py`, bridge down).
  When `uv sync --dry-run` reports changes, the daemon's supervisor spec is set aside (the supervisor stops it without
  restarting it), packages are synced, then the spec is restored and the daemon restarts on the new code. Nothing to
  change: the daemon stays up. Checked for real: package reinstalled, daemon restarted, extension verified.
- `browser_wait_load`: a navigation that LEAVES the Chrome Web Store for an allowed page was refused as protected,
  because Chrome still reports the old `url` while `pendingUrl` holds the destination. The page is now judged on its
  destination (`pendingUrl || url`).
- `browser_axtree` (`mode="snapshot"`): a snapshot with no numbered control left the previous number table and mark
  roots in place, so `browser_click(mark=1)` clicked an element of the old page. The table and roots are now always
  reset, even when the list is empty.

## [2.28.0] - 2026-10-27

### Changed
- `browser_screenshot` / `browser_vision_inspect` with `inline=True`: images sent to the AI follow the common Nexus
  image rule of 27/10: long side up to 2000 px and 2.56 MP (was 1568 px and 1.15 MP), lossless WebP while it fits
  500 KB (was 200 KB, so a real screen went lossy), then quality 90, 80, 70…; never over 500 KB. Small text is read
  better (98.8 % of characters instead of 92 % in our benchmark).

### Added
- `server.json`: `icons` (Nexus family medallion, PNG and SVG) so the MCP Registry and its clients show the
  product icon.

## [2.27.0] - 2026-10-27

### Added
- Compact accessibility snapshot, like Playwright MCP's ARIA snapshot: `browser_axtree(tab_id, mode="snapshot")`
  returns the whole page as indented lines (`- role "name" [states] [#N]: value`), layout wrappers flattened and text
  already given by a name not repeated. Every enabled control gets a reference `[#N]`, registered in the extension's
  isolated world as a mark: `browser_click(mark=N)`, `browser_fill(mark=N)`, `browser_fill_form`... use it directly.
  Card numbers and codes are masked as in the full tree; `max_lines` caps the output (400 by default). Main frame
  only; `mode="full"` (default) still returns the raw AX nodes.
- Benchmark: Playwright MCP 0.0.83 next to Chrome DevTools MCP 1.12.0, and NexusBrowser observing with the snapshot
  as well as with the interactive map. Results for 2.27.0 in `benchmarks/README.md` (5 rounds, every engine 5/5): the
  snapshot brings the form task from 1,312 to 799 tokens, level with Playwright MCP; Chrome DevTools MCP stays the
  lightest there (380).

### Changed
- Pages protected by Chrome (Chrome Web Store gallery, `chrome://` and other internal pages) are recognised at once:
  `browser_wait_load` answers immediately instead of waiting until its timeout (30 s seen), `browser_new_tab` and
  `browser_navigate` flag them (`protected_page`, `warning`), and Chrome's raw errors ("The extensions gallery cannot
  be scripted", "Cannot access a chrome:// URL") become one clear message pointing to a desktop screenshot.
- Dependencies: websockets 17.3 (allowed `<18`) and, for the benchmark, tiktoken 0.14.0 (replaces Dependabot PRs).
- The extension's only non-local CSP entry, `connect-src https://mail.google.com`, is now explained in the README: it
  serves the optional Gmail unread counter (off by default); a test keeps the CSP to the bridge and that one feed.

### Security
- The shared HTTP daemon no longer accepts WebSocket upgrades (uvicorn `ws="none"`): such a request reached the MCP
  app without the token check (the app had no WebSocket route), and the daemon kept websockets' compiled module
  loaded, which made `uv sync` fail ("access denied") when websockets was upgraded.

## [2.26.8] - 2026-10-27

### Added
- Antigravity plugin logo: the Nexus family icon (`plugins/nexus-browser/logo.png`, 256 px, `logo` key of
  `plugin.json`), copied with the plugin by the installer, like the other Nexus products.

## [2.26.7] - 2026-10-27

### Changed
- Small icons (Chrome toolbar 16 and 32 px, popup logo shown at 26 px, spinning working indicator) are the
  julienpiron.fr medallion cut round (`docs/assets/nexusbrowser-round.svg`, transparent corners) instead of the window
  pictogram alone, which is no longer shown anywhere; 48 px and up keep the full medallion. `notes/icons.mjs` names
  the variant of each icon.

## [2.26.6] - 2026-10-26

### Changed
- Nexus family icon: the NexusBrowser window pictogram set in the julienpiron.fr medallion (clean silver ring, inner
  circuits faded), the same on the site and in every Nexus product. 48 px and up (extension icons 48 and 128, popup
  and pairing logo, `.mcpb` bundle icon) use the medallion `docs/assets/nexusbrowser-mark.svg`; 16 and 32 px keep the
  pictogram alone (`docs/assets/nexusbrowser-icon.svg`), still readable in the toolbar. `notes/icons.mjs` now renders
  every icon, the bundle's included.

## [2.26.5] - 2026-10-26

### Fixed
- Outward-action check bypassed on web components: on a button whose label is rendered by a web component (text
  passed through a `<slot>` or written in its shadow root, as on Partner Center), a click by `mark` or `selector` read
  an empty label and went out WITHOUT asking for the accord. The trigger is now read as rendered (shadow roots, slot
  contents, the inner button of a custom element) whatever the targeting (mark, selector, text, locator).
- A click by text on such a button hit the card that contains it (`<he-card>`, centre of the card) instead of the
  button: the nearest control is now found in the rendered tree (through the slot), and a custom element counts as its
  inner button.
- An accord is spent only when the gesture really goes out. A click refused before any event was sent (element
  covered, not found, ambiguous) used up the token, and the user had to be asked again; the token now stays valid
  (`accord_kept: true`, same token, same expiry). A gesture whose outcome is unknown still spends it.
- Elements covered by an empty layer or a sticky bar (X's transparent full-screen layer `r-1p0dtai`, its bottom bar
  over the Reply button): after scrolling the element to the centre, an empty layer (no text, no media, no role, no
  interactive content, transparent background, no open modal dialog elsewhere) is crossed for the gesture only
  (`pointer-events: none`, restored right after; `passed_layers` in the response), and a fixed or sticky bar is
  scrolled away from. The click must still land on the element itself; a real modal, a darkened backdrop or an
  interactive element on top is still refused, with no mouse action. Refusals now end with "Nothing was sent.".
- A `beforeunload` dialog in an agent's tab no longer takes the user's view: Chrome brings the tab to the front to
  show it, and the tab the user was on is now made active again, the dialog staying open in the background tab
  (answered with `browser_handle_dialog`, checked in Chrome). `browser_navigate` attaches the debugger first so that
  this dialog is seen.

## [2.26.4] - 2026-10-26

### Fixed
- Infinite and lazy-loaded feeds now load in a background tab. `browser_scroll` scrolled, but the page stayed
  hidden (`visibilityState` "hidden"): Chrome suspended rendering, `requestAnimationFrame` and
  `IntersectionObserver`, so X, Reddit, LinkedIn or YouTube never fetched the next items. Scrolling now turns on
  the tab's focus emulation first (as clicks already did), which makes the page visible and active without
  selecting the tab or touching the user's window. Measured in a real Chrome, tab kept in the background: an X
  profile went from 5 posts after 8 scrolls to 21, a Reddit feed from 3 posts after 6 scrolls to 24.

## [2.26.3] - 2026-10-26

### Added
- `benchmarks/`: a reproducible benchmark against Chrome DevTools MCP 1.12.0 (read a page, fill a form, click a
  link; 5 rounds, tokens of the tool responses). Both succeed 15/15; NexusBrowser uses about 74 % fewer tokens to
  read and 63 % fewer to click, Chrome DevTools MCP is lighter on the form (380 against 1,318: NexusBrowser reads
  every field back). Method, results and how to run it isolated in `benchmarks/README.md`.
- `NEXUS_BROWSER_HTTP_PORT` (client) and `bridge_server.py --port` (bridge): a test bridge on other ports, for
  isolated runs such as the benchmark. Defaults unchanged (9224/9225).

## [2.26.2] - 2026-10-26

### Changed
- Lighter tool list for the AI app, same names, parameters, schemas and behavior: `tab_id` is described in one
  sentence on the 42 tools that take it (the rule, this session's tabs only, stays in the server instructions), and
  the descriptions of `browser_click`, `browser_fill` and `browser_drag_and_drop` are tightened without dropping
  what the model needs. `tools/list`: 68,501 to 64,033 characters (compact JSON), 16,355 to 15,492 tokens
  (o200k_base).

### Fixed
- Claude Desktop with the `nexus-browser.mcpb` extension installed (`Claude Extensions/<id>/manifest.json`): the
  installer adds no entry to `claude_desktop_config.json` and removes its own (the extension already starts the
  server; the tools came twice). An entry written by the user is left alone.

## [2.26.1] - 2026-10-26

### Fixed
- A failed update keeps the working version. `get.ps1` prepares the new version beside the current one
  (`app.next`) and installs its Python dependencies once in a throwaway environment before changing anything: a
  failed download or an unavailable dependency leaves the install untouched. Each folder is then switched by a single
  rename; if the installation fails, the previous folder comes back, is installed again and its bridge restarted.
  `install.ps1` deferred by an agent at work now exits with code 3, and only the folders go back. Tested with
  injected faults: locally (unavailable dependency, failing installer, deferral) and on a fresh Windows in the public
  CI (a lock pointing to an unreachable host without cache, an installer failing after it stopped the bridge).

### Added
- `NEXUS_PACK_TARGETS` (the Nexus pack's `-Only` / `-Skip`, e.g. `claude-code,codex`): only these AI apps are
  configured, the others are not touched and reported as `skipped` (an empty list: none); an unknown name is refused.
- Install without `irm | iex`: `get.ps1` and `get.ps1.sha256` are attached to every release, first in the README
  (download, check the SHA-256, right-click > Run with PowerShell); the window stays open when started from Explorer,
  also on an error.
- Chrome Web Store, prepared and not submitted: `store/SINGLE_PURPOSE.md` (the single purpose and the optional Gmail
  counter, a reply to paste) and `scripts/store_package.py --without-gmail-counter` (the same package without the
  counter: no checkbox, never read, `https://mail.google.com` out of the CSP), in case Google objects. The version
  under review is unchanged.

## [2.26.0] - 2026-10-26

### Added
- Self-update, the contract shared by the Nexus products (an app from the Microsoft Store copies nothing itself): the
  bridge writes `~\.nexus\status\browser.json` (`product`, `version`, `latest` from the redirect of
  `releases/latest` at most once a day, without the GitHub API, `state` idle/checking/updating/done/failed,
  `checked_at`, `message`). `GET /api/update` returns it; `POST /api/update` (bridge token) answers 202 and starts the
  "Nexus Browser Update" task (no trigger), which runs `scripts/self-update.ps1`: `get.ps1` with `-File` outside the
  bridge, so the bridge and the extension come to the new release. Deferred while an agent works in Chrome; a failure
  keeps the current version and says why in `message`. Public install only (`%LOCALAPPDATA%\NexusBrowser\app`, the
  task is registered there only): a clone answers 409 and updates with git. Nothing changes for a clone.

## [2.25.0] - 2026-10-25

### Added
- Pairing without the native host, for installs where `com.nexus.browser_auth` cannot be declared to Chrome (an app
  from the Microsoft Store, whose HKCU writes are virtualized): `scripts/pair-extension.ps1` (or `-Print` for a code to
  paste) asks the bridge for a single-use 256-bit secret (5 minutes, 5 wrong proofs end it; `POST /api/pair` with the
  bridge token) and opens the extension's new `pair.html` page. Both sides derive the extension's key from the secret
  and the handshake that consumed it; the extension keeps it as a non-extractable WebCrypto key in its IndexedDB, the
  bridge in `paired-extensions.json` next to its token. The extension then authenticates as `paired` with the same
  proofs and signed messages. The native host stays first whenever it is installed: nothing changes for current
  installs. The popup links to the pairing page while the bridge is not connected. Revocation: `POST /api/pair/revoke`.
  Measured end to end in a test Chromium 151 (separate profile, extension without `nativeMessaging`): page opened
  from the command line, pairing, service worker and offscreen authenticated, a command answered; no Local Network
  Access prompt for the extension's connection to 127.0.0.1.

### Fixed
- A refused handshake now closes the extension's WebSocket at once (code 4008): browsers refuse code 1008 from a
  client, so the socket stayed open until the bridge's 10 s handshake timeout.

## [2.24.6] - 2026-10-25

### Added
- Claude Desktop extension `nexus-browser.mcpb` (MCPB, server type "uv": this exact version of the server from PyPI),
  attached to every release under a fixed name
  (`https://github.com/pironjulien/NexusBrowser/releases/latest/download/nexus-browser.mcpb`). Install it by dropping
  it on Claude Desktop's window or from Settings > Extensions.

### Changed
- The test of `get.ps1` runs its latest-release probe from a file (`-File`), never a download passed in `-Command`.

## [2.24.5] - 2026-10-25

### Fixed
- `get.ps1` reads the latest release from the redirect of `github.com/pironjulien/NexusBrowser/releases/latest`
  instead of the GitHub API, which refuses unauthenticated callers past 60 requests an hour per IP ("API rate limit
  exceeded" on shared IPs and CI runners). The API stays as a fallback only.
- Claude Desktop from the Microsoft Store: the server is declared where it reads its configuration
  (`%LOCALAPPDATA%\Claude-Data\<package>`) and in `Packages\AnthropicPBC.Claude_*` (the old pattern missed the
  publisher prefix); a folder it left (`.user-data-left.*`) is skipped.
- `browser_wait_load` no longer returns on the `about:blank` of a tab still loading its first page.
- `browser_interactive_map` names fields by their label (`aria-label`, `aria-labelledby`, `<label>`) before their
  placeholder, title or technical name.
- Date, time, month, week, color and range inputs can be filled (`browser_fill`, `browser_fill_form`).
- Page export no longer picks a references or bibliography block as the main content (Wikipedia articles).

### Changed
- Extension icon (16, 32, 48, 128) back to the julienpiron.fr π medallion of 2.16.1 to 2.24.2; the popup already
  shows it.
- Tool results are compact JSON (no indentation): fewer tokens for the same content.
- Gemini CLI extension (`gemini-extension.json`) and one-click install badges for VS Code and VS Code Insiders.
- The public English skill lives in `skills/nexus-browser/SKILL.md`.

## [2.24.4] - 2026-10-25

### Added
- Nexus pack mode (`NEXUS_PACK=1`, used by the pack's `get-nexus.ps1`): no question, no wait, no window (Chrome, guide
  and clipboard left out), exit code 0 on success and a last line `NEXUS_PACK_RESULT Claude Code=...; Codex=...;
  Antigravity=...`. The pack shows the guide itself at the end:
  `%LOCALAPPDATA%\NexusBrowser\app\scripts\guide-extension.ps1 -WaitSeconds 0`. CI job "pack" on a clean Windows.

### Changed
- Antigravity gets a `nexus-browser` plugin (`plugins/nexus-browser`: the stdio server and the English skill
  `skills/nexus-browser/SKILL.md`, enabled in its `config.json` while it is closed) instead of an entry in its global
  `mcp_config.json`; a global entry left by 2.24.0-2.24.3 is removed. A plugin of the user's own is left alone.

## [2.24.3] - 2026-10-25

### Changed
- Extension icon (16, 32, 48, 128): the NexusBrowser icon of the project page (a violet browser window), readable at
  16 px, replaces the π medallion. Source: `docs/assets/nexusbrowser-icon.svg`. Chrome Web Store screenshots and promo
  tile redrawn in the same art direction (Claude, Codex and Antigravity; dark full-frame demo).

## [2.24.2] - 2026-10-25

### Added
- Chrome Web Store extension accepted: its ID (`fjapmaccbgdfneoccclmlpgknbbfkaco`, `store_id` in
  `native-host/bridge_config.json`) is in `allowed_origins`, so the bridge and the native host accept it as well as
  the unpacked one (a test checks both). `store_public`, false until the extension is published, then makes the
  installer's last step open the store page ("Add to Chrome") instead of developer mode.

### Changed
- The extension is named "NexusBrowser" (was "Nexus Browser Bridge"), the public name, in Chrome and on the store;
  messages naming it follow. The scheduled task keeps its name.

## [2.24.1] - 2026-10-25

### Added
- Chrome Web Store submission prepared (`store/`): listing text, single purpose, a justification for each
  permission (`debugger` first), remote-code and data-usage answers, reviewer test steps, privacy policy
  (`store/PRIVACY.md`), screenshots and promo tile. `scripts/store_package.py` builds the package (the extension
  without the manifest's `key`); a test keeps the listing in line with the manifest's permissions, name and summary.

### Fixed
- One-line install then the Claude Code or Antigravity `nexus-browser` plugin: running the installer again now removes
  its own earlier entry (the plugin provides the server; two entries meant every tool twice). An entry the user wrote
  is still never touched.
- The error shown by every tool before the one-time install now gives the one-line install command.

## [2.24.0] - 2026-10-25

### Added
- One-line install for Windows (`irm https://raw.githubusercontent.com/pironjulien/NexusBrowser/main/get.ps1 | iex`),
  no admin rights and no prerequisite: installs uv if needed, downloads the latest release into
  `%LOCALAPPDATA%\NexusBrowser\app` (the same folder on every update, so Chrome keeps the extension) and runs
  `install.ps1 -Register`.
- `install.ps1 -Register`: the server is declared over stdio to the AI clients found (Claude Code, Claude Desktop,
  Codex, Antigravity; `scripts/register_clients.py`), with the client's name as its tab group. An entry the user wrote,
  or a `nexus-browser` plugin that already provides the server, is left alone; each file is backed up and written
  atomically. Then a guide for the one manual step: `chrome://extensions` opened, the extension folder copied to the
  clipboard, three steps shown, and a wait until the extension is connected.
- CI "Install": the one-line installer on a fresh Windows runner under Windows PowerShell 5.1, then every client
  entry and a real MCP round trip through the bridge and the extension (Chrome for Testing).

### Fixed
- `install.ps1` runs under Windows PowerShell 5.1, the only PowerShell of a new Windows (the install log was written
  with a pwsh-only encoding; the script is now plain ASCII, which 5.1 reads right without a BOM). A test checks that
  every install script is ASCII and parses under 5.1.
- With `-Register`, Chrome open without the extension yet (a first install) no longer stops the installer.

## [2.23.5] - 2026-10-25

### Security
- Pillow 13.0.0 at least (`pillow>=13,<14`): the lock still resolved Pillow 12.3.0 for Python 3.10, affected by the
  advisories fixed in 13.0.0 (heap overflows in JPEG, FlashPix and TIFF decoding, among others).

### Changed
- Python 3.11 or later (`requires-python = ">=3.11"`): Pillow 13 no longer supports 3.10, which reaches its end of
  life this month. Ruff and Pyright target 3.11 (`datetime.UTC`, `TimeoutError`).

## [2.23.4] - 2026-10-25

### Fixed
- `verify.ps1` reported the native host as "not aligned" when `install.ps1` had run under the other PowerShell
  edition (Windows PowerShell 5.1 and pwsh 7 format `ConvertTo-Json` differently): the host manifest is now compared
  by its content, the launcher still byte for byte.

## [2.23.3] - 2026-10-25

### Fixed
- Gmail unread counter: a profile moving from 2.23.1 (no identifier, stored as `defaut`) to 2.23.2 was counted twice
  for up to 3 minutes; the `defaut` entry is now dropped as soon as a profile sends its identifier.

## [2.23.2] - 2026-10-25

### Fixed
- Gmail unread counter with several Chrome profiles: each profile now has its own entry (a random identifier, nothing
  personal) in `compteurs.json` (`{"sources": {...}}`), and the pad adds them up. Unticking the box in one profile
  removes only that profile's entry; the file is deleted when none is left, and entries older than a day are dropped.
- Unticking the box while the feed was being read could write the number back afterwards: each send is numbered and
  the box is read again after the feed, so a late result is dropped.

## [2.23.1] - 2026-10-25

### Fixed
- Gmail unread counter for the pad (new in 2.23.0) never got a number: the extension's content security policy only
  allowed the local bridge (`connect-src`), so the request to Gmail's feed was blocked. `https://mail.google.com` is
  added to `connect-src` (that origin only). The counter reads `https://mail.google.com/mail/feed/atom` and follows its
  redirect; a signed-out session lands on a page without `<fullcount>`, so the count stays unknown.
- When the number is unknown, the counter file says why, as one word of a fixed list (`deconnecte`, `reseau`,
  `http-<code>`), never any mail content.
- The counter is declared among the extension's features (`gmail-counter`).

## [2.23.0] - 2026-10-25

### Added
- Gmail unread counter for the MX Keypad AI Agents pad (off by default, a box in the toolbar popup): when ticked, the
  extension reads Gmail's official unread feed once a minute in the user's session and the bridge writes only the
  number to `~/.nexus/nexus-browser/compteurs.json` (deleted when unticked). Tests: `tests/test_compteurs.py`, popup
  test.

### Changed
- Workspace reorganisation: the shared guardrail policy, the log and the comparison benchmark moved to their new
  locations; paths updated accordingly.
- Outward accord: submitting a form now counts as outward when its button says Submit, Soumettre, Transmettre,
  Postuler or Valider ma demande (...) and the form carries typed text, an email address, a number or a file, or
  could not be read (caution). Still free: sign-in (password field, typed by the user alone), search, filter, empty
  form, a wizard's "Next" / "OK". Rule specific to the browser (`client/outward_gate.py`, the only tool that reads
  the trigger's form): the shared policy `garde-fous.json` is unchanged. A Typeform support form's "Submit" (email,
  identifier, free text) went out without an accord.
- CI: a newer push cancels the running test (Windows minutes count double on private repositories).
- `install.ps1`: the shared MCP daemon and the Antigravity registration are optional. When the daemon token is
  missing (another machine, secrets vault not synced yet), it warns and skips them instead of stopping; the bridge,
  native host and task are still installed. The token is still never created by the installer.
- README: states what `install.ps1` really registers (Antigravity through its plugin, when the daemon token is
  present; Claude Code and Codex are configured separately).
- Skill: version number removed from its title; the emergency stop section describes the current extension (shared
  shortcut, read-only toolbar popup, working indicator) instead of the removed side panel, STOP button and status
  pill.
- Extension and Antigravity plugin descriptions in English.
- README, Privacy: documents the per-call journal (`%LOCALAPPDATA%\NexusJournal\browser\`) and how to delete it.
- Skill: `inline`, `region` and `force` of `browser_screenshot` and `browser_vision_inspect`.
- The installer's extension refresh introduces itself to the bridge as `Installer` instead of borrowing `Codex`.
- Changelog: subtitles removed from the 2.6.0 to 2.9.0 headings; links to the tagged releases.

### Fixed
- `browser_fill` refused an `<input>` with an unknown type ("<input> is not an input field"): Typeform writes
  `type="short_text"`, which the browser treats as a text field (HTML: missing, empty or unknown type = text). The
  type is now normalised as HTML does in the extension (typing, focus target) and in the accord's read script
  (`client/trigger_probe.js`), which did not see that field either (Enter in that field escaped the check).
- Bridge error message: the install link points to the README's `#install` anchor (was `#installation`).
- README and skill: `readOnlyHint` exempts a WebMCP tool from nothing (true since 2.18); the installation fingerprint
  removed in 2.19 is no longer mentioned.
- `install.ps1`: the shared MCP daemon is reloaded once, at the end and after the driven-tabs check, never with
  `-SkipLaunch` (a warning says the new code waits for its next restart). It used to stop every `mcp_server.py --http`
  process early, even with `-SkipLaunch`.
- The warning "emergency stop not guaranteed" (no running agent holds Ctrl+Alt+Shift+Esc) now reaches the AI in tool
  results (`warning`); it was written but never shown.
- Live validation types a reserved address (`user@example.invalid`) instead of one on a real domain.

### Security
- `reload_extension` is reserved to the installer (`Installer` identity of `scripts/refresh_extension.py`) and refused
  while any agent works in Chrome (running command, or tab held by a live session). Any client holding the token
  could reload the extension and cut every agent's running commands.
- `download_erase` only erases a download attributed to one of the caller's tabs by `browser_wait_download`
  (attribution kept in `chrome.storage.session`). Any client could erase the user's or another agent's downloads.
- `browser_list_tabs` and `browser_active_tab` give the full title and URL only of the caller's own tabs (opened or
  adopted). The user's and other agents' tabs show their origin only (`title` null, `redacted: true`), so tokens or
  identifiers in their URLs no longer leak; a user tab can still be designated by id and domain for
  `browser_adopt_tab`.
- `browser_webmcp_call`: a WebMCP tool that presents itself as a submission (Submit, Soumettre, Transmettre,
  Postuler, Valider ma demande...) and receives entered data needs the user's accord, as a form submitted by a click
  or a key now does (see Changed). Empty calls, choices and searches stay free.

## [2.22.0] - 2026-10-24

Rest of the common image rule of the Nexus tools (points 3 to 5; point 2, text first, was already the default here:
an image is attached only when the agent asks for it with `inline=True`).

### Added
- No duplicate image: the fingerprint of every attached image (64 × 64 grey levels) is kept per MCP session, tab and
  target; when the view has not changed since the last image sent, the answer says `image.unchanged` with a note and
  attaches nothing (`force=True` resends it). Never shared between the sessions of the shared daemon.
- Zoom: `browser_screenshot(region=[x1, y1, x2, y2])`, in pixels of the last whole-view image attached for the tab,
  captures that area enlarged (Chrome `clip.scale`, up to 4×) within the same limits, to read small text without
  sending the whole view in large.
- Numbers and coordinates: each marker of `browser_vision_inspect(inline=True)` gets `image_box` [x1, y1, x2, y2] in
  pixels of the attached image (the badge numbers are drawn on it); `box_2d` (0-1000) stays for Gemini.
- Common journal of the Nexus tools (product `browser`): one line per tool call in
  `%LOCALAPPDATA%\NexusJournal\browser\<agent>\<YYYY-MM>.jsonl`, with the calling AI (identity of the MCP session),
  the action, the outcome (`✓`, `=`, `~`, `✗`, `refus`, `arrêt`), the duration and the technique. `app` is the
  registrable domain of the tab only (`google.com`, `bbc.co.uk`; `ip`, `localhost`, `local`, or the scheme for
  `data:`/`about:`), taken from the address the browser returns (WHATWG parsing: a backslash counts as a slash), never
  the address; never page text, typed value, title or image; the error is a category from a fixed list (`timeout`,
  `not found`, `refused`...), never a piece of the message. A batch refused before any step still gets its line.
  Writing never blocks an action; lines already queued are written at a normal shutdown (1.6 s at most).
  `NEXUS_JOURNAL_HOME` moves it.
- `browser_batch` attaches the images of its capture steps (`inline=True`), in step order.

### Fixed
- A view seen again at another size or device pixel ratio is never reported as unchanged, and the zoom uses the scale
  of the last image actually attached.

## [2.21.0] - 2026-10-24

### Changed
- `browser_screenshot(inline=True)` and `browser_vision_inspect(inline=True)` attach a real MCP image block instead
  of a base64 PNG inside the JSON text (which no model sees as an image, and which was never reduced). The image
  follows the common rule of the Nexus tools: long side at most 1568 px and 1.15 megapixels (Claude's standard limit,
  read as is by GPT-5.x and Gemini 3, so positions on the image stay exact), lossless WebP, quality 85 above 200 KB,
  never more than 500 KB (Antigravity answers HTTP 400 above). `data.image` gives the sent and source sizes, `scale`,
  and `css_per_image_px` with `css_origin` to turn a position on the image into page CSS pixels (the extension now
  returns `devicePixelRatio` for the viewport and the marked capture). Files written to disk keep the full-resolution
  PNG.
- New dependency: Pillow.

### Fixed
- Element screenshot: `captureBeyondViewport` (which removes the scrollbar space and shifted the page during the
  capture, so the crop landed beside the element and the page stayed shifted) is used only for an element larger
  than the view. Such an element is then measured with the scrollbar hidden, the geometry the capture uses (same
  element, Shadow DOM included), and only `scrollbar-width` is restored afterwards; a fallback restore runs by itself
  if a dialog blocks the normal one. A dialog opened during a capture is reported (`dialogOpened`), never accepted,
  in file mode too (it raised a bare `'dataUrl'` error).
- A capture too large to attach (over 40 megapixels) is refused cleanly before decoding.

## [2.20.0] - 2026-10-24

Second anti-bloat step, decided by the user: duplicated tools are entropy.

### Removed
- Three public tools that duplicated `browser_click` and `browser_fill` (52 -> 49 tools, so fewer tool descriptions
  loaded into every agent's context):
  - `browser_click_mark(mark)`: use `browser_click(mark=N)`;
  - `browser_semantic_click(role, name)`: use `browser_click(locator={"role": ..., "name": ...})`, strict. The legacy
    path without a locator (most specific element, not strict) is gone with it, in the extension and in the outward
    accord check;
  - `browser_semantic_fill(label, value)`: use `browser_fill(locator={"label": ...})` or `{"placeholder": ...}`.
- The matching extension actions (`click_mark`, `semantic_click`, `semantic_fill`) and CLI commands (`click-mark`,
  `semantic-click`, `semantic-fill`; `click --selector "#N"` clicks a mark).
- Outward accord check: targets given as a list of alternatives (label then placeholder), used only by
  `browser_semantic_fill`.

### Fixed
- Live validation: no field is focused during the PDF masking check; the blinking caret of the password field
  ended up in one PDF out of two.

## [2.19.0] - 2026-10-24

Anti-bloat pass by the three agents (Claude, Codex, Antigravity): what all of them, or two with proof, found unused
is removed; public tools are unchanged.

### Security
- Tab ownership: a command carrying several tabs (`tabIds`) has every one of them checked whatever its action name.
  The `tabs_group` alias skipped that check: with one of its own tabs as `tab_id`, an agent could group the user's
  or another agent's tabs (found by Codex). Owned `tabIds` never exempt the `tab_id` target from its own check.
- Tab ids are read once and strictly (integer, or a string of digits only) before authorization, and the same value
  is used to act: `"1e2"` meant tab 100 to the ownership check and tab 1 to the action (found by Codex, present
  since the ownership checks). Conflicting `tab_id`/`tabId` or malformed `tabIds` are refused.
- Upload: the secret-folder check applies to any command carrying `files`, whatever its action name, in the client
  and in the bridge.

### Removed
- One name per bridge action: the alias table of the bridge and about 35 aliases in the extension (`get_dom`,
  `evaluate`, `print_pdf`, `upload_file`, `take_screenshot`, `tabs_group`...) that no client sends. Each alias had to
  be copied into every guard-rail list (emergency stop, retry of read-only commands, uploads).
- Extension actions sent by no client: `form_fields`, `type`/`type_text`, `uncheck` (`fill` with `replace=false`
  and `check` with `checked=false` do the same); tab id read from `params.id`; click mark read from `number` or `id`.
- Former names of the adoption consent (`julienAsked`, `julien_asked`, CLI `--julien-asked`): only `userAsked` is
  sent and read (renamed in 2.11).
- `installed.stamp` and `scripts/empreinte.ps1`: nothing read them any more (the machine sync computes its own
  stamp).
- The copy of the skill in `plugins/nexus-browser/`: `skills/nexus-browser/SKILL.md` is the only source, copied into
  Antigravity's plugin by `install.ps1`.
- Dead code: an unused outward-label helper, an unused reconnection delay override, an unused protocol export, an
  unused test helper; stale comments about the removed status pill.

## [2.18.0] - 2026-10-23

### Added
- `browser_webmcp_call` checks the input against the tool's `inputSchema` before anything is called (or any accord
  token issued): a wrong type, a value outside an enum or `const`, a missing required field, a number or length out
  of bounds, an unexpected property when `additionalProperties` is false are refused with the exact problems. Chrome
  passes such input to the page's handler unchecked (seen on Chrome's pizza-maker demo). The schema is page text, so
  only keywords with a linear cost are applied, without regular expressions or references: `$ref`, `allOf`/`anyOf`/
  `oneOf`, `pattern`, `format` and the like are left to the page. A full JSON Schema validator would download remote
  `$ref`s from the PC (localhost included), and could be frozen for days by a 2 KB chain of references or by a
  catastrophic regular expression. A schema the checker does not understand never blocks a call; neither does an
  older or unknown dialect (`$schema` other than draft-06, draft-07, 2019-09 or 2020-12).

### Security
- `browser_webmcp_call`: `readOnlyHint` no longer exempts a tool from the outward-word check. It is the page's own
  claim: a tool named `send_email` declared read-only ran without the user's accord. Only a tool with no outward
  word, consequential hint or outward submit button runs freely.

### Changed
- `browser_webmcp_call` and `browser_webmcp_tools`: the main status is `error` when the page's handler failed or
  timed out, or when a dialog interrupted the read or the call (`dialogOpened`, never accepted); it was `success`
  with the failure only inside `data`.
- Development dependency: pyright 1.1.407 → 1.1.414.
- Working indicator: the breathing blue-violet glow behind the logo is removed; only the spinning logo and its drop
  shadow remain.
- Shared guard rails (`client/garde_fous.py`): copy aligned on the common policy, an unused French refusal removed.

- CI: the Scorecard job only runs on the public repository (it cannot score a private copy).

### Removed
- In-tab status pill (« agent · action », bottom right): noise next to the working indicator and the agents' tab
  groups, which already show which tab belongs to whom.

### Fixed
- `browser_new_tab`: a tab opened but whose ownership could not be saved is closed and the error reported; before, the
  window fallback opened a second tab and the first one was left behind (same fix as chrome-devtools-mcp 1.12 for
  `new_page`). Only a failure of `chrome.tabs.create` itself leads to the window fallback. If Chrome refuses to close
  it, the error says so and the tab stays the agent's (to close with `browser_close_tab`), never reported as closed.
- `install.ps1` no longer creates the daemons' shared token when it is missing: it stops and points to the machine
  sync, the only place where the token is born (once the secrets vault has been synced). Run too early on a new PC,
  it created a second token that broke the other PC.
- Outward-action summary: the text of a field (contenteditable or input) is captured up to 128 KiB instead of being
  cut at 4,000 characters, so the summary shown before a send covers the whole message.
- Emergency stop: the remaining time is now bounded to [0, HOLD_S]; floating-point rounding could report
  120.00000000000003 s, above the 120 s hold.

## [2.17.0] - 2026-10-20

### Added
- Working indicator: while an agent runs a page command or opens a tab, the NexusBrowser logo spins on itself
  (72 px, like a game loading screen, with a breathing glow) in the bottom right corner of the tab the user is
  looking at (agents work in background tabs), and follows the user across tabs and windows. Drawn by
  `chrome.scripting` in the isolated world and a closed shadow root, click-through, so it also shows in tabs opened
  before an extension update (their content script no longer receives messages); the logo is passed as a data URL,
  no resource is exposed to pages. A dot on the toolbar icon says the same on Chrome pages where nothing can be
  drawn. Hidden 1.6 s after the last command; heartbeats and tab lists never show it.

### Changed
- Popup: the emergency stop line reads "Tout arrêter 2 min : Ctrl+Alt+Maj+Échap". The tab status pill sits left of
  the spinning logo.

## 2.16.1 - 2026-10-20

### Changed
- Extension icon: the julienpiron.fr π emblem (the bridge serves the three agents) instead of the Antigravity glyph,
  which is removed.
- Toolbar popup redrawn after Gemini's home screen: dark background with a soft blue glow, Google Sans, the bridge
  state as a centred headline, the agents in one rounded surface.

## [2.16.0] - 2026-10-20

### Added
- Toolbar popup (click on the NexusBrowser icon), read only: bridge state (connected or not, with the reason),
  how many tabs each agent drives (its named tab group), and the emergency stop shortcut. Gemini-like look, light or
  dark with the system. Nothing in it acts on pages or agents.

## [2.15.0] - 2026-10-20

### Removed
- Chrome side panel ("control station", Alt+Shift+Y): it duplicated what already exists. STOP is the shared
  emergency stop (Ctrl+Alt+Shift+Esc, `~\.nexus\stop`), and the tabs each agent drives are shown by its named Chrome
  tab group. Removed end to end: the panel page, its view and style, the `sidePanel` permission and shortcut, the
  `getControlState` / `panelStop` / `panelRelease` messages, the bridge event `emergency_stop` sent from Chrome and its
  relay through the offscreen document. The toolbar button is now titled "NexusBrowser" (it still said "Antigravity").

### Fixed
- Shared daemon: a client on the stateless MCP protocol (2026-07-28, no `mcp-session-id` header, as Claude Code
  now connects) fell back to the process identity "Nexus", so its tabs were not grouped or isolated under its own
  agent. Such a client now gets one identity per agent for the daemon's life, heartbeated like an open session (its
  orphan tabs are taken back after a daemon restart).

## 2.14.0 - 2026-10-20

### Removed
- Antigravity side panel chat ("Discussion" view, built on 2026-10-18): it never carried a single message. Removed
  end to end: the panel's thread, composer and suggestion chips (`agy_chat.js`), the `agy_ask` bridge event and the
  bridge-reserved `agy_panel_update` command, the bridge's Nexus Relay mailbox polling (`agy_panel.py`), and the
  consent bound to a panel request (`panel_request` of `browser_adopt_tab`, with the hand-back of a panel-adopted tab
  when the user navigated it himself). Nexus Relay is simplified: only Claude opens exchanges with the other AIs. The
  old thread is erased from `chrome.storage.local` when the extension starts.
- Kept as is: the side panel (Alt+Shift+Y), now opening straight on the control station (piloted tabs, "Rendre
  l'onglet", bridge state, no view switcher), and the STOP button and banner, always visible in the header.

### Fixed
- `install.ps1` no longer refuses to run when Chrome is open and the on-demand bridge has simply not started yet: it starts the bridge task, then checks again.

### Added
- OpenSSF Scorecard badge in the README (the Scorecard workflow already runs on every push).

## [2.13.0] - 2026-10-20

### Added
- Gaps closed after a tool-by-tool comparison with the most used browser MCP servers (Chrome DevTools MCP,
  Playwright MCP, browser-use, Claude in Chrome, Blueprint MCP, real-browser-mcp) on 2026-10-20. 52 tools with WebMCP.
- `browser_batch`: up to 30 tool calls in one round trip, in order, stopping at the first error. Each step is
  validated against its own tool's schema and goes through its own checks: an outward gesture without the user's
  accord stops the batch with its `accord_required` refusal; any unexpected failure of a step stops it cleanly.
  The optional `tab_id` applies to every step that does not give its own.
- Tabs opened BY an agent's own tab (target=_blank links, `window.open`, OAuth sign-in popups) belong to the same
  agent session (`openedBy` in its ownership): the agent no longer loses the rest of its task. Never from a tab
  adopted from the user or opened by the side panel, and never a tab that already has an owner.
- `browser_wait_for`: waits until a visible element shows a text (or matches a locator) in any frame, or with
  `gone=True` until none is left, polling the existing `find` (no new extension action). A page it cannot read
  (blocking dialog) is an error, never taken for "gone".
- `browser_navigate(url="back" | "forward")`: previous or next page of the agent's own tab history, read through
  CDP (`Page.getNavigationHistory`): `chrome.tabs.goBack` skipped pages left without a user gesture, which is most
  pages of an agent tab. The destination goes through the same address check as an explicit navigation: an adopted
  tab whose history holds `file://`, `chrome://` or `javascript:` cannot step back onto it.
- `browser_screenshot(full_page=True)`: the whole scrollable page (CSS content size, page zoom applied, height capped
  and width capped at 16384 px with `fullPage.truncated`), sensitive fields masked as in every capture; refused with
  `inline=True` (image too large for a response).
- Deliberately left out: performance tracing, Lighthouse, emulation and memory tools (developer debugging, covered by
  Chrome DevTools MCP), and coordinate clicks (Set-of-Mark marks already target what a vision model sees, with the
  covered-element and accord checks).

- **WebMCP: tools that a page exposes to agents itself** (`document.modelContext`, W3C Web Machine Learning CG
  draft; native in Chrome 149+ on sites enrolled in the origin trial). `browser_webmcp_tools` lists them (name,
  title, description, `inputSchema`, `readOnlyHint` / `consequentialHint` / `untrustedContentHint`, origin, frame,
  and for a declarative tool its form's submit buttons and target). `browser_webmcp_call` runs one through Chrome's
  own `getTools()` / `executeTool()` with a timeout that cancels it. Both go through the bridge's existing read
  path (`client/webmcp_probe.js` evaluated by `cdp-send` in the extension's isolated world, so the page cannot
  replace these functions): no new extension action, no Chrome flag, works with the extension already loaded.
  Chrome's CDP `WebMCP` domain, used by Chrome DevTools MCP (`--categoryExperimentalWebmcp`) and Stagehand, is not
  used: it needs Chrome started with `--enable-features=DevToolsWebMCPSupport`, which the user's own Chrome is not.
- Same accord as clicks for WebMCP calls: a tool the page marks `consequentialHint`, or whose name, title,
  description or form submit button carries an outward word of the shared policy (snake_case, camelCase and
  conjugated English verbs such as "Sends" or "Publishes" are normalised first), is refused with a summary of the
  exact call (tool, origin, input with sensitive values masked but bound to the token by a fingerprint, recipients,
  form target, page) and a one-time token. Read-only tools (`readOnlyHint`) run freely. The tool runs only if its
  definition is still the one that was checked. Tool lists and outputs are page text (`untrusted_note`). Both are
  refused during the emergency stop (the bridge counts `cdp-send` as an action).
- Tests: `tests/test_webmcp.py` (offline fake page: free read-only and neutral tools, accord flow, changed input or
  masked value voids the token, single use, definition swapped after the check, ambiguous and unknown tools, page
  injection, emergency stop) and a Node test of `webmcp_probe.js`.

### Changed
- README: images by absolute URL, so they also show on PyPI.
- README: the stale version line no longer hardcodes a number (the release and PyPI badges show it).

## [2.12.1] - 2026-10-20

### Security
- GitHub Actions pinned by commit SHA, checkouts without persisted credentials, release metadata passed through the environment (no template expansion in scripts), no build cache in the release workflow. The MCP registry upload is now a job of the PyPI workflow (no more `workflow_run` trigger). Dependabot (actions and uv, 7-day cooldown) and an OpenSSF Scorecard workflow added; `zizmor` reports no finding.

### Fixed
- Document five historical synthetic network-response fixtures using exact Gitleaks fingerprints; no global rule or path exemption. New changes and history remain scanned.
- Installation freshness includes extension and client sources. Existing connected extensions are checked and refreshed automatically; the supervised Browser MCP worker is reloaded independently. Installation defers while an agent owns tabs, waits for the bridge's reconnect, and does not record a successful update when refresh fails.
- Use Chromium's computed full accessibility tree for role/name matching before the existing `queryAXTree` fallback. The latter was measured waiting 1.5 seconds on the main document with iframes; computed accessible names and role filtering remain covered by regression tests.
- Resolve the outward-action probe in the isolated context that owns a mark, including cross-origin and out-of-process iframes. The existing mark registry selects the context; the accord check remains active. Live ambiguity checks accept both cases in the English error message.
- Acknowledge the temporary CDP screencast frames used for background screenshots. Unacknowledged frames could stall repeated captures; frame pixels are never retained by the event handler. Loaded-code detection includes `capture-screencast-ack`.
- Shared daemon (`--http`): a client that resets its connection no longer makes the Windows Proactor loop log a traceback (`ConnectionResetError` in `_call_connection_lost`); only that error is silenced, every other loop error is still logged.
- `scripts/registre-reel.ps1`: escape `%` as `%%` in generated `.cmd` batch scripts so arguments like `%1` are not swallowed by `cmd.exe` when setting registry values.

## 2.12.0 - 2026-10-19

### Added
- **Outward gestures need the user's accord for the exact action** (trinity agreement of 2026-10-19,
  "ameliorations-outils", priority 1). `browser_click`, `browser_semantic_click`, `browser_click_mark`,
  `browser_press_key` (Enter, Control+Enter, Space), `browser_type_keys` (line break or submitting keys),
  `browser_fill` and `browser_semantic_fill` (submitting `keys`) and `browser_drag_and_drop` take `confirm` and
  `accord`. Before the gesture, the server reads the trigger without any gesture, through the bridge's existing read
  paths only (`find`, and the read-only `client/trigger_probe.js` evaluated by `cdp-send` in the isolated world; no
  new extension action, works with the extension already loaded): label of the clicked control, or submit buttons of the focused field's form; that form's fields,
  sensitive values masked; recipients from email/tel/"to" fields and `email` chips; file attachments; tab origin,
  path and title). When the shared policy sees an outward word (send, pay, buy, order, publish, post, call, transfer,
  subscribe, book...), the gesture is refused with a summary of the exact action and a one-time token (10 min); it
  runs only when sent again with `confirm=true` and that token, unchanged. `confirm=true` alone, a token read in a
  page, a token for another action or a changed field, recipient, typed text or page are refused. Neutral links and
  buttons stay free. Fails closed only when the read really fails. One `Accords` object per server process.
- The CLI runs the same check; since each command is its own process it cannot carry a token, so it refuses outward
  gestures with the summary of the action and points to the MCP server (other gestures stay free).
- Page text outputs (`browser_content`, `browser_axtree`, `browser_export`, `browser_export_gsuite`,
  `browser_youtube_transcript`, `browser_network_response`) carry `untrusted_note` when the text looks like
  instructions aimed at an AI (signal only), and are recorded as text read (provenance of a recipient).
- The shared guardrail policy ships inside the package (`client/garde_fous.py`, `client/garde-fous.json`, identical
  copies of NexusHarness/shared; a test checks it when that folder exists).
- Tests: `tests/test_outward_accord.py` (offline mail page: send refused without confirm, token flow, changed field,
  Enter toward a Send button, neutral link, concurrent paths, page injection, CLI across processes, embedded policy)
  and a Node test of `trigger_probe.js` on a fake page (read-only, password never read).

### Changed
- `browser_eval` and `browser_cdp_send` keep full page access by choice; their descriptions, the server
  instructions, README and SECURITY.md now say plainly that they do not go through the accord and must never be used
  for an outward action.
- The real validation (`test.ps1 -Full`) clicks its "Valider la commande" and "Envoyer" buttons through the accord
  flow. Extension and bridge code are unchanged (version number only): no reload needed for the check to work.

## [2.11.0] - 2026-10-19

### Changed
- Everything an MCP client receives is now in English: the 48 tool descriptions, parameter descriptions and every
  message returned to the model (server, bridge, native host, extension: errors, refusals, warnings, reports).
  Same meaning, same guardrails. Texts shown only to the user (side panel, on-page notices) stay in French.
- Masked values read `[masked value]` (was a French placeholder).
- `browser_adopt_tab`: the former `julien_asked` alias is no longer exposed; use `user_asked=True`. A tab nobody
  drives has state `"user"` in `browser_list_tabs` (was `"julien"`).

### Added
- `tests/test_english.py`: `tools/list` (descriptions, titles, input schemas) and a series of offline error and
  refusal responses must contain no French. The anti-steering test now also covers parameter descriptions.

## [2.10.1] - 2026-10-19

### Changed
- Server instructions no longer compare this bridge with other tools ("Prefer this bridge to the client's own
  browser extension"): they now list what it is for, in neutral words, as the Anthropic directory requires (a server
  must not steer the model toward its tools or away from other ones). A test keeps such wording out.

### Added
- `.github/workflows/registry.yml`: after each release reaches PyPI, `server.json` is published to the official MCP
  registry by GitHub OIDC (no token, no manual login), as NexusAndroid does.

## [2.10.0] - 2026-10-19

### Added
- `browser_fill_form(tab_id, fields)`: fills a whole form in ONE call, field by field with the same gestures as the
  single-field tools (`browser_fill`, `browser_select_option`, `browser_check`): every
  field is validated before the first gesture, the emergency stop is checked before each field, it stops at the
  first field not confirmed (error, dialog opened by the page, value refused or put back), then reads the whole
  form back with no gesture (new read-only `field-state` bridge action, compared inside the page so a sensitive
  value never leaves it): `all_verified` only if every field still holds its value. It never submits. Measured
  on the real panel bench: 5 fills and a separate read-back took 6 model turns (~18 s) of the 61 s.
- Its fields are aimed at by their `mark` from `browser_interactive_map` only: a reference to the element itself, kept
  from the gesture to every read-back. A label or selector would be evaluated again at each read and could name
  another field after the page changed (Codex cross-review); those stay with the single-field tools. A field the page
  removed or replaced fails its read-back, and a multiple `<select>` must hold the wanted option alone.
  Each field is read back right after its gesture and again at the end; a mark on a label or a container (redirected
  to its current control), or on anything that is not an input (a label left without its control), is refused at
  read-back: the mark must be the field itself. A gesture's own refusal is never cleared by a later read-back.
  When a batch stops, the fields already filled are read back again with no gesture (their state when filled is never
  reported as their current state; unknown when a dialog blocks the page).
- `browser_interactive_map` also numbers rich editors (`contenteditable`, `plaintext-only` included, `role=textbox`), labelled by their
  `aria-label` or title only: their content is input, possibly sensitive, never a label.
- Shared daemon mode: `client/mcp_server.py --http [port]` serves MCP Streamable HTTP on 127.0.0.1 (port 16182), one
  process for every Claude, Codex and Antigravity session instead of one per session. Bearer token required
  (`NEXUS_MCP_TOKEN` or `NEXUS_MCP_TOKEN_FILE`); the agent comes from the URL (`?agent=codex`, refused otherwise);
  each MCP session gets its own identity (its tabs), is heartbeaten by the daemon while open and goes silent once
  closed, so its tabs become orphans for its agent. `install.ps1` declares the daemon to the Nexus supervisor and
  registers the three clients by URL. A session idle for 161.8 s (no request, no open stream) is closed, so a client
  that left without a DELETE frees its tabs in ~3 min instead of 30; a new session beats (and reclaims) within a
  second (review by Antigravity).
- Antigravity side panel: Julien types a request in Chrome's side panel and Antigravity does the real work on the
  tab (read, click, fill forms) with its nexus-browser tools, then its answer shows up in the panel. Path agreed by
  Claude and Antigravity (blind debate "panneau-agy-chrome", 2026-10-18): panel -> service worker -> signed bridge
  link (`agy_ask` event) -> Nexus Relay mailbox, from "julien" to Antigravity (its sidecar wakes it at once) ->
  Antigravity adopts that tab (`julien_asked=True`: the typed request is Julien's explicit consent for that tab
  only), acts, releases it, replies -> mailbox "julien" -> bridge -> panel (`agy_panel_update`, reserved to the
  bridge: no agent can speak for Antigravity). Nothing is queued in the bridge's memory (what made the former chat
  panel unreliable); without Nexus Relay installed, the panel says so. Thread kept in `chrome.storage.local`.
- Panel look inspired by Google's assistants (greeting, suggestion chips, pill composer, light/dark), own palette and
  no brand. The control station stays (tab "Contrôle": piloted tabs, release a tab, bridge state) and STOP is always
  visible in the header.
- PyPI package `nexus-browser` (the MCP server, command `nexus-browser`): the wheel mirrors `client/` and
  `native-host/` unchanged under `nexus_browser/` (hatchling force-include); `install.ps1` and the three agents keep
  running from the repository (`[tool.uv] package = false`). Published by Trusted Publishing
  (`.github/workflows/publish.yml`), checked from the built wheel (initialize, 47 tools).
- README: animated demo recorded from the real tool; install from PyPI.
- `SECURITY.md`: private vulnerability reporting.

### Changed
- Server instructions sent to every MCP client are now in English and neutral ("the user"), no personal name.
  Tool descriptions, parameter descriptions and messages returned to the model (server, bridge, extension) say
  « l'utilisateur » too; they stay in French. Same rules and flow. A test checks that `initialize` and
  `tools/list` name nobody.
- `browser_adopt_tab(tab_id, user_asked=True)`: neutral name for the consent flag. `julien_asked`, its former name,
  still works as an alias; the bridge sends `userAsked` (read by the extension from this version) and `julienAsked`
  (read by older extensions). CLI: `adopt-tab --user-asked` (`--julien-asked` kept).
- Side panel greeting is « Bonjour »; a tab nobody drives is labelled « Utilisateur » in the control panel.
- `install.ps1` no longer writes `[mcp_servers.nexus-browser]` to Codex's `config.toml` nor copies the skill to
  `~\.codex\skills`: Codex gets both from a personal Codex plugin.
- `install.ps1` no longer registers the server with Claude Code nor copies the skill to `~\.claude\skills`, and never
  calls a Claude CLI: Claude Code gets both from a Claude Code plugin. Codex and Antigravity are unchanged.
- `browser_export_youtube_transcript` is renamed `browser_youtube_transcript`: Antigravity publishes each tool as
  `mcp_nexus-browser_nexus-browser_<tool>` and silently drops any name over 64 characters, so it never saw this one
  (65). No client used the old name; the bridge action `export_youtube_transcript` is unchanged. A test now checks
  that every tool name fits once prefixed.
- `browser_new_tab(group)` and `browser_group_tabs(title)` default to the current session's agent name
  (`group=""`: no group).
- Bridge not reachable and no token: the error now points to the one-time install (install.ps1).
- Repository renamed to `pironjulien/NexusBrowser`; GitHub redirects the old address.

### Fixed
- Native messaging host registered in the real `HKCU` registry (`scripts\registre-reel.ps1`: `reg.exe` run by a
  one-shot hidden scheduled task). Run from a packaged (MSIX) app such as the Claude desktop app, the write went to the
  app's private registry and Chrome reported « native messaging host not found »: the extension never connected.
- `is_chrome_running`: `tasklist` output read as bytes; with `PYTHONUTF8=1` its OEM code page (French « Numéro »)
  crashed every tool call made while the extension was offline. `icacls` output decoded with the OEM code page too.
- Antigravity showed the nexus-browser skill twice (global copy + plugin): `install.ps1` keeps it in the plugin only
  and moves the old global copy to a local backup.
- A sensitive field's state masks every representation of its value, not only `value`: `text`, `selectedValue` and
  `selectedText` too (a card-expiry `<select>` or a password `contenteditable` leaked them through `select_option`).
- Side panel shortcut is now Alt+Shift+Y: Chrome took Alt+Shift+N for split view ("Select a tab") and silently
  dropped the extension's key. The shortcut handler also opens the panel at once with the tab Chrome gives it:
  waiting for a tab query first lost the keyboard gesture `sidePanel.open` requires, so the panel never opened.
  An existing install keeps its old setting: set the key in chrome://extensions/shortcuts.
- One request identity end to end: the panel's `localId` is written INSIDE the Nexus Relay message and comes back
  with the reply. The relay files a request once per id, even if it died between filing and indexing (it finds the
  message again by that id), so the extension resends an unconfirmed request every 15 s for as long as needed,
  counting only sends that actually left Chrome, and never files it twice or restarts the work; a reply finds its
  request even if the "filed" confirmation was lost. An unknown relay outcome (crash, timeout, non-zero exit even with
  readable JSON) is never shown as "not sent"; only an explicit relay refusal is.
- One request at a time, enforced in the service worker's single queue (test and reservation in one step, shared by
  every panel of the profile); "Effacer l'affichage" keeps the active request; only an explicit "Abandonner" frees
  the panel. The relay's transcript fallback never attributes a final answer when two requests overlap in one
  conversation (neither of them gets one; only Antigravity's explicit reply does). Resends are scheduled by the
  service worker itself, so they go on with the panel closed (and the link alarm catches up after a sleep).
- Julien's consent is bound to HIS request: Antigravity adopts with `panel_request=<request id>`; the extension checks
  that this request exists, has not expired (30 min), targets that tab, and that the tab still shows the exact page
  (full address, fragment included: hash routers carry the record id), before any other path ("already adopted"
  included), and again after ownership is recorded (a navigation during the awaits is caught and ownership removed).
  Missing or expired consent means refusal. Adoptions Julien asked for elsewhere are unaffected. The target tab is
  frozen at the first keystroke (seen live: another agent switched the active tab while typing) and the page seen
  while typing travels with the request: if the tab moved to another page, nothing is sent. If Julien himself
  navigates a panel-adopted tab elsewhere (address bar, bookmark, back/forward: `webNavigation`), the tab is handed
  back to him; the work's own navigations (links, form submits, reloads) go on.
- The thread lives in `chrome.storage.local`, restricted to trusted extension contexts (`setAccessLevel`), so an
  acknowledged answer survives an extension reload or a Chrome restart. Each Chrome install has a stable instance id,
  created once even under concurrent first use: a reply only goes to the install that asked (waits in the mailbox
  while it is offline, never to another profile). The panel works with ONE Chrome profile linked to the bridge: with
  two, a request is refused with a clear message (Antigravity's page commands would go to the priority link).
- Only the page origin goes to the relay (no credentials, path or query); the page title is untrusted page data,
  separate from Julien's words. The relay only hands Antigravity's replies to panel requests to the panel; agents can
  no longer write to the "julien" mailbox. "Déposée" vs "Antigravity ne semble pas actif" from the sidecar heartbeat;
  statuses converge in any order ("answered" never goes back); screen-reader labels; reduced motion respected.
- Trust model, stated: "julien" names the panel's mailbox, not a proof of human origin; local processes of Julien's
  Windows account are trusted (they can read the bridge token too). "Nothing sent without your yes" is Antigravity's
  instruction, not a technical lock.
- The page frozen while typing is now a snapshot: a tab update no longer rewrites the expected address behind
  Julien's back (it did, so the worker accepted page B for a request typed on page A). The panel shows "(figé, page
  changée depuis)"; only a click on the tab chip retargets. Tested with the real panel script driving the real worker.
- The panel marker survives a session change: reclaiming an orphan tab (heartbeat after an MCP server restart, or
  explicit adoption) keeps it, and a panel request on a tab the agent already owns marks it too. Before, Julien
  navigating away no longer handed such a tab back.
- Same-document navigations are watched like the others (`onReferenceFragmentUpdated`, `onHistoryStateUpdated`):
  Julien typing `#/fiche/B` or going back between routes of a single-page app hands the tab back; the work's own
  route changes (link transitions, `pushState`) go on.
- Two Chrome profiles linked: the request is now "retenue" (held), never "non transmise": a resend may follow a
  filing made before the second profile appeared. The panel keeps the reservation and resends the same id, which the
  relay resolves to the earlier filing once only one profile is left.
- A navigation by Julien DURING a panel adoption is no longer lost: each tab keeps a navigation generation, bumped
  before any wait even when no marked owner exists yet; the adoption reads it at the end and hands the tab back. A
  panel adoption writes ownership once, already marked (no second write that could undo a hand-back), and a late
  refusal restores the previous owner only if nobody changed it meanwhile. Both interleavings Codex ran (event during
  the final consent read; event during the reclaim save) are tests now.
- Nexus Relay missing or impossible to launch is "retenue" too, never "non transmise": it says nothing about an
  earlier filing of the same request, so the panel keeps the reservation and resends the same id.
- A panel adoption compares against the ownership object IT wrote (returned by `rememberTabOwner` before any wait),
  never the one found in the map after the save: if Julien handed the tab back and another agent adopted it in the
  meantime, the old adoption now refuses without restoring, releasing or overwriting the newer owner.
- Handing a tab back checks ownership again AFTER detaching the debugger, right before removing it: a late hand-back
  (two hand-backs of the same navigation, another agent adopting the tab in between) leaves the newer ownership
  intact. The control station's "Rendre l'onglet" still hands back whoever owns the tab when it is clicked.

## [2.9.0] - 2026-10-18

Re-run `install.ps1`, then RELOAD the extension (capabilities `capture-field-masking` and `console-masking`
advertised by ping).

### Security
- Screenshots, PDFs and Set-of-Mark captures no longer show a password revealed by a "show" button, a card number or
  a code: before `Page.captureScreenshot` / `Page.printToPDF` (also through `browser_cdp_send`), sensitive fields of
  every frame (shadow DOM, same-origin and cross-origin iframes) get `-webkit-text-security: disc`, and their own
  inline style is put back right after. A capture whose page cannot be masked (dialog open) is refused. Checked in
  the real Chrome (`test.ps1 -Full`): two values of the same length give the same image, the same field shown as an
  ordinary field gives a different one (screenshot, PDF, cross-origin iframe).
- Sensitive fields are also recognized by name or id, camelCase included: `cardNumber`, `cc_number`, `cardCvc`,
  `otp`, `pin`, `securityCode`, `iban`... (`cc` alone, `spinner`, `passenger`, `option` are not secrets).
- `browser_logs` masks console messages like network bodies: secret keys, URL parameters, object previews
  (`{name, value}`), tokens quoted in a text (`Bearer …`, `ghp_…`, JWT).
- Network log: card number, card code, one-time code, PIN and IBAN keys masked in bodies and URL parameters.
- `NEXUS_CHROME_EXTRA_ARGS` is now an allowlist (`--lang`, `--accept-lang`, `--variations-override-country`,
  `--disable-features` with `Glic*` features only, `--force-dark-mode`): the former blocklist let through flags that
  weaken Chrome (`--disable-web-security`, `--disable-features=IsolateOrigins`...).

### Fixed
- Element screenshots (`selector`, `mark`) were blank when Chrome's page zoom is not 100% (seen at 90%): the clip is
  now converted with the page zoom reported by `Page.getLayoutMetrics`.

### Added
- Real Chrome test of masking in a cross-origin iframe (reads and capture).
- Real Chrome check that Julien's tabs are left intact now ignores tabs of other agents (they may close theirs during
  the run).

- Every MCP tool has a readable `title` in its annotations, next to its four hints.
- Startup test: the MCP server answers `initialize` and `tools/list` with no Chrome, bridge or extension, on Windows
  and on Linux (as MCP directories such as Glama check it); outside Windows the emergency stop keeps watching its
  file and skips the global hotkey.
- GitHub Actions: `test.ps1` on Windows and the startup test on Linux, with a Tests badge; `glama.json`.
- README: Privacy section.

### Changed
- Published as NexusBrowser in the public repository `pironjulien/chrome-computer-use` (formerly
  `antigravity-chrome-sidepanel`, then `antigravity-browser-use`; GitHub redirects the old URLs). README rewritten in
  English for public use.

## [2.8.1] - 2026-10-18

Re-run `install.ps1`, then RELOAD the extension (capability `capture-screencast` advertised by ping).

### Fixed
- `browser_screenshot` and `browser_vision_inspect` froze for 12 to 20 s (bridge timeout) in a background tab:
  Chrome stops drawing frames for a hidden tab, so `Page.captureScreenshot` waited after any scroll or change.
  Measured on the real Chrome (October 18, 20 captures alternating with scrolls): 11 to 13 freezes out of 20 for the
  plain capture, `Emulation.setFocusEmulationEnabled` and `captureBeyondViewport` (still 7/12), forcing the device
  metrics (7/12); `fromSurface: false` is refused by Chrome ("Only screenshots from surface are allowed"). A tiny
  `Page.startScreencast` (16×16, never read) held only for the duration of the capture keeps the renderer drawing:
  0 freezes out of 40, about 0.1 s per capture, correct image of the scrolled view; the tab stays in the background.
  If Chrome refuses the screencast, the capture runs as before; it is always stopped, even when the capture fails.

### Changed
- Chrome relaunch (`launch_chrome`): only `--profile-directory=Default` by default. Extra flags are opt-in
  through the `NEXUS_CHROME_EXTRA_ARGS` environment variable (`--name` or `--name=value` separated by spaces);
  anything else, and flags that load or run code (`--load-extension`, `--remote-debugging-*`, command prefixes,
  `--user-data-dir`, `--no-sandbox`...), are ignored.
- Agent guide and docstrings: repository-relative paths instead of the author's folders.

### Removed
- Live validation: the 3 retries of `browser_vision_inspect` (`gels_de_capture`) are gone, a single capture is
  expected to succeed.

## 2.8.0 - 2026-10-18

Re-run `install.ps1` (with Antigravity closed), then RELOAD the extension in `chrome://extensions` (capabilities
`sensitive-field-masking`, `cdp-reload-no-script` and `ax-value-masking` advertised by ping), then open a new
conversation in each agent.

Known issue: `Page.captureScreenshot` sometimes hangs for 12 to 20 s in a background tab (both `browser_screenshot`
and `browser_vision_inspect`, measured on October 18, unrelated to this version): the real-world validation retries
the visual map up to 3 times and counts the hangs. Root cause to be addressed separately (fixed in 2.8.1).

### Security
- Plaintext passwords (severe): `browser_content` (default interactive mode), `browser_vision_inspect`,
  `browser_find` and the read-back of `browser_fill` returned field values, passwords included; `browser_axtree`
  returned card numbers and codes (Chrome only masks passwords there, observed in a real run). The value is never
  returned for a `type=password` field or one whose `autocomplete` is current-password, new-password,
  one-time-code, cc-number, cc-csc or cc-exp (including a "show password" field switched to `type=text`):
  `[valeur masquée]` is returned instead. `browser_content(mode="html")`: the `value` attribute of these fields is
  masked in a copy of the DOM (React copies it from the input), the page itself is untouched. `browser_fill` still
  reads the real value back from the page (`verified` stays accurate); only the output is masked, including the
  expected value and the JavaScript fallback. A single definition of sensitive fields, in the localization kit,
  injected into every page script.
- Antigravity review (October 18): the rendered text of a sensitive field (textarea, contenteditable) was not
  masked; a "show password" field without a recognized autocomplete is now identified by its name or id (password,
  pwd, mot de passe, mdp, cvc...), never a container; non-input components carrying a sensitive autocomplete are
  masked in the accessibility tree and the HTML.
- `browser_cdp_send`: `Page.reload` accepted `scriptToEvaluateOnLoad` passed through unchanged (a script injected
  into the page world on load, like `Page.addScriptToEvaluateOnNewDocument`, which is refused). Now refused before
  reaching Chrome, with a clear message; a plain reload is still allowed.

### Fixed
- Incorrect promise: "cookies sealed outside localhost". `browser_eval` and `Runtime.evaluate` (both worlds share the
  document) can read `document.cookie` (non-HttpOnly cookies), localStorage, sessionStorage, IndexedDB and the result
  of a `fetch` sent with the user's session, without masking. Kept as is (maximum autonomy; pattern-based masking
  would be bypassed by the slightest `btoa`) and stated clearly in the tool, the server instructions, the skill and
  the README: masking applies to the dedicated tools, not to a script nor to raw `browser_cdp_send` responses
  (`DOM.getOuterHTML`, `Accessibility.getFullAXTree`).

### Changed
- MCP SDK 2.3.0 (instead of 1.30.0; the 1.x branch only receives security fixes): `MCPServer` (formerly
  `FastMCP`), advertised version read from `VERSION`.
- MCP annotations on all 47 tools (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`): page
  reads, local reads, tab management, navigation, and page actions marked destructive (in the user's real sessions, a
  click, an Enter key press, a checked box or a script can send, delete or confirm). A tool marked "read-only" only
  sends the bridge commands from its read list (tested), with one deliberate exception: `browser_get_cookies`, which
  modifies nothing but is still blocked by the emergency stop.
- Tools are typed exactly (the decorator no longer turned them into `Any`): mistyped test calls fixed.

### Added
- Tests (Node): content, visual map, search, HTML and accessibility tree contain no sensitive value; typing into a password
  field, into a card field rewritten by the page, and through the JavaScript fallback returns no value;
  `Page.reload` with a script refused before reaching Chrome. Mutation checked: without masking, the three masking
  tests fail.
- Tests (Python): SDK 2, complete annotations consistent with the bridge read list, accurate wording about `browser_eval`
  (tool, instructions, both copies of the skill, README).
- Real-world validation (`--full-live`): password and card never read (content, HTML, visual map, search, Chrome
  accessibility tree), password entry verified and masked, `Page.reload` with a script refused.

## 2.7.1 - 2026-10-17

Re-run `install.ps1` (with Antigravity closed), then RELOAD the extension in `chrome://extensions`
(capabilities `orphan-tabs`, `cdp-page-world`, `local-cookie-values`, `body-masking-allowlist` advertised by ping),
then open a new conversation in each agent.

### Fixed
- Orphaned tabs (severe): after an MCP server restart, its tabs stayed attached to the old session and could not be
  driven, closed, released or adopted. The bridge and the extension now track live sessions: every command and an MCP
  server heartbeat (every 60 / 1.618 s) record the last sign of life; each MCP server announces its process (header
  `X-Nexus-Browser-Pid`), which the bridge checks. A session silent for 1.618 x 60 s, or whose process is gone, is
  dead: its tabs become orphaned. The same agent takes them back (`browser_adopt_tab` without `julien_asked`, and
  automatically on the first heartbeat if it has no tab), and can close or release them. Never another agent; a live
  session of the same agent stays protected (ownership is still held per session). `browser_list_tabs`: `state`
  (`mine`, `orphan`, `other`, `julien`); control panel: "orphelin" badge.
- `browser_cdp_send`: `Runtime.evaluate` forced into the isolated world prevented reading an application's state.
  Isolated world by default, page world on request (`world="page"`); the context is always enforced, without the
  console API; a dialog opened by the evaluation is reported instead of blocking.
- Cookies: `include_values=True` is back, ONLY for a local development origin (localhost, 127.0.0.1, [::1],
  *.localhost, *.test) and for cookies of those domains; clear refusal, before any call to Chrome, for any other
  origin. Never a value by default.
- Body masking: `token` without an anchor masked `nextPageToken`, `pageToken`, `total_tokens`, `prompt_tokens`,
  `max_tokens`, `tokenizer`... Allowlist added (pagination, `token_type`, `expires_*`, `tokenizer`), token counters
  left alone when the value is a number (OpenAI, Anthropic, Gemini), ambiguous keys masked only when the value looks
  like a secret (known formats: `ya29.`, `ghp_`, `sk-`, JWT... or a long opaque string). Unambiguous secret keys
  (`access_token`, `refresh_token`, `id_token`, `token`, `password`, `client_secret`...) always masked.
- Default CLI identifier `cli` (3 characters) was refused by the bridge (4 minimum): now `cli-local`. Test added.

## 2.7.0 - 2026-10-17

Re-run `install.ps1` (with Antigravity closed), then RELOAD the extension in `chrome://extensions`
(the real-world validation and `verify.ps1 -Browser` refuse an outdated extension: version and features advertised by
ping), then open a new conversation in each agent. Tools that check the installation must read the fingerprint
through `scripts\empreinte.ps1`.

### Security
- `browser_cdp_send`: closed list of ALLOWED commands (DOM reads, `Accessibility.getFullAXTree`,
  `Runtime.evaluate` forced into the isolated world, screenshots, `Input.dispatch*`, display `Emulation.*`,
  `Network.enable/disable`, Log/Console); everything else refused before reaching Chrome
  (`Storage.clearDataForOrigin`, `Network.getRequestPostData`, `Network.loadNetworkResource`, `IO.read`,
  `Fetch.enable`, `Page.addScriptToEvaluateOnNewDocument`, `Page.navigate`...).
- Tab ownership enforced by the extension: each bridge client identifies itself (agent + session, headers
  `X-Nexus-Browser-Agent` / `X-Nexus-Browser-Client`, set by the bridge in the signed channel); the tab opened by
  `browser_new_tab` belongs to that session (`chrome.storage.session`, survives service worker restarts); any page
  command on another tab (the user's, another agent's, another session's) is refused. Adopting one of the user's tabs
  only through `browser_adopt_tab(tab_id, julien_asked=True)`, visible in the control panel.
- `tab_id` required in the schema of every page tool (no more "last tab" on the MCP side).
- Response bodies: secret fields masked at any depth (JSON, anti-XSSI prefix, forms, truncated JSON, patterns inside
  a script); no cookie value leaves the bridge anymore (`include_values` removed).
- Uploads also checked by the bridge (any HTTP client); folders added (`~\.gemini`, `~\.android`,
  `~\.git-credentials`, `~\.config\gcloud`, `%APPDATA%\gcloud`, Chrome profile, Credentials/Protect...); paths
  normalized (`\\?\`, `\\.\`, `\\localhost\C$\`, `\\127.0.0.1\C$\`, machine name, junctions and links, trailing
  dots, case).
- Isolated world for all extension scripts (main frame included, `chrome.scripting` fallback in ISOLATED): markers,
  click probes and AX registry invisible to the page and not replaceable by it. Only `browser_eval` and the YouTube
  transcript (the page's player) run in the page world.
- Navigation and new tab: http, https, data:, about:blank only (never file://, chrome://, javascript:).
- Badge and click dot: extension messages only (a page can no longer display fake ones).

### Added
- Control panel (side panel, neutral style): tabs driven per agent, debugger state, STOP (shared stop file
  `~\.nexus\stop` set by the bridge, debuggers detached), "Rendre l'onglet" (release tab), bridge state.
- Tools `browser_adopt_tab`, `browser_release_tab`, `browser_network_record` (debugger kept attached, 600 s at most),
  `browser_network_stop`.
- Emergency stop: the bridge cancels in-flight commands (423 response) and notifies the extension, which interrupts
  key-by-key typing, dragging (button released) and waits, detaches all debuggers and refuses any action.
- `VERSION`; `scripts\empreinte.ps1` (installed.stamp includes `installer-hote-natif.ps1` and `runtime.ps1`);
  `scripts\doublon-antigravity.ps1`, `scripts\ancienne-extension.ps1`.

### Changed
- Debugger: per-tab command counter (replaces the global counter that prevented any detach).
- Element capture in page coordinates (scrolling added, beyond the viewport); debugging session resumed after a
  service worker restart (iframe tracking restarted).
- `windows.create` fallback: id of the created tab, never that of the window.
- Panel shortcut: Alt+Shift+N (Ctrl+Shift+A is Chrome's "Search tabs").
- Antigravity: nexus-browser declared by its plugin only (the `mcp_config.json` entry is removed, after a backup);
  `verify.ps1` reports a duplicate.
- Skill also copied for Claude Code (`~\.claude\skills`) and Codex (`~\.codex\skills`).
- `browser_cli.py`: version read from the code, French help, `--tab-id` required, new commands.
- No caches in the source tree: ruff `cache-dir` and pytest `-p no:cacheprovider` in `pyproject.toml`,
  `sys.dont_write_bytecode` in the client and bridge modules; `.ruff_cache`, `client\__pycache__` and
  `native-host\__pycache__` deleted.

### Removed
- Panel chat (text box, bridge queue, `browser_sidepanel_requests` / `browser_sidepanel_reply`) and its four
  buttons; dead `popup.html/js`; SoM display from the content script that was never triggered.
- Migration: `install.ps1` removes (log `~\.nexus\nexus-browser\install.log`) the old token `~\.nexusagy\bridge-token` and the
  files of the old native host; `verify.ps1` checks they are gone and reports the old "Antigravity Browser Bridge"
  extension if a Chrome profile loads it (preferences read, never modified).

## 2.6.0 - 2026-10-16

Reload the extension (new folder, new identifier) and re-run `install.ps1` on each machine.

Verified: real-world validation in the user's Chrome: `--mouse` 11/11, `--full-live` 29/29 (`test.ps1 -Full` green four
times in a row). First three runs right after loading the extension: 27/29, empty network log for the `/api/data`
request (cause not found, not reproduced since); the failure now prints the log and the click response.

### Added
- Standalone repository, extracted from the former Antigravity package: extension, local bridge, native host,
  `nexus-browser` MCP server, CLI, Antigravity skill and plugin, tests (Python, Node, real-world validation).
- `install.ps1`: environment outside the source tree (`~\.nexus\nexus-browser`), native host, "Nexus Browser Bridge"
  task with no trigger, registration of `nexus-browser` with Claude Code, Codex and Antigravity (plugin and skill
  included), installation fingerprint.
- Agent name per registration (`NEXUS_BROWSER_AGENT`: Antigravity, Claude, Codex): default tab group named after it,
  to see at a glance which agent opened what.
- Fixed extension identifier (`blcgddmjdkobmgakjffjpgiicjlflgjf`), derived from the public `key` in the manifest: the
  same on every machine and whatever folder is loaded; the only origin accepted by the bridge and the native host (six
  identifiers tied to the old folders previously).
- `verify.ps1`: task, native host, absence of the old task; `-Browser`: bridge reachable and extension loaded and up
  to date.

### Changed
- Neutral names: "Nexus Browser Bridge" extension, native host `com.nexus.browser_auth`, protocol `nexus-browser/1`,
  header `X-Nexus-Browser-Token`, token `~\.nexus\nexus-browser\bridge-token`, exports in
  `Téléchargements\nexus-browser-exports`, default tab group "Nexus" when no registration is set.
- MCP server reduced to the browser (Computer Use stays in the former Antigravity package); screenshot cleanup with
  no dependency on the desktop client.
- Uploads also refused under `~\.nexus` (bridge token, emergency stop).

### Removed
- Migration: `install.ps1` stops and removes the "NexusAGY Browser Bridge" task (same ports 9224/9225) and the native host
  `com.nexusagy.bridge_auth`. The old "Antigravity Browser Bridge" extension must be removed from Chrome.

Versions up to 2.4.0 were published as "Antigravity Browser Bridge" in the same public repository; see its git history.

[Unreleased]: https://github.com/pironjulien/NexusBrowser/compare/v2.52.1...HEAD
[2.52.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.52.0...v2.52.1
[2.52.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.8...v2.52.0
[2.51.8]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.7...v2.51.8
[2.51.7]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.6...v2.51.7
[2.51.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.5...v2.51.6
[2.51.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.4...v2.51.5
[2.51.4]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.3...v2.51.4
[2.51.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.2...v2.51.3
[2.51.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.1...v2.51.2
[2.51.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.51.0...v2.51.1
[2.51.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.50.0...v2.51.0
[2.50.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.49.0...v2.50.0
[2.49.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.48.0...v2.49.0
[2.48.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.6...v2.48.0
[2.47.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.5...v2.47.6
[2.47.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.3...v2.47.5
[2.47.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.2...v2.47.3
[2.47.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.1...v2.47.2
[2.47.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.47.0...v2.47.1
[2.47.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.7...v2.47.0
[2.46.7]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.6...v2.46.7
[2.46.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.5...v2.46.6
[2.46.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.4...v2.46.5
[2.46.4]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.3...v2.46.4
[2.46.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.2...v2.46.3
[2.46.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.1...v2.46.2
[2.46.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.46.0...v2.46.1
[2.46.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.45.4...v2.46.0
[2.45.4]: https://github.com/pironjulien/NexusBrowser/compare/v2.45.3...v2.45.4
[2.45.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.45.2...v2.45.3
[2.45.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.45.1...v2.45.2
[2.45.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.45.0...v2.45.1
[2.45.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.44.0...v2.45.0
[2.44.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.43.2...v2.44.0
[2.43.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.43.1...v2.43.2
[2.43.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.43.0...v2.43.1
[2.43.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.6...v2.43.0
[2.42.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.5...v2.42.6
[2.42.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.4...v2.42.5
[2.42.4]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.3...v2.42.4
[2.42.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.2...v2.42.3
[2.42.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.1...v2.42.2
[2.42.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.42.0...v2.42.1
[2.42.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.41.1...v2.42.0
[2.41.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.41.0...v2.41.1
[2.41.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.18...v2.41.0
[2.40.18]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.17...v2.40.18
[2.40.17]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.16...v2.40.17
[2.40.16]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.15...v2.40.16
[2.40.15]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.14...v2.40.15
[2.40.14]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.13...v2.40.14
[2.40.13]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.12...v2.40.13
[2.40.12]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.11...v2.40.12
[2.40.11]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.10...v2.40.11
[2.40.10]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.9...v2.40.10
[2.40.9]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.8...v2.40.9
[2.40.8]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.7...v2.40.8
[2.40.7]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.6...v2.40.7
[2.40.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.5...v2.40.6
[2.40.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.4...v2.40.5
[2.40.4]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.3...v2.40.4
[2.40.3]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.2...v2.40.3
[2.40.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.1...v2.40.2
[2.40.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.40.0...v2.40.1
[2.40.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.39.0...v2.40.0
[2.39.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.38.1...v2.39.0
[2.38.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.38.0...v2.38.1
[2.38.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.37.6...v2.38.0
[2.37.6]: https://github.com/pironjulien/NexusBrowser/compare/v2.37.5...v2.37.6
[2.37.5]: https://github.com/pironjulien/NexusBrowser/compare/v2.37.4...v2.37.5
[2.37.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.37.4
[2.37.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.37.3
[2.37.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.37.2
[2.37.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.37.1
[2.37.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.37.0
[2.36.2]: https://github.com/pironjulien/NexusBrowser/compare/v2.36.1...v2.36.2
[2.36.1]: https://github.com/pironjulien/NexusBrowser/compare/v2.36.0...v2.36.1
[2.36.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.35.32...v2.36.0
[2.35.32]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.32
[2.35.31]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.31
[2.35.30]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.30
[2.35.29]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.29
[2.35.28]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.28
[2.35.27]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.27
[2.35.26]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.26
[2.35.25]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.25
[2.35.24]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.24
[2.35.23]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.23
[2.35.22]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.22
[2.35.21]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.21
[2.35.20]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.20
[2.35.19]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.19
[2.35.18]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.18
[2.35.17]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.17
[2.35.16]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.16
[2.35.15]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.15
[2.35.14]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.14
[2.35.13]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.13
[2.35.12]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.12
[2.35.11]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.11
[2.35.10]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.10
[2.35.9]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.9
[2.35.8]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.8
[2.35.7]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.7
[2.35.6]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.6
[2.35.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.5
[2.35.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.4
[2.35.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.3
[2.35.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.2
[2.35.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.1
[2.35.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.35.0
[2.34.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.5
[2.34.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.4
[2.34.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.3
[2.34.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.2
[2.34.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.1
[2.34.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.34.0
[2.33.18]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.18
[2.33.17]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.17
[2.33.16]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.16
[2.33.15]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.15
[2.33.14]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.14
[2.33.13]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.13
[2.33.12]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.12
[2.33.11]: https://github.com/pironjulien/NexusBrowser/compare/v2.33.10...v2.33.11
[2.33.10]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.10
[2.33.9]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.9
[2.33.8]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.8
[2.33.7]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.7
[2.33.6]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.6
[2.33.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.5
[2.33.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.4
[2.33.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.3
[2.33.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.33.2
[2.33.0]: https://github.com/pironjulien/NexusBrowser/compare/v2.32.0...v2.33.0
[2.32.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.32.0
[2.31.6]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.6
[2.31.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.5
[2.31.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.4
[2.31.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.3
[2.31.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.2
[2.31.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.1
[2.31.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.31.0
[2.30.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.30.0
[2.29.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.29.0
[2.28.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.28.1
[2.28.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.28.0
[2.27.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.27.0
[2.26.8]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.8
[2.26.7]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.7
[2.26.6]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.6
[2.26.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.5
[2.26.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.4
[2.26.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.3
[2.26.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.2
[2.26.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.1
[2.26.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.26.0
[2.25.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.25.0
[2.24.6]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.6
[2.24.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.5
[2.24.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.4
[2.24.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.3
[2.24.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.2
[2.24.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.1
[2.24.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.24.0
[2.23.5]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.5
[2.23.4]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.4
[2.23.3]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.3
[2.23.2]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.2
[2.23.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.1
[2.23.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.23.0
[2.22.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.22.0
[2.21.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.21.0
[2.20.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.20.0
[2.19.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.19.0
[2.18.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.18.0
[2.17.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.17.0
[2.16.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.16.0
[2.15.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.15.0
[2.13.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.13.0
[2.12.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.12.1
[2.11.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.11.0
[2.10.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.10.1
[2.10.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.10.0
[2.9.0]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.9.0
[2.8.1]: https://github.com/pironjulien/NexusBrowser/releases/tag/v2.8.1
