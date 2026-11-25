# NumerForge — Evaluation v2 (A7)

Date: 2026-11-25 22:50:32 · Model: `gpt-5.4-mini` · Prompts: 1 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 100.0% / 100.0% / None% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | None% / None% / None% |
| Held-out prompts / their tool F1 | 0 / None% |
| Plans produced / schema-valid | 1 / 100.0% |
| Plan valid before / after the validator loop | 100.0% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/2) |
| Numbers in replies found in tool data (lower bound) | 100.0% of 1 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 5966.84 / 5966.84 / 5966.84 |
| Cost per scenario with setup (mean) / total (USD) | 0.007499 / 0.0075 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 1) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Plan | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| FX-3 | plan (plan) | `get_army_status,get_visible_enemies,get_build_sites,get_recent_events,get_weather_forecast,search_game_knowledge` | TRUE | TRUE | `VALID` | 1/1 | TRUE | 5966.84 | UNKNOWN |
