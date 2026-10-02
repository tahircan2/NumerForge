# Bot arena summary (A6-04)

Matches: 3 (time-cap decisions: 1). Draw counts ½. Source: `evaluation/bot_arena/results.csv`.

| Difficulty | Matches | Win rate |
|---|---|---|
| Easy | 2 | 0% |
| Normal | 3 | 67% |
| Hard | 1 | 100% |

Regression check Easy < Normal < Hard: **PASS** (3 matches only — owner stopped the run; regenerate with
`BotArenaRunner.Run("Easy,Normal,Hard", 4)` then `BotArenaRunner.Summary()` for a larger sample).
