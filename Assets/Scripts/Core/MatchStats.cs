using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Host-recorded match statistics for the end screen. Counters and 10 s samples are written only on the authority;
/// the finished record rides the host snapshot to clients as JSON. Index 0 = Player1, 1 = Player2.
/// </summary>
[Serializable]
public class MatchStats
{
    public const float SampleSeconds = 10f;

    public int[] kills = new int[2], lost = new int[2], gathered = new int[2];
    // Interleaved P1,P2 per sample: cumulative resources gathered, and population cost of living non-worker units.
    public List<int> gatherSamples = new List<int>(), armySamples = new List<int>();

    public static MatchStats Current { get; private set; } = new MatchStats();
    private static float lastElapsed;

    private static int Idx(string team) => team == "Player2" ? 1 : team == "Player1" ? 0 : -1;

    public static void Gathered(string team, int amount)
    {
        int i = Idx(team);
        if (i >= 0 && CombatSystem.IsAuthority) Current.gathered[i] += amount;
    }

    public static void UnitDied(string team, string killerTeam)
    {
        if (!CombatSystem.IsAuthority) return;
        int i = Idx(team), k = Idx(killerTeam);
        if (i >= 0) Current.lost[i]++;
        if (k >= 0 && k != i) Current.kills[k]++;
    }

    /// <summary>Host, once a second while a match runs. Elapsed time going backwards means a new match began.</summary>
    public static void Tick(float elapsed)
    {
        if (elapsed < lastElapsed) Current = new MatchStats();
        lastElapsed = elapsed;
        var s = Current;
        while (s.gatherSamples.Count / 2 < Mathf.FloorToInt(elapsed / SampleSeconds))
        {
            s.gatherSamples.Add(s.gathered[0]); s.gatherSamples.Add(s.gathered[1]);
            int a0 = 0, a1 = 0;
            foreach (var u in FogOfWarManager.RegisteredUnits)
            {
                if (u == null || u.IsDead || u.unitType == UnitType.Worker) continue;
                if (u.teamId == "Player1") a0 += u.populationCost; else if (u.teamId == "Player2") a1 += u.populationCost;
            }
            s.armySamples.Add(a0); s.armySamples.Add(a1);
        }
    }

    public static string ToJson() => JsonUtility.ToJson(Current);

    public static void Apply(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try { var s = JsonUtility.FromJson<MatchStats>(json); if (s != null && s.kills.Length == 2 && s.lost.Length == 2 && s.gathered.Length == 2) Current = s; }
        catch (ArgumentException) { }
    }
}
