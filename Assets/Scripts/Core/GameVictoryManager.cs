using System;
using UnityEngine;

/// <summary>
/// Monitors TownCenter destruction and fires the game-over event.
/// Attached to or referenced by Phase2DemoSceneSetup.
/// </summary>
public class GameVictoryManager : MonoBehaviour
{
    private static GameVictoryManager instance;
    public static GameVictoryManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<GameVictoryManager>();
            return instance;
        }
        private set => instance = value;
    }

    public event Action<string> OnGameOver; // "Player1" or "Player2" = winner

    private bool gameEnded = false;

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
    }

    /// <summary>The single TC victory detector: host/offline, called when a Town Center is destroyed.
    /// A client only holds replicas and takes the result from the host snapshot.</summary>
    public void OnTownCenterDestroyed(string team)
    {
        if (gameEnded || !CombatSystem.IsAuthority || (team != "Player1" && team != "Player2")) return;
        foreach (var tc in FindObjectsByType<TownCenter>())
            if (tc.teamId == team && !tc.IsDestroyed && !tc.IsUnderConstruction) return;
        TriggerGameOver(team == "Player1" ? "Player2" : "Player1");
    }

    private float nextEliminationCheck;

    // A side with no living unit that cannot train another (no queued unit, nothing affordable at a finished producer)
    // can never act again; waiting for its Town Center to fall would leave the match hanging.
    private void Update()
    {
        if (gameEnded || !CombatSystem.IsAuthority || Time.time < nextEliminationCheck) return;
        var net = RTSNetworkManager.Instance;
        if (net != null && net.lobbyState != NetworkLobbyState.InGame) return;
        nextEliminationCheck = Time.time + 1f;
        MatchStats.Tick(RTSNetworkManager.MatchElapsed);
        if (RTSNetworkManager.MatchElapsed < 10f) return;
        foreach (string team in new[] { "Player1", "Player2" })
        {
            if (!IsEliminated(team)) continue;
            Debug.Log($"[GameVictoryManager] {team} has no units and cannot train any: eliminated.");
            TriggerGameOver(team == "Player1" ? "Player2" : "Player1");
            return;
        }
    }

    private static bool IsEliminated(string team)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && u.teamId == team) return false;
        var economy = PlayerEconomy.Instance;
        if (economy == null) return false;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.teamId != team || b.IsDestroyed || b.IsUnderConstruction) continue;
            if (b.QueueCount > 0) return false;
            foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
            {
                var def = GameData.GetUnit(type);
                if (def.trainedAt == b.buildingType.ToString() && economy.CanAfford(def.cost, def.populationCost, team)) return false;
            }
        }
        return true;
    }

    /// <summary>Host/offline only; a client asks through <c>NetworkedActionRequest.RequestSurrender</c>.</summary>
    public void Surrender(string loserTeam)
    {
        if (!CombatSystem.IsAuthority || (loserTeam != "Player1" && loserTeam != "Player2")) return;
        TriggerGameOver(loserTeam == "Player1" ? "Player2" : "Player1", true);
    }

    /// <summary>The other peer left or timed out mid-match; the side still connected wins.</summary>
    public void OpponentLeft(string leaverTeam)
    {
        if (leaverTeam != "Player1" && leaverTeam != "Player2") return;
        TriggerGameOver(leaverTeam == "Player1" ? "Player2" : "Player1", opponentLeft: true);
    }

    /// <summary>Host/offline: a team completed the Obelisk Proofs (ObeliskProofManager).</summary>
    public void ProofVictory(string winner)
    {
        if (!CombatSystem.IsAuthority || (winner != "Player1" && winner != "Player2")) return;
        TriggerGameOver(winner, byProof: true);
    }

    /// <summary>Client: the host snapshot carries the match result.</summary>
    public void ApplyHostResult(string winner, bool bySurrender, bool byProof = false) => TriggerGameOver(winner, bySurrender, byProof: byProof);

    private void TriggerGameOver(string winner, bool bySurrender = false, bool opponentLeft = false, bool byProof = false)
    {
        if (gameEnded) return;
        gameEnded = true;
        Winner = winner;
        EndedBySurrender = bySurrender;
        EndedByProof = byProof;
        EndedByOpponentLeft = opponentLeft;
        Debug.Log($"[GameVictoryManager] 🏆 GAME OVER — Winner: {winner}{(byProof ? " (Obelisk proof)" : bySurrender ? " (surrender)" : opponentLeft ? " (opponent left)" : "")}");
        OnGameOver?.Invoke(winner);

        // Pause game slightly then show screen
        VictoryScreenUI.Show(winner, SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1", bySurrender, opponentLeft, byProof);
    }

    public bool IsGameEnded => gameEnded;
    public string Winner { get; private set; }
    public bool EndedBySurrender { get; private set; }
    public bool EndedByProof { get; private set; }
    public bool EndedByOpponentLeft { get; private set; }
}
