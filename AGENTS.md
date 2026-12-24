# Development instructions

## Pitfalls

- In tests, build every sensitive path (user profile, `.claude\settings.json`…) only from the test profile
  (`BridgeSecurity.HomeDir()` / `TestEnvironment.Home`) and check it lies under the temporary folder first; never
  `SpecialFolder.UserProfile` or a hard-coded real path. A guard test that fails writes exactly where it must not: one
  such test overwrote a real `settings.json`.
- Several agents testing at once: give each its own `NEXUS_BROWSER_BUILD_ROOT` (default `~\.nexus\build\nexus-browser`
  is shared). One agent's test host locks the DLLs and the other's run silently tests the previous build (18/12/2026).
- A `browser_eval` cut by its timeout keeps running: never resend blindly after an "outcome unknown" result, read the
  page state first.
- Never start a browser binary yourself outside the comparative bench (`benchmarks/Compare`), which puts every browser
  on an invisible desktop: on Windows `chrome.exe --version` prints nothing and opens a window on the user's desktop.
  The bench writes its runs outside the repository (`~\.nexus-bench`): the tests read every file of the checkout.
  Before releasing a change of CDP commands, run it with a Chromium of the same major version as the installed Chrome (`--chrome`): Chrome 159
  refused a command that the bench's Chromium 151 accepts, and only the logs showed it (2.47.0 to 2.47.2).
- `browser_upload` must hand Chrome the real file path and check the size in the page: a path seen only inside a
  packaged (MSIX) app's virtualized AppData reaches Chrome as an empty 0-byte file without error.
