# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 18:06:00 · Model: `gpt-6-luna` · Conversations: 1 · Turns: 2

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 0.0% / 0 of 1 |
| Plans / schema-valid / valid before the validator loop | 1 / 100.0% / 100.0% |
| Model requests per turn | 1 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0 / {} |
| Errors | 1 |

| Category | Intent |
| :--- | ---: |
| Correction | 0.0% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-C1 | 1 | error (plan) | FALSE | n/a | n/a | n/a | n/a | n/a |
| MT-C1 | 2 | plan (plan) | FALSE | TRUE | TRUE | 1 | FALSE | 0 |
