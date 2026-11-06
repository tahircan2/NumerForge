# Bot tempo run 20261106T134651207

Completed records: 1. Raw source: metrics.jsonl.

Accelerated Editor simulation; this is not a real-time performance or human usability test. Sampling uses approximately one simulation second; short states and final partial intervals may be missed.

| Seed | P1 | P2 | Preset | Scale | Seconds | End | Winner |
|---|---|---|---|---|---|---|---|
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 496.0 | victory | Player1 |

| Difficulty | Games | Real victories | Time-cap score picks | Time-cap draws | Real win rate (95% Wilson) | LLM directives / fallbacks |
|---|---|---|---|---|---|---|
| Normal | 2 | 1 | 0 | 0 | 50% [9%, 91%] | 0 / 0 |

Small samples cannot establish a difficulty curve. Time-cap resource score picks are not victories.

| Seed/team | First exploration/scout s | First combat s | First wave s | Longest wave gap s | Idle worker % | Food depleted s | Pop capped s | No military cost affordable s | Proofs / group decisions / adjustments | Cast success / attempts | Observed s |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 13061/Player1 Normal | 0.0 | 316.1 | 316.1 | 316.1 | 2.2 | 0.0 | 0.0 | 392.6 | 0/0/0 | 5/97 | 494.9 |
| 13061/Player2 Normal | 0.0 | 328.5 | 328.5 | 328.5 | 2.0 | 0.0 | 0.0 | 421.8 | 1/7/0 | 0/0 | 494.9 |

Idle worker ratio is weighted by active, ungarrisoned worker-seconds. Food depletion means no Food node remains anywhere on the authoritative map; it is observer telemetry, not knowledge supplied to the bot. Affordable military cost considers current age and stockpiles, not production prerequisites/queues/population. These are separate indicators, not a diagnosed cause. Exploration/scout includes resource-discovery worker moves as well as early/objective scouting in repaired code; zero can mean an immediate opening exploration. Baseline code did not explore with idle workers, so this event is not a like-for-like early-scout latency comparison. Proof group decisions count successful reservation ticks; casts count requests accepted by the existing host plan path. Never-observed events are not zero seconds.

| UTC end | Unity | Version | Data fingerprint |
|---|---|---|---|
| 2026-11-06T13:48:03.8911384Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:17714f3a9a04eab5c936577bd7005c626cc5ff974a778a8e1d8deb26337100f4 |
