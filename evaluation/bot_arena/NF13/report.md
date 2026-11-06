# Bot tempo run 20261106T133230608

Completed records: 2. Raw source: metrics.jsonl.

Accelerated Editor simulation; this is not a real-time performance or human usability test. Sampling uses approximately one simulation second; short states and final partial intervals may be missed.

| Seed | P1 | P2 | Preset | Scale | Seconds | End | Winner |
|---|---|---|---|---|---|---|---|
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 822.7 | victory | Player1 |
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 507.7 | victory | Player1 |

| Difficulty | Games | Real victories | Time-cap score picks | Time-cap draws | Real win rate (95% Wilson) | LLM directives / fallbacks |
|---|---|---|---|---|---|---|
| Normal | 4 | 2 | 0 | 0 | 50% [15%, 85%] | 0 / 0 |

Small samples cannot establish a difficulty curve. Time-cap resource score picks are not victories.

| Seed/team | First exploration/scout s | First combat s | First wave s | Longest wave gap s | Idle worker % | Food depleted s | Pop capped s | No military cost affordable s | Proofs / group decisions / adjustments | Cast success / attempts | Observed s |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 13061/Player1 Normal | 0.0 | 298.0 | 331.4 | 331.4 | 2.1 | 0.0 | 62.8 | 599.4 | 1/6/0 | 13/102 | 821.6 |
| 13061/Player2 Normal | 0.0 | 355.9 | never observed | 821.6 | 3.6 | 0.0 | 2.1 | 756.3 | 0/0/0 | 0/0 | 821.6 |
| 13061/Player1 Normal | 0.0 | 319.3 | 319.3 | 319.3 | 2.0 | 0.0 | 11.8 | 410.4 | 0/0/0 | 8/106 | 506.5 |
| 13061/Player2 Normal | 0.0 | 331.0 | 312.9 | 312.9 | 1.2 | 0.0 | 0.0 | 428.6 | 0/0/0 | 0/0 | 506.5 |

Idle worker ratio is weighted by active, ungarrisoned worker-seconds. Food depletion means no Food node remains anywhere on the authoritative map; it is observer telemetry, not knowledge supplied to the bot. Affordable military cost considers current age and stockpiles, not production prerequisites/queues/population. These are separate indicators, not a diagnosed cause. Exploration/scout includes resource-discovery worker moves as well as early/objective scouting in repaired code; zero can mean an immediate opening exploration. Baseline code did not explore with idle workers, so this event is not a like-for-like early-scout latency comparison. Proof group decisions count successful reservation ticks; casts count requests accepted by the existing host plan path. Never-observed events are not zero seconds.

| UTC end | Unity | Version | Data fingerprint |
|---|---|---|---|
| 2026-11-06T13:34:24.7352129Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:17714f3a9a04eab5c936577bd7005c626cc5ff974a778a8e1d8deb26337100f4 |
| 2026-11-06T13:35:38.8698758Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:17714f3a9a04eab5c936577bd7005c626cc5ff974a778a8e1d8deb26337100f4 |
