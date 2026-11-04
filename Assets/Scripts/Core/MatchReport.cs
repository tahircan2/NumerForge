using System;
using System.Collections.Generic;
using System.Text;

/// <summary>Daily challenge state: armed from the lobby, consumed by the match report when that match ends.</summary>
public static class DailyChallenge
{
    public static DateTime? ArmedDate;
    public static DateTime Today => DateTime.UtcNow.Date;

    /// <summary>Sets seed and hypotheses for today's challenge (Small map, Normal bot is chosen by the lobby).</summary>
    public static void Prepare(DateTime? utcDate = null)
    {
        var date = (utcDate ?? Today).Date;
        LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1;
        LobbyNetworkUI.SelectedSeed = MatchModifiers.DailySeed(date);
        MatchModifiers.Set(MatchModifiers.DailyMask(date));
        ArmedDate = date;
    }
}

/// <summary>What the end screen shows beyond the tally: coach findings, new achievements and the daily result. Built once per match.</summary>
public static class MatchReport
{
    public static List<MatchCoach.Insight> Coach = new List<MatchCoach.Insight>();
    public static List<string> NewAchievements = new List<string>();
    public static string DailyLine = "";

    public static void Build(string winner, string localPlayer, bool byProof)
    {
        int me = localPlayer == "Player2" ? 1 : 0;
        bool won = winner == localPlayer;
        var stats = MatchStats.Current;
        var net = RTSNetworkManager.Instance;
        DateTime? dailyDate = DailyChallenge.ArmedDate;
        DailyChallenge.ArmedDate = null;
        bool daily = dailyDate.HasValue;
        DateTime now = dailyDate ?? DateTime.UtcNow;
        int seconds = (int)RTSNetworkManager.MatchElapsed;

        Coach = MatchCoach.Analyze(stats, me, won);
        DailyLine = "";
        if (daily)
        {
            PlayerProfile.RecordDaily(now, won, seconds);
            int streak = PlayerProfile.DailyStreak(now);
            DailyLine = won ? UiText.Format("daily.won", streak) : UiText.Format("daily.lost");
        }
        var profile = PlayerProfile.Current;
        profile.matches++;
        if (net != null && net.soloBot) AdaptiveDifficulty.Record(net.botDifficulty, won);
        if (won) { profile.wins++; profile.hypothesisWins |= stats.hypothesisMask; }
        NewAchievements = Achievements.Evaluate(new Achievements.Match
        {
            stats = stats, me = me, won = won, daily = daily, proofVictory = byProof, utcNow = now,
            botDifficulty = net != null && net.soloBot ? net.botDifficulty : "",
        }, profile.unlocked);
        profile.unlocked.AddRange(NewAchievements);
        PlayerProfile.Save();
    }

    public static string Text()
    {
        var sb = new StringBuilder();
        sb.Append("<b>").Append(UiText.Format("coach.title")).Append("</b>\n");
        foreach (var i in Coach)
        {
            string tag = i.severity == MatchCoach.Severity.Major ? "<color=#FF9A7A>" + UiText.Format("coach.sev.major") + "</color>"
                : i.severity == MatchCoach.Severity.Minor ? "<color=#FFD98A>" + UiText.Format("coach.sev.minor") + "</color>"
                : "<color=#9BE6A8>" + UiText.Format("coach.sev.info") + "</color>";
            sb.Append(tag).Append("  ").Append(i.Text).Append('\n');
        }
        if (!string.IsNullOrEmpty(DailyLine)) sb.Append("\n<b>").Append(DailyLine).Append("</b>");
        if (NewAchievements.Count > 0)
        {
            sb.Append("\n<color=#FFE08A><b>").Append(UiText.Format("ach.new")).Append("</b></color> ");
            for (int k = 0; k < NewAchievements.Count; k++) sb.Append(k > 0 ? ", " : "").Append(Achievements.Name(NewAchievements[k]));
        }
        return sb.ToString();
    }
}
