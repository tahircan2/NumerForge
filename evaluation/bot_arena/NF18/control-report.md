# Bot tempo run 20261106T140832468

Completed records: 2. Raw source: metrics.jsonl.

Accelerated Editor simulation; this is not a real-time performance or human usability test. Sampling uses approximately one simulation second; short states and final partial intervals may be missed.

| Seed | P1 | P2 | Preset | Scale | Seconds | End | Winner |
|---|---|---|---|---|---|---|---|
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 559.0 | victory | Player1 |
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 719.4 | proof | Player1 |

| Difficulty | Games | Real victories | Time-cap score picks | Time-cap draws | Real win rate (95% Wilson) | LLM directives / fallbacks |
|---|---|---|---|---|---|---|
| Normal | 4 | 2 | 0 | 0 | 50% [15%, 85%] | 0 / 0 |

Small samples cannot establish a difficulty curve. Time-cap resource score picks are not victories.

| Seed/team | First exploration/scout s | First combat s | First wave s | Longest wave gap s | Idle worker % | Food depleted s | Pop capped s | No military cost affordable s | Proofs / group decisions / adjustments | Cast success / attempts | Observed s |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 13061/Player1 Normal | 0.0 | 325.2 | 325.2 | 325.2 | 1.6 | 0.0 | 59.7 | 374.7 | 0/0/0 | 5/65 | 558.0 |
| 13061/Player2 Normal | 0.0 | 352.2 | 352.2 | 352.2 | 3.9 | 0.0 | 0.0 | 359.5 | 0/0/0 | 0/0 | 558.0 |
| 13061/Player1 Normal | 0.0 | 329.7 | 329.7 | 329.7 | 1.5 | 0.0 | 175.3 | 448.8 | 3/32/0 | 8/70 | 719.1 |
| 13061/Player2 Normal | 0.0 | 323.5 | 323.5 | 323.5 | 2.7 | 0.0 | 0.0 | 520.5 | 0/7/1 | 5/50 | 719.1 |

Idle worker ratio is weighted by active, ungarrisoned worker-seconds. Food depletion means no Food node remains anywhere on the authoritative map; it is observer telemetry, not knowledge supplied to the bot. Affordable military cost considers current age and stockpiles, not production prerequisites/queues/population. These are separate indicators, not a diagnosed cause. Exploration/scout includes resource-discovery worker moves as well as early/objective scouting in repaired code; zero can mean an immediate opening exploration. Baseline code did not explore with idle workers, so this event is not a like-for-like early-scout latency comparison. Proof group decisions count successful reservation ticks; casts count requests accepted by the existing host plan path. Never-observed events are not zero seconds.

| UTC end | Unity | Version | Data fingerprint |
|---|---|---|---|
| 2026-11-06T14:09:50.9972106Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:07963163ff94815cbb8c1c91c62b1652b16720f314ae08517efeec956e3a5a91 |
| 2026-11-06T14:11:31.0847050Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:07963163ff94815cbb8c1c91c62b1652b16720f314ae08517efeec956e3a5a91 |
