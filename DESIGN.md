# AI Vitals Design System

The canonical reference for keeping the dashboard, widgets, quick popup, and tray menu consistent. This document describes the current implementation and the rules future changes should follow.

## 1. Visual direction

AI Vitals is a local observation tool for people who use multiple AI coding assistants. Its primary job is to make quotas and provider health readable at a glance without looking like a generic SaaS dashboard or an overdecorated “AI” interface.

The direction is summarized as:

- **local instrument:** dark, precise, compact, and quiet;
- **functional glass:** transparency in widgets and popovers, never in bars or text;
- **data first:** color distinguishes providers, state, or selection; it does not decorate;
- **one visual signature:** the application's three activity rings;
- **restrained controls:** neutral borders by default and color only for selection, focus, or state.

Do not rely on flashy gradients, glows, multicolor borders, oversized promotional headlines, or cards that look copied from a generic web template.

## 2. Signature: activity rings

The application icon contains three open concentric rings designed for immediate activity reading:

| Ring | Dark-theme color | Visual meaning |
| --- | --- | --- |
| Outer | `#25DCCD` | Application identity |
| Middle | `#3D8BFF` / `CodexBrush` | Codex |
| Inner | `#FF8A4C` | Claude |

Rules:

- start arcs at 12 o'clock and use rounded ends;
- use the approved kit paths: normal radii 102/71/40, width 24 and gap 7 on a 256-unit canvas, with 88/74/60% arcs;
- below 32 px use the small variant (radii 100/62/24, width 30); choose the supplied light/dark variant;
- keep the track translucent: `#17293A` at 43% on light surfaces, white at 10% on dark surfaces;
- do not add letters inside the application icon;
- do not enclose the rings in a colored square;
- for nested quotas, place the longest-duration window outside and the shortest inside;
- when the center already contains the app or provider icon, do not add decorative blue/orange corner bars.

Assets:

- `src/AIVitals.App/Assets/AppIcon.svg`: master vector;
- `src/AIVitals.App/Assets/AppIcon.png`: 256 px preview;
- `src/AIVitals.App/Assets/AppIcon.ico`: Windows, taskbar, and executable icon;
- `src/AIVitals.App/Assets/Brand/`: approved small, dark-background and signature SVGs;
- `scripts/generate-app-icon.ps1 -KitDirectory <kit>`: imports the approved exports, including the multi-resolution ICO (`16, 20, 24, 32, 40, 48, 64, 128, 256`), without redrawing them;
- [Branding guide](docs/branding/README.md): usage, provenance and IBM Plex license.

## 3. Color

### Essential dark palette

| Name | Hex | Use |
| --- | --- | --- |
| Midnight | `#07111F` | Main canvas |
| Deep panel | `#0D1B2B` | Cards and panels |
| Raised surface | `#122238` | Fields, rows, and controls |
| Signal teal | `#31D6C6` | Application, success, and primary action |
| Codex blue | `#3D8BFF` | Codex data and states |
| Claude orange | `#FF9B2F` | Claude data and states |
| Antigravity violet | `#A57BFF` | Antigravity data and states |
| Gemini emerald | `#34D399` | Gemini data and states |

### WPF tokens

Do not use hexadecimal colors directly in XAML except in resource definitions or assets. Components consume `DynamicResource` so theme, language, and high contrast can change at runtime.

