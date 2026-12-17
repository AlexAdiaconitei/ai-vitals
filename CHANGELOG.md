# Changelog

All notable changes to AI Vitals are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.5.0] - 2026-12-16

### Added

- AI Vitals monitors Antigravity quotas through the local `agy` CLI (`agy usage --output-format json` on 1.5.22 and newer, `-p /usage` on 1.1.11 through 1.5.21). Before running `agy`, the adapter checks Windows Credential Manager and the local token files so signed-out machines never open a browser sign-in flow. Polling stops permanently if `agy` attempts to start a model turn.
- AI Vitals monitors Gemini quotas using local OAuth credentials from `~/.gemini/oauth_creds.json` or OpenCode `auth.json`. The adapter refreshes expired tokens in memory using the client credentials installed alongside Gemini CLI, leaves external credential files untouched on disk, and queries per-model quotas from Google Code Assist.
- The Summary grid, History filters and charts, Connections, Quick status popup, Onboarding, tray tooltip, and floating widget editor now support Codex, Claude Code, Antigravity, and Gemini. History adds a Daily quota period alongside 5-hour and Weekly, and Antigravity and Gemini include SVGL marks and theme-aware brushes.
- Codex adds a direct HTTP fallback (`https://chatgpt.com/backend-api/wham/usage`) using `auth.json` when the Codex CLI is missing or `codex app-server` cannot start. The adapter also detects API-key authentication and skips spawning `codex app-server` when no ChatGPT session exists.
- Floating widgets (both the quota widget and the activity traffic light) support opt-in edge auto-hide from the Widget editor, tray menu, and quick popup. Enabling edge auto-hide docks the widget to the nearest monitor edge with a 10 px peek strip (`5 px` for the compact vertical strip), slides out on pointer hover, waits 650 ms after the pointer leaves the window footprint before collapsing, stays clipped inside the active monitor on multi-display setups, and snaps without motion when Windows disables animations or high contrast is active.
- The quota widget adds two compact strip layouts without hover tooltips: `Compact horizontal strip` (single-row bar with 34 × 5 px horizontal meters) and `Compact vertical strip` (thin right-anchored ribbon with 6 × 32 px vertical meters). Each provider displays its logo, one short progress bar for the tightest active window, and percentages with live reset countdowns or grouped pool summaries. Horizontal and vertical bar modes also show live reset countdowns and pair single-provider multiples of four windows into two-column grids.

### Changed

- Claude Code OAuth polling sends a `claude-code` User-Agent header and reads `CLAUDE_CONFIG_DIR` and proxy settings from `settings.json`. It polls every four minutes with exponential backoff, obeys HTTP 429 `Retry-After` headers, and holds rejected tokens for one hour until credentials rotate.
- Claude Code classifies `user:profile` scope errors and non-subscription auth separately from missing credentials, and maps Enterprise monthly spend quotas when five-hour and weekly windows are absent.
- The Codex adapter starts `codex app-server` with `-c approval_policy=never -c features.plugins=false`, enforces startup and per-request timeouts, and closes stdin before terminating on shutdown.
- The Codex adapter classifies 401, 429, and API-key errors with localized health messages and a three-strike auth hold. Its mapper accepts decimal percentages and maps workspace monthly spend caps when standard windows are absent.

### Fixed

- A stale lower Claude Code OAuth reading no longer rolls back a fresher, higher live `statusLine` reading within the same reset window. OAuth rate limits and missing profile scope no longer degrade overall Claude health while the live `statusLine` bridge is reporting.
- Codex quota observation IDs round reset timestamps to the nearest minute so reset-second jitter across a minute boundary does not create duplicate history rows.

## [0.4.1] - 2026-11-05

### Fixed

- Update checks and package downloads use the public files of the latest stable GitHub release directly. A shared IP exhausting GitHub's anonymous API quota no longer blocks the updater with `403 (rate limit exceeded)`. The x64 and ARM64 channels remain separate.

