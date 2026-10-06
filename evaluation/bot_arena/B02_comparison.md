# B02 — measured root repairs, balance acceptance still open

The same six Small side/seed cases compare baseline `74cbd42` / run `20261006T084140246` with bot gameplay `b7d775b` / run `20261006T092254721`. Remaining after-run queue entries used Editor dispatch repair `96894c4`; two seed-1001 records preceded that Editor-only change. Both runs request 8x simulation, 25-minute cap and the same SSOT fingerprint. This is an accelerated Editor diagnostic, not a human difficulty or standalone performance result.

| Descriptive measure | Before | After |
|---|---:|---:|
| Completed matches | 6 | 6 |
| Real match victories | 2 | 0 |
| Resource-score time-caps | 4 | 6 |
| Median first military combat across 12 team records | 800.3 s | 413.7 s |
| Accepted operation requests | 0 | 34 |
| Proofs scored, all teams | 2 | 7 |
| Idle / active ungarrisoned worker-seconds, weighted | 3.85% | 8.18% |

Earlier combat and operation/Proof participation improved. Match completion and worker idleness did not. **Do not certify the difficulty curve, sustainable economy, or 15–25-minute human experience from this run.** Normal and Hard each have three resource-score picks, not three real wins. Proof scoring is distinct from winning the match by Proof. Raw per-team first-wave gaps, affordability, depletion and population-cap durations are in the generated before/after reports.

Code repairs address observed roots: affordable single production after a rejected double, first Numeric support cost reservation, ready Age-I Timing, nonreserved attack waves alongside objective scouting, public-band objective discovery, and fog-fair resource discovery. Resource lookup no longer reads unexplored nodes; the earlier omniscient economy cannot be restored as a balance shortcut. House teardown no longer uses a creating singleton getter. These are validated behavior changes, not SSOT stat inflation.

Interpretation limits: exploration now counts idle workers discovering resources, so its zero-second opening values cannot be compared as early-scout latency. Worker idleness excludes garrisoned workers and does not measure productive gathering. No-affordable-military uses age and stockpiles, not prerequisites/queues. Global Food depletion is observer-only telemetry. Reservation decisions are ticks, not unique Proof events. Simulation sampling is about one second and can miss brief/final states. Seed/side pairing controls map generation, not frame-timing-dependent combat determinism.

Run `20261006T092050913` was cancelled during an Editor domain reload before any completed row. The after-run was interrupted after two completed records and explicitly resumed with the four missing seed/side cases after Editor queue loss. Short run `20261006T114457791` verifies automatic two-session dispatch with a 3-second cap and is excluded from this comparison. Historical CSV rows are preserved; its mixed aggregate includes smoke/time-cap outcomes and is not acceptance evidence.

Remaining acceptance: ≥20 balanced multi-seed matches, 1x human pacing and counterplay, sustained economy/long idle gaps, route/temporary-operation feasibility, min/max targets, larger presets and optional LLM failure coverage. Independent acceptance and real peer/display checks remain in `docs/ops/PENDING_VERIFICATION.md`. Current balance acceptance fails; the measurement and focused source repairs can be reviewed independently.

Reproduce reports with the existing standard-library script:

```text
python evaluation/bot_arena/summarize.py --self-test
python evaluation/bot_arena/summarize.py --run-id 20261006T084140246
python evaluation/bot_arena/summarize.py --run-id 20261006T092254721
```
