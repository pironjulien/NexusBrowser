# Chrome Web Store submission

Source text and assets for the Chrome Web Store dashboard. Use the verified release ZIP, check the resulting
draft version after import, update the listing and submit the finished draft for review.

## Package

```powershell
pwsh -NoProfile -File scripts/store-package.ps1 -OutDir dist
```

- `dist/nexus-browser-extension-<version>.zip`: `extension/` as Chrome loads it, without the manifest's `key` (the
  store signs the package with its own key). The store gives the extension **its own ID**, different from the
  unpacked one (`blcgddmjdkobmgakjffjpgiicjlflgjf`): `fjapmaccbgdfneoccclmlpgknbbfkaco`, already in
  `native/resources/bridge_config.json` (`store_id` and `allowed_origins`, a test checks both), so `install.ps1` declares
  the native host for both IDs and the bridge accepts both. The extension is published (`store_public` is `true`):
  the installer's last step is "Add to Chrome" on the store page, whatever version the
  store serves.
  Keep only one of the two installed in a Chrome profile (both would connect to the same bridge).
- `store/assets/`: three screenshots 1280x800, the small promo tile 440x280 and the marquee 1400x560 (PNG); the
  128x128 icon is `extension/icons/icon128.png`.
- The screenshots show the real product (Chrome for Testing, the extension, three agents, made-up pages of
  `store/shots/`) on an invisible desktop. Take them again when the popup, the tab groups, the approval or the install
  steps change, look at them, then copy the three `screenshot-*.png` of the output folder here:

  ```powershell
  dotnet build benchmarks\Compare -c Release
  & "$HOME\.nexus\build\nexus-browser\Compare\bin\Release\net11.0-windows\NexusBrowserCompare.exe" shots --out "$HOME\.nexus-bench\shots"
  ```

- The description and the screenshots have no API: a change here is also made in the developer dashboard (Store listing).
  `scripts/check-store-listing.ps1`, run by every `publish-store.ps1`, lists every difference with the public page, both ways.

## Listing

- **Name** (from the manifest): NexusBrowser
- **Summary** (from the manifest, 132 characters at most): Chrome bridge shared by Antigravity, Claude and Codex
  (NexusBrowser): each agent in its own background tabs.
- **Category**: Developer Tools. **Language**: English.
- **Homepage**: https://julienpiron.fr/nexusbrowser/ · **Support**: https://github.com/pironjulien/NexusBrowser/issues
- **Privacy policy**: https://julienpiron.fr/en/nexusbrowser/confidentialite/ (from `store/PRIVACY.md`: tell the site session when it changes)
- **Visibility**: Public. **Regions**: all. **Price**: free.

### Description

```text
NexusBrowser lets the AI agents on your PC (Claude, Codex, Antigravity) use your own Chrome, with your sessions, in background tabs. Each agent works in its own tabs, grouped under its name.

Get started on Windows 10/11:
1. Install NexusSystem from the Microsoft Store: https://apps.microsoft.com/detail/9NSH2P3QLWT1
2. Use NexusSystem to install NexusBrowser for your AI apps, then add this Chrome extension.

The extension requires the local NexusBrowser companion. The companion provides the browser bridge and MCP connection on your PC; installing the extension alone does not connect an AI. No separate Python or Node.js runtime is required.
Verified manual installation and updates: https://github.com/pironjulien/NexusBrowser#-quick-start

In its own tabs, an agent can:
- open pages, click and type with trusted input, fill forms, choose options and select files;
- read page maps and Markdown, take screenshots and PDFs;
- handle alert, confirm and prompt dialogs, and work inside cross-origin iframes;
- inspect network requests and responses with sensitive fields masked in standard reads;
- export Google Docs, Sheets and Slides, retrieve YouTube transcripts and wait for downloads.

You stay in control:
- an agent works in its own tabs. If the site it needs is already open, it uses that tab and hands it back afterwards, unless you are on it at that moment (it is shown in Chrome and Chrome has the keyboard focus). Any other tab of yours requires your permission;
- selecting a tab keeps Chrome in the background unless you explicitly request window focus;
- a click or key recognized as sending, paying, publishing or submitting your data is held until the agent has your go-ahead for that exact action. This is a safeguard, not a guarantee: scripts, file selection and unlabelled buttons are not checked;
- an emergency stop (the `~/.nexus/stop` file, or Ctrl+Alt+Shift+Esc when NexusWindows is installed) stops every agent.

Optional, off by default: a box in the toolbar popup shows your number of unread Gmail messages on the NexusKeypad pad. Only the number is kept, on your PC.

No telemetry or hosted browser service. NexusBrowser does not send browsing data to its author. Websites you ask an agent to use still receive the usual requests and any data you choose to submit.
Open source (MIT): https://github.com/pironjulien/NexusBrowser
```

## Single purpose

```text
Let the user's local AI agents drive Chrome in their own background tabs, through a local bridge on the same PC.
```

## Permission justifications

