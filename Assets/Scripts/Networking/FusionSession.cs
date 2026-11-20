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
    // Closed runners may still deliver callbacks while their asynchronous shutdown finishes.
    public static bool IsCurrentRunner(NetworkRunner runner) => runner!=null && Instance!=null && Instance.Runner==runner
        && RTSNetworkManager.Instance!=null && !RTSNetworkManager.Instance.offline;

    private void Awake() => Instance = this;

    // N1: snapshot traffic per 10 s window, logged once per window while a match runs (host: sent, client: received).
    private int statSnapshots, statBytes, statRawBytes;
    private float statMaxGap, statLastSnapshot = -1f, statWindowStart = -1f;
    private int statFrames;
    public static int ClientStallFrames, ClientMovingFrames;
    // Development-only fault seams for the two-instance network test: -netversion X fakes another build version,
    // -netmapfault noack|throw makes the client skip or fail the map ack.
    private static string DevArg(string flag)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, flag);
        return Debug.isDebugBuild && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
    // Lazy: Debug.isDebugBuild cannot run in a MonoBehaviour's static initializer.
    private static string buildVersion;
    internal static string BuildVersion => buildVersion ??= DevArg("-netversion") ?? Application.version;
    private static string MapFault => DevArg("-netmapfault");
    public static readonly bool DiagnosticsEnabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-netstats") >= 0;

    private void CountSnapshot(int bytes, int rawBytes)
    {
        if (!DiagnosticsEnabled) return;
        float now = Time.realtimeSinceStartup;
        if (statLastSnapshot >= 0f) statMaxGap = Mathf.Max(statMaxGap, now - statLastSnapshot);
        statLastSnapshot = now;
        statSnapshots++;
        statBytes += bytes;
        statRawBytes += rawBytes;
    }

    private void Update()
    {
        if (!DiagnosticsEnabled || Runner == null || !Runner.IsRunning || RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return;
        float now = Time.realtimeSinceStartup;
        if (statWindowStart < 0f) statWindowStart = now;
        statFrames++;
        float span = now - statWindowStart;
        if (span < 10f) return;
        if (statLastSnapshot >= 0f) statMaxGap = Mathf.Max(statMaxGap, now - statLastSnapshot);
        string stall = Runner.IsServer ? "" : $", moving-unit stall frames {(ClientMovingFrames > 0 ? 100f * ClientStallFrames / ClientMovingFrames : 0f):F1}%";
        Debug.Log($"[NetStats] {(Runner.IsServer ? "host sent" : "client got")} {statSnapshots / span:F1} snapshots/s, " +
            $"{statBytes / span / 1024f:F1} KB/s gzip ({statRawBytes / span / 1024f:F1} KB/s json, {(statSnapshots > 0 ? statBytes / statSnapshots : 0)} B avg), " +
            $"max gap {statMaxGap * 1000f:F0} ms, {statFrames / span:F0} fps, rtt {PeerPingMs():F0} ms, units {FogOfWarManager.RegisteredUnits.Count}{stall}");
        statSnapshots = statBytes = statRawBytes = statFrames = ClientStallFrames = ClientMovingFrames = 0;
        statMaxGap = 0f;
        statWindowStart = now;
    }

    // Identity comes from the connection only: the host's own PlayerRef is Player1, the one remote peer is Player2.
    public static string TeamOf(NetworkRunner runner, PlayerRef player)
    {
        if (runner.IsServer) return player == runner.LocalPlayer ? "Player1" : "Player2";
        return player == runner.LocalPlayer ? "Player2" : "Player1";
    }

    public enum Link { Idle, Connecting, SearchingRoom, Joining, InRoom, RoomNotFound, RoomTaken, Failed }
    public Link State { get; private set; }
    public string StateDetail { get; private set; } = "";

    private void SetLink(Link state, string detail = "")
    {
        State = state;
        StateDetail = detail;
        RTSNetworkManager.Instance?.NotifyLobbyStateChanged();
    }

    // Round trip to the other peer in ms (host: the client; client: the host); -1 before a peer is connected.
    public float PeerPingMs()
    {
        if (Runner == null || !Runner.IsRunning) return -1f;
        if (!Runner.IsServer) return (float)Runner.GetPlayerRtt(Runner.LocalPlayer) * 1000f;
        foreach (PlayerRef p in Runner.ActivePlayers)
            if (p != Runner.LocalPlayer) return (float)Runner.GetPlayerRtt(p) * 1000f;
        return -1f;
    }

    // A newer Begin (e.g. the player switched room) cancels the older one's pending retries.
    private int beginGeneration;
    private System.Threading.Tasks.Task<StartGameResult> starting;
    // A scene reload destroys this component before Photon has released the old room; the next session waits for it.
    private static System.Threading.Tasks.Task pendingShutdown;

    private async System.Threading.Tasks.Task ShutdownRunner()
    {
        NetworkRunner old = Runner;
        Runner = null;
        ClientNetworkSync.Instance?.ResetOutcomes();
        awaitingAck.Clear();
        snapshotSequence = lastReceivedSnapshot = 0;
        WantFreshSnapshot = false;
        statSnapshots = statBytes = statRawBytes = statFrames = 0;
        statLastSnapshot = statWindowStart = -1f;
        statMaxGap = 0f;
        if (old != null) pendingShutdown = old.Shutdown();
        // A runner whose GameObject was destroyed with the scene may never report completion; never wait on it forever.
        if (pendingShutdown != null) await System.Threading.Tasks.Task.WhenAny(pendingShutdown, System.Threading.Tasks.Task.Delay(3000));
        pendingShutdown = null;
    }

    // patience: host = seconds to keep retrying while the old room still exists; client = seconds to wait for the room
    // to be listed (0 = wait forever, used when coming back from a match).
    public async void Begin(bool asHost, string sessionName, float patience = 0f)
    {
        int generation = ++beginGeneration;
        // Shutting a runner down inside StartGame makes Fusion log a failed start; let it finish first.
        if (starting != null) await System.Threading.Tasks.Task.WhenAny(starting, System.Threading.Tasks.Task.Delay(5000));
        if (generation != beginGeneration) return;
        await ShutdownRunner();
        if (generation != beginGeneration) return;
        float giveUp = Time.realtimeSinceStartup + patience;

        while (true)
        {
            SetLink(asHost ? Link.Connecting : Link.SearchingRoom);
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
            events.OnShutdown ??= new NetworkEvents.ShutdownEvent();
            events.OnShutdown.AddListener((r, reason) => { if (reason != ShutdownReason.Ok) HostLost(r, reason.ToString()); });

            // Joining a room that does not exist yet fails with a Fusion error log each try; wait until it is listed.
            if (!asHost)
            {
                int wait = await WaitForRoom(events, sessionName, generation, patience > 0f ? giveUp : float.MaxValue);
                if (generation != beginGeneration) return;
                if (wait == 1)
                {
                    await ShutdownRunner();
                    SetLink(Link.RoomNotFound, sessionName);
                    return;
                }
                if (wait == 2)
                {
                    await ShutdownRunner();
                    if (patience > 0f && Time.realtimeSinceStartup >= giveUp) { SetLink(Link.Failed, "Photon sunucusuna ulaşılamadı"); return; }
                    await System.Threading.Tasks.Task.Delay(2000);
                    if (generation != beginGeneration) return;
                    continue;
                }
                SetLink(Link.Joining, sessionName);
            }

            starting = Runner.StartGame(new StartGameArgs
            {
                GameMode = asHost ? GameMode.Host : GameMode.Client,
                SessionName = sessionName,
                PlayerCount = 2,
                ConnectionToken = Encoding.UTF8.GetBytes(BuildVersion),
            });
            var result = await starting;
            starting = null;
            if (generation != beginGeneration) return;
            if (result.Ok)
            {
                Debug.Log($"[FusionSession] {(asHost ? "Host" : "Client")} in session '{sessionName}'");
                SetLink(Link.InRoom, sessionName);
                return;
            }

            await ShutdownRunner();
            if (generation != beginGeneration) return;
            bool taken = result.ShutdownReason == ShutdownReason.GameIdAlreadyExists;
            if (asHost && taken && Time.realtimeSinceStartup < giveUp)
            {
                // The previous match's room is released by Photon a few seconds after its host left.
                Debug.Log($"[FusionSession] Room '{sessionName}' still held by Photon; retrying.");
                await System.Threading.Tasks.Task.Delay(1500);
                if (generation != beginGeneration) return;
                continue;
            }
            if (asHost) { Debug.LogError($"[FusionSession] StartGame failed: {result.ShutdownReason} {result.ErrorMessage}"); SetLink(taken ? Link.RoomTaken : Link.Failed, sessionName); return; }
            if (result.ShutdownReason == ShutdownReason.GameIsFull) { SetLink(Link.Failed, "Oda dolu"); return; }
            // Refused (other build version or a match in progress): retrying cannot help a join from the menu. A rejoin
            // after a match (patience 0) keeps waiting for the host's next lobby.
            if (result.ShutdownReason == ShutdownReason.ConnectionRefused && patience > 0f)
            { SetLink(Link.Failed, UiText.Format("network.refused", BuildVersion)); return; }
            Debug.LogWarning($"[FusionSession] Room '{sessionName}' not joinable yet ({result.ShutdownReason}); retrying.");
            if (patience > 0f && Time.realtimeSinceStartup >= giveUp) { SetLink(Link.RoomNotFound, sessionName); return; }
            await System.Threading.Tasks.Task.Delay(2000);
            if (generation != beginGeneration) return;
        }
    }

    // Leave the room and go back to idle (menu "back").
    public async void Leave()
    {
        int generation=++beginGeneration;
        if (starting != null) await System.Threading.Tasks.Task.WhenAny(starting, System.Threading.Tasks.Task.Delay(5000));
        if(generation!=beginGeneration) return;
        await ShutdownRunner();
        if(generation==beginGeneration) SetLink(Link.Idle);
    }

    // 0 = listed, 1 = timed out, 2 = Photon lobby unavailable, -1 = cancelled by a newer Begin.
    private async System.Threading.Tasks.Task<int> WaitForRoom(NetworkEvents events, string sessionName, int generation, float giveUp)
    {
        bool listed = false;
        events.OnSessionListUpdate ??= new NetworkEvents.SessionListUpdateEvent();
        events.OnSessionListUpdate.AddListener((_, sessions) => listed = sessions.Exists(s => s.Name == sessionName && s.IsOpen));
        // The runner collects its callback components only in StartGame; the lobby wait comes before that.
        Runner.AddCallbacks(events);
        var lobby = await Runner.JoinSessionLobby(SessionLobby.ClientServer);
        if (generation != beginGeneration) return -1;
        if (!lobby.Ok)
        {
            Debug.LogWarning($"[FusionSession] Photon lobby unavailable ({lobby.ShutdownReason}).");
            return 2;
        }
        Debug.Log($"[FusionSession] Waiting for room '{sessionName}'...");
        while (!listed)
        {
            await System.Threading.Tasks.Task.Delay(250);
            if (this == null || generation != beginGeneration) return -1;
            if (Time.realtimeSinceStartup >= giveUp) return 1;
        }
        Runner.RemoveCallbacks(events);
        return 0;
    }

    private async void RejoinLater(string sessionName)
    {
        int generation = beginGeneration;
        await System.Threading.Tasks.Task.Delay(2000);
        if (this != null && generation == beginGeneration) Begin(false, sessionName);
    }

    // A running match has no seat to (re)join: the map, fog and state were never sent to a newcomer.
    // Builds must match exactly (bundleVersion; bump it when the protocol, data or map generation changes).
    public static bool VersionAccepted(byte[] token, string hostVersion) =>
        token != null && token.Length > 0 && Encoding.UTF8.GetString(token) == hostVersion;

    private static void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
    {
        bool inGame = RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame;
        if (!inGame && VersionAccepted(token, BuildVersion)) return;
        Debug.LogWarning($"[FusionSession] Refused connect from {request.RemoteAddress}: " +
                         (inGame ? "match in progress." : $"version mismatch (host {BuildVersion})."));
        request.Refuse();
    }

    // Client: an established host connection dropped (host left or Fusion ConnectionTimeout); a refused join never
    // connected. A host that quits cleanly shuts our runner down instead of disconnecting it; our own shutdown
    // clears Runner first, so IsCurrentRunner filters it.
    private void OnHostLost(NetworkRunner runner, NetDisconnectReason reason) => HostLost(runner, reason.ToString());

    private void HostLost(NetworkRunner runner, string reason)
    {
        if(!IsCurrentRunner(runner)) return;
        var net = RTSNetworkManager.Instance;
        if (net == null || net.isHost) return;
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

    private static readonly byte[] SnapshotAckData = { 1 };
    private static readonly ReliableKey PlanKey = ReliableKey.FromInts(2, 0, 0, 0);
    private static readonly ReliableKey MapKey = ReliableKey.FromInts(3, 0, 0, 0);
    private static readonly ReliableKey AiQueryKey = ReliableKey.FromInts(4, 0, 0, 0);
    private static readonly ReliableKey AiReplyKey = ReliableKey.FromInts(5, 0, 0, 0);
    private static readonly ReliableKey AiProgressKey = ReliableKey.FromInts(6, 0, 0, 0);
    private const int MaxAiQueryBytes = 4096;

    // Client → host: one AI question (AiRequestRouter); the host answers only the sending connection.
    public bool SendAiQuery(string json)
    {
        if (Runner == null || !Runner.IsRunning || Runner.IsServer) return false;
        Runner.SendReliableDataToServer(AiQueryKey, Encoding.UTF8.GetBytes(json));
        return true;
    }

    public void SendAiToPeer(PlayerRef peer, bool final, string json)
    {
        if (Runner == null || !Runner.IsRunning || !Runner.IsServer || peer == Runner.LocalPlayer) return;
        // The reply can outlive the asker's connection (LLM calls take seconds).
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            if (p != peer) continue;
            Runner.SendReliableDataToPlayer(peer, final ? AiReplyKey : AiProgressKey, Encoding.UTF8.GetBytes(json));
            return;
        }
    }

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

    // The host already owns the schema-validated plan. The client sends only its approval/rejection.
    public bool SendPlanDecision(string planId, bool approve)
    {
        if (Runner == null || !Runner.IsRunning || Runner.IsServer) return false;
        byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new AiRequestRouter.PlanDecision { plan_id = planId, approve = approve }));
        if (!AiRequestRouter.TryReadDecision(data, out _)) return false;
        Runner.SendReliableDataToServer(PlanKey, data);
        return true;
    }

    private System.Collections.IEnumerator DelayApprovalReply(NetworkRunner runner, PlayerRef sender, string id, bool ok, string report)
    {
        yield return new WaitForSecondsRealtime(20f);
        if (IsCurrentRunner(runner) && runner.IsRunning)
            FusionCommands.Rpc_Result(runner, sender, "plan " + id, ok, report);
    }

    // Unique transfer keys prevent a new snapshot replacing an earlier transfer. One outstanding view per peer
    // bounds normal traffic; an expired acknowledgement allows recovery without permanently freezing replication.
    private readonly Dictionary<PlayerRef, (int sequence, float sentAt)> awaitingAck = new Dictionary<PlayerRef, (int, float)>();
    private int snapshotSequence, lastReceivedSnapshot;
    private bool loggedSnapshotTarget;
    public bool WantFreshSnapshot { get; set; }
    public bool CanSendSnapshot
    {
        get
        {
            if (!IsCurrentRunner(Runner) || !Runner.IsRunning || !Runner.IsServer || RTSNetworkManager.Instance == null
                || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return false;
            foreach (var p in Runner.ActivePlayers)
                if (p != Runner.LocalPlayer && SnapshotReady(p)) return true;
            return false;
        }
    }
    private bool SnapshotReady(PlayerRef p) => !awaitingAck.TryGetValue(p, out var pending)
        || Time.realtimeSinceStartup - pending.sentAt >= 2f;

    // Each peer gets the view of the team its connection maps to; the client never names the team it wants.
    public void PushSnapshots(string player1Json, string player2Json)
    {
        if (!CanSendSnapshot) return;
        WantFreshSnapshot = false;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            if (p == Runner.LocalPlayer || !SnapshotReady(p)) continue;
            string team = TeamOf(Runner, p);
            string json = team == "Player1" ? player1Json : player2Json;
            byte[] packed = Gzip(json);
            int sequence = ++snapshotSequence;
            awaitingAck[p] = (sequence, Time.realtimeSinceStartup);
            Runner.SendReliableDataToPlayer(p, ReliableKey.FromInts(1, sequence, 0, 0), packed);
            CountSnapshot(packed.Length, Encoding.UTF8.GetByteCount(json));
            if (!loggedSnapshotTarget) { loggedSnapshotTarget = true; Debug.Log($"[FusionSession] Snapshot to {p} = {team}"); }
        }
    }

    private void SnapshotAcked(PlayerRef p, int sequence)
    {
        if (!awaitingAck.TryGetValue(p, out var pending) || pending.sequence != sequence) return;
        awaitingAck.Remove(p);
        WantFreshSnapshot = true;
    }

    public void ForgetPeerSnapshots(PlayerRef p)
    {
        awaitingAck.Remove(p);
        if (Runner != null) AiRequestRouter.ForgetTeam(TeamOf(Runner, p));
    }

    private void OnReliableData(NetworkRunner runner, PlayerRef sender, ReliableKey key, byte[] data)
    {
        if(!IsCurrentRunner(runner)) return;
        key.GetInts(out int kind, out int sequence, out _, out _);
        if (runner.IsServer)
        {
            if (sender == runner.LocalPlayer) return;
            if (kind == 7 && data.Length == 1) { SnapshotAcked(sender, sequence); return; }
            if (key == AiQueryKey)
            {
                if (data.Length <= MaxAiQueryBytes) AiRequestRouter.OnPeerQuery(sender, TeamOf(runner, sender), Encoding.UTF8.GetString(data));
                return;
            }
            if (key == FusionCommands.CommandKey)
            {
                if (data.Length <= FusionCommands.MaxCommandBytes) FusionCommands.OnCommand(runner, sender, Encoding.UTF8.GetString(data));
                return;
            }
            if (key != PlanKey) return;
            if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return;
            if (!AiRequestRouter.TryReadDecision(data, out var decision))
            {
                Debug.LogWarning("[FusionSession] Invalid AI plan decision rejected.");
                return;
            }
            if (NetworkCommandChecks.ApprovalDisconnectCheck && decision.approve &&
                decision.plan_id == NetworkCommandChecks.DisconnectPlan)
            {
                Debug.Log("[NetParity] PASS host received approval before disconnect");
                Application.Quit(0);
                return;
            }
            bool ok = AiRequestRouter.DecidePlan(TeamOf(runner, sender), decision.plan_id, decision.approve, out string reason, out string report);
            if (NetworkCommandChecks.LateApprovalCheck && decision.plan_id == NetworkCommandChecks.LateApprovalPlan)
            {
                if (!NetworkCommandChecks.MissingApprovalCheck)
                    StartCoroutine(DelayApprovalReply(runner, sender, decision.plan_id, ok, string.IsNullOrEmpty(report) ? reason : report));
                return;
            }
            FusionCommands.Rpc_Result(runner, sender, "plan " + decision.plan_id, ok, string.IsNullOrEmpty(report) ? reason : report);
            return;
        }
        if (key == MapKey)
        {
            ApplyHostMap(runner, Encoding.UTF8.GetString(data));
            return;
        }
        if (key == AiReplyKey || key == AiProgressKey)
        {
            AiRequestRouter.OnHostMessage(key == AiReplyKey, Encoding.UTF8.GetString(data));
            return;
        }
        if (kind != 1) return;
        runner.SendReliableDataToServer(ReliableKey.FromInts(7, sequence, 0, 0), SnapshotAckData);
        if (sequence <= lastReceivedSnapshot) return;
        lastReceivedSnapshot = sequence;
        string snapshot = Gunzip(data);
        CountSnapshot(data.Length, Encoding.UTF8.GetByteCount(snapshot));
        if (ClientNetworkSync.Instance != null) ClientNetworkSync.Instance.ApplyHostSnapshot(snapshot, (float)runner.GetPlayerRtt(runner.LocalPlayer) * 1000f);
    }

    // The client builds nothing from its own lobby values: it regenerates the host's config and must reach its hash.
    private static void ApplyHostMap(NetworkRunner runner, string json)
    {
        MatchMapConfig config = null;
        MapReadyAckPayload ack;
        // Any failure still answers, so the host aborts with a reason instead of waiting for the ack timeout.
        try
        {
            config = JsonUtility.FromJson<MatchMapConfig>(json);
            if (MapFault == "throw") throw new System.InvalidOperationException("netmapfault");
            if (MapFault == "noack") { Debug.LogWarning("[FusionSession] netmapfault: map ack withheld"); return; }
            ack = MapNetworkHandshake.ProcessHostConfigOnClient(TeamOf(runner, runner.LocalPlayer), config, out MapRuntimeContext context);
            if (ack.isReady && MapLifecycleManager.Instance != null) MapLifecycleManager.Instance.ApplyMap(context);
            else if (ack.isReady) ack = new MapReadyAckPayload(ack.playerId, ack.mapHash, false, "NO_MAP_LIFECYCLE");
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            ack = new MapReadyAckPayload(TeamOf(runner, runner.LocalPlayer), "", false, "CLIENT_EXCEPTION: " + e.Message);
        }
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
        if (Runner != null) pendingShutdown = Runner.Shutdown();
    }
}

