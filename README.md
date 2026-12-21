<div align="center">

<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./docs/branding/ai-vitals-horizontal-on-dark.svg" />
    <img src="./docs/branding/ai-vitals-horizontal-color.svg" alt="AI Vitals" width="340" height="120" />
  </picture>
</h1>

**A private, local-first Windows companion for monitoring AI coding assistant usage.**

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?style=flat-square&logo=windows11&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Language](https://img.shields.io/badge/C%23-WPF-239120?style=flat-square&logo=csharp&logoColor=white)
![Privacy](https://img.shields.io/badge/privacy-local--first-31D6C6?style=flat-square)
![Built with Codex and Claude Code](https://img.shields.io/badge/built%20with-Codex%20%C2%B7%20GPT--5.6--Sol%20%26%20Claude%20Code%20%C2%B7%20Opus%205-000000?style=flat-square&logo=openai&logoColor=white)

[Overview](#overview) · [Screenshots](#screenshots) · [Features](#features) · [Getting started](#getting-started) · [Privacy](#privacy) · [Documentation](#documentation)

</div>

## Overview

AI Vitals keeps Codex, Claude Code, Antigravity, and Gemini usage within sight without interrupting your workflow. It runs as a lightweight Windows tray application and presents real provider data through an always-on-top widget, a quick-status popup, and a full dashboard.

The application has no account system, cloud backend, or telemetry. Usage observations, preferences, and history remain on the local machine.

> [!NOTE]
> AI Vitals displays only metrics published by each provider. Missing, expired, or stale data is labelled honestly and is never converted into a synthetic zero.

## Screenshots

AI Vitals has two widgets: a quota widget with five layouts, and an optional activity traffic light. Every image in this section shows the real 0.5.0 interface filled with sample data, so no account, project name or desktop content appears. For each quota layout, the right image places the widget over an AI-generated illustration of a code editor to show how much space it takes.

### Activity rings

<table>
  <tr>
    <td width="36%" align="center">
      <img src="./docs/images/widget-rings.png" alt="Activity-ring widget with Codex, Claude, Antigravity and Gemini" width="274" /><br />
      <sub>Widget</sub>
    </td>
    <td width="64%" align="center">
      <img src="./docs/images/widget-rings-cartoon.png" alt="The same widget over an illustrated code editor" /><br />
      <sub>Over an illustrated desktop, at the same scale</sub>
    </td>
  </tr>
</table>

### Horizontal bars

<table>
  <tr>
    <td width="36%" align="center">
      <img src="./docs/images/widget-horizontal.png" alt="Horizontal-bar widget with reset countdowns for Codex, Claude, Antigravity and Gemini" width="390" /><br />
      <sub>Widget</sub>
    </td>
    <td width="64%" align="center">
      <img src="./docs/images/widget-horizontal-cartoon.png" alt="The same widget over an illustrated code editor" /><br />
      <sub>Over an illustrated desktop, at the same scale</sub>
    </td>
  </tr>
</table>

### Vertical bars

<table>
  <tr>
    <td width="36%" align="center">
      <img src="./docs/images/widget-vertical.png" alt="Vertical-bar widget with Codex, Claude, Antigravity and Gemini" width="300" /><br />
      <sub>Widget</sub>
    </td>
    <td width="64%" align="center">
      <img src="./docs/images/widget-vertical-cartoon.png" alt="The same widget over an illustrated code editor" /><br />
      <sub>Over an illustrated desktop, at the same scale</sub>
    </td>
  </tr>
</table>

### Compact horizontal strip

A single row, 46 px high. Its width grows with the number of pinned providers.

<table>
  <tr>
    <td width="36%" align="center">
      <img src="./docs/images/widget-compact-horizontal.png" alt="Compact horizontal strip with Codex and Claude on a single row" width="390" /><br />
      <sub>Widget</sub>
    </td>
    <td width="64%" align="center">
      <img src="./docs/images/widget-compact-horizontal-cartoon.png" alt="The same widget over an illustrated code editor" /><br />
      <sub>Over an illustrated desktop, at the same scale</sub>
    </td>
  </tr>
</table>

### Compact vertical strip

A ribbon 106 px wide or less that sits against a screen edge.

<table>
  <tr>
    <td width="36%" align="center">
      <img src="./docs/images/widget-compact-vertical.png" alt="Compact vertical strip with Codex and Claude gauges" width="106" /><br />
      <sub>Widget</sub>
    </td>
    <td width="64%" align="center">
      <img src="./docs/images/widget-compact-vertical-cartoon.png" alt="The same widget over an illustrated code editor" /><br />
      <sub>Over an illustrated desktop, at the same scale</sub>
    </td>
  </tr>
</table>

### Activity traffic light

The second widget answers a different question: not how much quota is left, but what the agents are doing right now. Green is a turn that ended, yellow a turn being processed, red at least one tool running, and grey no reliable signal. It shows one light per agent session and never grows past two rows by two columns.

<table>
  <tr>
    <td width="24%" align="center">
      <img src="./docs/images/widget-activity-single.png" alt="AI Vitals traffic light with a single session" width="108" /><br />
      <sub>One session</sub>
    </td>
    <td width="38%" align="center">
      <img src="./docs/images/widget-activity-grid.png" alt="AI Vitals traffic light with three sessions, the odd one centred on the second row" width="178" /><br />
      <sub>Three sessions: the odd one centres</sub>
    </td>
    <td width="38%" align="center">
      <img src="./docs/images/widget-activity-carousel.png" alt="AI Vitals traffic light with four sessions and page dots for the rest" width="178" /><br />
      <sub>Five or more: pages every five seconds</sub>
    </td>
  </tr>
</table>

Each light carries the folder of its session when session labels are enabled, the duration of the turn it is running, and a count of tools working in parallel once there is more than one. The folder names above are invented.

### Full dashboard

![AI Vitals dashboard showing Codex, Claude Code, Antigravity and Gemini quota cards](./docs/images/dashboard.png)

### Tray interactions

<table>
  <tr>
    <td width="40%" align="center">
      <img src="./docs/images/tray-quick-status.png" alt="AI Vitals quick status opened with a left click on the tray icon" width="440" /><br />
      <sub>Left click: live quota status and widget shortcuts</sub>
    </td>
    <td width="30%" align="center">
      <img src="./docs/images/tray-menu.png" alt="AI Vitals context menu showing the quota widget tab" width="344" /><br />
      <sub>Right click: quota widget tab</sub>
    </td>
    <td width="30%" align="center">
      <img src="./docs/images/tray-menu-activity.png" alt="AI Vitals context menu showing the traffic light tab with its live state" width="344" /><br />
      <sub>Traffic light tab, with its live state</sub>
    </td>
  </tr>
</table>

The right-click menu carries one tab per widget. The traffic-light tab appears only once a provider integration is enabled, so an installation that uses the quota widget alone keeps the single-tab menu it always had.

## Features

- **Live provider monitoring** for Codex, Claude Code, Antigravity, and Gemini through local integrations.
- **Five quota widget layouts**: activity rings, horizontal bars, vertical bars, and two compact strips. The horizontal, vertical and compact layouts show the time left until each reset.
- **Edge auto-hide** for both widgets, off by default. A hidden widget leaves a 10 px strip at the screen edge and slides out when the pointer reaches it.
- **Optional activity traffic light** for Claude Code and Codex, implemented natively in C# as a second independent widget: one light per agent session, the running turn timed under each, and a carousel past four sessions.
- **Tray-first workflow** with quick status, dashboard access, and widget controls.
- **Usage history** with provider and date filters and a five-hour, daily, or weekly quota selector for charts and statistics, backed by SQLite.
- **CSV and JSON export** for the exact data currently in view.
- **Automatic freshness handling** for active, delayed, stale, and expired observations.
- **English and Spanish UI**, light/dark/system themes, and Windows high-contrast support.
- **Multi-monitor recovery** with `Ctrl+Shift+U` when a widget is off-screen, hidden at an edge, or click-through is enabled.
- **Local-first privacy** with no prompts, responses, transcripts, project paths, or raw session identifiers stored.

## How it works

| Layer | Responsibility |
| --- | --- |
| Provider adapters | Read structured usage data from Codex, Claude Code, Antigravity, and Gemini. |
| Application core | Normalizes quota observations and reduces ephemeral agent activity without mixing the two paths. |
| Local storage | Stores detailed observations in SQLite and preferences in JSON. |
| Windows UI | Presents the tray menu, quick popup, dashboard, quota widget, and activity traffic light. |

Codex reads quotas from the local `codex app-server` and falls back to the ChatGPT backend usage endpoint using `~/.codex/auth.json` when the CLI is absent or unreachable. Claude Code quotas come from the Anthropic OAuth usage endpoint, called with the credentials Claude Code keeps on this machine. The adapter waits for the time given in `Retry-After` and stops using a rejected token for one hour. The optional reversible `statusLine` bridge provides session telemetry. Antigravity queries the local `agy` CLI after a non-interactive credential preflight check. Gemini reads local OAuth credentials from Gemini CLI or OpenCode and queries Google Code Assist model quotas. The deterministic fake adapter is retained for automated tests.

## Install

Download the installer for your architecture from the [latest release](https://github.com/AlexAdiaconitei/ai-vitals/releases/latest):

| Architecture | Installer |
| --- | --- |
| Windows x64 | `AIVitalsApp-win-x64-Setup.exe` |
| Windows on ARM (ARM64) | `AIVitalsApp-win-arm64-Setup.exe` |

The installer is self-contained, so no .NET runtime is required, and it installs for the current user under `%LOCALAPPDATA%\AIVitalsApp` without an administrator prompt.

Releases are not code signed yet, so Windows SmartScreen shows a warning on first run. Choose **More info**, then **Run anyway**. Every release publishes a `SHA256SUMS.txt` asset and a checksum table in its notes; verify the download before running it:

```powershell
Get-FileHash .\AIVitalsApp-win-x64-Setup.exe -Algorithm SHA256
```

### Updates

AI Vitals checks the published releases when it starts and once a day afterwards, downloads a new version in the background, and installs nothing until you choose **Install and restart** from the About section or the tray menu. Automatic checking can be turned off in **About**, where a manual check is always available. Pre-releases are never offered to stable installations.

Versions through 0.4.0 can report `403 (rate limit exceeded)` when the shared IP quota for GitHub's anonymous API is exhausted. Wait for the quota to reset, or run the latest installer for your architecture over the existing installation to update immediately. There is no need to uninstall; local history and settings are preserved. Starting with 0.4.1, the updater reads the public release files directly, removing that API dependency.

### Uninstall

Uninstall AI Vitals from **Settings → Apps → Installed apps**. Uninstalling restores the Claude Code `statusLine`, removes activity hooks installed by AI Vitals from Claude Code and Codex, and removes the startup entry. Local usage history and settings are kept in `%LOCALAPPDATA%\AIVitals`; delete that folder to remove them, or use **Privacy → Delete all data** before uninstalling.

## Getting started

### Requirements

- Windows 10 22H2 or Windows 11
- [.NET SDK 9](https://dotnet.microsoft.com/download/dotnet/9.0) to build from source
- Codex, Claude Code, Antigravity (`agy`), or Gemini CLI installed and signed in locally for live provider data

### Run from source

```powershell
dotnet restore AIVitals.sln
dotnet run --project src/AIVitals.App/AIVitals.App.csproj
```

AI Vitals starts in the notification area. Left-click the tray icon for quick status, or open the context menu for the dashboard and widget controls. Choosing **Exit** stops the adapters and closes the resident process.

### Quota widget controls

Use the tray menu to show or hide the quota widget, change its layout, lock its position, or turn on edge auto-hide or click-through. The Widget section of the dashboard chooses which providers appear and in what order. Drag any free area to move it; the widget snaps to the current monitor's work area and restores its last position at startup.

With edge auto-hide on, the widget docks to the nearest monitor edge and slides away, leaving a strip 10 px wide, or 5 px for the compact vertical layout. Move the pointer onto the strip to bring it back. It hides again 250 ms after the pointer leaves. Auto-hide and click-through cannot be on together, because a click-through widget never sees the pointer. The traffic light has the same option with its own switch.

Press `Ctrl+Shift+U` to recover both widgets. This makes them visible, disables click-through and edge auto-hide, unlocks them, and moves them to the monitor containing the pointer.

### Activity traffic light

The Widget section of the dashboard also enables the traffic light. Claude Code and Codex are switched on independently and only after explicit confirmation, and Codex needs one additional review in its `/hooks` screen before a newly installed hook can run. The light starts grey after every application restart, turns yellow while the agent is processing, red while one or more tools are running, and green only after a fresh stop or session-start event. It never turns green on a signal it no longer trusts: a session that goes quiet returns to grey.

Connections also lists Codex threads whose last turn failed at a usage limit. Enable automatic continuation for pending tasks, arm a task separately, or use **Continue in CLI** manually. The global option includes tasks already blocked and can recover them after restart, sleep or an unobserved reset. Individual switches exclude tasks, and exclusions and execution reservations survive restarts. A new quota failure can continue again while automation remains enabled; an unconfirmed send cannot. AI Vitals checks quota before every execution, spaces starts two minutes apart and continues in the original local Orca Codex panel when its session mapping and idle input are verified, through the shared CLI daemon, or in a new terminal when the thread is free. Orca runtime histories replace stale copies in the default Codex home. Threads held by ChatGPT Desktop wait until it is fully closed. Unsupported permission constraints require using the original app. Private titles are hidden until explicitly enabled.

While automatic continuation is enabled, AI Vitals checks every three minutes. Starting during an existing five-hour block can still associate that failure with its current window. The card shows the last successful check and any threads that could not be read; one unsupported history does not hide other failures. Continuation requires a fresh quota reading and explicit backend authorization. The shared daemon connection uses WebSocket over its local control socket, while private metadata readers use JSONL over stdio. Only one AI Vitals instance can own a data directory. A bounded `codex-resume.jsonl` file in the app data directory records scan failures and continuation decisions without prompts, titles or project paths. See the [Codex architecture verification](docs/codex-resume-architecture-audit.md) for tested behavior and remaining release checks.

There is one light per agent session. The widget holds at most two rows by two columns. One session is a single narrow light, two sit side by side, three place the odd one centred on the second row, and past four the widget pages through them every five seconds, pausing while the pointer rests on it.

Under each light is the duration of the turn it is running, counted from the prompt AI Vitals saw. A turn already under way when the application starts is shown as a lower bound with a leading `~`, because its real beginning cannot be recovered, and a session that goes quiet stops counting instead of implying the agent is still working. A number beside a light counts tools running in parallel, and appears only from two upward, where the colour alone cannot tell you.

**Show session folder** is off by default. Enabling it labels each light with the last directory name of its session, so concurrent sessions can be told apart. A name too wide for its light slides between its two ends and trims to an ellipsis instead when Windows animations are off or high contrast is on; the full name is always in the tooltip.

Once either integration is enabled, the tray menu carries one tab per widget. The traffic-light tab has the same show, lock, auto-hide, click-through and recover actions, a shortcut to its settings, and a read-only row with the current state and session count. Without an enabled integration the tab strip is not shown at all. The Widget settings tab previews the traffic light next to the quota widget.

## Privacy

AI Vitals is designed around data minimization:

- no application account, backend, or analytics;
- no prompts, responses, conversation content, transcript files, or project paths;
- no provider credentials copied into application storage or modified on disk; external credential files are read-only, and refreshed Gemini OAuth access tokens stay in memory only;
- Claude Code session identifiers are pseudonymized locally with HMAC;
- raw provider responses, CLI output, and Google Code Assist project IDs are discarded after allowlisted quota fields are extracted;
- activity-hook input is bounded and filtered in the native helper process; only HMAC session/tool identifiers, provider, event type, and timestamp cross the current-user named pipe;
- session labels are opt-in and reduced to a leaf directory name. With **Show session folder** enabled, the helper adds the last folder of the session's working directory, never the parent path, the drive, or any control character. The label is rejected at the pipe boundary if it carries a path separator or exceeds 32 characters, it is displayed on the traffic light only, and it is never written to SQLite, history, or exports;
- activity state is memory-only: it is never inserted into SQLite, history, analytics, or exports, and stale signals become gray rather than green;
- activity hooks are opt-in, additive, reversible, and use no network connection;
- exports happen only when explicitly requested.

Local data is stored under `%LOCALAPPDATA%\AIVitals`. Development and verification overrides use `AI_VITALS_DATA_DIRECTORY`.

## Development and verification

Start the application locally from source:

```powershell
dotnet run --project src/AIVitals.App/AIVitals.App.csproj
```

To run against an isolated data directory without modifying local Claude Code settings:

```powershell
$env:AI_VITALS_DATA_DIRECTORY = Join-Path $env:TEMP 'AIVitals.Dev'
$env:AI_VITALS_SKIP_CLAUDE_INSTALLER = '1'
dotnet run --project src/AIVitals.App/AIVitals.App.csproj
```

Run the full automated test suite:

```powershell
dotnet test AIVitals.sln
```

Run one real Windows quality-matrix cell after publishing for the native architecture:

```powershell
.\scripts\verify-windows-quality-matrix.ps1 `
  -ExecutablePath .\artifacts\win-x64\AIVitals.App.exe `
  -ExpectedOs Windows11 `
  -ExpectedArchitecture X64 `
  -ExpectedScale 100
```

Each matrix run covers the six language/theme combinations, checks localized accessible names through UI Automation, and writes PNG screenshots plus JSON evidence to `artifacts/quality-matrix`.

Build an installer locally, exactly as the release workflow does:

```powershell
dotnet tool install -g vpk --version 1.2.0
.\scripts\extract-changelog-notes.ps1 -Version 0.1.0 -OutputPath artifacts\release-notes.md
.\scripts\pack-release.ps1 -Version 0.1.0 -Runtime win-x64 -ReleaseNotesPath artifacts\release-notes.md
```

Publishing is driven by tags: pushing `v0.1.0` runs [.github/workflows/release.yml](.github/workflows/release.yml), which refuses to build unless `CHANGELOG.md` has a section for that version, builds both architectures, and publishes them as one GitHub release. A tag with a hyphen, such as `v0.1.1-beta.1`, is published as a pre-release and reuses the notes written for `0.1.1`. See [docs/release-checklist.md](docs/release-checklist.md) for the manual verification each stable release needs.

## Project status

The domain model, local persistence, live Codex, Claude Code, Antigravity and Gemini adapters, both widgets, quick popup, dashboard, history, export, localization, themes, accessibility support, and the installer and update channel are implemented. The remaining release gates are the full Windows 10/11, x64/ARM64, and 100/150/200% DPI matrix documented in [docs/quality-matrix.md](docs/quality-matrix.md), and the clean-machine checks in [docs/release-checklist.md](docs/release-checklist.md).

## AI-assisted development

The AI Vitals codebase was created with AI assistance through **Codex, powered by GPT-5.6-Sol** and **Claude Code, powered by Opus 5**. Product direction, architecture, implementation, tests, documentation, and visual refinement were developed through an iterative, human-directed workflow.

## Documentation

- [Changelog](CHANGELOG.md)
- [Design system](DESIGN.md)
- [Logo assets and branding](docs/branding/README.md)
- [Provider adapter guide](docs/future-adapters.md)
- [Codex continuation architecture verification](docs/codex-resume-architecture-audit.md)
- [Windows quality matrix](docs/quality-matrix.md)
- [Release checklist](docs/release-checklist.md)
- [Claude Code `statusLine` research](docs/research/claude-code-statusline.md)
- [Domain language](plan/CONTEXT.md)
- [Validated product plan](plan/round-03-plan-final-validado.html)
- [Distribution plan](plan/round-04-distribucion-github-releases.html)

## About Me

**AlexAdiaconitei**. Software engineer specialized in backend development with Java and Spring Boot, comfortable working with JavaScript and Python. I enjoy building personal projects to keep learning, with a growing interest in infrastructure.

- GitHub: [@AlexAdiaconitei](https://github.com/AlexAdiaconitei)
- LinkedIn: [Alex Adiaconitei](https://www.linkedin.com/in/alexadiaconitei/)
