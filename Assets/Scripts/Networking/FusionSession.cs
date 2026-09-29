using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

// F7-01: Fusion Host Mode session beside the HTTP path; gameplay state moves over in F7-03+.
public class FusionSession : MonoBehaviour
{
    public static FusionSession Instance { get; private set; }
    public NetworkRunner Runner { get; private set; }

    private void Awake() => Instance = this;

    // Identity comes from the connection only: the host's own PlayerRef is Player1, the one remote peer is Player2.
    public static string TeamOf(NetworkRunner runner, PlayerRef player)
    {
        if (runner.IsServer) return player == runner.LocalPlayer ? "Player1" : "Player2";
        return player == runner.LocalPlayer ? "Player2" : "Player1";
    }

    // A newer Begin (e.g. the player switched room) cancels the older one's pending retries.
    private int beginGeneration;
    private System.Threading.Tasks.Task<StartGameResult> starting;

    public async void Begin(bool asHost, string sessionName)
    {
        int generation = ++beginGeneration;
        // Shutting a runner down inside StartGame makes Fusion log a failed start; let it finish first.
        if (starting != null) await starting;
        if (generation != beginGeneration) return;
        if (Runner != null) await Runner.Shutdown();
        if (generation != beginGeneration) return;

        var go = new GameObject("FusionRunner");
        Runner = go.AddComponent<NetworkRunner>();
        go.AddComponent<FusionPlayerLog>();
        // UnityEvent fields are only created by serialization, so a runtime-added component starts with them null.
        var events = go.AddComponent<NetworkEvents>();
        events.OnReliableData ??= new NetworkEvents.ReliableDataEvent();
        events.OnReliableData.AddListener(OnReliableData);
        events.OnConnectRequest ??= new NetworkEvents.ConnectRequestEvent();
        events.OnConnectRequest.AddListener(OnConnectRequest);
        events.OnDisconnectedFromServer ??= new NetworkEvents.DisconnectFromServerEvent();
        events.OnDisconnectedFromServer.AddListener(OnHostLost);

        // Joining a room that does not exist yet fails with a Fusion error log each try; wait until it is listed.
        if (!asHost && !await WaitForRoom(events, sessionName, generation)) return;

        starting = Runner.StartGame(new StartGameArgs
        {
            GameMode = asHost ? GameMode.Host : GameMode.Client,
            SessionName = sessionName,
            PlayerCount = 2,
        });
        var result = await starting;
        starting = null;
        if (generation != beginGeneration) return;
        RTSNetworkManager.Instance?.NotifyLobbyStateChanged();
        if (result.Ok) { Debug.Log($"[FusionSession] {(asHost ? "Host" : "Client")} in session '{sessionName}'"); return; }
        // A client can come back from a rematch before the host's new session exists, or be refused mid-match.
        if (asHost) { Debug.LogError($"[FusionSession] StartGame failed: {result.ShutdownReason} {result.ErrorMessage}"); return; }
        Debug.LogWarning($"[FusionSession] Room '{sessionName}' not joinable yet ({result.ShutdownReason}); retrying.");
        RejoinLater(sessionName);
    }

    private async System.Threading.Tasks.Task<bool> WaitForRoom(NetworkEvents events, string sessionName, int generation)
    {
        bool listed = false;
        events.OnSessionListUpdate ??= new NetworkEvents.SessionListUpdateEvent();
        events.OnSessionListUpdate.AddListener((_, sessions) => listed = sessions.Exists(s => s.Name == sessionName && s.IsOpen));
        // The runner collects its callback components only in StartGame; the lobby wait comes before that.
        Runner.AddCallbacks(events);
        var lobby = await Runner.JoinSessionLobby(SessionLobby.ClientServer);
        if (generation != beginGeneration) return false;
        if (!lobby.Ok)
        {
            Debug.LogWarning($"[FusionSession] Photon lobby unavailable ({lobby.ShutdownReason}); retrying.");
            RejoinLater(sessionName);
            return false;
        }
        Debug.Log($"[FusionSession] Waiting for room '{sessionName}'...");
        while (!listed)
        {
            await System.Threading.Tasks.Task.Delay(250);
            if (this == null || generation != beginGeneration) return false;
        }
        Runner.RemoveCallbacks(events);
        return true;
    }

    private async void RejoinLater(string sessionName)
    {
        int generation = beginGeneration;
        await System.Threading.Tasks.Task.Delay(2000);
        if (this != null && generation == beginGeneration) Begin(false, sessionName);
    }

