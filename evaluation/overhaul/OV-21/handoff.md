# OV-21 — horse surface and face, 2026-10-15

## Scope and result

`Horse_Polished.fbx` is a derivative of Quaternius `Horse.fbx`: one applied Catmull–Clark level, smooth skin shading, paired small eyes, nostrils and a closed mouth contour. The original FBX remains the animation source; `UnitArtBuilder.HorseFile` changes, and the generated cavalry prefab, horse mesh **and dependent tack mesh** are rebuilt together. The new import's 39-bone renderer order differs from the old 28-bone order, so retaining the old tack asset would attach its skin weights to the wrong bones. The prefab keeps its rider, tack, team blanket, animation controller, four skinned renderers and material slots.

| Mount mesh in prefab | Before | Candidate |
|---|---:|---:|
| Vertices | 1,350 | 3,263 |
| Triangles | 690 | 2,944 |
| Material slots | 5 | 5 |
| Runtime skinned renderers in cavalry prefab | 4 total | 4 total |

Close editor captures: [left head](horse_head.png), [right side](horse_right.png), [saddled side](cavalry_side.png), [four Walk poses](cavalry_walk_strip.png). The eyes and smoother neck are visible in the [same 8 m game-camera before](baseline_gallery_home_Clear_0.png) and [after](gallery3_home_Clear_0.png) frames. The mouth crease is subtle against the inherited dark muzzle, especially head-on. At [19.5 m before](baseline_gallery_home_Clear_1.png) and [after](gallery3_home_Clear_1.png), face details fall below useful screen size; the mount/rider silhouette matters instead. Home gallery foliage covers part of the lineup, so these frames do not certify overall army readability.

## Validation

- Blender MCP 5.2.2 LTS exported the derivative; Unity MCP imported and rebuilt the prefab. Unity generated the `.meta` file. `UnitMeshBatching.VerifyPrefabs` and `ArtReadabilityChecks.Run` passed; horse/tack/team-cloth renderer bone orders and bindpose counts matched after the final rebuild. Editor console had zero errors after the build (existing optional pipeline and shader built-in-parameter warnings remain).
- Imported hierarchy has the same named armature bones. Original Idle, Walk, Run and Death clips sampled on old/new models at 0/25/50/75%: maximum common-bone local position delta **0 m**, rotation delta **0°**. Four Walk poses rendered with tack and rider.
- Windows player build `Builds/OV-21-Perf` succeeded, 0 errors, 1 existing optional pipeline warning. Same Unity 6000.6.0f1, Direct3D12, RTX 3050 Ti, 1920×1080 High, Small seed 1001, 10 s warm-up + 60 s focused mixed 42/200-unit motion benchmark. Reports and captured frames are the JSON/PNG pairs here.

| Run | 42 frame P95 | 200 frame P95 | 200 main P95 | 200 GPU P95 |
|---|---:|---:|---:|---:|
| OV-20 historical | 10.88 ms | 23.45–25.84 ms | — | — |
| OV-20 repeat 1/2 | — | 23.41 / 31.82 ms | 22.67 / 30.09 ms | 16.41 / 15.69 ms |
| OV-21 candidate 1/2 | 11.54 ms | 23.96 / 25.67 ms | 22.60 / 24.05 ms | 15.97 / 15.95 ms |

The same old build ranged from 23.41 to 31.82 ms, mainly on the CPU, so the candidate's 200-unit spread does **not** establish a mesh-driven regression. It also does **not** meet the 20 ms stress target. The 42-unit candidate meets 16.67 ms. Unity frame-timing and memory counters did not report usable memory figures in this build; no VRAM claim is made.

## Audit and remaining checks

Master audit §6.1 visual presentation: cavalry art is improved in the captured 8 m view, but owner visual acceptance and full-game presentation remain open. Six-unit gameplay lifecycle (§ roster) was not changed or re-audited. The 200-unit stress budget and real-match/two-client behavior remain pending in `docs/ops/PENDING_VERIFICATION.md`. The 20 m camera cannot reveal small facial details; future readability work should target silhouette, foliage occlusion and AA rather than adding face polygons.