| Resource | Dark | Light | Use |
| --- | --- | --- | --- |
| `CanvasBrush` | `#07111F` | `#EEF3F8` | Dashboard background |
| `SidebarBrush` | `#091524` | `#E6EDF5` | Side navigation |
| `TopBarBrush` | `#07101B` | `#F8FAFD` | Header and footer |
| `PanelBrush` | `#0D1B2B` | `#FFFFFF` | Main cards |
| `PanelAltBrush` | `#0A1726` | `#F7FAFD` | Summary cards |
| `SurfaceBrush` | `#122238` | `#E8EFF6` | Rows and controls |
| `ElevatedBrush` | `#172A42` | `#DCE7F1` | Hover and elevation |
| `SelectionBrush` | `#163B55` | `#CCEAE7` | Active selection |
| `WidgetGlassBrush` | `#B80A1726` | `#D9F7FAFD` | Outer glass |
| `WidgetSurfaceBrush` | `#681A2B3D` | `#A6DCE7F1` | Controls on glass |
| `LineBrush` | `#263B53` | `#B9C7D6` | Borders, tracks, dividers |
| `TextBrush` | `#F5F8FC` | `#132033` | Primary text |
| `MutedTextBrush` | `#B7C4D3` | `#526277` | Secondary text |
| `SignalBrush` | `#31D6C6` | `#087F78` | App identity, success, CTA |
| `CodexBrush` | `#3D8BFF` | `#1769D2` | Codex |
| `WarmBrush` | `#FF9B2F` | `#965300` | Claude and warm selection |
| `ClaudeBrandBrush` | `#D97757` | `#A94F36` | Official Claude SVG |
| `AntigravityBrush` | `#A57BFF` | `#6B3FD9` | Antigravity data and SVG |
| `GeminiBrush` | `#34D399` | `#0F825A` | Gemini data and SVG |
| `DangerBrush` | `#FF9B9B` | `#A33141` | Destructive action |

`WindowsAppearance.Apply` is the source of truth for themes. In high contrast, every token must map to system colors; never preserve a brand color when it reduces legibility.

### Color usage

- A bar always retains its provider color.
- Teal means application identity, automatic connection, visibility, or positive selection.
- Blue may indicate Codex or the selected widget mode.
- Orange may indicate Claude or a selected theme; context must prevent ambiguity.
- Normal borders use `LineBrush`. Do not color every border in a section.
- A value, bar, or status may use color; explanatory text remains on `TextBrush` or `MutedTextBrush`.

## 4. Typography

| Role | Family | Approximate size | Weight |
| --- | --- | --- | --- |
| UI and body | `Segoe UI Variable Text, Segoe UI` | 11–13 px | Regular |
| Page title | Same family | 28 px | SemiBold |
| Card title | Same family | 15–18 px | SemiBold |
| Primary value | `Cascadia Mono, Consolas` | 17–25 px | Bold |
| Technical label | `Cascadia Mono, Consolas` | 9–10 px | Regular/SemiBold |
| Compact widget | Both families by role | 8–10 px | SemiBold/Bold |

Rules:

- Segoe communicates actions and meaning; Cascadia aligns numbers, shortcuts, and short labels.
- Do not uppercase complete sentences. Reserve uppercase for status labels and short eyebrows.
- Avoid body text below 10 px. Use 8–9 px only for `5H`, `W`, and compact-widget numbers with high contrast.
- Values must not compete with the provider name. Use only one dominant figure per block.
- Explicitly center text vertically in badges, pills, and buttons.

## 5. Iconography

### Interface icons

Use `Segoe Fluent Icons` with `Segoe MDL2 Assets` fallback through the `FluentIcon` style. Do not add another library for actions already available in Fluent.

| Action | Glyph |
| --- | --- |
| Dashboard | `E80F` |
| Show widget | `E890` |
| Widget/layout | `E7F4` / `ECA5` |
| Lock | `E72E` |
| Unlock | `E785` |
| Click-through/pin | `E718` |
| Recover/refresh | `E72C` |
| Move to display | `E7C2` |
| Settings | `E713` |
| Exit | `E7E8` |

Icon-only buttons always need a `ToolTip` and `AutomationProperties.Name`. Normal icon size is 13–18 px inside a 34–46 px interactive area.

### Provider SVGs