    // A running match has no seat to (re)join: the map, fog and state were never sent to a newcomer.
    private static void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
    {
        if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return;
        Debug.LogWarning($"[FusionSession] Refused connect from {request.RemoteAddress}: match in progress.");
        request.Refuse();
    }

    // Client: an established host connection dropped (host left or Fusion ConnectionTimeout); a refused join never
    // connected, and our own shutdown is `Requested`.
    private void OnHostLost(NetworkRunner runner, NetDisconnectReason reason)
    {
        var net = RTSNetworkManager.Instance;
        if (reason == NetDisconnectReason.Requested || net == null || net.isHost) return;
        if (ClientNetworkSync.Instance != null) ClientNetworkSync.Instance.isConnectedToHost = false;
        if (net.lobbyState != NetworkLobbyState.InGame)
        {
            // Host left the lobby: wait for it (or a new host) to open the room again.
            net.UpdateLobbyStatusFromHost(false, false, false, 3f, false);
            RejoinLater(net.roomName);
            return;
        }
        Debug.LogWarning($"[FusionSession] Host connection lost during match: {reason}");
        GameVictoryManager.Instance?.OpponentLeft(net.hostPlayerId);
    }

    private static readonly ReliableKey SnapshotKey = ReliableKey.FromInts(1, 0, 0, 0);
    private static readonly ReliableKey PlanKey = ReliableKey.FromInts(2, 0, 0, 0);
    private static readonly ReliableKey MapKey = ReliableKey.FromInts(3, 0, 0, 0);

    public bool SendMapConfig(string configJson)
    {
        if (Runner == null || !Runner.IsRunning || !Runner.IsServer) return false;
        bool sent = false;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            if (p == Runner.LocalPlayer) continue;
            Runner.SendReliableDataToPlayer(p, MapKey, Encoding.UTF8.GetBytes(configJson));
            sent = true;
        }
        return sent;
    }

    // An approved AI plan goes to the host whole (reliable data: no RPC size limit), so the host validates it atomically.
    public bool SendPlan(string planJson)
    {
        if (Runner == null || !Runner.IsRunning || Runner.IsServer) return false;
        Runner.SendReliableDataToServer(PlanKey, Encoding.UTF8.GetBytes(planJson));
        return true;
    }

    // Reliable data is a queue slower than 10 Hz of snapshots, so each peer has at most one in flight: stale ones are
    // skipped rather than queued, and the next send waits for the peer's ack.
    private readonly HashSet<PlayerRef> awaitingAck = new HashSet<PlayerRef>();
    private bool loggedSnapshotTarget;

    // Each peer gets the view of the team its connection maps to; the client never names the team it wants.
    public void PushSnapshots(string player1Json, string player2Json)
    {
        if (Runner == null || !Runner.IsRunning || !Runner.IsServer) return;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            if (p == Runner.LocalPlayer || awaitingAck.Contains(p)) continue;
            string team = TeamOf(Runner, p);
            Runner.SendReliableDataToPlayer(p, SnapshotKey, Gzip(team == "Player1" ? player1Json : player2Json));
            awaitingAck.Add(p);
            if (!loggedSnapshotTarget) { loggedSnapshotTarget = true; Debug.Log($"[FusionSession] Snapshot to {p} = {team}"); }
        }
    }

    public void SnapshotAcked(PlayerRef p) => awaitingAck.Remove(p);

    private void OnReliableData(NetworkRunner runner, PlayerRef sender, ReliableKey key, byte[] data)
    {
        if (runner.IsServer)
        {
            if (key != PlanKey || sender == runner.LocalPlayer) return;
            if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return;
            ActionPlanData plan = JsonUtility.FromJson<ActionPlanData>(Encoding.UTF8.GetString(data));
            plan?.Normalize();
            bool ok = AiCommanderPanel.ExecutePlanOnHost(plan, TeamOf(runner, sender), out string reason);
            FusionCommands.Rpc_Result(runner, sender, "plan " + plan?.plan_id, ok, reason);
            return;
        }
        if (key == MapKey)
        {
            ApplyHostMap(runner, Encoding.UTF8.GetString(data));
            return;
        }
        if (key != SnapshotKey) return;
        FusionCommands.Rpc_SnapshotAck(runner);
        if (ClientNetworkSync.Instance != null) ClientNetworkSync.Instance.ApplyHostSnapshot(Gunzip(data), (float)runner.GetPlayerRtt(runner.LocalPlayer) * 1000f);
    }

    // The client builds nothing from its own lobby values: it regenerates the host's config and must reach its hash.
    private static void ApplyHostMap(NetworkRunner runner, string json)
    {
        MatchMapConfig config = JsonUtility.FromJson<MatchMapConfig>(json);
        var ack = MapNetworkHandshake.ProcessHostConfigOnClient(TeamOf(runner, runner.LocalPlayer), config, out MapRuntimeContext context);
        if (ack.isReady && MapLifecycleManager.Instance != null) MapLifecycleManager.Instance.ApplyMap(context);
        else if (ack.isReady) ack = new MapReadyAckPayload(ack.playerId, ack.mapHash, false, "NO_MAP_LIFECYCLE");
        Debug.Log($"[FusionSession] Host map seed {config?.seed}: {(ack.isReady ? "applied" : "FAILED " + ack.clientError)}");
        string error = ack.clientError ?? "";
        FusionCommands.Rpc_MapAck(runner, ack.isReady, ack.mapHash ?? "", error.Length > 150 ? error.Substring(0, 150) : error);
    }

    private static byte[] Gzip(string json)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest)) { byte[] b = Encoding.UTF8.GetBytes(json); gz.Write(b, 0, b.Length); }
        return ms.ToArray();
    }

    private static string Gunzip(byte[] data)
    {
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private void OnDestroy()
    {
        if (Runner != null) Runner.Shutdown();
    }
}

