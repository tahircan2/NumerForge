using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Opt-in standalone regression: -host/-client -autoready -room NAME -fps N -netbench -netstats.
// Never changes saved preferences. Uses the real Photon connection and normal gameplay commands.
public class NetworkBenchmark : MonoBehaviour
{
    private readonly List<float> frames = new List<float>();
    private readonly List<Unit> army = new List<Unit>();
    private bool sampling;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-netbench") < 0) return;
        new GameObject("NetworkBenchmark").AddComponent<NetworkBenchmark>();
    }

    private void Update() { if (sampling) frames.Add(Time.unscaledDeltaTime * 1000f); }

    private IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-bench-quality" && int.TryParse(args[i + 1], out int quality))
            {
                QualitySettings.SetQualityLevel(Mathf.Clamp(quality, 0, QualitySettings.names.Length - 1), true);
                foreach (var aa in FindObjectsByType<QualityAntiAliasing>()) aa.Apply();
            }
        float deadline = Time.realtimeSinceStartup + 120f;
        while (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            if (Time.realtimeSinceStartup > deadline) { Debug.LogError("[NetBench] FAIL match start timeout"); Application.Quit(1); yield break; }
            yield return null;
        }
        yield return new WaitForSecondsRealtime(3f);
        var net = RTSNetworkManager.Instance;
        var commands = NetworkedActionRequest.Instance;
        TownCenter tc = null;
        Unit worker = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is TownCenter town && b.teamId == "Player2") tc = town;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u.teamId == "Player2" && u.unitType == UnitType.Worker) { worker = u; break; }
        if (tc == null || worker == null) { Debug.LogError("[NetBench] FAIL missing starting entities"); Application.Quit(1); yield break; }
        if (!net.IsHostAuthority) commands.RequestGarrisonAuthoritative("Player2", worker.unitId, tc.buildingId);
        deadline = Time.realtimeSinceStartup + 15f;
        while (!worker.IsGarrisoned && Time.realtimeSinceStartup < deadline) yield return null;
        Debug.Log($"[NetBench] {(net.IsHostAuthority ? "host" : "client")} garrison={(worker.IsGarrisoned ? "PASS" : "FAIL")}");
        if (!worker.IsGarrisoned) { Application.Quit(1); yield break; }
        yield return new WaitForSecondsRealtime(2f);
        if (!net.IsHostAuthority) commands.RequestUnloadAuthoritative("Player2", tc.buildingId);
        deadline = Time.realtimeSinceStartup + 15f;
        while (worker.IsGarrisoned && Time.realtimeSinceStartup < deadline) yield return null;
        Debug.Log($"[NetBench] {(net.IsHostAuthority ? "host" : "client")} unload={(!worker.IsGarrisoned ? "PASS" : "FAIL")}");
        if (worker.IsGarrisoned) { Application.Quit(1); yield break; }
        if (net.IsHostAuthority)
        {
            Vector3 center = tc.transform.position + new Vector3(0, 0, -20);
            // 198 soldiers + the two starting workers = 200; hold prevents combat during the movement window.
            for (int i = 0; i < 198; i++)
            {
                int slot = i % 99;
                var unit = Unit.Create(UnitType.Spearman, i < 99 ? "Player1" : "Player2",
                    center + new Vector3((slot % 9 - 4) * 1.4f + (i < 99 ? -8f : 8f), 0, (slot / 9 - 5) * 1.4f));
                unit.unitId = "NetBench_" + i;
                unit.holdGround = true;
                army.Add(unit);
            }
        }
        yield return new WaitForSecondsRealtime(4f);
        Debug.Log($"[NetBench] sample quality={QualitySettings.GetQualityLevel()} resolution={Screen.width}x{Screen.height} cap={Application.targetFrameRate} graphics={SystemInfo.graphicsDeviceType}");
        sampling = true;
        for (int pass = 0; pass < 6; pass++)
        {
            if (net.IsHostAuthority)
                foreach (var unit in army)
                    if (unit != null && !unit.IsDead)
                        commands.RequestMoveAuthoritative(unit.teamId, unit.unitId, unit.transform.position + new Vector3(pass % 2 == 0 ? 5f : -5f, 0, 0));
            yield return new WaitForSecondsRealtime(5f);
        }
        sampling = false;
        frames.Sort();
        Debug.Log($"[NetBench] movement frames={frames.Count} p50={Percentile(0.50f):F2}ms p95={Percentile(0.95f):F2}ms p99={Percentile(0.99f):F2}ms units={FogOfWarManager.RegisteredUnits.Count}");
        if (!net.IsHostAuthority && (FogOfWarManager.RegisteredUnits.Count < 100 || Time.time - ClientNetworkSync.Instance.lastPacketReceivedTime > 2f))
        { Debug.LogError("[NetBench] FAIL missing or stale replicas"); Application.Quit(1); yield break; }
        if (net.IsHostAuthority)
            for (int i = 0; i < 99; i++)
            {
                var a = army[i]; var b = army[i + 99];
                if (a != null && b != null) { commands.RequestAttackUnitAuthoritative(a.teamId, a.unitId, b.unitId); commands.RequestAttackUnitAuthoritative(b.teamId, b.unitId, a.unitId); }
            }
        yield return new WaitForSecondsRealtime(15f);
        Debug.Log("[NetBench] COMPLETE");
        Application.Quit();
    }

    private float Percentile(float p) => frames.Count == 0 ? 0f : frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * p))];
}
