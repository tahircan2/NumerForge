# G03 — first investigation checkpoint, 2026-10-06

Task remains **active**, baseline `62cc235` / G02 #275. This checkpoint does not close graphics, audio or release acceptance.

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

- `GC.GetAllocatedBytesForCurrentThread` exists but returned 0 both for 1,000 warmed LateUpdate calls and a positive control retaining 100 × 1,024-byte arrays. **Counter unavailable in this session; no byte rate or CPU/FPS improvement is certified.** The array-lifetime fix is established by source inspection and native behavior, not a successful allocation measurement.
- Audio preflight: 41 live AudioSources, all mixer-routed, one AudioListener; 60 resource clips, 13 Streaming and 47 DecompressOnLoad. No demonstrated routing/import defect; no audio assets/settings changed. Source count is not voice count. The 20-source effect pool uses PlayOneShot; overlapping voice bounds still need profiling, as do crowd footsteps under hidden movement. These are investigation candidates, not certified defects.
- Non-development Windows build `build-ae5f98fa98`: succeeded, 14.04 s, 289.54 MiB, 0 errors / 1 warning. Executable `Builds/G03-Hotspots/NumerForge.exe`; local build includes the owner's existing package/material modifications, so not clean-checkout acceptance.
- Hidden standalone attempt: seed1001, 42 mixed units, 1366×768, Ultra, 10 s after warmup. Match reached Running and stayed at 42 units, but screenshot capture failed and process exited 1. `rejected-hidden-smoke.json` is retained **only as rejected diagnostic evidence**; CPU/frame numbers are excluded from graphics conclusions. GPU/render/GC/Gfx counters have zero samples. A rendered Windows smoke is still pending.

## Exact continuation

Stay on G03: obtain a rendered, focus-controlled normal/stress baseline with a valid GPU/component profiler; isolate the dominant pass before tuning fog/foliage/labels. Establish allocation-counter availability with a positive control first. Inspect actual audio voice concurrency and hidden-movement audibility before changing pool or footstep behavior. Preserve G02 owner layout/selection decisions and mandatory military Value information. Then compare equal workloads, run the rendered Windows smoke, and update this handoff and PENDING_VERIFICATION. Do not start AI01 or close G03 from this checkpoint.
