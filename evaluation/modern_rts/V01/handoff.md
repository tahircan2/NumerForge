# V01 — Modern RTS combined acceptance (agent measurement round), 2026-10-09

Base: master `3eb0796` (after NAV-04, PR #317). Plan: `docs/MODERN_RTS_FOG_NAVIGATION_INPUT_PLAN_v1.md` §9, §10 V01.
Gameplay was not changed. This round collects the automated and measured evidence. **It does not grant acceptance.**
Owner visual acceptance, the player A/B, two-PC play and independent audit are still open (§4).

## 1. Automated regression (Editor, MainScene)

| Check | Result |
|---|---|
| `ReleaseGate.Run()` (10 checks: GameData, PlanApproval, AtomicPlan, NetworkReplica, SoloEntry, Language, AiPackage, Pathfinding, MapCore, MapAiSecurity) | PASS → `gate.json`. The first run FAILED on a stale local `ai/dist/AiService` schema. It passed after `uv run --project ai --group package python ai/build_package.py` (that folder is a gitignored build output). |
| `PathfindingSelfCheckRunner.RunChokeCheck/RunMarchCheck/RunFormationCheck/RunQueueCheck()` | PASS |
| `InputComfortChecks`, `PlayerInformationChecks`, `CommandHudChecks`, `ArtReadabilityChecks` (real GPU) | PASS |
| Play Mode solo Small_1v1 seed 1001: `FogVisionChecks.Run()` | PASS (112² vision grid raw 4299 B / gzip 299 B) |

## 2. V00 probes rerun (`probes.json` vs `../V00/probes.json`, Editor Play Mode)

| Probe | V00 | V01 | Reading |
|---|---|---|---|
| Hidden enemy building stage shown | Heavy (leak) | **Normal** (frozen last-seen) | FOG-01 fixed |
| Hidden resource DTO amount | 363 = live (leak) | **500** = last seen | FOG-01 fixed |
| Raw `ExecuteHostMoveValidation` without speed | resets speed | resets speed | The probe calls this primitive directly. AI MOVE_GROUP now goes through the host group path (NAV-01), so this probe no longer measures the AI path. `RunFormationCheck` covers the speed instead. |
| `AdjustTargetForObstacles` duplicates at TC edge | 3/6/2 | 3/6/2 | Same situation: the AI no longer uses this path after NAV-01. The manual/shared path has 0 duplicates. |
| Blind Siege at the TC (centre tile never visible) | 306 dmg | 306 dmg | Under the FOG-05 rule, any visible footprint tile makes the building visible. The probe still measures the old centre-tile rule. This is not a leak under the current contract (`FogVisionChecks` PASS). |
| `MarkFogDirty` callers | none | none | The probe greps a stale name. Event dirtying is `FogOfWarManager.VisionChanged()` (FOG-02a), called from 2 scripts |
| First path, 40 units (Editor) | P95 41 ms | **P95 82 ms** (5 frames) | Still ≤100 ms in the Editor. This is a regression versus V00, and it needs a standalone measurement. |
| First path, 200 units (Editor) | P95 461 / max 483 ms | **P95 694 / max 714 ms** | Got worse. This is NAV-02's time-budgeted scheduler, which trades latency for frame time. It is a diagnostic stress run only. |
| Fog logic ×2 teams, 205 units (Editor) | P50 0.22 / P95 1.01 ms | P50 0.47 / P95 1.33 ms | LOS (FOG-02b) costs more. P95 is still ≤1.5 ms, but this is 112² in the Editor, not 288². |

## 3. Windows diagnostic player (`bench-42.json`, `bench-200.json`)

Same machine and arguments as V00: i5-11400H / RTX 3050 Ti Laptop, D3D12, `Builds/V01-Diag`, temporary
FrameTimingStats (restored), 1920×1080 windowed High, seed 1001, fixed camera, host move every 5 s, 60 s, focus loss 0.

| Units | Frame P50 / P95 / P99 ms | Main P95 | GPU P50 / P95 | V00 frame P95 | §9.3 start budget |
|---|---|---|---|---|---|
| 42 | 9.94 / 10.78 / 11.79 | 6.38 | 9.75 / 10.13 | 13.59 | ≤16.67 (real match) |
| 200 | 16.69 / 18.09 / 19.63 | 13.26 | 16.03 / 16.99 | 19.95 | ≤20 |

The GPU frame dropped by about 2.6 ms at 42 units. The likely cause is FOG-03, which replaced the volumetric ray-march with the composite, but this was not isolated. The workload is the same fixed-camera run with no bot or combat, so it **is not** the 10-minute real-match acceptance. The 42-unit run hit the 6000-sample buffer.

## 4. Gallery (4 quality × 4 weather × 3 zoom = 48)

`{gallery-q0,gallery-q2,bench-42,gallery-q5}_weather-zone_{Clear,Rain,Storm,Heatwave}_{0,1,2}.jpg` (Very Low / Medium /
High / Ultra) plus home/obelisk × 3 zoom per quality. Contact sheet: `matrix48-contact.jpg`. The PNGs were re-encoded to JPEG
q85, so the JSON `screenshot` fields still name `.png`.

These are agent observations, not acceptance:
- Fog presentation is identical across quality levels. Unexplored is a dark, opaque cover; explored is a dimmed, desaturated cover. That replaces the
  light blue-grey veil from V00.
- Storm/Rain: the visible area around the units has a bright haze ring. The owner should judge it; it is not graded here.
- Home Clear z1: foreground tree canopies render bright above the dark explored cover, and the army shows as blue
  silhouettes under the trees. The owner should check this as a possible tall-object/explored side channel (FOG-03 "Hidden info side channels").

## 5. Ledger — plan §9 against evidence

| §9 item | Evidence now | State |
|---|---|---|
| 9.1 Fog state transitions, hidden building/resource, blind attack | `FogVisionChecks`, `PlayerInformationChecks`, probes §2 (host perspective) | ⏳ two-process client perspective |
| 9.1 LOS fixtures | `FogVisionChecks` (FOG-02b) | ⏳ river/bridge/hill live; 288² |
| 9.1 Path / slot / queue / march / choke fixtures | Pathfinding self-checks §1 | ⏳ live 20/40 army bridge, opposing traffic, new obstacle |
| 9.1 Half-building click | `InputComfortChecks` (synthetic) | ⏳ real mouse × buildings × zoom |
| 9.1 Two processes, 60/144/240 FPS, stale snapshot | — | ⏳ not run |
| 9.1 Atomic plan / HUD / info / replica / release gate | `ReleaseGate` PASS, `CommandHudChecks` | ✅ automated scope |
| 9.2 48-shot gallery | §4 (weather-zone matrix) | ✅ captured · ⏳ owner review |
| 9.2 Camera-motion video, motion-off pixel stability | — (no capture tool in this round) | ⏳ |
| 9.2 Resolutions 1366×768 / 2560×1440 / 3440×1440, UI 1.25, TR/EN | — | ⏳ |
| 9.2 Owner + ≥3 players A/B, 15–20 min comfort | — | ⏳ human |
| 9.3 Frame P95 42 / 200 fixed-camera | §3 | ✅ under budget (diagnostic workload) |
| 9.3 10-min real match P95, command feedback, 40-unit first move standalone | — (Editor latency only, §2) | ⏳ |
| 9.3 Fog composite GPU P95 ≤0.5 ms, fog logic 288²/200 | — (no GPU marker) | ⏳ |
| 9.3 Memory/GC across matches | — | ⏳ |
| Defaults fixed ("son ayar") | Not fixed: it waits for the owner A/B. The current values are FOG-06/07 constants in `FogComposite.cs`, the explored slider default and NAV-03/04 spacing 1.6 m / column wait 12 s | ⏳ owner |
| Independent mapped audit (§11) | — | ⏳ |

The per-task open rows in `docs/ops/PENDING_VERIFICATION.md` (RTS01 … NAV-04) remain the detailed ledger. None were closed here.
