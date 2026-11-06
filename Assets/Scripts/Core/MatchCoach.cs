using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Post-match coach: deterministic rules over the host-recorded <see cref="MatchStats"/>, no model call and no hidden data
/// (the match is over, and every number is the player's own or the public final tally). At most four findings, worst first.
/// Thresholds are the constants below; they are guidance for a casual RTS, not a validated skill model.
/// </summary>
public static class MatchCoach
{
    public enum Severity { Major = 0, Minor = 1, Info = 2 }

    public struct Insight
    {
        public Severity severity;
        public string key;
        public object[] args;
        public string Text => UiText.Format(key, args);
    }

    public const float IdleMajor = 0.20f, IdleMinor = 0.10f;
    public const int BlockMajor = 60, BlockMinor = 25;
    public const float AgeIiSlowSeconds = 480f, AgeIiFastSeconds = 330f;
    public const int FiveMinuteWorkers = 10, BankThreshold = 800, WorkersLostMinor = 5;

    public static List<Insight> Analyze(MatchStats s, int me, bool won)
    {
        var found = new List<Insight>();
        if (s == null || me < 0 || me > 1) return found;
        int enemy = 1 - me;
        int samples = s.workerSamples.Count / 2;
        float seconds = samples * MatchStats.SampleSeconds;

        // Idle workers, ignoring the first minute (the opening has nothing to do yet).
        int idle = 0, total = 0;
        for (int k = 6; k < samples; k++) { idle += s.idleWorkerSamples[k * 2 + me]; total += s.workerSamples[k * 2 + me]; }
        if (total > 0)
        {
            float ratio = idle / (float)total;
            if (ratio >= IdleMajor) Add(found, Severity.Major, "coach.idle", Mathf.RoundToInt(ratio * 100f));
            else if (ratio >= IdleMinor) Add(found, Severity.Minor, "coach.idle", Mathf.RoundToInt(ratio * 100f));
        }

        int blocked = s.popBlockedSeconds[me];
        if (blocked >= BlockMajor) Add(found, Severity.Major, "coach.popblock", blocked);
        else if (blocked >= BlockMinor) Add(found, Severity.Minor, "coach.popblock", blocked);

        float age2 = s.ageIiAt[me];
        if (age2 < 0f) { if (seconds >= 600f) Add(found, Severity.Major, "coach.age.never", Mathf.RoundToInt(seconds / 60f)); }
        else if (age2 > AgeIiSlowSeconds) Add(found, Severity.Minor, "coach.age.slow", Clock(age2));
        else if (age2 <= AgeIiFastSeconds) Add(found, Severity.Info, "coach.age.fast", Clock(age2));

        if (samples >= 30)
        {
            int workers = s.workerSamples[29 * 2 + me];
            if (workers < FiveMinuteWorkers) Add(found, workers < FiveMinuteWorkers - 3 ? Severity.Major : Severity.Minor, "coach.workers5", workers);
        }

        int lastMinuteSamples = Mathf.CeilToInt(60f / MatchStats.SampleSeconds) + 1;
        if (samples >= 18 + lastMinuteSamples && s.bankSamples.Count >= samples * 2)
        {
            int minimum = int.MaxValue;
            for (int k = samples - lastMinuteSamples; k < samples; k++)
                minimum = Mathf.Min(minimum, s.bankSamples[k * 2 + me]);
            if (minimum >= BankThreshold) Add(found, Severity.Info, "coach.bank", minimum);
        }

        if (!won && samples >= 30)
        {
            int mine = s.armySamples[29 * 2 + me], theirs = s.armySamples[29 * 2 + enemy];
            if (theirs > 0 && mine * 2 <= theirs) Add(found, Severity.Major, "coach.army5", mine, theirs);
        }

        if (!won && s.gathered[enemy] > 0 && s.gathered[me] * 10 < s.gathered[enemy] * 6)
            Add(found, Severity.Major, "coach.economy", s.gathered[me], s.gathered[enemy]);

        if (s.workersLost[me] >= WorkersLostMinor) Add(found, Severity.Minor, "coach.workerslost", s.workersLost[me]);
        if (s.kills[me] >= 5 && s.kills[me] >= 2 * Mathf.Max(1, s.lost[me])) Add(found, Severity.Info, "coach.trades", s.kills[me], s.lost[me]);

        found.Sort((a, b) => a.severity.CompareTo(b.severity));
        if (found.Count > 4) found.RemoveRange(4, found.Count - 4);
        if (found.Count == 0) Add(found, Severity.Info, "coach.clean");
        return found;
    }

    private static void Add(List<Insight> list, Severity severity, string key, params object[] args) =>
        list.Add(new Insight { severity = severity, key = key, args = args });

    private static string Clock(float seconds) => $"{(int)(seconds / 60f)}:{(int)(seconds % 60f):00}";
}
