using Fusion;
using UnityEngine;

// F7-01: Fusion Host Mode session beside the HTTP path; gameplay state moves over in F7-02+.
public class FusionSession : MonoBehaviour
{
    public static FusionSession Instance { get; private set; }
    public NetworkRunner Runner { get; private set; }

    private void Awake() => Instance = this;

    public async void Begin(bool asHost, string sessionName)
    {
        if (Runner != null) await Runner.Shutdown();

        var go = new GameObject("FusionRunner");
        Runner = go.AddComponent<NetworkRunner>();
        go.AddComponent<FusionPlayerLog>();

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = asHost ? GameMode.Host : GameMode.Client,
            SessionName = sessionName,
            PlayerCount = 2,
        });
        if (result.Ok) Debug.Log($"[FusionSession] {(asHost ? "Host" : "Client")} in session '{sessionName}'");
        else Debug.LogError($"[FusionSession] StartGame failed: {result.ShutdownReason} {result.ErrorMessage}");
    }

    private void OnDestroy()
    {
        if (Runner != null) Runner.Shutdown();
    }
}

public class FusionPlayerLog : SimulationBehaviour, IPlayerJoined, IPlayerLeft
{
    public void PlayerJoined(PlayerRef player) => Debug.Log($"[FusionSession] OnPlayerJoined {player} (players: {Count()})");
    public void PlayerLeft(PlayerRef player) => Debug.Log($"[FusionSession] OnPlayerLeft {player} (players: {Count()})");

    private int Count()
    {
        int n = 0;
        foreach (var _ in Runner.ActivePlayers) n++;
        return n;
    }
}
