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
    public string runId;

    [Serializable]
    public class TeamMetrics
    {
        public string team, difficulty;
        public float observedSeconds, workerSeconds, idleWorkerSeconds, foodDepletedSeconds, populationCappedSeconds, noMilitaryAffordableSeconds;
        public float firstCombatSeconds = -1, firstWaveSeconds = -1, longestWaveGapSeconds, firstScoutSeconds = -1;
        public int samples, waves, scoutOrders, scoutsTrained, proofGroupDecisions, proofAdjustments, proofs, operationAttempts, operationSuccesses, llmDirectives, llmFallbacks, investments, finalAge;
        private float lastWaveAt;
        public void Sample(float elapsed, float duration, int workers, int idle, bool foodDepleted, bool capped, bool noAffordable, bool combat, int waveCount)
        {
            if (duration <= 0) return;
            samples++; observedSeconds += duration; workerSeconds += workers * duration; idleWorkerSeconds += idle * duration;
            if (foodDepleted) foodDepletedSeconds += duration;
            if (capped) populationCappedSeconds += duration;
            if (noAffordable) noMilitaryAffordableSeconds += duration;
            if (combat && firstCombatSeconds < 0) firstCombatSeconds = elapsed;
            longestWaveGapSeconds = Mathf.Max(longestWaveGapSeconds, elapsed - lastWaveAt);
            if (waveCount > waves) { if (firstWaveSeconds < 0) firstWaveSeconds = elapsed; lastWaveAt = elapsed; }
            waves = waveCount;
        }
    }
    [Serializable]
    public class MatchMetrics
    {
        public string runId, dateUtc, version, unityVersion, dataFingerprint, preset, reason, winner;
        public uint seed;
        public float timeScale, maxMinutes, elapsedSeconds;
        public TeamMetrics player1, player2;
    }
    public static string MetricsPath => Path.Combine(Path.GetDirectoryName(ResultsPath), "metrics.jsonl");
    private readonly TeamMetrics metrics1 = new TeamMetrics { team = "Player1" }, metrics2 = new TeamMetrics { team = "Player2" };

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
        p1.TraceRunId = p2.TraceRunId = runId;
        p1.TraceSeed = p2.TraceSeed = (int)seed;

        // AR-Q11: bots wait for the AI service so an LLM side's first decision is not a start-up fallback.
        bool llm = GameData.GetBotDifficulty(player1Difficulty)?.llmStrategist == true || GameData.GetBotDifficulty(player2Difficulty)?.llmStrategist == true;
        p1.enabled = p2.enabled = false;
        LobbyNetworkUI.SelectedSeed = seed;
#if UNITY_EDITOR
        MatchModifiers.Set(UnityEditor.SessionState.GetInt("arena.hypotheses", 0)); // a domain reload on entering Play clears statics
        LobbyNetworkUI.SelectedPresetId = (MapPresetId)UnityEditor.SessionState.GetInt("arena.preset", (int)MapPresetId.Small_1v1);
