# Real and realistic sites: the plan

The comparative bench ([README.md](README.md)) runs local pages on fresh profiles. It never saw what went wrong on
17/12/2026 on real sites: Gmail held a star or a deletion 3 s to more than a minute in a background tab, and a reload
lost it while the click had answered "success" (fixed in 2.41.0: `unsaved`, `browser_wait_for(saved=True)`); a new tab
was a stranger to a site the user had just signed in to (2.41.0 takes over the user's tab). This plan adds what
WindowsAgentArena is to NexusWindows: a public benchmark with a model agent, in a normal and a strict mode.

## Choice

| Benchmark | Tasks | Where | Judged by | Account risk | Kept |
|---|---|---|---|---|---|
| [WebArena-Verified](https://github.com/ServiceNow/webarena-verified) | 812, hard subset 258 | self-hosted (shopping, admin, GitLab, Reddit) | the server's state and normalized answers | none | **yes: the score** |
| [Online-Mind2Web](https://github.com/OSU-NLP-Group/Online-Mind2Web) | 300 on 136 live sites | real sites | an LLM judge (WebJudge) | low without sign-in, bot checks | read-only probe, outside the score |
| REAL, WebVoyager, BrowseComp, AssistantBench, WebGames | | | client state, LLM judge or answers only | | no: client-side state, aging tasks or reading only |
| ClawBench | 153 on live sites | real sites, accounts created | agent judge | high | never |

WebArena-Verified is the recognized standard where success is read from the server, with no real account: exactly the
class of the Gmail failure. Its Docker images (about 60 to 75 GB slim, Map and Wikipedia left out at first) run under
WSL2 like NexusWindows' WAA.

## How

- **Isolation**: Chrome for Testing on a fresh profile, with a copy of the extension and a bridge of the bench's own,
  as `Compare` does. Never the user's profile or accounts.
- **Agent**: NexusWindows' `bench\waa-agent` loop, NexusBrowser's tools only, a `-BudgetUsd` cap, a fixed-seed
  rehearsal of 12 tasks before a full run.
- **Normal mode**: every tool allowed.
- **Strict mode** (the three axes): no tab activation (`browser_select_tab`), no window brought forward, no new
  window, no `browser_eval` or `browser_cdp_send` to act. A task with no background route ends "blocked".
- **Measured in both**: the "user" sentinel tab's visibility and focus changes, the Windows foreground every 250 ms,
  real mouse and keyboard input, windows created, false successes, and apart: "success announced, server state absent
  after a reload", with the delay until the server has it.
- **Persistence suite** (own, deterministic, no model): self-hosted webmail (Roundcube or SnappyMail on a local IMAP
  server) and WebArena's GitLab; star, trash, archive, edit, each judged by IMAP or the server's API after a reload in a
  new background tab; local optimistic pages that write after a delay and warn on `beforeunload`; the session seen
  from a new tab.

## Cost and order

About 70 to 100 USD of model calls per full hard run, so about 200 USD for both modes, plus about 15 USD per
rehearsal; about 75 GB of disk for the images. No API budget for it (17/12/2026), so the order is:

1. **Free, now**: the persistence suite and the strict-mode measures, deterministic, no model, in `Compare`. Done
   on 18/12/2026 for local pages (`save-pending`, `save-silent`, `user-tab-session`, see [README.md](README.md)),
   then the webmail the cheap native way: a local webmail in `Compare`'s own server (no Docker, no IMAP server), with
   an in-memory mailbox per trial that plays the IMAP judge (`webmail-star`, `webmail-trash`, `webmail-refresh`), and
   the person's busy tab (`user-tab-busy`). Still to do: a real webmail (Roundcube or SnappyMail on a local IMAP
   server) and WebArena's GitLab, judged by IMAP or the server's API, once the Docker images can run under WSL2.
2. **Later, small**: a fixed-seed sample of the hard subset (about 30 tasks, about 10 USD) once a budget exists,
   never on an AI subscription (no automated load on the user's accounts).
3. **Full runs**: only with a budget the user grants.
