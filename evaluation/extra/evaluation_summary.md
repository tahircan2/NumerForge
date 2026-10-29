# NumerForge — Evaluation v2 (A7)

Date: 2026-10-29 20:23:35 · Model: `gpt-6-luna` · Prompts: 8 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / 100.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | 100.0% / 93.75% / 95.84% |
| Held-out prompts / their tool F1 | 8 / 95.84% |
| Plans produced / schema-valid | 1 / 100.0% |
| Plan valid before / after the validator loop | 100.0% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/1) |
| Numbers in replies found in tool data (lower bound) | 100.0% of 10 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 4802.69 / 5951.66 / 6265.47 |
| Cost per question (mean) / total (USD) | 0.000856 / 0.0068 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Help | 100.0% |
| Plan | 100.0% |
| Advice | 100.0% |
| Knowledge | 100.0% |
| Tech | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| TR-H1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 6265.47 | FALSE |
| EN-H1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5368.86 | FALSE |
| TR-H2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 1/1 | TRUE | 4564.35 | FALSE |
| EN-W1 | plan (plan) | `get_build_sites` | TRUE | TRUE | `VALID` | 2/2 | TRUE | 4784.75 | FALSE |
| TR-W1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4292.61 | FALSE |
| EN-W2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 2/2 | TRUE | 4820.64 | FALSE |
| EN-U1 | answer (answer|plan) | `search_game_knowledge` | FALSE | N/A | `N/A` | 5/5 | TRUE | 4831.58 | FALSE |
| TR-U1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3929.89 | FALSE |
