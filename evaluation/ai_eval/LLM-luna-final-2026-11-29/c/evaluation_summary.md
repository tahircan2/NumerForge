# NumerForge — Evaluation v2 (A7)

Date: 2026-11-29 21:06:29 · Model: `gpt-6-luna` · Prompts: 2 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / 100.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | None% / None% / None% |
| Held-out prompts / their tool F1 | 0 / None% |
| Plans produced / schema-valid | 2 / 100.0% |
| Plan valid before / after the validator loop | 100.0% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/3) |
| Numbers in replies found in tool data (lower bound) | 100.0% of 4 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 2825.53 / 3056.91 / 3082.62 |
| Cost per scenario with setup (mean) / total (USD) | 0.000513 / 0.001 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| TwoProblems | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| T11-A | plan (plan|clarify|answer) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 3/3 | TRUE | 3082.62 | FALSE |
| T11-B | plan (plan|clarify) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 1/1 | TRUE | 2568.45 | FALSE |
