using System.Collections.Generic;

/// <summary>
/// "Otomatik" bot level: keeps the match close for this player. It looks at the results against the three rule-based bots
/// (kept in the local profile): two wins in a row at a level move up, two losses in a row move down, anything else stays.
/// The LLM commander is never chosen automatically because it costs the host API money.
/// </summary>
public static class AdaptiveDifficulty
{
    public static readonly string[] Levels = { "Easy", "Normal", "Hard" };
    public const int MaxKept = 14;

    /// <summary>Result entries are "Level:W" or "Level:L".</summary>
    public static string Pick(IReadOnlyList<string> results)
    {
        if (results == null || results.Count == 0) return "Normal";
        int level = System.Array.IndexOf(Levels, Split(results[results.Count - 1], out _));
        if (level < 0) level = 1;
        int streak = 0; bool? last = null;
        for (int i = results.Count - 1; i >= 0; i--)
        {
            string name = Split(results[i], out bool won);
            if (name != Levels[level]) break;
            if (last == null) last = won;
            if (won != last.Value) break;
            streak++;
        }
        if (streak >= 2 && last == true) level = System.Math.Min(Levels.Length - 1, level + 1);
        else if (streak >= 2 && last == false) level = System.Math.Max(0, level - 1);
        return Levels[level];
    }

    public static void Record(string difficulty, bool won)
    {
        if (System.Array.IndexOf(Levels, difficulty) < 0) return;
        var list = PlayerProfile.Current.botResults;
        list.Add(difficulty + (won ? ":W" : ":L"));
        if (list.Count > MaxKept) list.RemoveRange(0, list.Count - MaxKept);
    }

    private static string Split(string entry, out bool won)
    {
        int i = entry.IndexOf(':');
        won = i >= 0 && i + 1 < entry.Length && entry[i + 1] == 'W';
        return i >= 0 ? entry.Substring(0, i) : entry;
    }
}
