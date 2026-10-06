# G03 — first investigation checkpoint, 2026-10-06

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
