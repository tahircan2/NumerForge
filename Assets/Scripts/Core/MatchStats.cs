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

    // Coach and achievements (host-recorded, so they ride the same snapshot JSON). Interleaved P1,P2 per 10 s sample unless noted.
    public List<int> workerSamples = new List<int>(), idleWorkerSamples = new List<int>(), bankSamples = new List<int>();
    public int[] popBlockedSeconds = new int[2], workersLost = new int[2], buildingsLost = new int[2], farmFood = new int[2], opsMask = new int[2];
    public float[] ageIiAt = { -1f, -1f }, ageIiiAt = { -1f, -1f }; // match seconds, -1 = never
    // Losses per type (index = team * type count + type) so the AI can tell "lost earlier" from "never had".
    public int[] unitLosses = new int[2 * Enum.GetValues(typeof(UnitType)).Length];
    public int[] buildingLosses = new int[2 * Enum.GetValues(typeof(BuildingType)).Length];
    public int hypothesisMask;

    public static MatchStats Current { get; private set; } = new MatchStats();
    private static float lastElapsed;
    private static readonly int[] lastAge = { 1, 1 };

    private static int Idx(string team) => team == "Player2" ? 1 : team == "Player1" ? 0 : -1;
    private static bool CanRecord => CombatSystem.IsAuthority && GameVictoryManager.Instance?.IsGameEnded != true;

    public static void Gathered(string team, int amount)
    {
        int i = Idx(team);
        if (i >= 0 && CanRecord) Current.gathered[i] += amount;
    }

    public static void FarmGathered(string team, int amount)
    {
        int i = Idx(team);
        if (i >= 0 && CanRecord) Current.farmFood[i] += amount;
    }

    public static void OperationCast(string team, string op)
    {
        int i = Idx(team), bit = System.Array.IndexOf(OperationNames, op);
        if (i >= 0 && bit >= 0 && CanRecord) Current.opsMask[i] |= 1 << bit;
    }

    public static void BuildingLost(string team, BuildingType type)
    {
        int i = Idx(team);
        if (i < 0 || !CanRecord) return;
        Current.buildingsLost[i]++;
        Current.buildingLosses[i * (Current.buildingLosses.Length / 2) + (int)type]++;
    }

    public static int UnitsLost(string team, UnitType type) => Lost(Current.unitLosses, Idx(team), (int)type);
    public static int BuildingsLost(string team, BuildingType type) => Lost(Current.buildingLosses, Idx(team), (int)type);
    private static int Lost(int[] losses, int team, int type)
    {
        int per = losses != null ? losses.Length / 2 : 0;
        return team >= 0 && type < per ? losses[team * per + type] : 0;
    }

    public static readonly string[] OperationNames = { "ADD", "SUBTRACT", "MULTIPLY", "DIVIDE", "DERIVATIVE", "POWER", "MEASURE" };

    public static void UnitDied(string team, string killerTeam, UnitType type)
    {
        if (!CanRecord) return;
        int i = Idx(team), k = Idx(killerTeam);
        if (i >= 0 && type == UnitType.Worker) Current.workersLost[i]++;
        if (i >= 0) Current.unitLosses[i * (Current.unitLosses.Length / 2) + (int)type]++;
        if (i >= 0) Current.lost[i]++;
        if (k >= 0 && k != i) Current.kills[k]++;
    }

    /// <summary>Host, once a second while a match runs. Elapsed time going backwards means a new match began.</summary>
    public static void Tick(float elapsed)
    {
        if (!CanRecord) return;
        if (elapsed < lastElapsed) { Current = new MatchStats(); lastAge[0] = lastAge[1] = 1; }
        float dt = Mathf.Clamp(elapsed - lastElapsed, 0f, 2f);
        lastElapsed = elapsed;
        var s = Current;
        s.hypothesisMask = MatchModifiers.Mask;
        if (PlayerEconomy.Instance != null)
            for (int t = 0; t < 2; t++)
            {
                var eco = PlayerEconomy.Instance.GetEconomy(t == 0 ? "Player1" : "Player2");
                if (eco == null) continue;
                if (eco.currentPopulation >= eco.maxPopulation) s.popBlockedSeconds[t] += Mathf.RoundToInt(dt);
                if (eco.currentAge > lastAge[t])
                {
                    if (eco.currentAge >= 2 && s.ageIiAt[t] < 0f) s.ageIiAt[t] = elapsed;
                    if (eco.currentAge >= 3 && s.ageIiiAt[t] < 0f) s.ageIiiAt[t] = elapsed;
                    lastAge[t] = eco.currentAge;
                }
            }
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
            int w0 = 0, w1 = 0, i0 = 0, i1 = 0;
            foreach (var u in FogOfWarManager.RegisteredUnits)
            {
                if (u == null || u.IsDead || !(u is WorkerUnit w)) continue;
                bool idle = w.state == UnitState.Idle;
                if (u.teamId == "Player1") { w0++; if (idle) i0++; } else if (u.teamId == "Player2") { w1++; if (idle) i1++; }
            }
            s.workerSamples.Add(w0); s.workerSamples.Add(w1); s.idleWorkerSamples.Add(i0); s.idleWorkerSamples.Add(i1);
            int b0 = 0, b1 = 0;
            if (PlayerEconomy.Instance != null)
            {
                var e0 = PlayerEconomy.Instance.GetEconomy("Player1"); var e1 = PlayerEconomy.Instance.GetEconomy("Player2");
                if (e0 != null) b0 = e0.food + e0.wood + e0.gold;
                if (e1 != null) b1 = e1.food + e1.wood + e1.gold;
            }
            s.bankSamples.Add(b0); s.bankSamples.Add(b1);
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
