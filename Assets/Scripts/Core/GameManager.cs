using System;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager instance;
    public static GameManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<GameManager>();
            return instance;
        }
        private set => instance = value;
    }

    [Header("Match State")]
    public string localPlayerTeam = "Player1";
    public bool isGameOver = false;
    public string winnerTeam = "";

    public event Action<string> OnGameOver;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        // Ensure windowed 1280x720 and background execution for dual-instance multiplayer
        Application.runInBackground = true;
        if (!Application.isEditor)
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        }
    }

    private void Start()
    {
        Debug.Log("[GameManager] Faz 1 Unity Core RTS Game Loop Started.");
    }

    private void Update()
    {
        if (isGameOver) return;
        CheckWinCondition();
    }

    private void CheckWinCondition()
    {
        TownCenter[] tcs = FindObjectsByType<TownCenter>();
        bool p1HasTC = false;
        bool p2HasTC = false;

        foreach (var tc in tcs)
        {
            if (tc.IsDestroyed) continue;
            if (tc.teamId == "Player1") p1HasTC = true;
            if (tc.teamId == "Player2") p2HasTC = true;
        }

        if (tcs.Length >= 2)
        {
            if (!p1HasTC && p2HasTC)
            {
                EndGame("Player2");
            }
            else if (!p2HasTC && p1HasTC)
            {
                EndGame("Player1");
            }
        }
    }

    public void EndGame(string winner)
    {
        isGameOver = true;
        winnerTeam = winner;
        Debug.Log($"[GameManager] GAME OVER! Winner: {winnerTeam}");
        OnGameOver?.Invoke(winnerTeam);
    }
}