Provider logos were downloaded from [SVGL](https://svgl.app/) and are bundled locally so runtime behavior does not depend on the network:

| Provider | File | Color |
| --- | --- | --- |
| Claude | `Assets/Providers/claude-ai.svg` | Original `#D97757`, tintable with `ClaudeBrandBrush` |
| Codex dark | `Assets/Providers/codex-dark.svg` | Original white, tintable with `CodexBrush` |
| Codex light | `Assets/Providers/codex-light.svg` | Variant for light surfaces |
| Antigravity | `Assets/Providers/antigravity.svg` | Single-path silhouette extracted from SVGL, tintable with `AntigravityBrush` |
| Gemini | `Assets/Providers/gemini.svg` | Single-path silhouette extracted from SVGL, tintable with `GeminiBrush` |

Render provider assets with `SvgLogo`. It extracts the geometry and supports `Tint`; do not use emoji, scaled PNGs, or approximate brand recreations.

To add a provider:

1. Find the official SVG on SVGL or from the provider's official source.
2. Save it under `src/AIVitals.App/Assets/Providers/`.
3. Preserve `viewBox`, `fill-rule`, and geometry; remove scripts and active metadata.
4. Add a light/dark variant only when tinting does not preserve the brand.
5. Verify at 14, 18, 24, and 40 px.
6. Add a semantic color resource instead of repeating hex values in views.
7. Record the source and license here when they differ from SVGL.

## 6. Surfaces, borders, and elevation

- Dashboard surfaces are opaque and remain stable while scrolling.
- Widgets and tray surfaces use `AllowsTransparency=True`, a transparent outer background, and `WidgetGlassBrush` panels.
- Bars and text remain opaque on glass.
- Card radius: 7–10 px.
- Widget/popover radius: 15–16 px.
- Button radius: 6–8 px.
- Normal border: 1 px with `LineBrush`.
- Widget shadow: blur 17, depth 4, approximate opacity 0.32.
- Tray/popup shadow: blur 22–26, depth 6–7, opacity 0.42–0.48.

Do not stack a shadow, colored border, and selected background unless all three are required to communicate state. Before adding decoration, remove one layer and verify that the component remains understandable.

## 7. Spacing and composition

Preferred scale: `4, 6, 8, 10, 12, 14, 16, 18, 22` px.

- Related-card gap: 10–14 px.
- Card padding: 14–18 px.
- Widget padding: 8–11 px.
- Icon/text gap: 5–10 px.
- Dashboard header: 54 px.
- Sidebar: 202 px.
- Dashboard footer: 28 px.
- Main window: 1440 × 860; minimum 1080 × 700.

The sidebar uses a neutral border and one selected surface. Do not add different colored outline pills for each section.

## 8. Widgets

### Shared rules

- Use a glass background, neutral border, and short shadow.
- Keep the header compact with the app icon and an interaction-state glyph.
- Free, locked, auto-hide, and click-through states never consume space as visible text; expose them as accessible glyphs with tooltips.
- Edge auto-hide docks a floating widget (quota or traffic light) to the nearest horizontal edge of its current monitor work area and clips the sliding surface inside the window bounds so it never leaks onto an adjacent monitor. While collapsed, 10 px of the glass frame plus a 3 px teal (`SignalBrush`) peek handle remain visible and hover-interactive (`5 px` with a `2 × 14 px` handle for the thin compact vertical strip), the drop shadow opacity drops to zero so invisible halo pixels never intercept desktop clicks, hovering slides the widget out over 190 ms with cubic ease-out, and leaving the full window footprint collapses it after a 650 ms close delay so resting the pointer on the margin peek spot never flickers. When Windows disables client-area animations or high contrast is active, the slide snaps immediately with zero motion. Edge auto-hide and click-through are mutually exclusive because `WS_EX_TRANSPARENT` prevents hover detection on the peek strip. `Ctrl+Shift+U` recovery disables both and returns the widget to the active monitor.
- Single-clicking a widget drags it when unlocked and does nothing when locked; it never opens a popup or context menu. Double-clicking opens the dashboard.
- Use short quota labels: `5H`, `W`, `W·S`, `W·O`, or compact `D`/`M`/duration labels for future windows.
- Do not show long labels such as “immediate” or “total” inside the widget.

### Activity traffic light

- The activity traffic light is a second independent always-on-top window, not a quota visual mode.
- It shares the usage widget's frame: 7 px margin, `11,8,11,10` padding, 15 px corner radius, the same drop shadow, and a 19 px header. The header carries the rings icon and the lock, unlock, or click-through glyph, and nothing else: the widget is too narrow to spend a row on its own name, and every light already reports its own state.
- One light per agent session, plus one grey light for an enabled provider that has not reported yet. Each light is a 64 × 104 tile with a 26 px lamp column of three 13 px lamps.
- A light footer carries how long the current turn has run, as `m:ss` and `h:mm:ss` past an hour. It is measured from the `UserPromptSubmit` this application saw, so a turn already running at startup shows nothing rather than a guess, and a stale session stops counting instead of implying the agent is still working. The row is reserved even when empty: a row that appeared with each prompt would resize the window every few seconds.
- The grid never exceeds two rows by two columns, and its width stays inside the range the vertical usage widget occupies:

  | Sessions | Grid | Window |
  | --- | --- | --- |
  | 1 | one light | `108 × 161` |
  | 2 | two columns | `178 × 161` |
  | 3 | two, then one centred | `178 × 271` |
  | 4 | two by two | `178 × 271` |
  | 5 or more | two by two, paged | `178 × 287` |

- Past four sessions the widget pages rather than grows. One page every five seconds, held while the pointer is over the widget, with page dots and an accessible page position. The page turn is a 200 ms cross-fade, and an instant swap when the system asks for no animation or reports high contrast.
- Order lights by the configured provider order, then by first sighting. A light must never change place because its own state changed.
- Red means at least one tool is running, yellow means a turn is processing without a running tool, and green means a fresh idle event. All lamps dimmed plus “No signal” is the restart, missing, invalid, or stale state.
- Aggregate conservatively wherever one color stands for the whole widget, as the tray state row does: red, then yellow, then unknown, then green. Never turn missing or stale input green.
- Keep each lamp static. A state change must not blink, pulse, resize a light, or raise a notification. Three things may change on their own, and none of them reports the traffic-light state: the carousel between pages, an overlong label sliding to reveal its end, and the turn timer counting seconds. One shared 1 Hz clock drives every timer, and it runs only while a turn is live and the widget is on screen.
- Label a light with its session's leaf directory name when the user opted into session labels, otherwise with the provider name, disambiguated by the first four characters of the pseudonymous session key when one provider owns several sessions. The full text is always in the tooltip.
- A label that fits is centred and still. One that does not slides between its two ends at 26 px/s, holding 1.4 s at each end, capped at 30 fps, and only while its light is on screen. Where the system asks for no animation or reports high contrast, the label is trimmed with an ellipsis and never moves.
- Always pair color with the localized text status and an accessible name. Show the tool count only from two upward: red already means one tool is running, so a badge reading `1` repeats the color instead of adding to it.
- It owns its position, visible, locked, click-through, and session-label settings.

### Rings

- One connection: `146 × 178`.
- Two connections: `274 × 178`.
- More than two: `274 × 294`.
- Current maximum diameter: 74 px. Each inner window shrinks by 15 px, with a 29 px minimum.
- Place the longest window outside and the shortest inside.
- Center the provider logo inside the rings.

### Horizontal bars

- Width: 476 px (584 px when any pinned provider renders paired columns).
- Dynamic height: `58 + bandRows × 17 + connections × 4`.
- Fixed 106 px provider-name column followed by fixed-width band columns (`38 px` short label, `*` bar track, `38 px` rounded percentage, `52 px` live reset countdown) so bars and numbers stay strictly aligned across all rows and providers.
- When a single provider exposes a multiple of four quota windows, its bands arrange into two columns (`2 × N/2`) instead of four stacked rows.
- Keep bars close together; do not create a full card for every limit.

### Vertical bars

- Fixed height: 420 px.
- Dynamic compact width; each column is 36 px wide so short label, percentage, and live reset countdown fit beneath a 9 px vertical track.
- When a single provider exposes a multiple of four quota windows, its bands arrange into two columns with stacked vertical bars (`2 × N/2`) instead of four columns side by side.
- Show only the provider icon, never icon plus name.
- Hide the application name in the vertical header to prevent truncation; retain the app icon and state glyph.

### Compact horizontal strip

- Fixed height: 46 px (single glass pill row with 12 px corner radius, no hover tooltips so unhide interactions remain unobstructed).
- Dynamic width measured from pinned providers and formatted countdown text.
- Leading 15 px activity rings icon with a muted localized `Used` / `Usado` label, followed by one inline segment per pinned provider: 14 px provider SVG, one 34 × 5 px short progress bar showing the tightest active quota window, and monospace percentages with reset countdowns (`3% 2h 35m · 97% 11h 45m`, or grouped pools such as `Gemini 67% 5h · 17% sem | Claude/GPT 0% 5h · 0% sem`).
- Trailing interaction-state glyph with accessible name.

### Compact vertical strip

- Thin vertical ribbon (`70–106 px` window width, 12 px corner radius, 5 px edge auto-hide peek notch, right-edge anchored across mode switches unless parked on the left, no hover tooltips).
- Compact centered header with 13 px rings icon and 10 px state glyph.
- Each provider centers its 14 px SVG above optional pool headers (`Gemini`, `Claude/GPT`) and up to two side-by-side mini vertical gauges (`6 × 24 px` vertical bar, window label such as `5H` or `W`, rounded percentage, and reset countdown).

## 9. Tray menu and quick popup

Right-click does not use the native `ContextMenuStrip`. It opens a 344 px wide WPF popover that shares the widget background, shadow, typography, and radii. Its height is `498`, plus `44` while the widget tab strip is shown and `94` while an update is waiting.

- Header: activity rings, AI Vitals name, `LOCAL · TRAY` eyebrow, and dashboard access.
- Keep all widget actions in one block.
- One tab per widget, as a two-segment strip: usage, and the traffic light. The traffic-light tab appears only once a provider integration is enabled in settings, and the strip is hidden entirely while it is not, so a single-widget install keeps its original height.
- Both tabs carry the same six-action row and the same block height below it, so switching tabs never changes the popover height. Usage places its five layout modes there across two rows (`Rings`, `Horizontal`, `Vertical`, then `Compact H`, `Compact V`); the traffic light places a read-only state row with a colored dot, the localized state, and the live session count.
- Quick actions: show, lock, edge auto-hide, click-through, recover, and move for the usage widget; show, lock, edge auto-hide, click-through, recover, and settings for the traffic light, which has no separate move action.
- Modes, tabs, and themes use segmented controls; only the selected choice receives color.
- Separate Settings and Exit in the footer.
- Clicking outside or pressing `Esc` closes the popover.

Left-click opens the quick-status popup immediately, without waiting for the double-click timeout. Double-click opens the dashboard. Tray surfaces are anchored to the notification icon's Shell bounds, captured at activation as a fallback, and constrained to that monitor's work area in screen pixels. The popup can control the widget without forcing the dashboard to open.

## 10. Dashboard

- Use restrained side navigation and make content the dominant surface.
- The summary combines quotas, chart, widget preview, observations, and adapter health.
- The Widget section previews the selected mode with current data.
- The history table shows `Time`, `Provider`, `Capability`, `Value`, and `Context`. Technical quality remains in storage/export and is not a visual column.
- History offers five-hour, daily, and weekly account quota trends. The period selector refreshes the graph and summary statistics together; provider/date filters still govern the observation table and exports. Missing periods stay empty, and model/client-specific weekly quotas never stand in for the account quota.
- Format units for people: `45.7 s`, `3 min 05 s`, `40%`, `1,180 tokens`, `1.6628 USD`; never expose `45678 milliseconds`.
- Context may show the model, `Account`, or a short pseudonymous session identifier. Never show prompts or full paths. The paused Codex card may show a leaf project name; private thread titles require its separate, off-by-default opt-in and are never persisted.
- The header places **Recover widget** next to the shortcut and explains it in a tooltip.
- The sidebar footer links GitHub and Ko-fi; it is not a theme-status panel.

## 11. Language and states

Write from the user's task, not from the implementation.

Preferred copy:

- “OAuth quotas connected automatically.”
- “Recover widget.”
- “Context usage,” “Duration,” and “Account.”
- “Waiting for data” before a reading exists.
- “Last known value” when an observation is stale.

Avoid:

- claiming OAuth quotas depend on Claude's first response;
- manual connect/disconnect controls when detection is automatic;
- “visual mode” without showing all choices together;
- “immediate” and “total” as in-widget window names;
- converting absence, timeout, or error into `0%`;
- internal terms such as bridge, mapper, or statusLine in primary actions. Mention the status line only as a secondary explanation of optional telemetry.

## 12. Accessibility

- Windows high contrast takes priority over theme and brand.
- Every interactive icon needs a tooltip and automation name.
- Keep focus visible; focus may use `WarmBrush` with a 2 px border.
- Never rely on color alone. Pair state with a glyph, text, or spatial selection.
- Restrict 8–9 px figures to the widget; the dashboard uses larger text.
- Scrollbars use a transparent track and rounded 9 px thumb with a 30 px minimum.
- Respect `SystemParameters.ClientAreaAnimation`; do not add motion when Windows disables it.

## 13. Components and sources of truth

| Area | Primary file |
| --- | --- |
| Base tokens | `src/AIVitals.App/App.xaml` |
| Runtime theme and language | `src/AIVitals.App/WindowsAppearance.cs` |
| Dashboard | `src/AIVitals.App/MainWindow.xaml` |
| Widget | `src/AIVitals.App/WidgetWindow.xaml` |
| Widget geometry | `src/AIVitals.App/WidgetGeometry.cs` |
| Edge auto-hide | `src/AIVitals.App/WidgetEdgeAutoHideController.cs` |
| Compact strip text and gauges | `src/AIVitals.Application/CompactQuotaFormatter.cs` |
| Provider names, marks, and brushes | `src/AIVitals.App/ProviderCatalog.cs` |
| Widget projection | `src/AIVitals.App/WidgetViewModel.cs` |
| Activity state and IPC | `src/AIVitals.AgentActivity/` |
| Activity hook helper | `src/AIVitals.AgentActivity.Hook/` |
| Activity traffic light | `src/AIVitals.App/ActivityWidgetView.xaml` |
| Activity widget geometry | `src/AIVitals.Application/ActivityWidgetGeometry.cs` |
| Activity projection and carousel | `src/AIVitals.App/ActivityWidgetViewModel.cs` |
| Sliding labels | `src/AIVitals.App/MarqueeText.cs` |
| Tray menu | `src/AIVitals.App/TrayMenuWindow.xaml` |
| Quick popup | `src/AIVitals.App/QuickPopupWindow.xaml` |
| Bar/ring controls | `UsageMeter`, `UsageRing`, `ActivityRingsIcon` |
| SVG logos | `src/AIVitals.App/SvgLogo.cs` and `Assets/Providers/` |
| ES/EN copy | `src/AIVitals.Application/UiLanguageCatalog.cs` |

## 14. Checklist for future changes

Before accepting a visual change:

- [ ] It uses dynamic resources, not repeated hex values.
- [ ] It works in dark, light, and high-contrast modes.
- [ ] Secondary text and small values remain legible.
- [ ] Every colored border communicates meaning.
- [ ] Actions use Fluent icons and providers use official SVGs.
- [ ] Icon-only controls have tooltips and accessible names.
- [ ] Every published quota window is shown once.
- [ ] Labels are short and units are human-readable.
- [ ] No prompts, paths, private titles, or credentials are exposed.
- [ ] Geometry changes are verified at 100%, 150%, and 200% scaling.
- [ ] Dashboard, popup, tray, all five quota layouts, edge auto-hide, and the activity traffic light at one, three, and five sessions are visually captured.
- [ ] Motion is verified with animations disabled and in high contrast, where the carousel swaps instantly and long labels trim instead of sliding.
- [ ] This document is updated when a design-system rule changes.

The baseline automated check is `scripts/verify-windows-quality-matrix.ps1`. Supplement it with visual inspection of the tray, all five quota geometries, and the activity traffic light at one, three, and five sessions, because they are independent windows outside the dashboard.
