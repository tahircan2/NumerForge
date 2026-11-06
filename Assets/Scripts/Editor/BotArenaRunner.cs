using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// A6-04: runs a queue of bot-vs-bot matches, one Play Mode session each (fresh state per match), and summarises win
/// rates per difficulty. Drive it from the CLI:
/// <c>unity command eval 'return BotArenaRunner.Run("Easy,Normal,Hard", 2);'</c> then
/// <c>unity command eval 'return BotArenaRunner.Summary();'</c>. The queue survives domain reloads via SessionState.
/// </summary>
public static class BotArenaRunner
{
    private const string QueueKey = "BotArena.Queue";
    private const string RunningKey = "BotArena.Running";
    private const string Scene = "Assets/Scenes/MainScene.unity";
    private static readonly string[] Order = { "Easy", "Normal", "Hard" };

    /// <summary>Every unordered pair of the given difficulties, matchesPerPair times, sides alternating on a shared seed.</summary>
    /// <param name="seedBase">Held-out runs use a base no tuning run used (development runs: 1000).</param>
    public static string Run(string difficulties = "Easy,Normal,Hard", int matchesPerPair = 2, float timeScale = 4f, float maxMinutes = 25f, uint seedBase = 1000)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "exit Play Mode first";
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return "wait for script compilation and asset refresh";
        var names = difficulties.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
        foreach (var n in names) if (GameData.GetBotDifficulty(n) == null) return $"unknown difficulty '{n}'";

        // AR-Q15c: the gateway the match starts inherits this; every LLM decision lands in a local, git-ignored log.
        System.Environment.SetEnvironmentVariable("AI_STRATEGY_LOG", System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "evaluation", "logs", "strategy.jsonl")));
        var queue = new List<string>();
        string runId = System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");
        uint seed = seedBase;
        for (int a = 0; a < names.Length; a++)
            for (int b = a + 1; b < names.Length; b++)
                for (int i = 0; i < matchesPerPair; i++)
                {
                    if (i % 2 == 0) seed++;
                    var (p1, p2) = i % 2 == 0 ? (names[a], names[b]) : (names[b], names[a]);
                    queue.Add(string.Join("|", p1, p2, seed, timeScale.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        maxMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture), runId));
                }
        if (queue.Count == 0) return "need at least two difficulties";
        SessionState.SetString(QueueKey, string.Join(";", queue));
        if (EditorSceneManager.GetActiveScene().path != Scene) EditorSceneManager.OpenScene(Scene);
        EditorApplication.EnterPlaymode();
        return $"{queue.Count} matches queued; run {runId} → {BotArena.MetricsPath}";
    }

    public static string Stop()
    {
        SessionState.EraseString(QueueKey);
        SessionState.EraseBool(RunningKey);
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        return "bot arena stopped";
    }

    public static string Pending() => $"{Queue().Count} matches left";

    [InitializeOnLoadMethod]
    private static void Hook()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += ResumeQueue;
        // A script reload loses the arena coroutine and world registries; that run cannot be resumed.
        if (SessionState.GetBool(RunningKey, false) && EditorApplication.isPlaying)
            EditorApplication.delayCall += AbortReloadedRun;
    }

    private static void AbortReloadedRun()
    {
        if (!SessionState.GetBool(RunningKey, false)) return;
        Debug.LogWarning("[BotArena] Run invalidated by script reload; no match result recorded. Restart from a clean scene.");
        Stop();
    }

    private static void ResumeQueue()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= ResumeQueue;
        if (Queue().Count > 0) EditorApplication.EnterPlaymode();
    }

    private static List<string> Queue()
    {
        string raw = SessionState.GetString(QueueKey, "");
        return raw.Length == 0 ? new List<string>() : raw.Split(';').ToList();
    }

    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        var queue = Queue();
        if (queue.Count == 0) return;
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetBool(RunningKey, true);
            var f = queue[0].Split('|');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var arena = new GameObject("BotArena").AddComponent<BotArena>();
            arena.player1Difficulty = f[0];
            arena.player2Difficulty = f[1];
            arena.seed = uint.Parse(f[2]);
            arena.timeScale = float.Parse(f[3], inv);
            arena.maxMinutes = float.Parse(f[4], inv);
            arena.runId = f.Length > 5 ? f[5] : "legacy";
            BotArena.Finished += OnFinished;
        }
        else if (change == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.EraseBool(RunningKey);
            EditorApplication.update -= ResumeQueue;
            EditorApplication.update += ResumeQueue;
        }
    }

    private static void OnFinished()
    {
        BotArena.Finished -= OnFinished;
        SessionState.EraseBool(RunningKey);
        var queue = Queue();
        if (queue.Count > 0) queue.RemoveAt(0);
        if (queue.Count == 0) SessionState.EraseString(QueueKey);
        else SessionState.SetString(QueueKey, string.Join(";", queue));
        if (queue.Count == 0) Debug.Log("[BotArena] queue done\n" + Summary());
        EditorApplication.ExitPlaymode();
    }

    /// <summary>Win rate per difficulty (draw = ½) and the regression check Easy &lt; Normal &lt; Hard; also writes summary.md.</summary>
    public static string Summary()
    {
        string path = BotArena.ResultsPath;
        if (!File.Exists(path)) return "no results yet";
        var played = new Dictionary<string, int>();
        var points = new Dictionary<string, float>();
        int rows = 0, timeouts = 0;
        foreach (var line in File.ReadAllLines(path).Skip(1))
        {
            var f = line.Split(',');
            if (f.Length < 8 || f[7] == "start_failed") continue;
            rows++;
            if (f[7] == "timeout") timeouts++;
            foreach (var (team, diff) in new[] { ("Player1", f[2]), ("Player2", f[3]) })
            {
                played[diff] = played.TryGetValue(diff, out int p) ? p + 1 : 1;
                float pt = f[4] == team ? 1f : f[4] == "" ? 0.5f : 0f;
                points[diff] = (points.TryGetValue(diff, out float s) ? s : 0f) + pt;
            }
        }

        var sb = new StringBuilder("# Bot arena summary (A6-04)\n\n");
        sb.AppendLine($"Matches: {rows} (time-cap decisions: {timeouts}). Draw counts ½. Source: `evaluation/bot_arena/results.csv`.\n");
        sb.AppendLine("Historical aggregate; includes resource-score picks at the time cap. Use run-filtered metrics.jsonl reports for current validation.\n");
        sb.AppendLine("| Difficulty | Matches | Score outcome share (incl. timeout) |\n|---|---|---|");
        var rates = new List<float>();
        foreach (var d in Order.Concat(played.Keys.Except(Order)))
        {
            if (!played.TryGetValue(d, out int n)) continue;
            float r = points[d] / n;
            if (System.Array.IndexOf(Order, d) >= 0) rates.Add(r);
            sb.AppendLine($"| {d} | {n} | {r:P0} |");
        }
        bool ordered = rates.Count == Order.Length && rates[0] < rates[1] && rates[1] < rates[2];
        sb.AppendLine($"\nHistorical outcome-order diagnostic Easy < Normal < Hard: **{(rates.Count == Order.Length ? ordered ? "ordered" : "not ordered" : "incomplete")}**. This is not a certified difficulty curve.");
        string text = sb.ToString();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path), "summary.md"), text);
        return text;
    }
}
