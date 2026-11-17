# G03 — native crowd rendering repair, 2026-10-07

Latest evidence supersedes the historical checkpoints below. Implementation validation passed with release limitations; this does **not** close the graphics budget or full release acceptance. PR #276 contains this scope. Implementation handoff: `docs/archive/tasks/G03-measured-hotspots-audio.md`. Independent acceptance remains open in PENDING_VERIFICATION.

## Retained changes and evidence

- Native PlayerSettings CPU mesh deformation was the dominant crowd bottleneck. `GPUBatched` retains geometry/skin weights while batching GPU deformation dispatches. Equal 20-second prepared-grass cases isolate that setting: GPU P50 **101.55 → 22.07 ms**, frame P50 **101.96 → 23.13 ms** (`prepared-grass-200`, `gpu-batched-200`). Graphics API remains D3D12.
- Offline native mesh batching combines compatible body renderers, keeps every bone/transform/clip path and team cape/equipment separate. Persisted five-prefab checks compare all animated vertices in every clip at three phases, tolerance 1 mm. Spearman spear retains exact vertices/normals/UV/triangles, combining duplicate wood/metal submesh slots from four to two. Builders preserve and verify both changes.
- Ring trees already inherited three authored LODs; the earlier wrapper-only search was wrong. Green/pine .02/.01/0 thresholds were ineffective with High lodBias2. Only Nature tree prefabs now use .30/.12/.005 with supported native crossfade. Existing instancing/frustum culling retained. Trees outside the view are not drawn; instances/shared assets remain in memory. No streaming/unloading or new forest manager is claimed.
- Grass keeps its original density/three meshes/LOD shares/wind. Static yaw/hash/tint cached once; chunk bounds use actual terrain heights with 1 m margins. Blade storage grows 32→40 bytes (up to ~10.4 MB extra each on CPU/GPU at 1.3 million tufts). Native reference/RNG/stride/height checks passed. Full per-tuft compute preparation and GPU append-buffer compaction were **removed**: their measured small gains did not justify extra memory/dispatches. No runtime compute pass was added; `GrassReference.compute` is Editor-only validation.
- Rider/mount animators use native CullUpdateTransforms. Actual decorated cavalry verified both animators offscreen, continued walking state time, then visible skinned renderers with the same state and advancing time on re-entry. Diagnostic unit simulation was disabled before moving it outside map bounds; Unit.Create correctly clamps initial placement. Initial test assumptions about placement and cape-origin bounds were corrected; no product failure was found.
- World SFX now replace one clip per pooled source (20 total), rather than layering unlimited PlayOneShot voices. Hidden/garrisoned units are filtered before stride/crowd attenuation. Native AudioPresentationChecks passed 60 effects and hidden/garrisoned crowd independence. Mixer/import settings unchanged; physical listening remains open.
- Earlier fog-buffer reuse and silhouette enumerator boxing fixes below remain retained.

## Final measured Windows player

i5-11400H / RTX3050Ti Laptop 4 GB / 16 GB RAM, Unity6000.6.0f1, nondevelopment D3D12, 1920×1080 High/MSAA4, Small seed1001, UI1, fixed camera, five selected units, host-validated movement every5s. All visuals enabled, VSync0/cap200 for measurement. Warmup10s. Baseline windows20s, final windows60s; do not present different window lengths as a controlled single-setting experiment. The equal20s pair above isolates the principal repair. No bot/combat or earned population acceptance.

| Units | Original frame P50/P95 (ms) | Final frame P50/P95/P99 (ms) | Original → final GPU P50 (ms) |
|---|---|---|---|
| 42 | 27.56 / 29.15 | 17.71 / 18.73 / 18.98 | 27.32 → 17.46 |
| 200 | 108.18 / 114.40 | 23.12 / 25.94 / 30.18 | 106.70 → 22.52 |

Final captures have exit0, focus-loss samples0, stable requested/start/end42 or200 and valid GPU timing. This is about56/43 FPS by reciprocal median frame time, **not 60 FPS acceptance**. Normal60FPS and stressP95≤20ms targets remain failed; stressP99≤33.3ms passed this fixture only. GC allocation and graphics-memory counters have samples0/values-1: unavailable, never zero allocation or VRAM headroom. Uncapped GPU utilization can remain high even with less work per frame; no utilization percentage reduction is certified.

Final diagnostic build `build-288ddd3213`: 14.64s,290.28MiB,0 errors/1 warning, `Builds/G03-FinalMeasured/NumerForge.exe`. Owner GameView index7, quality5, original VSync/cap and FrameTimingStats=false restored; GPUBatched intentionally retained. Shipping-settings build `build-4f1ed899b3`: 8.50s,290.28MiB,0 errors/1 warning, `Builds/G03-Release/NumerForge.exe`. Native Console0 errors. Existing owner package/material edits were present locally for both baseline/final but excluded from this PR.

