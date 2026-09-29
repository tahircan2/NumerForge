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

    public async void Begin(bool asHost, string sessionName)
    {
        if (Runner != null) await Runner.Shutdown();

        var go = new GameObject("FusionRunner");
        Runner = go.AddComponent<NetworkRunner>();
        go.AddComponent<FusionPlayerLog>();
        // UnityEvent fields are only created by serialization, so a runtime-added component starts with them null.
        var events = go.AddComponent<NetworkEvents>();
        events.OnReliableData ??= new NetworkEvents.ReliableDataEvent();
        events.OnReliableData.AddListener(OnSnapshotData);

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = asHost ? GameMode.Host : GameMode.Client,
            SessionName = sessionName,
            PlayerCount = 2,
        });
        if (result.Ok) Debug.Log($"[FusionSession] {(asHost ? "Host" : "Client")} in session '{sessionName}'");
        else Debug.LogError($"[FusionSession] StartGame failed: {result.ShutdownReason} {result.ErrorMessage}");
    }

    private static readonly ReliableKey SnapshotKey = ReliableKey.FromInts(1, 0, 0, 0);

    // Each peer gets the view of the team its connection maps to; the client never names the team it wants.
    public void PushSnapshots(string player1Json, string player2Json)
    {
        if (Runner == null || !Runner.IsRunning || !Runner.IsServer) return;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            if (p == Runner.LocalPlayer) continue;
            string team = TeamOf(Runner, p);
            Runner.SendReliableDataToPlayer(p, SnapshotKey, Encoding.UTF8.GetBytes(team == "Player1" ? player1Json : player2Json));
            if (!loggedSnapshotTarget) { loggedSnapshotTarget = true; Debug.Log($"[FusionSession] Snapshot to {p} = {team}"); }
        }
    }

    private bool loggedSnapshotTarget;

    private void OnSnapshotData(NetworkRunner runner, PlayerRef sender, ReliableKey key, byte[] data)
    {
        if (runner.IsServer || key != SnapshotKey) return;
        if (ClientNetworkSync.Instance != null) ClientNetworkSync.Instance.ApplyHostSnapshot(Encoding.UTF8.GetString(data), (float)runner.GetPlayerRtt(runner.LocalPlayer) * 1000f);
    }

    private void OnDestroy()
    {
        if (Runner != null) Runner.Shutdown();
    }
}

public class FusionCommands : SimulationBehaviour
{
    public static bool TrySend(ActionRequestPayload payload)
    {
        NetworkRunner runner = FusionSession.Instance != null ? FusionSession.Instance.Runner : null;
        if (runner == null || !runner.IsRunning || runner.IsServer) return false;
        payload.player_id = null;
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
        bool ok = NetworkedActionRequest.Instance != null && NetworkedActionRequest.Instance.ExecuteOnHost(req, team);
        Debug.Log($"[FusionCommands] {req.action_type} from {info.Source} = {team} unit '{req.unit_id}': {(ok ? "PASS" : "REJECT")}");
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
        if (Runner.IsServer && player != Runner.LocalPlayer) RTSNetworkManager.Instance?.RegisterPlayerLeave(team);
    }

    private int Count()
    {
        int n = 0;
        foreach (var _ in Runner.ActivePlayers) n++;
        return n;
    }
}
