# G02 HUD / selection handoff — 2026-10-06

Implementation PR: #275.

Owner revision: restore the original top ribbon and centered Age plaque rather than the earlier two-row design. Top height 68; Age anchor (.5,1), position (0,-6), size 300x66; top tab/status positions restored. New Proof chip removed; weather and public Proof share a single clipped, intermittently scrolling line. Command letter badges removed; bindings/callbacks unchanged. Bottom unit/building portrait frame is 151.2x137.28 reference pixels (previously 92.4x81.84); absent portraits hide their frame and return the width to the group summary. Native TMP + RectMask2D reveal uses a two-second opening pause, 30 reference pixels/s and an end pause; reduced motion uses discrete pages. Canonical text is unchanged.

Friendly selected units share one pooled Hovl effect, continuously sized to an ellipse enclosing formation bounds, with a fixed particle population instead of one effect per unit. Dead/garrisoned/non-own units are excluded. Selected enemy garrison effects are hidden too. Single building/resource/enemy effects retain their kinds. All four selection prefabs use .5 simulation speed (including particle rotation); spark speed and size multipliers are halved again, and the one-shot pop scale is halved/capped. Deselection/disable clears effects promptly. Rebuild recipe updated; source Hovl import is unavailable in this checkout, so existing built prefabs were edited/saved with native PrefabUtility instead of rebuilding from that missing source. No hand-authored meta/YAML.

Friendly Numeric caster identity now shows its live Value instead of factory IDs. Authored local alert toasts are TR/EN; canonical AI DTO/log strings remain unchanged. No SSOT, combat/economy, AI authorization or gameplay execution changes.

## Verification

- Fresh native CommandHudChecks, LanguageChecks and PlayerInformationChecks passed at final source. Checks prove command callback/binding parity, absent key badges, live caster identity, reveal pause/travel/reset/reduced-motion reach, zero/line/2D formation corners, and .5 speed on every saved selection particle system.
- Final Play Mode: six-unit group has exactly one persistent mark; hidden garrison member excluded from bounds; Numeric, Town Center and Food each display one mark; deselection clears marks. Actual geometry/content checks pass at 1366x768, TR/EN scale1, plus EN1.25 and TR.8 with the AI drawer. Live scrolling observed at offset331.16 without countdown text updates resetting it. Native portrait measurements confirm151.2x137.28. Final PNGs below were captured while each state was held across tool calls and inspected. This is a diagnostic factory army, not earned population acceptance.
- Final non-development Windows x64 build `build-eadd934a05`: succeeded, 8.90s, 289.54MB, zero errors / one existing warning. Earlier revised build `build-830501119c` also passed; superseded by final formation-corner change.
- Final standalone exited0; native `final-standalone.json` records the actual 1280x720 / Ultra / UI1 / TR / 42-unit fixed-camera workload, 10-second sample after warm-up, Direct3D12. Launch requested1366x768; the actual reported size is1280x720. It proves startup/render/exit, not a GPU budget or endurance pass. Player log contains no Error/Exception/FAIL matches. Editor transport Curl52 entries remain unrelated and are not a zero-all-console claim.
- Original user UI preference1.09620762 and language0 restored; Editor stopped; original GameView selection restored and only our temporary size removed. Owner material/package changes left intact and excluded from commit. Local build includes them, so clean-install parity is unverified.

![TR group](final-group-tr.png)
![EN Numeric](final-numeric-en.png)
![EN building](final-building-en.png)
![EN food](final-food-en.png)

## Acceptance and limits

Mapped presentation/information requirements: PARTIAL, scoped owner changes implemented and checked. Military Value badges, own selection Value and hidden-state boundaries retained; no balance/authority acceptance inferred from HUD rendering. The original top panel geometry deliberately preserves its pre-existing collisions at large UI scale, visible in1366x768/1.25. Scrolling fixes text overflow inside a slot, not overlapping slots. This task does not claim a complete responsive-layout pass, A14/G-phase closure or release readiness.

A single formation ellipse is a visual bound, not an exact concave footprint. Terrain slopes, bridge/uneven-height and extremely dispersed formations still need independent review. Full physical keyboard/mouse/restart, TR/EN/resolution/scale/peer/age/weather matrices, reduced-motion usability, huge live armies and sustained profiling remain in PENDING_VERIFICATION. Old `hud-*`, `revised-*`, `matrix.json` and earlier standalone files are historical pre-final diagnostics, not evidence for this final source. G01 GPU and B02 balance failures stay open.
