using System;
using System.Collections.Generic;
using UnityEngine;

public class RTSNetworkManager : MonoBehaviour
{
    public static RTSNetworkManager Instance { get; private set; }

    [Header("Network Session Settings")]
    public string roomName = "IkiMasa_Room_1";
    public bool isHost = true;
    public string localPlayerId = "Player1";

    [Header("Network Players")]
    public string hostPlayerId = "Player1";
    public string clientPlayerId = "Player2";

    public bool IsHostAuthority => isHost;

    public event Action<string> OnPlayerJoined;
    public event Action<string> OnPlayerLeft;

    private HashSet<string> connectedPlayers = new HashSet<string>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Initialize session in Awake for synchronous availability
        StartSession(isHost);
    }

    public void StartSession(bool asHost)
    {
        isHost = asHost;
        localPlayerId = asHost ? hostPlayerId : clientPlayerId;
        if (!connectedPlayers.Contains(localPlayerId))
        {
            connectedPlayers.Add(localPlayerId);
        }

        Debug.Log($"[RTSNetworkManager] Started Session '{roomName}' as {(isHost ? "HOST (Player1)" : "CLIENT (Player2)")}");
    }

    public void RegisterPlayerJoin(string playerId)
    {
        if (!connectedPlayers.Contains(playerId))
        {
            connectedPlayers.Add(playerId);
            Debug.Log($"[RTSNetworkManager] Player joined session: {playerId}");
            OnPlayerJoined?.Invoke(playerId);
        }
    }

    public void RegisterPlayerLeave(string playerId)
    {
        if (connectedPlayers.Contains(playerId))
        {
            connectedPlayers.Remove(playerId);
            Debug.Log($"[RTSNetworkManager] Player left session: {playerId}");
            OnPlayerLeft?.Invoke(playerId);
        }
    }

    public bool IsPlayerConnected(string playerId)
    {
        return connectedPlayers.Contains(playerId);
    }
}