public class FusionCommands : SimulationBehaviour
{
    private static int nextRequestId;
    // Host side: highest request id executed per connection; RPCs are reliable and ordered, so anything else is a replay.
    private static readonly Dictionary<PlayerRef, int> lastRequestId = new Dictionary<PlayerRef, int>();

    public static void ForgetPeer(PlayerRef p) => lastRequestId.Remove(p);
    public static void ResetReplayGuard() => lastRequestId.Clear();

    private static NetworkRunner LiveRunner()
    {
        NetworkRunner runner = FusionSession.Instance != null ? FusionSession.Instance.Runner : null;
        return runner != null && runner.IsRunning ? runner : null;
    }

    public static bool RequestLobby()
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || runner.IsServer) return false;
        Rpc_RequestLobby(runner);
        return true;
    }

    public static bool SendReturnToLobby()
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || !runner.IsServer) return false;
        Rpc_ReturnToLobby(runner);
        return true;
    }

    // A client cannot pull the host out of a running match; after game over the host coordinates the return.
    [Rpc]
    private static void Rpc_RequestLobby(NetworkRunner runner, RpcInfo info = default)
    {
        if (!runner.IsServer || info.Source == runner.LocalPlayer) return;
        if (GameVictoryManager.Instance == null || !GameVictoryManager.Instance.IsGameEnded) return;
        RTSNetworkManager.Instance?.ReturnToLobby();
    }

    [Rpc]
    private static void Rpc_ReturnToLobby(NetworkRunner runner)
    {
        if (runner.IsServer || RTSNetworkManager.Instance == null) return;
        Debug.Log("[FusionCommands] Host returned to lobby.");
        RTSNetworkManager.Instance.StartCoroutine(RTSNetworkManager.ReloadLobbyScene());
    }

    public static bool TrySend(ActionRequestPayload payload)
    {
        NetworkRunner runner = FusionSession.Instance != null ? FusionSession.Instance.Runner : null;
        if (runner == null || !runner.IsRunning || runner.IsServer) return false;
        payload.player_id = null;
        payload.request_id = ++nextRequestId;
        Rpc_Command(runner, JsonUtility.ToJson(payload));
        return true;
    }

    // Static RPCs reach every peer; only the host acts, with the team of the sending connection, never the body's.
    [Rpc]
    public static void Rpc_Command(NetworkRunner runner, string json, RpcInfo info = default)
    {
        if (!runner.IsServer || info.Source == runner.LocalPlayer) return;
        ActionRequestPayload req = JsonUtility.FromJson<ActionRequestPayload>(json);
        if (req == null) return;
        string team = FusionSession.TeamOf(runner, info.Source);
        string id = $"{req.action_type} #{req.request_id}";
        if (lastRequestId.TryGetValue(info.Source, out int last) && req.request_id <= last)
        {
            Debug.LogWarning($"[FusionCommands] {id} from {team} rejected: replayed request id (last {last}).");
            Rpc_Result(runner, info.Source, id, false, "replayed request");
            return;
        }
        lastRequestId[info.Source] = req.request_id;
        bool ok = NetworkedActionRequest.Instance != null && NetworkedActionRequest.Instance.ExecuteOnHost(req, team);
        Debug.Log($"[FusionCommands] {id} from {info.Source} = {team} unit '{req.unit_id}': {(ok ? "PASS" : "REJECT")}");
        Rpc_Result(runner, info.Source, id, ok, ok ? "" : "rejected by host");
    }

    // The host's answer to one command or plan, sent only to the peer that asked.
    public static void Rpc_Result(NetworkRunner runner, PlayerRef target, string id, bool ok, string message)
    {
        if (message != null && message.Length > 200) message = message.Substring(0, 200);
        Rpc_ResultTo(runner, target, id, ok, message ?? "");
    }

    [Rpc]
    private static void Rpc_ResultTo(NetworkRunner runner, [RpcTarget] PlayerRef target, string id, NetworkBool ok, string message)
    {
        if (runner.IsServer) return;
        Debug.Log($"[FusionCommands] Host result {id}: {(ok ? "PASS" : "REJECT")} {message}");
        bool plan = id.StartsWith("plan ");
        if (AoEHUDManager.Instance != null && (plan || !ok))
            AoEHUDManager.Instance.ShowStatusMessage(ok ? $"✅ AI plan accepted: {message}" : $"❌ Host rejected {id}: {message}");
    }

    public static bool SendReady(bool ready)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || runner.IsServer) return false;
        Rpc_Ready(runner, ready);
        return true;
    }

    [Rpc]
    private static void Rpc_Ready(NetworkRunner runner, NetworkBool ready, RpcInfo info = default)
    {
        if (!runner.IsServer || info.Source == runner.LocalPlayer || RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.SetClientReady(ready);
    }

    // Host → client lobby view; the host alone owns ready/countdown/map choice.
    public static void SendLobbyState(RTSNetworkManager net)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || !runner.IsServer) return;
        Rpc_LobbyState(runner, net.isHostReady, net.isClientReady, net.countdownTimer,
            net.lobbyState == NetworkLobbyState.InGame, (int)LobbyNetworkUI.SelectedPresetId, LobbyNetworkUI.SelectedSeed);
    }

    [Rpc]
    private static void Rpc_LobbyState(NetworkRunner runner, NetworkBool hostReady, NetworkBool clientReady, float countdown,
        NetworkBool matchStarted, int preset, uint seed)
    {
        if (runner.IsServer || RTSNetworkManager.Instance == null) return;
        if (ClientNetworkSync.Instance != null)
        {
            ClientNetworkSync.Instance.isConnectedToHost = true;
            ClientNetworkSync.Instance.currentPingMs = (float)runner.GetPlayerRtt(runner.LocalPlayer) * 1000f;
        }
        LobbyNetworkUI.SelectedPresetId = (MapPresetId)preset;
        LobbyNetworkUI.SelectedSeed = seed;
        RTSNetworkManager.Instance.UpdateLobbyStatusFromHost(hostReady, clientReady, true, countdown, matchStarted);
    }

    [Rpc]
    public static void Rpc_MapAck(NetworkRunner runner, NetworkBool ready, string mapHash, string error, RpcInfo info = default)
    {
        if (!runner.IsServer || info.Source == runner.LocalPlayer || RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.OnClientMapAck(new MapReadyAckPayload(FusionSession.TeamOf(runner, info.Source), mapHash, ready, error));
    }

    [Rpc]
    public static void Rpc_SnapshotAck(NetworkRunner runner, RpcInfo info = default)
    {
        if (runner.IsServer && FusionSession.Instance != null) FusionSession.Instance.SnapshotAcked(info.Source);
    }
}

public class FusionPlayerLog : SimulationBehaviour, IPlayerJoined, IPlayerLeft
{
    public void PlayerJoined(PlayerRef player)
    {
        string team = FusionSession.TeamOf(Runner, player);
        Debug.Log($"[FusionSession] OnPlayerJoined {player} = {team} (players: {Count()})");
        if (Runner.IsServer && player != Runner.LocalPlayer) RTSNetworkManager.Instance?.RegisterPlayerJoin(team);
    }

    public void PlayerLeft(PlayerRef player)
    {
        string team = FusionSession.TeamOf(Runner, player);
        Debug.Log($"[FusionSession] OnPlayerLeft {player} = {team} (players: {Count()})");
        if (Runner.IsServer && FusionSession.Instance != null) FusionSession.Instance.SnapshotAcked(player);
        if (Runner.IsServer) FusionCommands.ForgetPeer(player);
        if (Runner.IsServer && player != Runner.LocalPlayer) RTSNetworkManager.Instance?.RegisterPlayerLeave(team);
    }

    private int Count()
    {
        int n = 0;
        foreach (var _ in Runner.ActivePlayers) n++;
        return n;
    }
}
