#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SoloEntryChecks
{
    public static System.Threading.Tasks.Task ShutdownRace { get; private set; }
    [MenuItem("NumerForge/Checks/Solo shutdown race")]
    public static void StartShutdownRace() => ShutdownRace = CheckShutdownRace();
    private static async System.Threading.Tasks.Task CheckShutdownRace()
    {
        if (Application.isPlaying || FusionSession.Instance != null || RTSNetworkManager.Instance != null)
            throw new InvalidOperationException("Run without a runtime session.");
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var root = new GameObject("ShutdownRaceCheck"); root.SetActive(false);
            var fusion = root.AddComponent<FusionSession>();
            typeof(FusionSession).GetProperty("Instance").SetValue(null, fusion);
            var runner = root.AddComponent<NetworkRunner>();
            typeof(FusionSession).GetProperty("Runner").SetValue(fusion, runner);
            typeof(FusionSession).GetProperty("State").SetValue(fusion, FusionSession.Link.Connecting);
            var pending = new System.Threading.Tasks.TaskCompletionSource<StartGameResult>();
            typeof(FusionSession).GetField("starting", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fusion, pending.Task);
            fusion.Leave(); // Suspends while the older StartGame finishes.
            var generation = typeof(FusionSession).GetField("beginGeneration", BindingFlags.Instance | BindingFlags.NonPublic);
            generation.SetValue(fusion, (int)generation.GetValue(fusion) + 1); // Newer Begin supersedes this Leave.
            pending.SetResult(default(StartGameResult));
            await System.Threading.Tasks.Task.Delay(20);
            Check(fusion.Runner == runner && fusion.State == FusionSession.Link.Connecting,
                "An older Leave must not shut down the newer runner or overwrite its connection state.");
            Debug.Log("[SoloEntryChecks] PASS — superseded asynchronous Leave cannot cancel a new session.");
        }
        finally
        {
            typeof(FusionSession).GetProperty("Instance").SetValue(null, null);
            SceneManager.SetActiveScene(previous); EditorSceneManager.CloseScene(scene, true);
        }
    }
    [MenuItem("NumerForge/Checks/Solo entry and session isolation")]
    public static void Run()
    {
        if (Application.isPlaying || RTSNetworkManager.Instance != null || FusionSession.Instance != null
            || UnityLiveStateBridge.Instance != null || SelectionManager.Instance != null || FogOfWarManager.Instance != null
            || UnityEngine.Object.FindAnyObjectByType<RTSCameraController>() != null || FogOfWarManager.RegisteredUnits.Count != 0)
            throw new InvalidOperationException("Run outside Play Mode with no runtime session or world.");
        var fields = new[] { "instance", "keptIsHost", "keptRoom", "keptOffline", "keptBotDifficulty" }
            .Select(n => typeof(RTSNetworkManager).GetField(n, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
        var saved = fields.Select(f => f.GetValue(null)).ToArray();
        var ecoField = typeof(PlayerEconomy).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
        var oldEco = ecoField.GetValue(null);
        var camera = Camera.main;
        var position = camera != null ? camera.transform.position : Vector3.zero;
        var rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var root = new GameObject("SoloEntryCheck"); root.SetActive(false);
            ecoField.SetValue(null, root.AddComponent<PlayerEconomy>()); // No real economy event or auto-created singleton.
            var net = root.AddComponent<RTSNetworkManager>(); fields[0].SetValue(null, net);
            net.isHost = false; net.localPlayerId = "Player2"; net.isClientConnected = true;
            net.isHostReady = net.isClientReady = true; net.soloBot = true;
            fields[4].SetValue(null, "Hard");
            net.ConfigureSolo();
            Check(net.offline && net.isHost && net.localPlayerId == "Player1", "Solo must restore authoritative local Player1.");
            Check(!net.isClientConnected && !net.isHostReady && !net.isClientReady && !net.soloBot
                && net.lobbyState == NetworkLobbyState.LobbyWaiting, "Solo setup must clear the old lobby handshake.");
            Check(net.botDifficulty == "Hard" && net.GetComponent<FusionSession>() == null, "Solo must retain difficulty without opening Photon.");
            net.RegisterPlayerJoin("Player2");
            net.UpdateLobbyStatusFromHost(true, true, true, 3, true);
            Check(!net.isClientConnected && net.lobbyState == NetworkLobbyState.LobbyWaiting, "Late online lobby messages must not start a local game.");

            var replacement = root.AddComponent<RTSNetworkManager>(); fields[0].SetValue(null, null);
            typeof(RTSNetworkManager).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(replacement, null);
            Check(replacement.offline && replacement.isHost && replacement.botDifficulty == "Hard"
                && replacement.GetComponent<FusionSession>() == null, "Rematch must preserve offline mode and difficulty.");

            var fusion = root.AddComponent<FusionSession>();
            typeof(FusionSession).GetProperty("Instance").SetValue(null, fusion);
            var runner = root.AddComponent<NetworkRunner>();
            typeof(FusionSession).GetProperty("Runner").SetValue(fusion, runner);
            Check(!FusionSession.IsCurrentRunner(runner) && !FusionSession.IsCurrentRunner(null), "Offline and null runners must be rejected.");
            // Must return before touching the runner, sender, key or malformed/null packet.
            typeof(FusionSession).GetMethod("OnReliableData", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(fusion, new object[] { runner, default(PlayerRef), default(Fusion.Sockets.ReliableKey), null });
            replacement.offline = false;
            Check(FusionSession.IsCurrentRunner(runner), "The current online runner must remain eligible.");
            var foreignRoot = new GameObject("ForeignRunnerCheck"); foreignRoot.SetActive(false);
            Check(!FusionSession.IsCurrentRunner(foreignRoot.AddComponent<NetworkRunner>()), "Another runner must not inherit session authority.");
            typeof(FusionSession).GetProperty("Runner").SetValue(fusion, null);
            Check(!FusionSession.IsCurrentRunner(runner), "A closed runner must not regain authority.");
            replacement.LeaveSession();
            Check(fields[1].GetValue(null) == null && !(bool)fields[3].GetValue(null), "Leaving must clear the retained role and offline flag.");
            Debug.Log("[SoloEntryChecks] PASS — local setup, rematch, stale ingress and online runner identity.");
        }
        finally
        {
            typeof(FusionSession).GetProperty("Instance").SetValue(null, null);
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, saved[i]);
            ecoField.SetValue(null, oldEco);
            if (camera != null) { camera.transform.position = position; camera.transform.rotation = rotation; }
            SceneManager.SetActiveScene(previous); EditorSceneManager.CloseScene(scene, true);
        }
    }
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
#endif