## [0.4.0] - 2026-11-03

### Added

- Switch History between five-hour and weekly account quotas for Codex and Claude Code. The graph and statistics follow the selected period and can display readings saved by earlier versions. Missing weekly readings stay empty instead of showing another quota or a zero.
- Claude quota tooltips, widget tooltips and the Connections page explain how to restore updates by opening Claude Code in a terminal when its session expires. The guidance is available in English and Spanish and clarifies that Claude Desktop alone does not renew this connection.

### Changed

- Adopted the approved AI Vitals logo kit across the Windows app, tray, widget headers, About page, README and landing page. The brand now uses the same refined ring geometry throughout, with small-size and dark-background variants, the supplied multi-resolution Windows icon and a complete favicon set.

### Fixed

- A left click on the tray icon opens quick status immediately, without waiting for the Windows double-click timeout. Double-click still opens the dashboard.
- Quick status and the tray menu open beside the tray icon, so moving the pointer after clicking no longer makes them appear elsewhere. Both stay within the icon's monitor work area.
- History uses the latest reading in each time bucket, so lower readings after a quota reset or correction are preserved.

## 0.3.3 - 2026-10-12

### Fixed

- Tasks are continued when the five-hour window is unused after a reset. Codex reports that window as starting at the server's current second, so a local clock a few seconds behind saw it as not yet started and the fresh quota check rejected the start every five minutes.
- A thread whose earlier continuation was sent but not confirmed is continued again when it hits the next limit. The new blocked turn proves the earlier prompt was consumed. Previously every later block of that thread stayed disarmed.
- A prompt sent to an Orca terminal is confirmed by the new turn in the thread. The turn runs in the terminal, so the app's own read never reported it as in progress and the attempt was logged as an unknown outcome.
- Orca terminals that Orca still marks with an old Codex update notice are continued when the composer shows its empty placeholder. Orca's wait command also exits with an error when the terminal is not idle; that is now read as a held attempt instead of a failure.

## 0.3.2 - 2026-10-10

### Fixed

- Orca terminals with an empty Codex composer are continued. The app decoded Orca CLI output with the Windows ANSI code page, so the composer prompt character arrived garbled and every attempt was held as `composer-missing`. Orca output is now read as UTF-8.
- A task whose start is rejected by the fresh quota check waits five minutes before the next attempt. It was retried on every one-minute tick, which filled the diagnostic log and rotated away older entries.

## 0.3.1 - 2026-10-08

### Fixed

- Orca terminals are recognised when the scanner reports the Orca runtime-home mirror of a default-home rollout. Orca hard-links those transcripts, so ownership now compares file identity instead of requiring the same path. Previously these threads fell through to `codex resume`, found the writer lock held by the Orca pane and never continued.
- The continuation diagnostic log records which route handled each attempt (Orca, shared daemon, new terminal) and why it was held, such as a busy pane, a changed terminal or a composer that was not empty. It records no terminal text.

## 0.3.0 - 2026-10-05

### Added

- Paused Codex threads on the Connections page, with reset time, project and permission summary. Each thread can be opened in Codex, continued manually, armed for automatic continuation or dismissed. Private titles are hidden until the user enables them.
- Automatic continuation of pending tasks when Codex confirms quota recovery, including tasks discovered after their reset and tasks restored after restart or sleep. Individual tasks can be excluded; a later quota failure can continue again while automation remains enabled. Authorizations, exclusions, announcements and execution reservations survive restarts.
- Continuation in the original local Orca Codex terminal, using its runtime home and exact session-to-pane metadata. Busy panes, user drafts, changed terminal incarnations and unconfirmed submissions are held without a duplicate prompt.
- Continuation in an open Codex CLI through WebSocket over the shared daemon's local control socket. Threads not loaded in the shared daemon get a visible `codex resume --no-daemon` terminal. Threads held elsewhere wait and retry. Automatic starts are spaced two minutes apart and quota is checked before each one.