#endif
        net.ConfigureSolo();
        net.StartSoloMatch(withBot: true);
        if (net.lobbyState != NetworkLobbyState.InGame)
        {
            Write("", "", 0f, "start_failed", 0, 0, p1, p2);
            yield break;
        }

        if (llm)
        {
            Time.timeScale = 0f;
            float giveUp = Time.unscaledTime + 60f;
            while ((AiServiceHost.Instance == null || !AiServiceHost.Instance.IsReady) && Time.unscaledTime < giveUp) yield return null;
        }
        p1.enabled = p2.enabled = true;
        Time.timeScale = timeScale;
        var victory = GameVictoryManager.Instance;
        float sampledAt = 0;
        while (!(victory != null && victory.IsGameEnded) && RTSNetworkManager.MatchElapsed < maxMinutes * 60f)
        {
            // Owner rule: arena runs are not frame-time benchmarks and stay at or under 60 FPS; GameSettings re-applies its cap on focus changes.
            if (Application.targetFrameRate <= 0 || Application.targetFrameRate > 60) Application.targetFrameRate = 60;
            victory = victory != null ? victory : GameVictoryManager.Instance;
            // AR-Q11: a pending model call costs the game time it would at 1× play, not timeScale× more.
            Time.timeScale = p1.LlmPending || p2.LlmPending ? 1f : timeScale;
            float elapsed = RTSNetworkManager.MatchElapsed;
            if (elapsed - sampledAt >= 1f)
            {
                Sample(metrics1, p1, elapsed, elapsed - sampledAt);
                Sample(metrics2, p2, elapsed, elapsed - sampledAt); sampledAt = elapsed;
            }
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

    private static void Sample(TeamMetrics metrics, SoloBotController bot, float elapsed, float duration)
    {
        var eco = PlayerEconomy.Instance.GetEconomy(metrics.team);
        int workers = 0, idle = 0; bool combat = false, foodDepleted = true, affordable = false;
        foreach (var unit in FogOfWarManager.RegisteredUnits)
        {
            if (unit == null || unit.IsDead || unit.IsGarrisoned || unit.teamId != metrics.team) continue;
            if (unit.unitType == UnitType.Worker) { workers++; if (unit.state == UnitState.Idle) idle++; }
            else if (unit.state == UnitState.Attacking || unit.attackTarget != null || unit.attackTargetBuilding != null) combat = true;
        }
        foreach (var resource in FogOfWarManager.RegisteredResources)
            if (resource != null && resource.resourceType == ResourceType.Food && !resource.IsDepleted) { foodDepleted = false; break; }
        foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
        {
            if (type == UnitType.Worker) continue;
            var data = GameData.GetUnit(type);
            if (data.minAge <= eco.currentAge && eco.food >= data.cost.food && eco.wood >= data.cost.wood && eco.gold >= data.cost.gold)
            { affordable = true; break; }
        }
        metrics.Sample(elapsed, duration, workers, idle, foodDepleted, eco.currentPopulation >= eco.maxPopulation, !affordable, combat, bot.AttackCount);
    }

    private static void CopyBotMetrics(TeamMetrics metrics, SoloBotController bot, string difficulty, int proofs)
    {
        metrics.difficulty = difficulty; metrics.firstScoutSeconds = bot.FirstScoutSeconds; metrics.scoutOrders = bot.ScoutOrders; metrics.scoutsTrained = bot.ScoutsTrained;
        metrics.proofGroupDecisions = bot.ProofGroupDecisions; metrics.proofAdjustments = bot.ProofAdjustments; metrics.proofs = proofs;
        metrics.operationAttempts = bot.OperationAttempts; metrics.operationSuccesses = bot.OperationSuccesses;
        metrics.llmDirectives = bot.LlmDirectives; metrics.llmFallbacks = bot.LlmFallbacks;
        metrics.investments = bot.Investments; metrics.finalAge = PlayerEconomy.Instance?.GetEconomy(metrics.team)?.currentAge ?? 0;
    }

    private void Write(string winner, string winnerDifficulty, float minutes, string reason, int s1, int s2, SoloBotController p1, SoloBotController p2)
    {
        string path = ResultsPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (!File.Exists(path)) File.WriteAllText(path, Header + "\n");
        string row = string.Join(",", DateTime.Now.ToString("s"), seed, player1Difficulty, player2Difficulty, winner, winnerDifficulty,
            minutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), reason, s1, s2, Quote(p1.Summary), Quote(p2.Summary));
        File.AppendAllText(path, row + "\n");
        CopyBotMetrics(metrics1, p1, player1Difficulty, ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.ProofsP1 : 0);
        CopyBotMetrics(metrics2, p2, player2Difficulty, ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.ProofsP2 : 0);
        var result = new MatchMetrics { runId = runId, dateUtc = DateTime.UtcNow.ToString("o"), version = Application.version,
            unityVersion = Application.unityVersion, dataFingerprint = GameData.ContentFingerprint,
            preset = LobbyNetworkUI.SelectedPresetId.ToString(), seed = seed, timeScale = timeScale, maxMinutes = maxMinutes,
            elapsedSeconds = minutes * 60, reason = reason, winner = winner, player1 = metrics1, player2 = metrics2 };
        File.AppendAllText(MetricsPath, JsonUtility.ToJson(result) + "\n");
        Debug.Log($"[BotArena] {player1Difficulty} vs {player2Difficulty} (seed {seed}): {(winner == "" ? "draw" : $"{winner} ({winnerDifficulty})")} {reason} {minutes:0.0} min, score {s1}/{s2}");
        Finished?.Invoke();
    }

    private static string Quote(string s) => "\"" + s.Replace("\"", "'").Replace("\n", " / ") + "\"";
}
