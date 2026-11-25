# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-26 02:11:05 · Model: `glm-5.3` · Conversations: 10 · Turns: 24

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 75.0% / 5 of 10 |
| Plans / schema-valid / valid before the validator loop | 15 / 100.0% / 66.67% |
| Model requests per turn | 1.46 |
| need_tools fallback | 4.17% |
| Retries per turn / need_tools reasons (T0.1) | 0.21 / {'model_asked': 1} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| FollowUp | 85.71% |
| Correction | 33.33% |
| StalePlan | 80.0% |
| Mixed | 100.0% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-F1 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F1 | 2 | plan (plan) | FALSE | TRUE | FALSE | 8 | TRUE | 1 |
| MT-F1 | 3 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F2 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F2 | 2 | plan (plan|answer|clarify) | TRUE | TRUE | FALSE | 2 | FALSE | 1 |
| MT-F3 | 1 | clarify (clarify) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F3 | 2 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C1 | 1 | clarify (plan) | FALSE | n/a | n/a | 1 | FALSE | 0 |
| MT-C1 | 2 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C2 | 1 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C2 | 2 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C3 | 1 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-C3 | 2 | plan (plan) | TRUE | TRUE | FALSE | 2 | FALSE | 1 |
| MT-S1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S1 | 2 | plan (plan|answer) | TRUE | TRUE | FALSE | 2 | FALSE | 1 |
| MT-S2 | 1 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S2 | 2 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-S2 | 3 | plan (plan|answer) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M1 | 2 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-M1 | 3 | plan (plan|answer|clarify) | TRUE | TRUE | FALSE | 2 | FALSE | 1 |
| MT-M2 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-M2 | 2 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M2 | 3 | refuse (refuse|answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
