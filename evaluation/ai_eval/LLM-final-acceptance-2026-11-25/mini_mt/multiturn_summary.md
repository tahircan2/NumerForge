# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-25 22:49:28 · Model: `gpt-5.4-mini` · Conversations: 5 · Turns: 12

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 58.33% / 1 of 5 |
| Plans / schema-valid / valid before the validator loop | 7 / 100.0% / 100.0% |
| Model requests per turn | 1 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| FollowUp | 60.0% |
| Correction | 0.0% |
| StalePlan | 100.0% |
| Mixed | 66.67% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-F1 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F1 | 2 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-F1 | 3 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F2 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F2 | 2 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C1 | 1 | answer (plan) | FALSE | n/a | n/a | 1 | FALSE | 0 |
| MT-C1 | 2 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S1 | 2 | plan (plan|answer) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M1 | 2 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-M1 | 3 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