### Fixed

- Release notes extraction works in Windows PowerShell 5.1 without an explicit changelog path. The repository-relative default is resolved after parameter binding.
- Orca sessions are scanned in their own `CODEX_HOME`; validation, daemon sockets, writer locks and new CLI processes use the detected thread's home. A current Orca history replaces stale copies in the default Codex home, including copies whose latest quota failure has already been resolved.
- Pending tasks no longer remain disarmed with no recorded reset after quota has recovered. Enabling automatic continuation includes existing pending tasks, and their switches remain usable without a known reset. The former thirty-minute startup deadline, two-hour retry expiry and fixed three-task cap no longer leave authorized work stranded.
- Explicit per-task exclusions are persisted separately from automatic state changes. Legacy unarmed entries with a known reset preserve their exclusion; windowless entries disarmed by the old recovery rule can be recovered. Ambiguous submissions still cannot be retried automatically.
- The control socket now performs the required HTTP Upgrade and exchanges WebSocket frames. The CLI byte proxy does not convert JSONL into WebSocket; sending JSONL through it left initialization waiting indefinitely. Connection setup has a separate five-second deadline so an unavailable daemon leaves time for the terminal fallback.
- An unsupported or unreadable thread no longer aborts the scan of every other thread. Partial scans preserve pending authorizations and show how many threads could not be checked.
- Continuation requires the backend's explicit `ordinaryUsageAllowed` permission, followed by another quota check on the selected execution route. A denied or unavailable permission waits without consuming an execution attempt.
- A second AI Vitals process using the same data directory cannot start. New turns that immediately fail or are interrupted are reported as failures rather than successful continuations.
- Starting during an existing five-hour block still binds its window, even if the failure occurred more than thirty minutes earlier. Automatic scanning stays at three-minute intervals while enabled, independently of quota freshness.
- Loaded Codex threads in `systemError` can continue after their last turn is verified as the same usage-limit failure. The Connections page shows the last successful scan; a bounded `codex-resume.jsonl` diagnostic log records scans, decisions, quota rejection and attempt outcomes without conversation content.
- Expired, missing or partially refreshed quota windows cannot authorize continuation. AI Vitals requires the reset plus sixty seconds, a complete fresh quota reading and a reread of the exact failed turn immediately before execution.
- All recent thread pages are scanned. A weekly quota is not assigned to an unrelated older five-hour failure. Fresh available quota and backend authorization can recover pending tasks even when the original reset was not observed.
- Waking or restarting preserves pending authorization. Daemon timeouts cannot escape to the WPF dispatcher or trigger a second launch after an ambiguous send.
- A new terminal is reported as continuing only after a new turn is observed. Lost replies and interrupted startup checks are shown as unconfirmed and are never retried automatically.

### Security

- New CLI launches reproduce the recorded model, effort, approvals, working directory and supported sandbox settings, including workspace writable roots, network access and temporary-directory exclusions. Restricted read policies, custom permission profiles, granular approvals and unknown constraints that cannot be represented faithfully are refused; those threads can be continued in their original app.
- npm and pnpm shims are resolved to Node directly. Resume arguments do not pass through `cmd.exe`.
- Resume state stores only identifiers, timestamps, quota sources and decisions. No conversation messages, private titles, paths or credentials are persisted. Reading the rollout tail temporarily exposes surrounding records in memory; only the latest supported turn context is parsed and retained. The v4 global switch migrates to off rather than authorizing new executions under changed rules.

## 0.2.0 - 2026-09-05

### Added

