# V00 — Modern RTS baseline, 2026-10-08

Base: master `7337b53` (after PR #296). Plan: `docs/MODERN_RTS_FOG_NAVIGATION_INPUT_PLAN_v1.md` §10 V00.
No gameplay changed. Failures below are the baseline the next tasks must move.

## 1. Live repro of plan §2 findings (`probes.json`)

Editor Play Mode, solo Small 112², seed 1001, `RtsBaselineProbes.Start(...)`. Diagnostic spawns, not earned population.

| Finding | Result | Plan task |
|---|---|---|
| `MarkFogDirty` has callers | **No** — fog is 10 Hz polling only | FOG-02 |
| AI MOVE_GROUP group speed | Set 1.0 → host move without speed → **null** (reset). With speed passed → 1.0 | NAV-01 |
| Slot uniqueness, 40 units × 4 formations | Open ground: 0 duplicates both paths. At own TC: **AI path 3/6/2 duplicate tiles** (Box/Battle/Flank), manual `ClaimUniqueWalkableTile` 0 | NAV-01 |
| Hidden enemy building | Last-seen ✓, tile not visible ✓, still rendered ✓, host damage Normal → **Heavy stage shown while unseen** | FOG-01 |
| Hidden resource stock | Explored, unseen node changed on host → DTO `amount_remaining` **equals live value** (363) | FOG-01 |
| Blind building attack | Siege 5.5 m from TC footprint edge, TC centre 8.97 m away and never visible: **306 damage dealt while hidden** (1000 → 694). Visibility is judged at the building centre; footprint-edge visibility rule is FOG-01's decision | FOG-01 |
| First path after one-frame group order | 40 units: P50 2 / P95 4 frames, max **41 ms**. 200 units: P50 12 / P95 23 / max 24 frames, max **483 ms** (8 paths/frame budget) | NAV-02 (target ≤100 ms for 40) |
| Fog logic CPU, 205 registered units | `UpdateFogForTeam` ×2: P50 0.22 / P95 1.01 ms. Last-seen ×2 + entity visibility: P50 0.07 / P95 0.75 ms (Editor, excludes mask upload/render) | FOG-02 |

## 2. Windows player frame timing (`bench-42.json`, `bench-200.json`)

i5-11400H / RTX 3050 Ti Laptop, Unity 6000.6.0f1, D3D12 non-development diagnostic build (`Builds/V00-Diag`, temporary
FrameTimingStats, restored), 1920×1080 windowed High, seed 1001, fixed camera, host move every 5 s, 60 s window, focus loss 0.
Reproduce: `-visualbench -bench-units 42|200 -bench-seconds 60 -bench-quality 3 -bench-seed 1001 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -fps 200 -bench-output <abs.json> [-bench-gallery]`.

| Units | Frame P50 / P95 / P99 ms | Main thread P95 | GPU P50 / P95 ms | G03 frame P95 |
|---|---|---|---|---|
| 42 | 12.63 / 13.59 / 13.95 | 6.35 | 12.47 / 12.78 | 18.73 |
| 200 | 18.33 / 19.95 / 21.18 | 15.35 | 17.52 / 18.49 | 25.94 |

Both are under the plan §9.3 starting budgets for this **fixed-camera, no bot/combat** workload; it is not the 10-minute
real-match acceptance. Likely cause of the gain vs G03 is E06 removing light shafts; not isolated. GC/Gfx memory counters
unavailable (samples 0), never zero.

## 3. Fog gallery (`bench-42_*.jpg`, `gallery-contact.jpg`)

15 shots: home/obelisk × 3 zooms (Clear), weather zone × 3 zooms × Clear/Storm/Heatwave. PNGs re-encoded to JPEG q85
for the repo (JSON `screenshot` fields still name the original `.png`). Observed baseline problems:

- Visible area is under a blue-grey haze; terrain colour is washed out (home far, obelisk mid).
- Bright vertical cone/column at the vision edge is still present (volumetric scattering), despite E06 removing shafts.
- Unexplored is a flat light blue-grey, not a dark opaque cover; explored vs unexplored is hard to tell apart.
- Vision boundary is a wide soft gradient, not a ~1 tile edge.

## Not done here (→ `docs/ops/PENDING_VERIFICATION.md` V00)

48-image matrix and camera-motion video, two-process host/client, 10-minute real match, physical mouse, player A/B.
