# FOG-01 — information memory, 2026-10-08

Editor Play Mode, solo Small 112², seed 1001, `RtsBaselineProbes.Start("evaluation/modern_rts/FOG-01/probes.json")`
(same probe and seed as V00). Host perspective only.

| Finding | V00 | FOG-01 |
|---|---|---|
| Hidden enemy TC damaged to 30 % | shown stage **Heavy** while unseen | shown stage **Normal** (last seen); host stage Heavy |
| Explored, unseen resource changed 500 → 363 | DTO `amount_remaining` 363 (live) | DTO 500 (last seen), `visible=false` |
| Siege 5.5 m from TC footprint, centre unseen | 306 damage while hidden | 0 while hidden; approached, centre seen, then 306 |

Not measured here: two-process client view, re-reveal restage, building destroyed out of sight, host-world
resource model vanishing on hidden depletion (still happens; `ResourceNode.OnDepleted`).