- An activity traffic light, a second always-on-top widget that shows what your agents are doing right now. Green is a turn that ended, yellow a turn being processed, red at least one tool running, and grey no reliable signal. It starts grey after every restart and returns to grey when a session goes quiet, because a stale reading must never pass for an idle agent. It keeps its own position, lock and click-through settings, and `Ctrl+Shift+U` recovers it alongside the quota widget.
- The traffic light shows one light per agent session, so several agents at once stay legible. It holds at most two rows by two columns at the width the vertical quota widget already occupies: one session is a single narrow light, three place the odd one centred on the second row, and past four the widget pages through them every five seconds instead of growing, pausing while the pointer rests on it. Lights keep their place when their state changes, and a session that ends without saying so disappears once it outlives every freshness window.
- Each light times the turn it is running, under the lamps. The duration is measured from the prompt AI Vitals saw, so a turn already under way when the application starts reads as a lower bound with a leading `~` rather than passing for an exact time, and a session that goes quiet stops counting. A count beside a light appears from two tools upward, where it reports work happening in parallel that the colour alone cannot.
- Sessions can be told apart by their folder. **Show session folder** is off by default; enabling it labels each light with the last directory name of its session, never the path. A label too wide for its light slides between its two ends so the whole name can be read, and trims to an ellipsis instead when Windows animations are off or high contrast is on.
- Claude Code and Codex feed the traffic light through opt-in lifecycle hooks, enabled independently and only after explicit confirmation. Codex additionally requires the new hooks to be reviewed in its `/hooks` screen. Installation is additive and reversible: hooks written by anything else are left untouched, and uninstalling AI Vitals removes only its own.
- The tray menu splits its widget controls into one tab per widget. The traffic-light tab carries show, lock, click-through and recover, a shortcut to its settings, and a read-only row with the current state and session count. It appears only once a provider integration is enabled, so an installation without one keeps the menu it had.
- The Widget settings tab previews the traffic light beside the quota widget, using a fixed sample scene that never subscribes to live activity.
- A waiting update is announced where the application is actually visible: the tray icon carries a dot, a system notification is raised once per version, the left-click quick view carries the same install entry as the right-click menu, and the dashboard's About tab shows a dot in its navigation entry.

### Fixed

- Codex hooks run instead of failing on Windows. Codex executes the Windows command through PowerShell, where a quoted executable path is a string expression and the arguments after it are a parse error, so every hook exited 1 and the traffic light never lit. The Windows command now begins with the call operator.
- A hook entry that no longer matches what AI Vitals wants is rewritten rather than left in place. Entries were recognised by their full path and compared by their command alone, so one written by an earlier installation, a moved installation or an isolated run survived every uninstall, and one whose other fields had drifted was never repaired. Codex could end up holding two hooks for the same event, asking to trust each separately, and leaving the pair half enabled.
- The pending-update banner in the tray menu follows the interface language. Its text was formatted once, when the update arrived, and kept the language of that moment for the rest of the session. The same applies to the version and update copy in the About tab, which is now rebuilt when the language is applied.
- Claude Code no longer turns transient OAuth metadata into permanent quota columns. For example, Anthropic briefly returned an undocumented `nimbus_quill` object with `0%` utilization and no reset window; older builds stored it as an unknown `Q` quota and restored it after every restart. Unknown windowless OAuth fields now remain historical diagnostics instead of occupying the dashboard or widget, and new readings are accepted only for the published five-hour and seven-day quota families.

### Security

- Activity never leaves the machine and never reaches storage. The local hook helper reads only a session identifier, a tool identifier and the event type, pseudonymises both identifiers with HMAC before they cross a named pipe restricted to the current user, and discards prompts, responses, transcripts, paths, tool input and tool output. Traffic-light state lives in memory alone: it is never written to SQLite, history or exports, and it is gone when the application closes. The optional session folder is the only agent-supplied text that is ever displayed, is reduced to a single directory name, and is rejected at the pipe if it carries a path separator or a control character.

## 0.1.1 - 2026-08-08

### Fixed

