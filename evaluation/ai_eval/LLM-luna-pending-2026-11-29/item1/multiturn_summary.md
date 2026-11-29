# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 17:56:08 · Model: `gpt-6-luna` · Conversations: 2 · Turns: 4

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 75.0% / 1 of 2 |
| Plans / schema-valid / valid before the validator loop | 4 / 100.0% / 100.0% |
| Model requests per turn | 1 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| Correction | 50.0% |
| StalePlan | 100.0% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-C2 | 1 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C2 | 2 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S1 | 2 | plan (plan|answer) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
