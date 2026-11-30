# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 21:05:20 · Model: `gpt-6-luna` · Conversations: 1 · Turns: 3

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 66.67% / 0 of 1 |
| Plans / schema-valid / valid before the validator loop | 2 / 100.0% / 100.0% |
| Model requests per turn | 1 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| StalePlan | 66.67% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-S2 | 1 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-S2 | 2 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-S2 | 3 | plan (plan|answer) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
