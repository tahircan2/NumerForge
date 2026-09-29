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

    private TownCenter player1TC;
    private TownCenter player2TC;
    private bool gameEnded = false;

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
    }

    public void RegisterTownCenters(TownCenter p1, TownCenter p2)
    {
        player1TC = p1;
        player2TC = p2;
        Debug.Log("[GameVictoryManager] Town Centers registered. Watching for destruction...");
    }

    private void Update()
    {
        // A client holds only the enemy buildings it has seen; it takes the result from the host snapshot.
        if (gameEnded || !CombatSystem.IsAuthority) return;

        // Auto-discover if not yet registered
        if (player1TC == null || player2TC == null)
        {
            TownCenter[] tcs = FindObjectsByType<TownCenter>();
            foreach (var tc in tcs)
            {
                if (tc != null && !tc.IsDestroyed)
                {
                    if (tc.teamId == "Player1" && player1TC == null) player1TC = tc;
                    if (tc.teamId == "Player2" && player2TC == null) player2TC = tc;
                }
            }
            // Cannot evaluate victory until both teams have had their Town Centers registered
            if (player1TC == null || player2TC == null) return;
        }

        bool p1Destroyed = (player1TC == null || player1TC.IsDestroyed);
        bool p2Destroyed = (player2TC == null || player2TC.IsDestroyed);

        if (p1Destroyed && p2Destroyed)
        {
            // Draw (extremely rare)
            TriggerGameOver("Draw");
        }
        else if (p1Destroyed)
        {
            TriggerGameOver("Player2"); // Player2 wins
        }
        else if (p2Destroyed)
        {
            TriggerGameOver("Player1"); // Player1 wins
        }
    }

    /// <summary>Host/offline only; a client asks through <c>NetworkedActionRequest.RequestSurrender</c>.</summary>
    public void Surrender(string loserTeam)
    {
        if (!CombatSystem.IsAuthority || (loserTeam != "Player1" && loserTeam != "Player2")) return;
        TriggerGameOver(loserTeam == "Player1" ? "Player2" : "Player1", true);
    }

    /// <summary>Client: the host snapshot carries the match result.</summary>
    public void ApplyHostResult(string winner, bool bySurrender) => TriggerGameOver(winner, bySurrender);

    private void TriggerGameOver(string winner, bool bySurrender = false)
    {
        if (gameEnded) return;
        gameEnded = true;
        Winner = winner;
        EndedBySurrender = bySurrender;
        Debug.Log($"[GameVictoryManager] 🏆 GAME OVER — Winner: {winner}{(bySurrender ? " (surrender)" : "")}");
        OnGameOver?.Invoke(winner);

        // Pause game slightly then show screen
        VictoryScreenUI.Show(winner, SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1", bySurrender);
    }

    public bool IsGameEnded => gameEnded;
    public string Winner { get; private set; }
    public bool EndedBySurrender { get; private set; }
}
