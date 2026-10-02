using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// A6-04 bot-vs-bot match: an offline host session where one SoloBotController plays each side, at a raised time scale.
/// Both bots use the normal fog-fair, validator-gated pipeline; nothing here touches gameplay state. When the match ends
/// (or hits the time cap) one CSV row goes to <c>evaluation/bot_arena/results.csv</c> and <see cref="Finished"/> fires.
/// Started by the Editor-only BotArenaRunner.
/// </summary>
public class BotArena : MonoBehaviour
{
    public string player1Difficulty = "Normal";
    public string player2Difficulty = "Normal";
    public uint seed = 42;
    public float timeScale = 4f;
    public float maxMinutes = 25f;

    public static event Action Finished;

    public static string ResultsPath => Path.Combine(Application.dataPath, "..", "evaluation", "bot_arena", "results.csv");
    public const string Header = "date,seed,p1,p2,winner,winner_difficulty,minutes,reason,p1_score,p2_score,p1_summary,p2_summary";

    private IEnumerator Start()
    {
        RTSNetworkManager net;
        while ((net = RTSNetworkManager.Instance) == null || FindAnyObjectByType<SoloBotController>() == null) yield return null;
        yield return null;

        var p2 = FindAnyObjectByType<SoloBotController>();
        p2.Team = "Player2";
        p2.DifficultyOverride = player2Difficulty;
        var p1 = new GameObject("SoloBotController (Player1)").AddComponent<SoloBotController>();
        p1.Team = "Player1";
        p1.DifficultyOverride = player1Difficulty;

        LobbyNetworkUI.SelectedSeed = seed;
        net.offline = true;
        net.StartSession(true);
        net.StartSoloMatch(withBot: true);
        if (net.lobbyState != NetworkLobbyState.InGame)
        {
            Write("", "", 0f, "start_failed", 0, 0, p1, p2);
            yield break;
        }

        Time.timeScale = timeScale;
        var victory = GameVictoryManager.Instance;
        while (!(victory != null && victory.IsGameEnded) && RTSNetworkManager.MatchElapsed < maxMinutes * 60f)
        {
            victory = victory != null ? victory : GameVictoryManager.Instance;
            yield return null;
        }

        float minutes = RTSNetworkManager.MatchElapsed / 60f;
        int s1 = Score("Player1"), s2 = Score("Player2");
        string winner, reason;
        if (victory != null && victory.IsGameEnded)
        {
            winner = victory.Winner;
            reason = victory.EndedByProof ? "proof" : "victory";
        }
        else
        {
            // ponytail: time-cap tiebreak by remaining resource value; a 10 % margin keeps near-equal matches a draw.
            winner = s1 > s2 * 1.1f ? "Player1" : s2 > s1 * 1.1f ? "Player2" : "";
            reason = "timeout";
        }
        Time.timeScale = 1f;
        Write(winner, winner == "Player1" ? player1Difficulty : winner == "Player2" ? player2Difficulty : "draw", minutes, reason, s1, s2, p1, p2);
    }

    // Resource value of everything a side still owns (living units + finished buildings), costs from GameData.
    private static int Score(string team)
    {
        int total = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && u.teamId == team) total += Value(GameData.GetUnit(u.unitType).cost);
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsDestroyed && !b.IsUnderConstruction && b.teamId == team) total += Value(GameData.GetBuilding(b.buildingType).cost);
        return total;
    }

    private static int Value(ResourceCost c) => c.food + c.wood + c.gold;

    private void Write(string winner, string winnerDifficulty, float minutes, string reason, int s1, int s2, SoloBotController p1, SoloBotController p2)
    {
        string path = ResultsPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (!File.Exists(path)) File.WriteAllText(path, Header + "\n");
        string row = string.Join(",", DateTime.Now.ToString("s"), seed, player1Difficulty, player2Difficulty, winner, winnerDifficulty,
            minutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), reason, s1, s2, Quote(p1.Summary), Quote(p2.Summary));
        File.AppendAllText(path, row + "\n");
        Debug.Log($"[BotArena] {player1Difficulty} vs {player2Difficulty} (seed {seed}): {(winner == "" ? "draw" : $"{winner} ({winnerDifficulty})")} {reason} {minutes:0.0} min, score {s1}/{s2}");
        Finished?.Invoke();
    }

    private static string Quote(string s) => "\"" + s.Replace("\"", "'").Replace("\n", " / ") + "\"";
}
