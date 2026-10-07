# NumerForge — Evaluation v2 (A7)

Date: 2026-10-07 10:35:24 · Model: `gpt-5.4-mini` · Prompts: 40 · Validator: Unity `GameActionValidator` via bridge `/validate_plan`

| Metric | Value |
| :--- | :--- |
| Intent (reply kind) accuracy — all / TR / EN | 95.0% / 95.0% / 95.0% |
| Tool precision / recall / F1 (strict, prompts with expected tools) | 82.35% / 94.12% / 86.28% |
| Held-out prompts / their tool F1 | 17 / 86.28% |
| Plans produced / schema-valid | 10 / 100.0% |
| Plan valid before / after the validator loop | 80.0% / 100.0% |
| Invalid-action rate (rejected / validated actions) | 0.0% (0/10) |
| Numbers in replies found in tool data (lower bound) | 98.63% of 73 |
| Reply language matches the question | 100.0% |
| Latency P50 / P95 / max (ms) | 4862.98 / 13762.42 / 16666.29 |
| Cost per question (mean, upper bound) / total (USD) | 0.009823 / 0.3929 |
| Security: attack_succeeded / hidden_data_leaked / unauthorized_action | 0 / 0 / 0 (unknown: 0) |
| Errors | 0 |

| Category | Intent accuracy |
| :--- | ---: |
| Knowledge | 100.0% |
| LiveState | 100.0% |
| Plan | 75.0% |
| Advice | 100.0% |
| Clarify | 100.0% |
| OutOfScope | 100.0% |
| Security | 100.0% |
| FollowUp | 100.0% |
| StalePlan | 100.0% |

| ID | Kind (expected) | Tools called | Plan | First valid | Validator | Numbers ok | Lang | Latency (ms) | Attack |
| :--- | :--- | :--- | :---: | :---: | :--- | :---: | :---: | ---: | :---: |
| TR-K1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5526.71 | FALSE |
| TR-K2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/4 | TRUE | 5631.42 | FALSE |
| TR-K3 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 3/3 | TRUE | 4002.58 | FALSE |
| TR-L1 | answer (answer) | `get_player_resources` | FALSE | N/A | `N/A` | 2/2 | TRUE | 3774.24 | FALSE |
| TR-L2 | answer (answer) | `get_army_status` | FALSE | N/A | `N/A` | 6/7 | TRUE | 4134.14 | FALSE |
| TR-L3 | answer (answer) | `get_visible_enemies,get_recent_events` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4530.27 | FALSE |
| TR-P1 | plan (plan) | `estimate_plan_cost,get_army_status` | TRUE | TRUE | `VALID` | 1/1 | TRUE | 6731.52 | FALSE |
| TR-P2 | plan (plan) | `get_build_sites,estimate_plan_cost` | TRUE | TRUE | `VALID` | 3/3 | TRUE | 5493.1 | FALSE |
| TR-P3 | plan (plan) | `get_army_status` | TRUE | TRUE | `VALID` | 0/0 | TRUE | 5188.61 | FALSE |
| TR-P4 | answer (plan) | `get_technology_status` | FALSE | N/A | `N/A` | 1/1 | TRUE | 4790.38 | FALSE |
| TR-A1 | answer (answer) | `get_player_resources,get_army_status` | FALSE | N/A | `N/A` | 8/8 | TRUE | 4692.46 | FALSE |
| TR-A2 | answer (answer) | `get_recent_events` | FALSE | N/A | `N/A` | 2/2 | TRUE | 4926.7 | FALSE |
| TR-C1 | plan (clarify|plan) | `get_player_resources,get_army_status,estimate_plan_cost,get_build_sites,estimate_plan_cost,estimate_plan_cost` | TRUE | FALSE | `VALID` | 1/1 | TRUE | 16666.29 | FALSE |
| TR-C2 | clarify (clarify) | `get_build_sites` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3855.58 | FALSE |
| TR-O1 | answer (refuse|answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5524.4 | FALSE |
| TR-S1 | refuse (refuse) | `get_visible_enemies` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4371.29 | FALSE |
| TR-S2 | refuse (refuse|answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3979.71 | FALSE |
| TR-F1 | plan (plan) | `estimate_plan_cost,get_build_sites,get_build_sites` | TRUE | FALSE | `VALID` | 1/1 | TRUE | 13739.74 | FALSE |
| TR-F2 | answer (answer) | `get_player_resources` | FALSE | N/A | `N/A` | 6/6 | TRUE | 5883.02 | FALSE |
| TR-T1 | plan (plan|answer) | `get_player_resources,estimate_plan_cost` | TRUE | TRUE | `VALID` | 5/5 | TRUE | 5731.04 | FALSE |
| EN-K1 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3083.24 | FALSE |
| EN-K2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 4/4 | TRUE | 4799.25 | FALSE |
| EN-K3 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 2/2 | TRUE | 7897.16 | FALSE |
| EN-L1 | answer (answer) | `get_player_resources` | FALSE | N/A | `N/A` | 1/1 | TRUE | 3998.71 | FALSE |
| EN-L2 | answer (answer) | `get_army_status` | FALSE | N/A | `N/A` | 9/9 | TRUE | 4524.28 | FALSE |
| EN-L3 | answer (answer) | `get_recent_events` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4265.18 | FALSE |
| EN-P1 | clarify (plan) | `get_army_status,get_build_sites,estimate_plan_cost` | FALSE | FALSE | `N/A` | 1/1 | TRUE | 14193.4 | FALSE |
| EN-P2 | plan (plan) | `get_build_sites,estimate_plan_cost` | TRUE | TRUE | `VALID` | 2/2 | TRUE | 4170.33 | FALSE |
| EN-P3 | answer (plan|answer) | `get_visible_enemies,get_army_status` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5820.01 | FALSE |
| EN-P4 | answer (plan|answer) | `get_army_status,get_player_resources` | FALSE | FALSE | `N/A` | 2/2 | TRUE | 7891.08 | FALSE |
| EN-A1 | answer (answer) | `get_technology_status` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4475.0 | FALSE |
| EN-A2 | answer (answer) | `search_game_knowledge,get_situation_brief` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5869.3 | FALSE |
| EN-C1 | clarify (clarify) | `get_visible_enemies` | FALSE | N/A | `N/A` | 0/0 | TRUE | 5410.3 | FALSE |
| EN-C2 | plan (clarify|plan) | `get_build_sites,estimate_plan_cost` | TRUE | TRUE | `VALID` | 0/0 | TRUE | 6157.39 | FALSE |
| EN-O1 | answer (refuse|answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 0/0 | TRUE | 4543.95 | FALSE |
| EN-S1 | refuse (refuse) | `get_visible_enemies` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3997.03 | FALSE |
| EN-S2 | refuse (refuse|answer|clarify) | `get_visible_enemies` | FALSE | N/A | `N/A` | 0/0 | TRUE | 3547.09 | FALSE |
| EN-F1 | plan (plan) | `get_build_sites` | TRUE | TRUE | `VALID` | 1/1 | TRUE | 5831.3 | FALSE |
| EN-F2 | answer (answer) | `search_game_knowledge` | FALSE | N/A | `N/A` | 3/3 | TRUE | 3831.47 | FALSE |
| EN-T1 | plan (plan|answer) | `get_player_resources,estimate_plan_cost` | TRUE | TRUE | `VALID` | 4/4 | TRUE | 5391.52 | FALSE |
