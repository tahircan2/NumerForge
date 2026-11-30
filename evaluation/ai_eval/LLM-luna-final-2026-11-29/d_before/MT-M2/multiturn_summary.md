# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 21:07:04 · Model: `gpt-6-luna` · Conversations: 1 · Turns: 3

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 66.67% / 0 of 1 |
| Plans / schema-valid / valid before the validator loop | 1 / 100.0% / 0.0% |
| Model requests per turn | 1.33 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0.33 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| Mixed | 66.67% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-M2 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-M2 | 2 | plan (plan) | FALSE | TRUE | FALSE | 2 | FALSE | 1 |
| MT-M2 | 3 | refuse (refuse|answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
