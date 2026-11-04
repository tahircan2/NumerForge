using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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

    public static Data Current => cached ??= Load(PathOnDisk);

    public static void Save()
    {
        try { SaveTo(PathOnDisk, Current); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("[Profile] not saved: " + e.Message); }
    }

    private static Data Load(string path) => Read(path) ?? Read(path + ".bak") ?? new Data();

    private static Data Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path).Trim();
            if (!json.StartsWith("{", StringComparison.Ordinal) || !json.EndsWith("}", StringComparison.Ordinal)) return null;
            var data = JsonUtility.FromJson<Data>(json);
            if (data == null) return null;
            data.unlocked ??= new List<string>();
            data.daily ??= new List<DailyRecord>();
            data.botResults ??= new List<string>();
            return data;
        }
        catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning("[Profile] unreadable: " + e.Message);
            return null;
        }
    }

    private static void SaveTo(string path, Data data)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(json, 0, json.Length);
                stream.Flush(true);
            }
            if (!File.Exists(path)) File.Move(temporary, path);
            else File.Replace(temporary, path, Read(path) != null ? path + ".bak" : null);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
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
