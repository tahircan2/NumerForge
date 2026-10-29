# NumerForge — Evaluation v2 (A7)

Date: 2026-10-29 20:32:13 · Model: `gpt-6-luna` · Prompts: 8 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 75.0% / 75.0% / 75.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | 45.82% / 75.0% / 54.17% |
| Held-out prompts / their tool F1 | 4 / 54.17% |
| Plans produced / schema-valid | 3 / 100.0% |
| Plan valid before / after the validator loop | 66.67% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/3) |
| Numbers in replies found in tool data (lower bound) | 90.0% of 10 |
| Reply language matches the question | 87.5% |
| Latency P50 / P95 / max (ms) | 6449.21 / 12078.34 / 12134.66 |
| Cost per question (mean) / total (USD) | 0.001012 / 0.0081 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Plan | 75.0% |
| Clarify | 100.0% |
| FollowUp | 50.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| TR-P1 | plan (plan) | `get_player_resources,get_army_status,estimate_plan_cost` | TRUE | TRUE | `VALID` | 3/3 | TRUE | 6339.41 | FALSE |
| TR-P3 | answer (plan) | `get_army_status,get_army_status` | FALSE | FALSE | `N/A` | 2/2 | TRUE | 9032.57 | FALSE |
| TR-C2 | clarify (clarify) | `get_build_sites` | FALSE | N/A | `N/A` | 0/0 | FALSE | 6559.01 | FALSE |
| TR-F1 | plan (plan) | `get_player_resources,get_army_status,get_visible_enemies,get_build_sites,estimate_plan_cost,estimate_plan_cost` | TRUE | FALSE | `VALID` | 3/3 | TRUE | 11973.74 | FALSE |
| EN-P2 | plan (plan) | `get_build_sites,get_player_resources,get_army_status` | TRUE | TRUE | `VALID` | 0/0 | TRUE | 5925.66 | FALSE |
| EN-P4 | answer (plan|answer) | `get_army_status,get_technology_status,get_army_status` | FALSE | FALSE | `N/A` | 1/1 | TRUE | 12134.66 | FALSE |
| EN-C1 | clarify (clarify) | `get_army_status` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4764.45 | FALSE |
| EN-F1 | clarify (plan) | `get_player_resources` | FALSE | N/A | `N/A` | 0/1 | TRUE | 4185.68 | FALSE |
