# G01 — fog and cover readability; acceptance remains partial

Source `b034f24` (plus `77899fc`), Windows x64 Mono non-development measurement build `build-292f6a7e61`: 11.48 s, 289.54 MB, zero errors, one existing optional pipeline warning. Built-in/Linear/D3D12, Unity 6000.6.0f1, Small seed1001, High/MSAA4/VSync0/cap200, 1920×1080, UI scale1/TR. Original owner package/material edits remain outside commits and present in this local build. Frame Timing Stats was enabled only for the measurement build and restored to false; no project settings diff remains.

Fog previously added `density * stepDistance` light while exponentially attenuating the scene. At high optical depth that produces too much scatter. The shader now integrates `1 - exp(-density * stepDistance)`. The native GPU check renders the actual shader with unit incident light: scatter + transmittance remains one at 12/24 steps. A separately compiled old-integration variant fails (RGB1.565, T0 at 12 steps). The first attempted negative check had insufficient optical depth and stale-asset risk; the final check uses deliberately thick fog and a distinct in-memory shader. The mask, ray density, weather effects and visibility rules are unchanged. Unknown-space albedo now blends toward ink blue, preserving the existing visible-space aerial haze; Low-tier flat overlay is retained.

Own covered units remain visible. Unselected silhouettes use alpha0.22; selected silhouettes alpha0.68 and win overlapping stencil pixels. Team hue is retained for P1/P2; garrisoned units are excluded explicitly. Missing-camera frames detach safely. Native Play Mode lifecycle passed: one buffer attached, zero while disabled, one after re-enable, then zero buffers and zero tagged materials after destruction. Editor returned to stopped mode. Fresh ArtReadabilityChecks / VisualBenchmarkChecks / PlayerInformationChecks / CommandHudChecks pass; console has zero errors. Military Value badges remain present.

## Measured windows

Ten-second warm-up followed by ≥60 seconds at the unchanged G00 army camera. Native factory armies move via host validation every five seconds, with no bot/combat. Sampling stops before screenshot encoding, sorting and the optional gallery. Factory units do not prove earned population/economy; 200 units exceed the normal combined population ceiling. Existing Editor and desktop apps stayed open.

| Observation | Frame P50 / P95 / P99, ms | GPU P50 / P95 / P99, ms | Focus at end |
|---|---|---|---|
| G00 42, historical baseline | 35.92 / 45.92 / 54.22 | 35.58 / 44.13 / 46.61 | true |
| G00 200, historical baseline | 87.68 / 105.82 / 123.96 | 87.53 / 106.39 / 124.37 | true |
| G01 final ink 42, 60.02 s / 2437 frames | 24.11 / 28.27 / 31.00 | 23.94 / 28.21 / 30.11 | false |
| G01 final ink 200, 60.05 s / 873 frames | 65.99 / 81.15 / 87.81 | 65.76 / 81.43 / 88.02 | true |

Final main-thread P50/P95: 7.81/14.46ms normal, 25.61/30.91ms stress. Render-thread P50/P95: 3.08/5.23ms normal, 8.01/9.72ms stress. Total Used Memory P50/max: 486.02/488.70MiB normal, 550.58/553.66MiB stress. GC Allocated and Gfx Used Memory remain unavailable (zero samples/-1), never zero allocation or VRAM headroom.

**60 FPS / P95≤20ms acceptance: FAILED in both final windows.** Stress P99 also exceeds33.3ms. These runs do not prove a causal performance gain: background load, focus and laptop conditions are not fully isolated. The normal final run was unfocused at its last sample; the diagnostic records only end focus, not focus throughout. The new palette's standalone cost is not isolated. GPU time remains the largest component; no individual hotspot is established from this table.

Retained earlier raw JSON observations: initial G01 normal P9544.37ms; initial stress P95144.55ms had concurrent Editor checks and is excluded from acceptance. Repeated G00 control P95105.16ms ended unfocused and is not a focus-matched control. Quiet pre-gallery G01 stress P9567.60ms; source77899fc normal/stress P9526.12/67.95ms. None closes the budget. Earlier diagnostic images not published as final evidence are archived locally under `scratch/G01-before-ink/`; the prior mid-zoom home/Obelisk and G00 control PNGs are retained for comparison.

## Native art matrix and findings

`g01_ink42_gallery_*.json/png`: 15 actual 1080p captures, all inspected. Home/army + Obelisk under Clear at three native heights; the actual contested weather zone under Clear/Storm/Heatwave at three heights (8,19.50,31.01m; pitch50). The Python artifact check passed PNG dimensions, unique 15-case coverage, ordered heights, successful captures, actual steady weather and weather-zone membership. This is rendered diagnostic coverage, not a human readability pass.

The seeded Obelisk is outside the contested weather zone (27.5,20.5), so weather effects were checked separately at the runtime zone center (0.5,0.5). No map bounds or placement rules were changed. Gallery starts after the measured window, holds the native weather timer and uses the existing SetWeather/factory APIs. It adds five own units at each extra focus (42→47→52) solely for art inspection; it does not verify legal spawn/path/bridge placement. Factory soldiers near the river can overlap water/bridge edges; those images cannot alone establish a gameplay navigation defect. No preferences are written. Every image has its camera/target/weather/population metadata.

Ink fog separates unknown territory from lit terrain more clearly; the Obelisk's cyan runes and selected Numeric Adept remain identifiable in the mid view. Selection circles/cover silhouettes still dominate dense formations, and close foliage occupies too much screen space. At maximum zoom the Value labels are very small; Storm lowers world/label contrast further. Home minimum-height capture crops the Town Center rather than proving a close building hero view. A native OBELISK_TARGET proactive toast remains English in TR (`ProactiveAlertService.cs:139`; captured in Storm zoom2); the Proof HUD itself is translated. These findings remain open for G02/interface and subsequent art/performance work. Darkening unknown fog does not remove hidden entities; enemy silhouette rendering remains excluded.

Reproduce final coverage:

```text
Builds/G01-Readability/NumerForge.exe -visualbench -bench-gallery -bench-units 42 -bench-seconds 60 -bench-seed 1001 -bench-quality 3 -fps 200 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -popupwindow -bench-output evaluation/visual_performance/g01_ink42_gallery.json
python evaluation/visual_performance/check_gallery.py evaluation/visual_performance/g01_ink42_gallery
```

Remaining acceptance: sustained actual combat/economy and independent review; equal-focus repeated A/B/thermal conditions; actual GC/VRAM measurement; P2/garrison/live fog transitions and target feedback at zoom/weather extremes; Low/Medium fallback and Rain/reduced effects; complete resolution/scale/TR-EN/physical peer matrix; close Town Center view; dense foliage and distant-label readability. Mapped A14 / master fog, information, Value and performance contracts are partial, not closed. No phase or whole-release closure.