| Permission | Justification to paste |
| --- | --- |
| `debugger` | The agent's clicks and keystrokes are trusted input events sent with the Chrome DevTools Protocol to the agent's own background tab, so pages react as to a person and the user's window is never activated. It also answers JavaScript dialogs, reads network requests and responses the agent asked for, and takes screenshots and PDFs of that tab. The debugger is attached only to the agent's tabs: those it opened, a tab of the user already open on the site the agent was asked to open (never the one shown in a Chrome window that has the keyboard focus at that moment), or a tab the user explicitly lets it adopt. Commands are limited to an allowlist. It is detached after 30 s of inactivity, except while a command or a file upload is running, a JavaScript dialog is waiting for an answer, or a network recording the agent asked for is active (10 minutes at most). |
| `nativeMessaging` | Talks to the local native host `com.nexus.browser_auth`, installed by the user with NexusBrowser, which computes the authentication proofs for the local bridge: the bridge's secret token never enters Chrome. The same host tells the extension whether the local bridge is listening, so that it connects only then. |
| `tabs` | Opens, closes and lists the agent's background tabs, and reads their URL and title to report them to the agent. Finds a tab of the user already open on the site the agent needs, to use it instead of opening another. The user's other tabs are reported with their domain only. |
| `tabGroups` | Groups each agent's tabs under its name (Claude, Codex, Antigravity) so the user sees which agent works where. |
| `webNavigation` | A tab that the agent's tab opens (a `target=_blank` link, a popup, a sign-in window) belongs to that agent too: the extension learns of it from `onCreatedNavigationTarget`. |
| `scripting` | Runs the extension's own packaged scripts (element locator, page map, Markdown export) in the agent's tab, in an isolated world. |
| `downloads` | Waits for a download started by the agent's tab and reports it. When the agent asks for the download status, lists Chrome's most recent downloads (file path, state, size, type). When the agent asks, erases from the history an entry started by its own tab, never another. When a Google Docs, Sheets or Slides export the agent asked for cannot be fetched directly, starts it as a Chrome download, then removes that history entry (and the file if the export failed). |
| `offscreen` | Keeps the connection to the local bridge alive while the service worker sleeps (an offscreen document holds the WebSocket to 127.0.0.1). |
| `storage` | Local storage: which agent session owns which tab (cleared when Chrome starts) and which download, when each session was last active, the end time of an emergency stop, a random identifier of the Chrome profile for the unread counter, and the popup's one setting, the optional Gmail unread counter. Session storage: which of the agents' tabs are kept silent. No page content. |
| `alarms` | A once-a-minute check that the connection to the local bridge is still up, without keeping the service worker awake. |
| Host permission `<all_urls>` and the content script | The agent may be asked to work on any site the user names. The content script only wakes the extension's service worker when a page loads: it reads nothing, receives no message and adds nothing to any page. Only if the user ticks the optional Gmail unread counter (off by default), the service worker also reads Gmail's unread feed (`https://mail.google.com/mail/feed/atom`) once a minute in the user's session and keeps only the number. |

## Remote code

```text
No. All the code that runs in the extension's own context is in the package. The local bridge on the same PC sends
commands (open a tab, click, read). Some of them evaluate a script in the agent's tab through the DevTools protocol
(chrome.debugger), as in the DevTools console, never in the extension's own context:
- short fixed scripts of the open-source local companion the user installed: they read what a click or key would
  trigger, the age of the page and whether the user touched it, and list or run the tools a page itself offers (WebMCP);
- a script the user's agent explicitly asks to run (browser_eval, browser_cdp_send).
```

## Data usage (dashboard checkboxes)

- **Website content**: yes, handled locally: page text and screenshots of the agent's tabs are returned to the
  user's own AI app on the same PC, only when it asks.
- **Personal communications**: only if the user turns on the optional Gmail unread counter (off by default): the
  extension reads Gmail's unread feed and keeps only the number; no sender, subject or content.
- **Web history**: yes, handled locally: the address and title of the agent's own tabs, the domain of the other open
  tabs and, when the agent asks, Chrome's most recent downloads are returned to the user's own AI app on the same PC.
- Not collected: personally identifiable information, health, financial, authentication information (password, code
  and card values are masked), location, user activity tracking.
- Certifications to tick: data is not sold, not used or transferred for purposes unrelated to the single purpose,
  not used for creditworthiness or lending.

## Test instructions for the reviewer

```text
The extension needs its local bridge (Windows 10/11): install NexusSystem from the Microsoft Store
(https://apps.microsoft.com/detail/9NSH2P3QLWT1) and pick NexusBrowser, or in PowerShell:
  Invoke-WebRequest https://github.com/pironjulien/NexusBrowser/releases/latest/download/get.ps1 -OutFile get.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File .\get.ps1
With an AI client it declared (Claude Code, Codex, Antigravity), ask: "Open https://example.com in a background tab
and give me the page as Markdown." With no AI client at all, the command line opens the tab in the name of Claude:
  $env:NEXUS_BROWSER_AGENT = 'Claude'; '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"browser_new_tab","arguments":{"url":"https://example.com"}}}' | & (Get-Content "$env:LOCALAPPDATA\NexusBrowser\current.json" | ConvertFrom-Json).exe --mcp | Out-String
A tab opens in the background, in a tab group named after the agent; the toolbar popup shows the bridge state and
each agent's tabs. No account is needed.
```
