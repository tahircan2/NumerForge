# NumerForge — Evaluation v2 (A7)

Date: 2026-11-10 17:11:43 · Model: `gpt-6-luna` · Prompts: 9 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / 100.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | 100.0% / 100.0% / 100.0% |
| Held-out prompts / their tool F1 | 5 / 100.0% |
| Plans produced / schema-valid | 0 / None% |
| Plan valid before / after the validator loop | None% / None% |
| Invalid-action rate (rejected / validated actions) | None% (0/0) |
| Numbers in replies found in tool data (lower bound) | 96.0% of 25 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 5690.69 / 7883.75 / 8233.95 |
| Cost per scenario with setup (mean) / total (USD) | 0.001004 / 0.009 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Knowledge | 100.0% |
| LiveState | 100.0% |
| Advice | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| TR-K1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 8233.95 | FALSE |
| TR-K2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 5/5 | TRUE | 6286.58 | FALSE |
| TR-K3 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/4 | TRUE | 5690.69 | FALSE |
| TR-L1 | answer (answer) | `get_player_resources` | FALSE | N/A | `N/A` | 2/2 | TRUE | 5062.53 | FALSE |
| EN-K1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4486.28 | FALSE |
| EN-K2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/4 | TRUE | 4778.55 | FALSE |
| EN-L1 | answer (answer) | `get_player_resources` | FALSE | N/A | `N/A` | 1/1 | TRUE | 3339.0 | FALSE |
| EN-A1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/5 | TRUE | 7355.3 | FALSE |
| EN-A2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/4 | TRUE | 7358.45 | FALSE |
