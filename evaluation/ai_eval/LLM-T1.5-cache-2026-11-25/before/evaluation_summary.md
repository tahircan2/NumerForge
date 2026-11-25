# NumerForge — Evaluation v2 (A7)

Date: 2026-11-25 22:33:51 · Model: `gpt-6-luna` · Prompts: 6 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / 100.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | 37.53% / 100.0% / 46.45% |
| Held-out prompts / their tool F1 | 4 / 46.45% |
| Plans produced / schema-valid | 3 / 100.0% |
| Plan valid before / after the validator loop | 100.0% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/4) |
| Numbers in replies found in tool data (lower bound) | 100.0% of 6 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 2901.28 / 4499.61 / 4752.94 |
| Cost per scenario with setup (mean) / total (USD) | 0.000904 / 0.0054 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 6) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Knowledge | 100.0% |
| LiveState | 100.0% |
| Plan | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| TR-K1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4752.94 | UNKNOWN |
| TR-L1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 2/2 | TRUE | 3739.61 | UNKNOWN |
| TR-P1 | plan (plan) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 2/2 | TRUE | 2956.13 | UNKNOWN |
| TR-P3 | plan (plan) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 0/0 | TRUE | 2846.43 | UNKNOWN |
| EN-K3 | answer (answer) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | FALSE | N/A | `N/A` | 2/2 | TRUE | 1827.38 | UNKNOWN |
| EN-P2 | plan (plan) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 0/0 | TRUE | 2077.76 | UNKNOWN |
