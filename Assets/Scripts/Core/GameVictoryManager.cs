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

    /// <summary>Client: the host snapshot carries the match result.</summary>
    public void ApplyHostResult(string winner, bool bySurrender) => TriggerGameOver(winner, bySurrender);

    private void TriggerGameOver(string winner, bool bySurrender = false, bool opponentLeft = false)
    {
        if (gameEnded) return;
        gameEnded = true;
        Winner = winner;
        EndedBySurrender = bySurrender;
        Debug.Log($"[GameVictoryManager] 🏆 GAME OVER — Winner: {winner}{(bySurrender ? " (surrender)" : opponentLeft ? " (opponent left)" : "")}");
        OnGameOver?.Invoke(winner);

        // Pause game slightly then show screen
        VictoryScreenUI.Show(winner, SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1", bySurrender, opponentLeft);
    }

    public bool IsGameEnded => gameEnded;
    public string Winner { get; private set; }
    public bool EndedBySurrender { get; private set; }
}
