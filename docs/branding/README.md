# AI Vitals logo assets

The approved logo kit from 18 October 2026 refines the original three activity rings. The outer teal ring represents the application, the blue ring Codex and the orange ring Claude. Use the supplied SVG paths and exports rather than redrawing them.

| Surface | Asset |
| --- | --- |
| Executable, taskbar, installer and tray | `src/AIVitals.App/Assets/AppIcon.ico` |
| Standard symbol | `src/AIVitals.App/Assets/AppIcon.svg` |
| PNG preview | `src/AIVitals.App/Assets/AppIcon.png` (256 px) |
| Dark surfaces and small UI marks | `src/AIVitals.App/Assets/Brand/symbol-*.svg` |
| About page | `src/AIVitals.App/Assets/Brand/signature-*.svg` |
| README header | `ai-vitals-horizontal-color.svg` / `ai-vitals-horizontal-on-dark.svg` |
| Landing page | Matching assets and relative-path web manifest on `gh-pages` |

The normal symbol uses a 256-unit canvas, radii 102/71/40, 24-unit rings and 7-unit gaps. The small symbol uses radii 100/62/24 with 30-unit rings; use it below 32 px. The arcs cover 88%, 74% and 60% of a turn, with rounded ends. Ring colours are `#25DCCD`, `#3D8BFF` and `#FF8A4C`. The standard track is `#17293A` at 43% opacity; dark variants use a white track at 10% and slightly thinner arcs. Keep the symbol transparent and preserve its proportions.

The WPF headers render the kit's exact paths, switch variants with the interface theme and retain system colours in high contrast. The tray loads the same ICO as the executable, with the existing update badge added when needed. Provider logos and usage-meter colours remain separate from the application mark.

To import a newer approved kit from its `kit` directory:

```powershell
./scripts/generate-app-icon.ps1 -KitDirectory 'D:/PROGRAMACION/logo-generator/logos/ai-vitals/kit'
```

The import validates every source before replacing anything. All required assets are committed; building or installing the app does not require access to the source kit.

The wordmark and signature use IBM Plex Sans converted to paths, so no font installation is needed. Its [SIL Open Font License](IBM-Plex-OFL.txt) is included here and is shipped with the application under `licenses/IBM-Plex-OFL.txt`.