Runnable evidence check: `python evaluation/visual_performance/G03/verify_evidence.py`. Checks reproducible settings/camera/SSOT/scatter, focus, counts, timing availability, improved tails and all15 rendered gallery outputs. Native regression: `GrassPreparationChecks.Run(); NatureArtBuilder.VerifyRingTreeLods(); UnitMeshBatching.VerifyPrefabs(); ArtReadabilityChecks.Run(); VisualBenchmarkChecks.Run(); CommandHudChecks.Run(); PlayerInformationChecks.Run(); InputComfortChecks.Run();`. In Play: `AudioPresentationChecks.Run()` and `ArtReadabilityChecks.RunFogBuffers` as below. All passed after final code changes.

Reproduce timing with the diagnostic executable, visible desktop launch: `-visualbench -bench-units 200 -bench-seconds 60 -bench-quality 3 -bench-seed 1001 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -fps 200 -bench-output <absolute.json>`. Use42 for normal; append `-bench-gallery` for the15 post-measurement shots. GPU timing requires the diagnostic build's temporary FrameTimingStats flag; the final shipping-settings smoke is not a comparable GPU benchmark.

Shipping-settings visible smoke also passed exit0/rendered screenshot (`release-smoke.json/.png`), FrameTimingStats=false. This proves rendered startup/movement, not comparable GPU timing or a clean-machine install.

Full-resolution15gallery PNGs remain local/reproducible with `-bench-gallery`; Git retains all metadata and `final-gallery.jpg` contact sheet. Evidence script checks retained full-size before/final captures and gallery metadata/contact sheet, not missing raw gallery files. Unity-generated mesh/meta empty YAML fields contain native trailing spaces; authored-code/document whitespace checks passed without hand-editing generated metadata.

Mapped audit result: researchA15 fog buffer reuse/lighting checks passed, no whole-A15 closure; legacy spell primitive/material lifecycle was not shown hot in this scope and remains an independent audit expectation. Master authority/SSOT/visibility/approval execution was not changed. Graphics/presentation/audio full acceptance remains partial as listed below.

## Remaining acceptance / next work

Fifteen gallery cases captured all three zooms at home/obelisk and Clear/Storm/Heatwave inside the weather zone, no active weather transitions. Inspected baseline/final dense scene and representative close/far/weather images. Body/mount/equipment remain rendered; existing near forest obstruction, heavy blue cover silhouettes, dense badge overlaps, tiny distant actors and fog readability remain unresolved visual acceptance. Do not certify the whole gallery as aesthetically approved. Independent continuous tree-transition viewing, physical audio/mixer mute/reduced-effect listening, 10-minute representative economy/combat, larger map/resolution/language/scale matrix, two physical PCs/clean-machine and independent A15/master performance/presentation audit remain in PENDING_VERIFICATION. No AI01 or new phase started.

