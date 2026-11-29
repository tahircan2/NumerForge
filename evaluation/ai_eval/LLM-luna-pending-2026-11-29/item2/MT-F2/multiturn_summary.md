# NumerForge — Multi-turn evaluation (T0.4)

Date: 2026-11-29 18:04:58 · Model: `gpt-6-luna` · Conversations: 1 · Turns: 2

| Metric | Value |
| :--- | :--- |
| Intent (turns) / conversations with every turn right | 100.0% / 1 of 1 |
| Plans / schema-valid / valid before the validator loop | 1 / 100.0% / 0.0% |
| Model requests per turn | 1.5 |
| need_tools fallback | 0.0% |
| Retries per turn / need_tools reasons (T0.1) | 0.5 / {} |
| Errors | 0 |

| Category | Intent |
| :--- | ---: |
| FollowUp | 100.0% |

| ID | Turn | Kind (expected) | Intent | Schema | First valid | Requests | Fallback | Retries |
| :--- | ---: | :--- | :---: | :---: | :---: | ---: | :---: | ---: |
| MT-F2 | 1 | answer (answer) | TRUE | n/a | n/a | 1 | FALSE | 0 |
| MT-F2 | 2 | plan (plan|answer|clarify) | TRUE | TRUE | FALSE | 2 | FALSE | 1 |
