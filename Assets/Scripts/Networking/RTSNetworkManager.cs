using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum NetworkLobbyState
{
    LobbyWaiting,
    LobbyReady,
    StartingCountdown,
    InGame
}

public class RTSNetworkManager : MonoBehaviour
{
    private static RTSNetworkManager instance;
    public static RTSNetworkManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<RTSNetworkManager>();
            }
            return instance;
        }
        private set => instance = value;
    }

    [Header("Network Session Settings")]
    public string roomName = "NumerForge_Room_1";
    public bool isHost = true;
    [Tooltip("Solo/offline run: no Photon Cloud session.")]
    public bool offline = false;
    /// <summary>Solo match against the built-in bot (SoloBotController plays Player2).</summary>
    public bool soloBot;
    /// <summary>Host-only bot difficulty name from ai/bot/bot_profiles.json.</summary>
    public string botDifficulty = "Normal";
    public string localPlayerId = "Player1";

    [Header("Network Players")]
    public string hostPlayerId = "Player1";
    public string clientPlayerId = "Player2";

    [Header("Lobby Handshake State")]
    public NetworkLobbyState lobbyState = NetworkLobbyState.LobbyWaiting;
    public bool isHostReady = false;
    public bool isClientReady = false;
    public bool isClientConnected = false;
    public float countdownTimer = 3f;

    public bool IsHostAuthority => isHost;

    private float matchStartTime;
    // Host: hash of the map sent to the client; the match starts only on a matching ack.
    private string pendingMapHash;
    // A client that never acks (crashed, hung, lost packet) must not hold the host in the countdown forever.
    public const float MapHandshakeTimeoutSeconds = 30f;
    private float mapSentAt;
    // Why the last match start was aborted; shown in the lobby footer on both sides until the next countdown.
    public string lobbyNotice;
    public static bool MapHandshakeTimedOut(float sentAt, float now) => now - sentAt >= MapHandshakeTimeoutSeconds;

    // Offline scenes have no lobby, so the match runs from scene load.
    public static float MatchElapsed
    {
        get
        {
            var net = Instance;
            if (net == null) return Time.timeSinceLevelLoad;
            return net.lobbyState == NetworkLobbyState.InGame ? Time.time - net.matchStartTime : 0f;
        }
    }

    public event Action<string> OnPlayerJoined;
    public event Action<string> OnPlayerLeft;
    public event Action OnLobbyStateChanged;
    public event Action OnMatchStarted;

    public void NotifyLobbyStateChanged() => OnLobbyStateChanged?.Invoke();

    private HashSet<string> connectedPlayers = new HashSet<string>();

    // Role chosen once per process; a lobby reload must not re-detect it from a port the other side may still hold.
    private static bool? keptIsHost;
    private static string keptRoom;
    private static bool keptOffline;
    private static string keptBotDifficulty;
    private float nextLobbyPush;
    private bool returningToLobby;
    private bool autoReady; // test automation: ready up as soon as both players are in the room

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        bool explicitRoleSet = false;
        // Check command-line arguments for client/host flags
        string[] args = System.Environment.GetCommandLineArgs();
        if (args != null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg.Equals("-client", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("-player2", StringComparison.OrdinalIgnoreCase))
                {
                    isHost = false;
                    explicitRoleSet = true;
                }
                else if (arg.Equals("-host", StringComparison.OrdinalIgnoreCase) ||
                         arg.Equals("-player1", StringComparison.OrdinalIgnoreCase))
                {
                    isHost = true;
                    explicitRoleSet = true;
                }
                else if (arg.Equals("-offline", StringComparison.OrdinalIgnoreCase))
                {
                    offline = true;
                }
                else if (arg.Equals("-autoready", StringComparison.OrdinalIgnoreCase))
                {
                    autoReady = true;
                }
                else if (arg.Equals("-room", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    roomName = args[i + 1];
                }
            }
        }

        if (keptIsHost.HasValue)
        {
            isHost = keptIsHost.Value;
            roomName = keptRoom;
            offline = keptOffline;
            if (offline && keptBotDifficulty != null) botDifficulty=keptBotDifficulty;
            explicitRoleSet = true;
        }

        // Launched with no role flag: stay idle until the player picks Create/Join in the menu. After a match the
        // role and room are kept, and the rematch waits for Photon to release the old room.
        if (!explicitRoleSet && !offline)
        {
            localPlayerId = isHost ? hostPlayerId : clientPlayerId;
            return;
        }
        StartSession(isHost, isHost ? 20f : 0f);
    }

    private void Update()
    {
        if (autoReady && !offline && lobbyState != NetworkLobbyState.InGame && isClientConnected
            && !(isHost ? isHostReady : isClientReady))
            SetLocalReady(true);

        // Host manages match countdown when both players are ready
        if (isHost && lobbyState == NetworkLobbyState.StartingCountdown && pendingMapHash == null)
        {
            countdownTimer -= Time.deltaTime;
            if (countdownTimer <= 0f)
            {
                countdownTimer = 0f;
                BeginMapHandshake();
            }
        }
        if (isHost && lobbyState == NetworkLobbyState.StartingCountdown && pendingMapHash != null
            && MapHandshakeTimedOut(mapSentAt, Time.unscaledTime))
            AbortToLobby("MAP_ACK_TIMEOUT");

        if (isHost && !offline && lobbyState != NetworkLobbyState.InGame && Time.unscaledTime >= nextLobbyPush)
        {
            nextLobbyPush = Time.unscaledTime + 0.25f;
            FusionCommands.SendLobbyState(this);
        }
    }

    public void ConfigureHost(string room)
    {
        offline=false;
        if (!string.IsNullOrWhiteSpace(room)) roomName = room.Trim();
        isHost = true;
        isClientConnected = false;
        isHostReady = false;
        isClientReady = false;
        soloBot = false;
        lobbyState = NetworkLobbyState.LobbyWaiting;
        connectedPlayers.Clear();
        connectedPlayers.Add(hostPlayerId);
        StartSession(true, 6f);

        if (UnityLiveStateBridge.Instance != null)
        {
            UnityLiveStateBridge.Instance.StartBridgeServer();
        }

        OnLobbyStateChanged?.Invoke();
    }

    public void ConfigureClient(string room)
    {
        offline=false;
        if (!string.IsNullOrWhiteSpace(room)) roomName = room.Trim();
        isHost = false;
        isClientConnected = false;
        isHostReady = false;
        isClientReady = false;
        soloBot = false;
        lobbyState = NetworkLobbyState.LobbyWaiting;
        connectedPlayers.Clear();
        connectedPlayers.Add(clientPlayerId);
        StartSession(false, 12f);

        if (UnityLiveStateBridge.Instance != null)
        {
            UnityLiveStateBridge.Instance.StopBridgeServer();
        }

        OnLobbyStateChanged?.Invoke();
    }

    // Menu "back": drop the Photon session and forget the role so the next Create/Join starts clean.
    public void LeaveSession()
    {
        keptIsHost = null;
        keptOffline=false;
        isClientConnected = false;
        isHostReady = false;
        isClientReady = false;
        soloBot = false;
        lobbyState = NetworkLobbyState.LobbyWaiting;
        connectedPlayers.Clear();
        if (FusionSession.Instance != null) FusionSession.Instance.Leave();
        if (UnityLiveStateBridge.Instance != null) UnityLiveStateBridge.Instance.StopBridgeServer();
        OnLobbyStateChanged?.Invoke();
    }

    public void ConfigureSolo()
    {
        LeaveSession();
        offline=true;
        isHost=true;
        if(keptBotDifficulty!=null) botDifficulty=keptBotDifficulty;
        StartSession(true);
        if(UnityLiveStateBridge.Instance!=null) UnityLiveStateBridge.Instance.StartBridgeServer();
        OnLobbyStateChanged?.Invoke();
    }

    public void SetLocalReady(bool ready)
    {
        if (isHost)
        {
            isHostReady = ready;
            CheckBothReady();
        }
        else
        {
            isClientReady = ready;
            FusionCommands.SendReady(ready);
        }
        OnLobbyStateChanged?.Invoke();
    }

    // Host: the client's ready flag, from its Fusion connection only.
    public void SetClientReady(bool ready)
    {
        if (!isHost || lobbyState == NetworkLobbyState.InGame) return;
        isClientReady = ready;
        CheckBothReady();
        OnLobbyStateChanged?.Invoke();
    }

    public void StartSoloMatch(bool withBot = false)
    {
        if (isHost && lobbyState != NetworkLobbyState.InGame)
        {
            soloBot = withBot;
            if(withBot) keptBotDifficulty=botDifficulty;
            Debug.Log("[RTSNetworkManager] 🎮 Host manually started in solo test mode.");
            if (PrepareHostMap(out _)) StartMatch();
        }
    }

    public void CheckBothReady()
    {
        if (isHostReady && isClientReady && isClientConnected)
        {
            if (lobbyState != NetworkLobbyState.StartingCountdown && lobbyState != NetworkLobbyState.InGame)
            {
                lobbyState = NetworkLobbyState.StartingCountdown;
                countdownTimer = 3f;
                lobbyNotice = null;
                Debug.Log("[RTSNetworkManager] ⏱️ Both players READY! Starting 3-second match countdown...");
                OnLobbyStateChanged?.Invoke();
            }
        }
        else if (lobbyState == NetworkLobbyState.StartingCountdown)
        {
            lobbyState = isClientConnected ? NetworkLobbyState.LobbyReady : NetworkLobbyState.LobbyWaiting;
            countdownTimer = 3f;
            pendingMapHash = null;
            Debug.Log("[RTSNetworkManager] ⚠️ Ready cancelled by one of the players.");
            OnLobbyStateChanged?.Invoke();
        }
    }

    private bool PrepareHostMap(out MatchMapConfig config)
    {
        config = null;
        var lifecycle = MapLifecycleManager.Instance;
        if (lifecycle == null || !lifecycle.InitializeMap(LobbyNetworkUI.BuildMatchConfig())) return false;
        config = lifecycle.ActiveContext.Config;
        return true;
    }

    // The host sends its generated config (final seed after retries + mapHash); the client regenerates and acks.
    private void BeginMapHandshake()
    {
        if (!PrepareHostMap(out MatchMapConfig config))
        {
            AbortToLobby("host map generation failed");
            return;
        }
        pendingMapHash = config.mapHash;
        mapSentAt = Time.unscaledTime;
        if (FusionSession.Instance == null || !FusionSession.Instance.SendMapConfig(JsonUtility.ToJson(config)))
        {
            AbortToLobby("no Fusion session to send the map");
            return;
        }
        Debug.Log($"[RTSNetworkManager] Map sent to client (seed {config.seed}, hash {config.mapHash.Substring(0, 8)}...), waiting for ack.");
    }

    public void OnClientMapAck(MapReadyAckPayload ack)
    {
        if (!isHost || pendingMapHash == null || lobbyState != NetworkLobbyState.StartingCountdown) return;
        string hostHash = pendingMapHash;
        pendingMapHash = null;
        if (MapNetworkHandshake.VerifyClientAck(ack, hostHash, out string reason))
        {
            Debug.Log($"[RTSNetworkManager] Client map verified ({hostHash.Substring(0, 8)}...).");
            StartMatch();
        }
        else
        {
            AbortToLobby(reason);
        }
    }

    private void AbortToLobby(string reason)
    {
        Debug.LogError($"[RTSNetworkManager] Match start aborted: {reason}");
        pendingMapHash = null;
        lobbyNotice = reason;
        if (isHost && !offline) FusionCommands.SendLobbyNotice(reason);
        isHostReady = false;
        isClientReady = false;
        soloBot = false;
        countdownTimer = 3f;
        lobbyState = isClientConnected ? NetworkLobbyState.LobbyReady : NetworkLobbyState.LobbyWaiting;
        OnLobbyStateChanged?.Invoke();
    }

    public void StartMatch()
    {
        lobbyState = NetworkLobbyState.InGame;
        matchStartTime = Time.time;
        Debug.Log("[RTSNetworkManager] 🚀 MATCH STARTED! Authoritative gameplay is live.");
        if (isHost && UnityLiveStateBridge.Instance != null) UnityLiveStateBridge.Instance.StartBridgeServer(); // also after a lobby reload
        if (isHost && !offline) FusionCommands.SendLobbyState(this);
        OnLobbyStateChanged?.Invoke();
        OnMatchStarted?.Invoke();
    }

    // Host decides: it sends the client back and reloads after it; a client asks the host, or reloads alone if the
    // host is already gone (its join then retries until the host's lobby is up).
    public void ReturnToLobby()
    {
        if (returningToLobby) return;
        bool online = !offline && FusionSession.Instance != null;
        if (online && !isHost && FusionCommands.RequestLobby()) return;
        returningToLobby = true;
        bool told = online && isHost && FusionCommands.SendReturnToLobby();
        // ponytail: no ack; 0.5 s lets the RPC leave before the runner shuts down with the scene.
        StartCoroutine(ReloadLobbyScene(told ? 0.5f : 0f));
    }

    // DontDestroyOnLoad session objects would carry the old match into the lobby; the scene setup recreates them.
    // The AI bridge is reset instead: it keeps its port, which a recreated bridge could not bind again.
    public static IEnumerator ReloadLobbyScene(float delay = 0f)
    {
        if (UnityLiveStateBridge.Instance != null) UnityLiveStateBridge.Instance.ResetForLobby();
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        if (ClientNetworkSync.Instance != null) Destroy(ClientNetworkSync.Instance.gameObject);
        if (NetworkedActionRequest.Instance != null) Destroy(NetworkedActionRequest.Instance.gameObject);
        if (VictoryScreenUI.Instance != null) Destroy(VictoryScreenUI.Instance.gameObject);
        GameActionValidator.ResetPlanExecutionHistory();
        FusionCommands.ResetReplayGuard();
        yield return null; // Destroy is deferred; the new scene's Awake-time setup must see them gone.
        LobbyNetworkUI.CoverNextLoad = true;
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    public void UpdateLobbyStatusFromHost(bool hostReady, bool clientReady, bool clientConnected, float countdown, bool matchStarted)
    {
        if(offline) return;
        isHostReady = hostReady;
        isClientReady = clientReady;
        isClientConnected = clientConnected;
        countdownTimer = countdown;

        if (matchStarted && lobbyState != NetworkLobbyState.InGame)
        {
            StartMatch();
        }
        else if (!matchStarted && countdown > 0f && hostReady && clientReady)
        {
            if (lobbyState != NetworkLobbyState.StartingCountdown) lobbyNotice = null;
            lobbyState = NetworkLobbyState.StartingCountdown;
        }
        else if (!matchStarted)
        {
            lobbyState = clientConnected ? NetworkLobbyState.LobbyReady : NetworkLobbyState.LobbyWaiting;
        }

        OnLobbyStateChanged?.Invoke();
    }

    public void StartSession(bool asHost, float patience = 0f)
    {
        isHost = asHost;
        keptIsHost = asHost;
        keptRoom = roomName;
        keptOffline=offline;
        localPlayerId = asHost ? hostPlayerId : clientPlayerId;
        if (!connectedPlayers.Contains(localPlayerId))
        {
            connectedPlayers.Add(localPlayerId);
        }

        // Synchronize local player team across managers
        if (SelectionManager.Instance != null)
        {
            SelectionManager.Instance.playerTeam = localPlayerId;
        }

        if (FogOfWarManager.Instance != null)
        {
            FogOfWarManager.Instance.localPlayerTeam = localPlayerId;
        }

        if (PlayerEconomy.Instance != null)
        {
            PlayerEconomy.Instance.NotifyResourcesChanged();
        }

        // Position camera to focus on local player's home base
        var rtsCam = FindAnyObjectByType<RTSCameraController>();
        string localTeam = (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            ? SelectionManager.Instance.playerTeam : (asHost ? "Player1" : "Player2");

        TownCenter localTc = null;
        var allTcs = FindObjectsByType<TownCenter>();
        foreach (var tc in allTcs)
        {
            if (tc.teamId == localTeam) { localTc = tc; break; }
        }

        Vector3 spawnTarget = localTc != null ? localTc.transform.position : (asHost ? new Vector3(0f, 0f, -39f) : new Vector3(0f, 0f, 39f));
        if (rtsCam != null)
        {
            rtsCam.FocusOnPosition(spawnTarget);
        }
        else if (Camera.main != null)
        {
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(spawnTarget);
            Camera.main.transform.position = new Vector3(spawnTarget.x, gy + 20f, spawnTarget.z - 17f);
            Camera.main.transform.rotation = Quaternion.Euler(50f, 0f, 0f);
        }

        Debug.Log($"[RTSNetworkManager] 🎮 Started Session '{roomName}' as {(isHost ? "HOST (Player1)" : "CLIENT (Player2)")}");

        if (offline) return;
        var fusion = GetComponent<FusionSession>() ?? gameObject.AddComponent<FusionSession>();
        fusion.Begin(asHost, roomName, patience);
    }

    public void RegisterPlayerJoin(string playerId)
    {
        if(offline) return;
        if (!connectedPlayers.Contains(playerId))
        {
            connectedPlayers.Add(playerId);
            Debug.Log($"[RTSNetworkManager] Player joined session: {playerId}");
        }
        if (playerId == clientPlayerId)
        {
            isClientConnected = true;
            OnLobbyStateChanged?.Invoke();
        }
        OnPlayerJoined?.Invoke(playerId);
    }

    public void RegisterPlayerLeave(string playerId)
    {
        if(offline) return;
        if (connectedPlayers.Contains(playerId))
        {
            connectedPlayers.Remove(playerId);
            Debug.Log($"[RTSNetworkManager] Player left session: {playerId}");
            if (playerId == clientPlayerId && lobbyState == NetworkLobbyState.InGame)
                GameVictoryManager.Instance?.OpponentLeft(playerId);
            if (playerId == clientPlayerId)
            {
                isClientConnected = false;
                isClientReady = false;
                soloBot = false;
                CheckBothReady();
                OnLobbyStateChanged?.Invoke();
            }
            OnPlayerLeft?.Invoke(playerId);
        }
    }

    public bool IsPlayerConnected(string playerId)
    {
        return connectedPlayers.Contains(playerId);
    }
}