Research used native Unity documentation: [GPU batched deformation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/MeshDeformation.GPUBatched.html), [LODGroup transitions and culling](https://docs.unity3d.com/6000.0/Documentation/Manual/class-LODGroup.html), [offscreen animator transforms](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AnimatorCullingMode.CullUpdateTransforms.html). Measured evidence, rather than documentation alone, determined retention.

## Historical checkpoints (superseded where stated above)

Task remains **active**, baseline `62cc235` / G02 #275. This checkpoint does not close graphics, audio or release acceptance.

Second native checkpoint: `editor-component-samples.json` and `editor-component-after.json` each contain 30 captured frames from a Small idle match, 2 registered units / 6 health-bar updates, 1920×720, Ultra, normal profiling (no deep/editor profiling). This is not the 42/200-unit release workload. UnitSilhouette's IReadOnlyList selection enumeration boxed its enumerator: 29 ordinary frames showed 40 B each; one renderer-cache refresh showed 672 B. Indexed traversal now shows 0 B on 29 ordinary frames and 632 B on the refresh. Window means: 61.07 → 21.07 B/invocation, removing the consistent 40 B; the existing periodic renderer-cache allocations remain. No CPU-time/FPS gain is claimed. Native profiler also reports 0 B in the sampled fog, AudioService and health-bar callbacks. GPU status includes `NotSupportedWithNativeGfxJobs`; no GPU pass-cost attribution is certified. Profiler enabled/GPU/editor flags were restored to false.

Caller/type tracing: UnitSilhouette is bootstrapped once and updated by Unity; SelectionManager exposes its List as IReadOnlyList, while FogOfWarManager exposes a concrete HashSet. Only the boxed selection traversal changed. Native empty and nonempty selection-set equivalence passed; shader energy/cover and changing-probe checks passed again after the change. Re-run the selection assertion in a live match:

```csharp
var sel = SelectionManager.Instance;
var cover = UnityEngine.Object.FindAnyObjectByType<UnitSilhouette>();
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var saved = new System.Collections.Generic.List<Unit>(sel.SelectedUnits);
try {
    foreach (var group in new[] { new Unit[0], new System.Collections.Generic.List<Unit>(FogOfWarManager.RegisteredUnits).ToArray() }) {
        sel.SelectUnits(group);
        typeof(UnitSilhouette).GetMethod("LateUpdate", flags).Invoke(cover, null);
        var actual = (System.Collections.Generic.HashSet<Unit>)typeof(UnitSilhouette).GetField("selected", flags).GetValue(cover);
        if (!actual.SetEquals(sel.SelectedUnits)) throw new System.Exception("Cover selection diverged");
    }
} finally { sel.SelectUnits(saved); }
```

## Implemented

Research A15 identified two new one-element arrays in every active `VolumetricFog.LateUpdate`. They are now component-owned buffers, matching the existing frustum-corner buffer. The ambient probe is still evaluated every frame; quality, shader, mask, density, visibility and gameplay rules are unchanged. Caller tracing: `FogOfWarManager` attaches the camera component and selects the flat fallback; Unity invokes `LateUpdate`.

Native `ArtReadabilityChecks.RunFogBuffers(fog)` passed on an isolated Play-mode camera at Ultra: buffer identities persist and material ambient lighting follows two different probes. The check reads back RenderSettings because Unity processes the assigned probe. Existing actual-GPU fog energy/cover checks, CommandHudChecks.Run and PlayerInformationChecks.Run passed. Fresh compilation and final Console inspection had no errors. Editor returned to stopped, quality 5; no player preferences or owner package/material edits were committed.

Runnable native check (Play mode, Medium or above):

```csharp
var go = new GameObject("FogBufferCheck", typeof(Camera));
try { ArtReadabilityChecks.RunFogBuffers(go.AddComponent<VolumetricFog>()); }
finally { UnityEngine.Object.Destroy(go); }
```

## Evidence and limits

- `GC.GetAllocatedBytesForCurrentThread` exists but returned 0 both for 1,000 warmed LateUpdate calls and a positive control retaining 100 × 1,024-byte arrays. **That API is unavailable in this session.** The later native profiler provides the separate, positive nonzero/zero allocation evidence above. There is no before-fix fog allocation measurement or CPU/FPS improvement claim.
- Audio preflight: 41 live AudioSources, all mixer-routed, one AudioListener; 60 resource clips, 13 Streaming and 47 DecompressOnLoad. No demonstrated routing/import defect; no audio assets/settings changed. Source count is not voice count. The 20-source effect pool uses PlayOneShot; overlapping voice bounds still need profiling, as do crowd footsteps under hidden movement. These are investigation candidates, not certified defects.
- Initial non-development Windows build `build-ae5f98fa98`: succeeded, 14.04 s, 289.54 MiB, 0 errors / 1 warning. Final build after the silhouette change `build-03aaa42280`: succeeded, 8.72 s, 289.54 MiB, 0 errors / 1 warning. Executable `Builds/G03-Hotspots/NumerForge.exe`; local build includes the owner's existing package/material modifications, so not clean-checkout acceptance. The rejected hidden smoke below used the initial build; final rendered runtime smoke remains pending.
- Hidden standalone attempt: seed1001, 42 mixed units, 1366×768, Ultra, 10 s after warmup. Match reached Running and stayed at 42 units, but screenshot capture failed and process exited 1. `rejected-hidden-smoke.json` is retained **only as rejected diagnostic evidence**; CPU/frame numbers are excluded from graphics conclusions. GPU/render/GC/Gfx counters have zero samples. A rendered Windows smoke is still pending.

## Exact continuation

Stay on G03: obtain a rendered, focus-controlled normal/stress baseline with a valid GPU/component profiler; isolate the dominant pass before tuning fog/foliage/labels. Establish allocation-counter availability with a positive control first. Inspect actual audio voice concurrency and hidden-movement audibility before changing pool or footstep behavior. Preserve G02 owner layout/selection decisions and mandatory military Value information. Then compare equal workloads, run the rendered Windows smoke, and update this handoff and PENDING_VERIFICATION. Do not start AI01 or close G03 from this checkpoint.
