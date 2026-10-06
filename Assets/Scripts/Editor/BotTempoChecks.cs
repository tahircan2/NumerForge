#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class BotTempoChecks
{
    [MenuItem("NumerForge/Checks/Bot tempo measurements")]
    public static void Run()
    {
        var data = new BotArena.TeamMetrics { team = "Player1", difficulty = "Normal" };
        data.Sample(5, 5, 2, 1, false, false, false, false, 0);
        data.Sample(10, 5, 4, 0, true, true, true, true, 1);
        Check(data.samples == 2 && data.observedSeconds == 10 && data.workerSeconds == 30 && data.idleWorkerSeconds == 5,
            "Idle ratio uses worker-seconds, not the last sample's worker count.");
        Check(data.foodDepletedSeconds == 5 && data.populationCappedSeconds == 5 && data.noMilitaryAffordableSeconds == 5,
            "Economic blockers accumulate duration independently.");
        Check(data.firstCombatSeconds == 10 && data.firstWaveSeconds == 10 && data.longestWaveGapSeconds == 10,
            "Opening no-wave time is included; contact and first wave are separate.");
        data.Sample(12, 2, 0, 0, false, false, false, false, 1);
        data.Sample(100, 0, 99, 99, true, true, true, true, 2);
        Check(data.observedSeconds == 12 && data.samples == 3 && data.waves == 1 && data.firstCombatSeconds == 10,
            "Paused/zero duration does not contaminate samples or first events.");
        var row = new BotArena.MatchMetrics { runId = "test", reason = "timeout", winner = "Player1", seed = 42,
            timeScale = 4, maxMinutes = 25, player1 = data };
        var copy = JsonUtility.FromJson<BotArena.MatchMetrics>(JsonUtility.ToJson(row));
        Check(copy.reason == "timeout" && copy.winner == "Player1" && copy.runId == "test" && copy.player1.idleWorkerSeconds == 5,
            "Time-cap tiebreak identity remains distinct from victory in native JSON output.");
        Debug.Log("[BotTempoChecks] PASS");
    }
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
#endif
