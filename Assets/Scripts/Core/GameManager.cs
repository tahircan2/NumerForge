using System;
using UnityEngine;
using RTS.Buildings;

namespace RTS.Core
{
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Match State")]
        public string localPlayerTeam = "Player1";
        public bool isGameOver = false;
        public string winnerTeam = "";

        public event Action<string> OnGameOver;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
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
            // Section 18: Win Condition = Town Center destroyed
            TownCenter[] tcs = FindObjectsOfType<TownCenter>();
            bool p1HasTC = false;
            bool p2HasTC = false;

            foreach (var tc in tcs)
            {
                if (tc.IsDestroyed) continue;
                if (tc.teamId == "Player1") p1HasTC = true;
                if (tc.teamId == "Player2") p2HasTC = true;
            }

            // Only check win condition if TCs were placed in scene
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
}
