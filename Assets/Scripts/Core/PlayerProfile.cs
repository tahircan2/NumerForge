using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Local player profile (profile.json in the persistent data folder): unlocked achievements, which hypotheses have been
/// won with, and the daily-challenge history. Offline and per machine; the achievement ids are the Steamworks API names
/// to use when a Steam build maps them.
/// </summary>
public static class PlayerProfile
{
    [Serializable] public class DailyRecord { public string date; public bool won; public int seconds; }

    [Serializable]
    public class Data
    {
        public List<string> unlocked = new List<string>();
        public int hypothesisWins;                 // bit per hypotheses.json index
        public int matches, wins;
        public List<DailyRecord> daily = new List<DailyRecord>();
        public List<string> botResults = new List<string>(); // "Normal:W" etc., newest last (AdaptiveDifficulty)
    }

    public static string PathOnDisk => System.IO.Path.Combine(Application.persistentDataPath, "profile.json");
    private static Data cached;

    public static Data Current
    {
        get
        {
            if (cached != null) return cached;
            try { if (File.Exists(PathOnDisk)) cached = JsonUtility.FromJson<Data>(File.ReadAllText(PathOnDisk)); }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { Debug.LogWarning("[Profile] unreadable, starting fresh: " + e.Message); }
            return cached ??= new Data();
        }
    }

    public static void Save()
    {
        try { File.WriteAllText(PathOnDisk, JsonUtility.ToJson(Current)); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("[Profile] not saved: " + e.Message); }
    }

    /// <summary>Test hook: replaces the in-memory profile without touching the disk.</summary>
    public static void UseForTest(Data data) => cached = data;

    public static string TodayKey(DateTime utc) => utc.ToString("yyyy-MM-dd");

    public static bool DailyDone(DateTime utc)
    {
        string key = TodayKey(utc);
        return Current.daily.Exists(d => d.date == key && d.won);
    }

    /// <summary>Consecutive UTC days with a won daily challenge, counting back from today (or yesterday if today is still open).</summary>
    public static int DailyStreak(DateTime utc)
    {
        int streak = 0;
        DateTime day = utc.Date;
        if (!DailyDone(day)) day = day.AddDays(-1);
        while (DailyDone(day)) { streak++; day = day.AddDays(-1); }
        return streak;
    }

    public static void RecordDaily(DateTime utc, bool won, int seconds)
    {
        string key = TodayKey(utc);
        var existing = Current.daily.Find(d => d.date == key);
        if (existing == null) Current.daily.Add(new DailyRecord { date = key, won = won, seconds = seconds });
        else if (won && (!existing.won || seconds < existing.seconds)) { existing.won = true; existing.seconds = seconds; }
        if (Current.daily.Count > 120) Current.daily.RemoveRange(0, Current.daily.Count - 120);
    }
}