// Gameplay runs in Unity Update, not Fusion ticks. Waiting for the sender tick can stall
// ordered gameplay and lobby RPCs when frame rates differ.
public class FusionCommands : SimulationBehaviour
{
    private static int nextRequestId;
    // Host side: highest request id executed per connection; commands share one reliable ordered stream, so anything else is a replay.
    private static readonly Dictionary<PlayerRef, int> lastRequestId = new Dictionary<PlayerRef, int>();

    public static void ForgetPeer(PlayerRef p) => lastRequestId.Remove(p);
    public static void ResetReplayGuard() => lastRequestId.Clear();

    private static NetworkRunner LiveRunner()
    {
        NetworkRunner runner = FusionSession.Instance != null ? FusionSession.Instance.Runner : null;
        return FusionSession.IsCurrentRunner(runner) && runner.IsRunning ? runner : null;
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
    [Rpc(TickAligned = false)]
    private static void Rpc_RequestLobby(NetworkRunner runner, RpcInfo info = default)
    {
        if (!FusionSession.IsCurrentRunner(runner) || !runner.IsServer || info.Source == runner.LocalPlayer) return;
        if (GameVictoryManager.Instance == null || !GameVictoryManager.Instance.IsGameEnded) return;
        RTSNetworkManager.Instance?.ReturnToLobby();
    }

    [Rpc(TickAligned = false)]
    private static void Rpc_ReturnToLobby(NetworkRunner runner)
    {
        if (!FusionSession.IsCurrentRunner(runner) || runner.IsServer || RTSNetworkManager.Instance == null) return;
        Debug.Log("[FusionCommands] Host returned to lobby.");
        RTSNetworkManager.Instance.StartCoroutine(RTSNetworkManager.ReloadLobbyScene());
    }

    public static bool TrySend(ActionRequestPayload payload)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || !runner.IsRunning || runner.IsServer) return false;
        payload.player_id = null;
        payload.request_id = ++nextRequestId;
        byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
        if (data.Length > MaxCommandBytes) return false;
        runner.SendReliableDataToServer(CommandKey, data);
        return true;
    }

    // NAV-01: a group order's GUID list outgrows the 512 B RPC payload, so every command shares one ordered
    // reliable stream (mixing channels could reorder a group move and a later stop).
    internal static readonly ReliableKey CommandKey = ReliableKey.FromInts(8, 0, 0, 0);
    internal const int MaxCommandBytes = 16384;

    // Only the host acts, with the team of the sending connection, never the body's.
    internal static void OnCommand(NetworkRunner runner, PlayerRef source, string json)
    {
        if (!FusionSession.IsCurrentRunner(runner) || !runner.IsServer || source == runner.LocalPlayer) return;
        ActionRequestPayload req;
        try { req = JsonUtility.FromJson<ActionRequestPayload>(json); } catch (System.ArgumentException) { return; }
        if (req == null) return;
        string team = FusionSession.TeamOf(runner, source);
        string id = $"{req.action_type} #{req.request_id}";
        if (lastRequestId.TryGetValue(source, out int last) && req.request_id <= last)
        {
            Debug.LogWarning($"[FusionCommands] {id} from {team} rejected: replayed request id (last {last}).");
            Rpc_Result(runner, source, id, false, "replayed request");
            return;
        }
        lastRequestId[source] = req.request_id;
        bool ok = NetworkedActionRequest.Instance != null && NetworkedActionRequest.Instance.ExecuteOnHost(req, team);
        Debug.Log($"[FusionCommands] {id} from {source} = {team} unit '{req.unit_id}': {(ok ? "PASS" : "REJECT")}");
        Rpc_Result(runner, source, id, ok, ok ? "" : NetworkedActionRequest.HostRejectReason ?? "rejected by host");
    }

    // The host's answer to one command or plan, sent only to the peer that asked.
    public static void Rpc_Result(NetworkRunner runner, PlayerRef target, string id, bool ok, string message)
    {
        if (message != null && message.Length > 200) message = message.Substring(0, 200);
        Rpc_ResultTo(runner, target, id, ok, message ?? "");
    }

    [Rpc(TickAligned = false)]
    private static void Rpc_ResultTo(NetworkRunner runner, [RpcTarget] PlayerRef target, string id, NetworkBool ok, string message)
    {
        if (!FusionSession.IsCurrentRunner(runner) || runner.IsServer) return;
        Debug.Log($"[FusionCommands] Host result {id}: {(ok ? "PASS" : "REJECT")} {message}");
        bool plan = id.StartsWith("plan ");
        bool cheat = id.StartsWith("cheat ");
        if (AoEHUDManager.Instance != null && (plan || cheat || !ok))
            AoEHUDManager.Instance.ShowStatusMessage(cheat ? (ok ? $"✅ {message}" : $"❌ {message}")
                : plan ? (ok ? "✅ AI plan accepted (details in the AI chat)" : "❌ Host rejected the AI plan (details in the AI chat)")
                : $"❌ Host rejected {id}: {message}");
        if (cheat) DebugCheatManager.LastClientMessage = message;
        if (plan && AiCommanderPanel.Instance != null) AiCommanderPanel.Instance.OnHostPlanResult(id.Substring(5), ok, message);
    }

    // A client's cheat goes to the host, which applies it to the team of the sending connection.
    public static bool SendCheat(string cmd, string arg)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || runner.IsServer) return false;
        Rpc_Cheat(runner, cmd ?? "", arg ?? "");
        return true;
    }

    [Rpc(TickAligned = false)]
    private static void Rpc_Cheat(NetworkRunner runner, string cmd, string arg, RpcInfo info = default)
    {
        if (!FusionSession.IsCurrentRunner(runner) || !runner.IsServer || info.Source == runner.LocalPlayer || cmd.Length > 32 || arg.Length > 64) return;
        string team = FusionSession.TeamOf(runner, info.Source);
        string msg = "cheats disabled";
        bool ok = DebugCheatManager.Instance != null && DebugCheatManager.Instance.ExecuteForTeam(cmd, arg, team, out msg);
        Debug.Log($"[FusionCommands] cheat {cmd} {arg} from {team}: {(ok ? "OK" : "FAIL")} {msg}");
        Rpc_Result(runner, info.Source, "cheat " + cmd, ok, msg);
    }

    public static bool SendReady(bool ready)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || runner.IsServer) return false;
        Rpc_Ready(runner, ready);
        return true;
    }

    [Rpc(TickAligned = false)]
    private static void Rpc_Ready(NetworkRunner runner, NetworkBool ready, RpcInfo info = default)
    {
        if (!FusionSession.IsCurrentRunner(runner) || !runner.IsServer || info.Source == runner.LocalPlayer || RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.SetClientReady(ready);
    }

    // Host → client lobby view; the host alone owns ready/countdown/map choice.
    public static void SendLobbyState(RTSNetworkManager net)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || !runner.IsServer) return;
        Rpc_LobbyState(runner, net.isHostReady, net.isClientReady, net.countdownTimer,
            net.lobbyState == NetworkLobbyState.InGame, (int)LobbyNetworkUI.SelectedPresetId, LobbyNetworkUI.SelectedSeed, DebugCheatManager.CheatsAvailable, MatchModifiers.Mask);
    }

    public static void SendLobbyNotice(string reason)
    {
        NetworkRunner runner = LiveRunner();
        if (runner == null || !runner.IsServer) return;
        Rpc_LobbyNotice(runner, reason.Length > 150 ? reason.Substring(0, 150) : reason);
    }

    // The next lobby push (0.25 s) refreshes the client's lobby UI, which shows the notice.
    [Rpc(TickAligned = false)]
    private static void Rpc_LobbyNotice(NetworkRunner runner, string reason)
    {
        if (!FusionSession.IsCurrentRunner(runner) || runner.IsServer || RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.lobbyNotice = reason;
    }

    [Rpc(TickAligned = false)]
    private static void Rpc_LobbyState(NetworkRunner runner, NetworkBool hostReady, NetworkBool clientReady, float countdown,
        NetworkBool matchStarted, int preset, uint seed, NetworkBool cheats, int hypotheses)
    {
        if (!FusionSession.IsCurrentRunner(runner) || runner.IsServer || RTSNetworkManager.Instance == null) return;
        if (ClientNetworkSync.Instance != null)
        {
            ClientNetworkSync.Instance.isConnectedToHost = true;
            ClientNetworkSync.Instance.currentPingMs = (float)runner.GetPlayerRtt(runner.LocalPlayer) * 1000f;
        }
        LobbyNetworkUI.SelectedPresetId = (MapPresetId)preset;
        LobbyNetworkUI.SelectedSeed = seed;
        DebugCheatManager.CheatsAvailable = cheats;
        MatchModifiers.Set(hypotheses);
        RTSNetworkManager.Instance.UpdateLobbyStatusFromHost(hostReady, clientReady, true, countdown, matchStarted);
    }

    [Rpc(TickAligned = false)]
    public static void Rpc_MapAck(NetworkRunner runner, NetworkBool ready, string mapHash, string error, RpcInfo info = default)
    {
        if (!FusionSession.IsCurrentRunner(runner) || !runner.IsServer || info.Source == runner.LocalPlayer || RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.OnClientMapAck(new MapReadyAckPayload(FusionSession.TeamOf(runner, info.Source), mapHash, ready, error));
    }

}

public class FusionPlayerLog : SimulationBehaviour, IPlayerJoined, IPlayerLeft
{
    public void PlayerJoined(PlayerRef player)
    {
        if(!FusionSession.IsCurrentRunner(Runner)) return;
        string team = FusionSession.TeamOf(Runner, player);
        Debug.Log($"[FusionSession] OnPlayerJoined {player} = {team} (players: {Count()})");
        if (Runner.IsServer && player != Runner.LocalPlayer) RTSNetworkManager.Instance?.RegisterPlayerJoin(team);
    }

    public void PlayerLeft(PlayerRef player)
    {
        if(!FusionSession.IsCurrentRunner(Runner)) return;
        string team = FusionSession.TeamOf(Runner, player);
        Debug.Log($"[FusionSession] OnPlayerLeft {player} = {team} (players: {Count()})");
        if (Runner.IsServer && FusionSession.Instance != null) FusionSession.Instance.ForgetPeerSnapshots(player);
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
