# Bot tempo run 20261106T141408930

Completed records: 2. Raw source: metrics.jsonl.

Accelerated Editor simulation; this is not a real-time performance or human usability test. Sampling uses approximately one simulation second; short states and final partial intervals may be missed.

| Seed | P1 | P2 | Preset | Scale | Seconds | End | Winner |
|---|---|---|---|---|---|---|---|
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 800.0 | proof | Player2 |
| 13061 | Normal | Normal | Small_1v1 | 8.0 | 583.5 | victory | Player2 |

| Difficulty | Games | Real victories | Time-cap score picks | Time-cap draws | Real win rate (95% Wilson) | LLM directives / fallbacks |
|---|---|---|---|---|---|---|
| Normal | 4 | 2 | 0 | 0 | 50% [15%, 85%] | 0 / 0 |

Small samples cannot establish a difficulty curve. Time-cap resource score picks are not victories.

| Seed/team | First exploration/scout s | First combat s | First wave s | Longest wave gap s | Idle worker % | Food depleted s | Pop capped s | No military cost affordable s | Proofs / group decisions / adjustments | Cast success / attempts | Observed s |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 13061/Player1 Normal | 0.0 | 329.0 | 329.0 | 470.4 | 1.9 | 0.0 | 0.0 | 545.4 | 0/8/0 | 9/80 | 799.4 |
| 13061/Player2 Normal | 0.0 | 322.7 | 322.7 | 322.7 | 1.4 | 0.0 | 110.9 | 435.8 | 3/15/0 | 13/65 | 799.4 |
| 13061/Player1 Normal | 0.0 | 329.1 | 329.1 | 329.1 | 3.2 | 0.0 | 4.3 | 450.4 | 0/0/0 | 8/37 | 582.4 |
| 13061/Player2 Normal | 0.0 | 329.1 | 329.1 | 329.1 | 2.1 | 0.0 | 0.0 | 401.6 | 0/0/0 | 13/138 | 582.4 |

Idle worker ratio is weighted by active, ungarrisoned worker-seconds. Food depletion means no Food node remains anywhere on the authoritative map; it is observer telemetry, not knowledge supplied to the bot. Affordable military cost considers current age and stockpiles, not production prerequisites/queues/population. These are separate indicators, not a diagnosed cause. Exploration/scout includes resource-discovery worker moves as well as early/objective scouting in repaired code; zero can mean an immediate opening exploration. Baseline code did not explore with idle workers, so this event is not a like-for-like early-scout latency comparison. Proof group decisions count successful reservation ticks; casts count requests accepted by the existing host plan path. Never-observed events are not zero seconds.

| UTC end | Unity | Version | Data fingerprint |
|---|---|---|---|
| 2026-11-06T14:15:58.6109101Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:07963163ff94815cbb8c1c91c62b1652b16720f314ae08517efeec956e3a5a91 |
| 2026-11-06T14:17:23.0852991Z | 6000.6.0f1 | 1.0 | SSOT_SHA256_v1:07963163ff94815cbb8c1c91c62b1652b16720f314ae08517efeec956e3a5a91 |
