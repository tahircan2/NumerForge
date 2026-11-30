# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 21:04:14 · Model: `gpt-6-luna` · Conversations: 1 · Turns: 3

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 100.0% / 1 of 1 |
| Plans / schema-valid / valid before the validator loop | 2 / 100.0% / 100.0% |
| Model requests per turn | 1 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| Mixed | 100.0% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-M1 | 1 | plan (plan) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
| MT-M1 | 2 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-M1 | 3 | plan (plan|answer|clarify) | TRUE | TRUE | TRUE | 1 | FALSE | 0 |