- The Claude Code headline no longer shows the weekly percentage where the five-hour one belongs. Anthropic omits the reset instant while a window carries no usage yet, and a band with no reset used to lose its period, sort last, and hand the immediate slot to the weekly quota until the next request republished a reset. Window names this application understands now carry their own duration, so a five-hour window stays labelled and ordered as one from the moment it opens.
- An expired Claude session is reported instead of leaving the last percentage on screen as though it were current. The stored expiry is checked before polling, a rejected request is read as a session to renew rather than as a network failure, and the account is polled again as soon as Claude Code rewrites its credentials, so the reading returns when you come back instead of at some later poll.
- Missing Claude Code credentials are reported. The account poller used to skip in silence, leaving an absent account quota with nothing to explain it.
- One reading is stored once. Anthropic publishes the same reset instant as either the last second of a minute or the first of the next, which gave a single reading two identities and two rows in the history.

### Added

- Each provider card in the dashboard, and each widget tooltip, says why an adapter is in the state it reports: waiting for Claude Code activity, session expired, credentials missing, or account unreachable. The reasons follow the interface language.

## 0.1.0 - 2026-08-06

### Added

- Local-first Windows tray application for monitoring Codex and Claude Code usage.
- Live Codex integration through the local app server and Claude Code integration through OAuth usage data.
- Optional, reversible Claude Code `statusLine` bridge for session telemetry, whose installation backup of `settings.json` is removed once the uninstall round trip is verified.
- Guided first-run onboarding built on the dashboard chrome, with an English/Spanish toggle and English as the default for new installations.
- Always-on-top widget with activity-ring, horizontal-bar, and vertical-bar layouts.
- Quick-status popup, right-click tray controls, full dashboard, and configurable widget behavior.
- SQLite usage history with provider and date filters, analytics, and CSV or JSON export. Session duration is recorded once per whole minute to keep the history compact.
- Resilient Claude Code telemetry: the account-usage poller survives network timeouts, the status line listener survives named-pipe failures and accepts several concurrent sessions, and bridge and account health are reported independently so an idle status line never masks live account quotas.
- Status line payloads read as UTF-8, with the user's previous rendering preserved when a payload exceeds the bridge size limit.
- Quota meters that follow the reported percentage instead of collapsing to zero on a stale reading; staleness is shown by dimming the widget band and by the freshness text.
- Distinct labelling for the account-wide `seven_day_oauth_apps` quota, so it is not shown as a second unnamed weekly window.
- English and Spanish interfaces with light, dark, system, and high-contrast support.
- Widget locking, click-through mode, multi-monitor placement, and `Ctrl+Shift+U` recovery.
- Automated unit, integration, adapter-contract, accessibility, and Windows quality-matrix checks.
- Professional English documentation, real application screenshots, and privacy-safe promotional artwork.
- Windows installer published on GitHub Releases for x64 and ARM64. It installs for the current user, so no administrator prompt appears, and each architecture updates only from packages built for it.
- Consented application updates. AI Vitals checks the published releases, downloads a new version in the background, and installs it only when asked; automatic checking can be switched off, and pre-releases are never offered to stable installations.
- An About section showing the installed version and update channel, with a manual check, the automatic-check preference, and an opt-in "start with Windows" that is disabled by default.
- Uninstalling restores the Claude Code `statusLine` to what it was, removes the startup entry, and keeps local usage history and settings.

### Changed

- The Claude Code status line helper now runs from a fixed location outside the versioned application directory, so the path stored in Claude Code's settings survives updates. An existing installation is moved there automatically on the first start.

### Security

- Kept usage data, settings, and history on the local machine without application telemetry.
- Published a SHA256 checksum for every release asset. Releases are not code signed yet, so Windows SmartScreen warns on first run until a certificate is in place.
- Excluded prompts, responses, transcripts, project paths, provider credentials, and raw session identifiers from storage.
- Added local HMAC pseudonymization for Claude Code session identifiers and allowlisted payload extraction.
