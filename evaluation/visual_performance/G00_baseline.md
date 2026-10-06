# G00 — measured standalone baseline; graphics budget failed

Source `566d1ca`, Windows x64 non-development measurement build `build-f5a40ca8b8` (12.31 s, 289.53 MB, zero errors, one existing optional pipeline warning). Unity 6000.6.0f1 / Built-in / Linear / Direct3D12. Scene `Assets/Scenes/MainScene.unity`, Small seed 1001, fixed camera (24.5, 20.02, −67.5), 10-second warm-up, ≥60-second sample, High / MSAA 4 / VSync off / launch cap 200 / UI scale 1. Native screenshot resolution is 1920×1080. Both rendered previews exited code 0 and report focused, frame timing enabled and screenshot captured.

Hardware: i5-11400H, 12 logical cores, 16,121 MB RAM; RTX 3050 Ti Laptop, reported graphics capacity 3,962 MB (driver total 4,096 MiB). Capacity is not measured usage. The Editor and desktop apps remained open; this is a local target-device baseline, not an isolated lab or clean-machine result. Original owner material/package edits remain outside commits and present in the local build.

| Metric | Normal 42 total units | Stress 200 total units |
|---|---:|---:|
| Observed sample duration | 60.02 s | 60.07 s |
| Unscaled frame samples | 1,637 | 675 |
| Frame interval P50 / P95 / P99 | 35.92 / 45.92 / 54.22 ms | 87.68 / 105.82 / 123.96 ms |
| Main thread P50 / P95 / P99 | 14.08 / 23.45 / 29.08 ms | 27.40 / 36.49 / 44.90 ms |
| Render thread P50 / P95 / P99 | 5.24 / 9.11 / 11.90 ms | 8.82 / 11.77 / 16.57 ms |
| GPU P50 / P95 / P99 | 35.58 / 44.13 / 46.61 ms | 87.53 / 106.39 / 124.37 ms |
| Unity Total Used Memory P50 / max | 481.30 / 528.66 MiB | 552.76 / 556.47 MiB |
| GC Allocated In Frame | Unavailable | Unavailable |
| Gfx Used Memory / total VRAM usage | Unavailable | Unavailable |

**Proposed 1080p High 60-FPS / P95≤20ms / P99≤33.3ms budget: FAILED in both tested workloads.** The GPU is the largest measured frame-time component in these windows. This does not identify the responsible shader/effect by itself. Do not claim zero GC, VRAM headroom or perfect performance from unavailable counters. A late nvidia-smi observer sample was taken after process exit and is excluded from memory acceptance.

Workload: native mixed Spearman/Archer/Cavalry/Numeric/Siege army, all diagnostic soldiers owned by Player1, movement via host validation every five seconds, no bot/combat; two native starting workers included in the totals. Units use the existing factory as NetBench does. They are not earned/queued, population accounting and current Age-I capacity are not validated. The 200-unit stress exceeds the normal combined population ceiling and is not an advertised army size. Units survived the full windows, 42→42 and 200→200. Weather remains native and seed-driven; these captures are not three-weather or steady-weather tests. Screenshot readback/encoding and percentile sorting occur after sampling.

Visual inspection of both native PNGs confirms: foliage heavily occludes the formation; saturated occlusion silhouettes and dense always-visible Value labels dominate the crowded view; pale fog reduces scene contrast; the five-unit summary truncates its type line. The command grid is readable in this one 1080p/scale-1/TR mixed-selection view, which does not prove physical key/peer or full responsive acceptance. G01 owns art/silhouette/fog/feedback; G02 owns responsive hierarchy; G03 owns measured hotspots and audio. These observations do not authorize hidden-state disclosure or removing team/command accessibility cues.

Excluded first attempt: `g00_excluded_hidden42_high.json`, source f329d6c, hidden launch; screen capture failed, GPU/render counters missing and implausibly low frame intervals. It is retained as failed evidence, not a graphics baseline. Final code explicitly requests frame timings, uses a synchronous native screenshot and reports capture failure with nonzero exit; native percentile/empty-metric checks pass. Frame Timing Stats was enabled only for the measurement build and restored to the original false value in memory and the project file; Git confirms no remaining settings diff.

Reproduction, using a rendered interactive preview:

```text
Builds/G00-Measurement/NumerForge.exe -visualbench -bench-units 42 -bench-seconds 60 -bench-seed 1001 -bench-quality 3 -fps 200 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -popupwindow -bench-output evaluation/visual_performance/g00_normal42_high.json
Builds/G00-Measurement/NumerForge.exe -visualbench -bench-units 200 -bench-seconds 60 -bench-seed 1001 -bench-quality 3 -fps 200 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -popupwindow -bench-output evaluation/visual_performance/g00_stress200_high.json
```

Nearest-rank percentiles are calculated after the window. Supported release metrics and timing enablement follow [Unity ProfilerRecorder](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Unity.Profiling.ProfilerRecorder.html) and [Unity 6.6 frame timing](https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/profile-rendering/frame-timing-manager/get-timing-data); availability is checked on the actual player rather than inferred from Editor counters.

Remaining: ten-minute representative combat/economy, three zoom/weather, multiple presets, complete resolution/scale/TR-EN and physical peer matrices, actual GC/development-profiler and VRAM measurements, GPU component A/B and independent acceptance. No A14, visual phase or release closure.
