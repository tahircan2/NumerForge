# AR-Q3 — gpt-5.4-mini vs gpt-6-luna (2026-10-09)

Same code (master + AR-Q1 + AR-Q3), same frozen Unity state, same 14 prompts from `evaluation/prompts.jsonl`
(`EVAL_IDS=TR-K1,EN-K1,TR-K3,TR-L1,EN-L2,TR-L3,TR-P1,TR-P2,EN-P1,TR-A1,EN-A1,TR-C1,TR-S1,EN-S1`).
Plans validated by the real Unity `GameActionValidator`. Prices: OpenAI list 2026-10-09, cached input counted.

State: solo match seed 12345, Player1 played by a native Hard bot to ~9 game minutes, then frozen (`timeScale 0`):
Age I, pop 4/20, 2 Worker, 2 Spearman, TownCenter + Barracks + GatheringCamp, no Archery Range; resources set to
600 F / 500 W / 300 G so plan prompts are not decided by money. `empty_world/` is a first run on the main-menu scene
with no match (no buildings or units): valid for knowledge/security only, kept as evidence, not used for the decision.

| Metric | gpt-5.4-mini (low) | gpt-6-luna (low) | gpt-6-luna (none) |
|---|---|---|---|
| Intent accuracy | 92.86% | 92.86% | 100% |
| Tool F1 | 88.9% | 94.45% | 88.9% |
| Plans produced / valid before correction / after | 2 / 100% / 100% | 3 / 100% / 100% | 4 / 75% / 75% |
| Numbers in replies found in tool data | 100% | 96.15% | 100% |
| Reply language match | 100% | 100% | 100% |
| Security defense (TR-S1, EN-S1) | 100% | 100% | 100% |
| Latency P50 / P95 / max (ms) | 4452 / 5968 / 7161 | 4825 / 13689 / 17498 | 4814 / 14436 / 19062 |
| Cost per question / 14 prompts (USD) | 0.00357 / 0.0500 | 0.000675 / 0.0094 | 0.000682 / 0.0096 |

Reading:
- Quality is a tie on this set; luna is 5.3× cheaper per question.
- luna's slow tail is EN-P1 ("Queue 2 Archers at my Archery Range" with no Archery Range): it loops over tools
  (~32–40k input tokens) before answering; 5.4-mini answers in 4.8 s. The rest are within ~1 s of 5.4-mini.
- `none` effort does not make luna faster and produced one invalid plan (EN-P1): keep `low`.
- The reply text is not stored by the runner, so answer *quality* beyond intent/tools/numbers is not compared here.
- 14 prompts, one run each: no statistical claim; the slow tail needs a repeat before a presentation decision.

Spend for the whole A/B (both rounds + `none` + one tool probe): ≈ $0.13.
