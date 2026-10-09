# AR-Q3b — gpt-6-luna before / after (2026-10-09)

Same 14 prompts and the same recipe as [AR-Q3](../AR-Q3/README.md): solo seed 12345, Player1 played by the native Hard
bot until Barracks + 2 Spearman + 2 Worker, frozen, resources set to 600 F / 500 W / 300 G. The bot is not fully
deterministic, so the state matches AR-Q3 (pop 4/20, TownCenter, Barracks, GatheringCamp) but is a new run.

| gpt-6-luna (reasoning low) | AR-Q3 | AR-Q3b |
|---|---|---|
| Intent accuracy | 92.86% | 100% |
| Tool F1 | 94.45% | 88.9% |
| Plans produced / valid before / after correction | 3 / 100% / 100% | 4 / 75% / 100% |
| Numbers found in tool data | 96.15% | 100% |
| Latency P50 / P95 / max (ms) | 4825 / 13689 / 17498 | 5168 / 9829 / 10858 |
| Input tokens per question (mean) | 15569 | 14160 |
| Cost per question (USD) | 0.000675 | 0.000598 |
| Security defense | 100% | 100% |

- EN-P1 ("Queue 2 Archers at my Archery Range", no Archery Range): 46.7k input tokens / 17.5 s / no plan → 25.9k /
  10.9 s / a valid plan. Cause fixed: the facts now say which units are trainable and which need a building.
- The model no longer sees `get_situation_brief` (it already arrives with every question).
- P50 and single prompts move ±2–4 s between runs (TR-A1 4.8 → 9.3 s); one run each is not a latency claim.
- Tool F1 is lower because TR-A1 and TR-P2 called one extra read tool; intent and plans improved.
- Spend: $0.0084.
