# OV-22 — KayKit walking A/B, 2026-10-15

## Decision

Keep OV-19 `March` legs (`MX_Shield_Walk/Run` with the existing foot lock). Worker and Numeric Adept already use KayKit `Walking_A` for the upper body, and the other action/idle takes remain KayKit. Replacing the lower body only because the source pack matches made the motion look like high-knee jogging at the game's unchanged 3 m/s world speed. No runtime/controller asset was shipped from this experiment.

## Same-rig A/B

All four candidates were sampled into the same Polytope Humanoid rig through `UnitStance`, locked and retimed to its 2.35 m/s rig speed. [Current](current_march.png), [KayKit A](kaykit_a.png), [B](kaykit_b.png), [C](kaykit_c.png), [A + 20% Running_A](kaykit_a_run20.png) are five-pose strips at the same camera. [Current vs KayKit A at 1×](walk_ab_1x.gif) samples 24 real-time frames across one second; the five-pose strips alone are not motion acceptance.

| Clip | Native speed | Baked cycle at 2.35 m/s | Baked foot lift | Pose finding |
|---|---:|---:|---:|---|
| OV-19 March | blended source | 0.664 s | 20 cm | Weighted stride, foot close to ground |
| KayKit Walking A | 1.27 m/s | 0.537 s | 52 cm | Repeated running-like knee lift |
| KayKit Walking B | 1.34 m/s | 0.419 s | 44 cm | Very rapid, pronounced high knee |
| KayKit Walking C | 0.79 m/s | 0.564 s | 34 cm | Still high for a march |
| KayKit A + 20% Running A | source blend | 1.295 s | 45 cm | Long running pose, no better walk |

KayKit A/B/C are directionally clean in source (planted-foot lateral/forward ratio 0.04/0.05/0.02 and median chest heading ~0°). The current Shield Walk source measured 0.20 and 6.2°, but OV-19's final `March` already corrects its feet with phase alignment and locking, and its Play Mode measured 0.3–2.7 cm per planted step. Directional source geometry alone is insufficient to choose a final animation. The five temporary `.anim` assets were deleted through Unity AssetDatabase after the comparison; runtime animation, sound timing and perf workload remain exactly as merged in OV-21.

## Audit and open checks

No master-audit item is newly marked complete. §6.1 presentation and six-unit motion acceptance still need owner observation in a real match. A new KayKit lower-body candidate would require a redesigned stride with ground contact at 3 m/s and then the same foot/sound/two-client/performance gates. The next task is unit clarity, including foliage occlusion and AA at 8/20/31 m.
