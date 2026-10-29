using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Kanıtlar": sixteen achievements that teach something or reward a distinct way of winning (no play-time counters).
/// <see cref="Evaluate"/> is pure: it reads one finished match and returns the ids that were not unlocked before.
/// </summary>
public static class Achievements
{
    public static readonly string[] Ids =
    {
        "FIRST_PROOF", "HARD_WIN", "LLM_WIN", "SWIFT_AGE", "AGE_THREE", "FARMER", "OPERATOR", "NO_WORKER_LOST",
        "FORTRESS", "BIG_ECONOMY", "COMEBACK", "PROOF_VICTORY", "TIDY_ECONOMY", "HYPOTHESIS_MASTER", "DAILY_FIRST", "DAILY_STREAK",
    };

    public struct Match
    {
        public MatchStats stats;
        public int me;            // 0 or 1
        public bool won;
        public string botDifficulty; // "" against a human
        public bool daily;
        public bool proofVictory;
        public DateTime utcNow;
    }

    /// <summary>Ids earned by this match that the profile does not hold yet (the profile is not changed).</summary>
    public static List<string> Evaluate(Match m, IReadOnlyCollection<string> alreadyUnlocked)
    {
        var earned = new List<string>();
        var s = m.stats;
        if (s == null || m.me < 0 || m.me > 1) return earned;
        int me = m.me, enemy = 1 - m.me;
        int samples = s.workerSamples.Count / 2;
        float seconds = samples * MatchStats.SampleSeconds;
        void Grant(string id, bool condition) { if (condition && !Has(alreadyUnlocked, id) && !earned.Contains(id)) earned.Add(id); }

        Grant("FIRST_PROOF", m.won);
        Grant("HARD_WIN", m.won && m.botDifficulty == "Hard");
        Grant("LLM_WIN", m.won && m.botDifficulty == "LLM");
        Grant("SWIFT_AGE", s.ageIiAt[me] >= 0f && s.ageIiAt[me] <= 330f);
        Grant("AGE_THREE", s.ageIiiAt[me] >= 0f);
        Grant("FARMER", s.farmFood[me] >= 500);
        Grant("OPERATOR", s.opsMask[me] == (1 << MatchStats.OperationNames.Length) - 1);
        Grant("NO_WORKER_LOST", m.won && seconds >= 300f && s.workersLost[me] == 0);
        Grant("FORTRESS", m.won && seconds >= 300f && s.buildingsLost[me] == 0);
        Grant("BIG_ECONOMY", m.won && s.gathered[enemy] > 0 && s.gathered[me] >= 2 * s.gathered[enemy]);
        Grant("PROOF_VICTORY", m.won && m.proofVictory);
        Grant("DAILY_FIRST", m.daily && m.won);

        bool behind = false;
        for (int k = 18; k < samples; k++)
            if (s.armySamples[k * 2 + enemy] >= 6 && s.armySamples[k * 2 + me] * 2 <= s.armySamples[k * 2 + enemy]) { behind = true; break; }
        Grant("COMEBACK", m.won && behind);

        var coach = MatchCoach.Analyze(s, me, m.won);
        bool problems = coach.Exists(i => i.severity != MatchCoach.Severity.Info);
        Grant("TIDY_ECONOMY", m.won && seconds >= 300f && !problems);

        int allHypotheses = (1 << Mathf.Min(GameData.Hypotheses.Count, 30)) - 1;
        int wins = PlayerProfile.Current.hypothesisWins | (m.won ? s.hypothesisMask : 0);
        Grant("HYPOTHESIS_MASTER", allHypotheses != 0 && (wins & allHypotheses) == allHypotheses);
        Grant("DAILY_STREAK", PlayerProfile.DailyStreak(m.utcNow) >= 3);
        return earned;
    }

    private static bool Has(IReadOnlyCollection<string> set, string id)
    {
        foreach (var x in set) if (x == id) return true;
        return false;
    }

    public static string Name(string id) => UiText.Format("ach." + id + ".name");
    public static string Description(string id) => UiText.Format("ach." + id + ".desc");
}
