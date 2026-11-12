# NumerForge — Evaluation v2 (A7)

Date: 2026-11-12 16:21:38 · Model: `gpt-6-luna` · Prompts: 1 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / None% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | None% / None% / None% |
| Held-out prompts / their tool F1 | 0 / None% |
| Plans produced / schema-valid | 0 / None% |
| Plan valid before / after the validator loop | None% / None% |
| Invalid-action rate (rejected / validated actions) | None% (0/0) |
| Numbers in replies found in tool data (lower bound) | None% of 0 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 3209.19 / 3209.19 / 3209.19 |
| Cost per scenario with setup (mean) / total (USD) | 0.000127 / 0.0001 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Clarify | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| HO-TR-11 | clarify (clarify) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3209.19 | FALSE |
