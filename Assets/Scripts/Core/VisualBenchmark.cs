using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;

/// <summary>Opt-in rendered standalone diagnostic: -visualbench. Never writes player preferences.</summary>
public class VisualBenchmark : MonoBehaviour
{
    [Serializable] public class Distribution
    {
        public string name, unit;
        public int samples;
        public double mean, p50, p95, p99, max;
    }
    [Serializable] private class Report
    {
        public string utc, unity, version, ssot, cpu, gpu, api, os, quality, workload, screenshot;
        public int width, height, ramMb, graphicsCapacityMb, requestedUnits, startUnits, endUnits, frameCap, vsync, msaa;
        public uint seed;
        public float seconds, uiScale;
        public bool isEditor, focused, frameTimingEnabled, screenshotCaptured;
        public Vector3 cameraPosition, cameraRotation;
        public Distribution[] metrics;
    }
    private sealed class Metric : IDisposable
    {
        public readonly string name, unit;
        private readonly double scale;
        private readonly ProfilerRecorder recorder;
        // ponytail: fixed capacity covers a 60s/200fps run; longer/faster captures include list growth in their GC data.
        public readonly List<double> values = new List<double>(32768);
        public Metric(ProfilerCategory category, string name, string unit, double scale)
        { this.name = name; this.unit = unit; this.scale = scale; recorder = ProfilerRecorder.StartNew(category, name); }
        public void Sample()
        {
            if (!recorder.Valid || recorder.Count == 0) return;
            long value = recorder.LastValue;
            if (unit == "ms" && value <= 0) return; // Unavailable timing is not a zero-ms result.
            values.Add(value * scale);
        }
        public void Dispose() => recorder.Dispose();
    }
    private readonly List<double> frames = new List<double>(32768);
    private readonly List<Metric> counters = new List<Metric>();
    private readonly List<Unit> army = new List<Unit>();
    private bool sampling;
    private string output;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-visualbench") >= 0)
            new GameObject("VisualBenchmark").AddComponent<VisualBenchmark>();
    }
    private static string Arg(string key, string fallback)
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }
    private static int Number(string key, int fallback, int min, int max) =>
        int.TryParse(Arg(key, ""), out int value) ? Mathf.Clamp(value, min, max) : fallback;
    private void Update()
    {
        if (!sampling) return;
        FrameTimingManager.CaptureFrameTimings();
        if (Time.unscaledDeltaTime > 0) frames.Add(Time.unscaledDeltaTime * 1000d);
        foreach (var metric in counters) metric.Sample();
    }
    private IEnumerator Start()
    {
        output = Path.GetFullPath(Arg("-bench-output", Path.Combine(Application.persistentDataPath, "visual-benchmark.json")));
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        float deadline = Time.realtimeSinceStartup + 120;
        while (RTSNetworkManager.Instance == null || SelectionManager.Instance == null || Camera.main == null)
        {
            if (Time.realtimeSinceStartup > deadline) { Debug.LogError("[VisualBench] FAIL setup timeout"); Application.Quit(1); yield break; }
            yield return null;
        }
        yield return null;
        int count = Number("-bench-units", 42, 2, 200), seconds = Number("-bench-seconds", 60, 10, 600);
        uint seed = (uint)Number("-bench-seed", 1001, 1, int.MaxValue);
        QualitySettings.SetQualityLevel(Number("-bench-quality", 5, 0, QualitySettings.names.Length - 1), true);
        QualitySettings.vSyncCount = 0; // The tier resets VSync; preserve the launch frame cap for a reproducible capture.
        foreach (var aa in FindObjectsByType<QualityAntiAliasing>()) aa.Apply();
        LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1; LobbyNetworkUI.SelectedSeed = seed;
        var net = RTSNetworkManager.Instance; net.ConfigureSolo(); net.StartSoloMatch(false);
        if (net.lobbyState != NetworkLobbyState.InGame) { Debug.LogError("[VisualBench] FAIL match start"); Application.Quit(1); yield break; }
        yield return null;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        Vector3 centre = home.transform.position + Vector3.back * 12;
        var types = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.NumericAdept, UnitType.Siege };
        // Diagnostic population uses the same native factory as NetBench; this is not earned army/economy acceptance.
        int toSpawn = Mathf.Max(0, count - FogOfWarManager.RegisteredUnits.Count);
        for (int i = 0; i < toSpawn; i++)
        {
            var unit = Unit.Create(types[i % types.Length], "Player1", centre + new Vector3(i % 12 - 6, 0, i / 12 - 4) * 1.5f);
            unit.unitId = "VisualBench_" + i; unit.holdGround = true; army.Add(unit);
        }
        yield return null;
        SelectionManager.Instance.SelectUnits(army.Take(5));
        var camera = RTSCameraController.Instance;
        camera.FocusOnPosition(centre); camera.enabled = false; // Fixed view, independent of desktop mouse focus.
        yield return new WaitForSecondsRealtime(10); // Warm-up: shader/asset loads and native entity registration.
        counters.Add(new Metric(ProfilerCategory.Render, "CPU Main Thread Frame Time", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "CPU Render Thread Frame Time", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "GPU Frame Time", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Memory, "GC Allocated In Frame", "bytes", 1));
        counters.Add(new Metric(ProfilerCategory.Memory, "Total Used Memory", "MiB", 1d / (1024 * 1024)));
        counters.Add(new Metric(ProfilerCategory.Memory, "Gfx Used Memory", "MiB", 1d / (1024 * 1024)));
        int startUnits = FogOfWarManager.RegisteredUnits.Count;
        float started = Time.realtimeSinceStartup, nextMove = started; int pass = 0;
        sampling = true;
        while (Time.realtimeSinceStartup - started < seconds)
        {
            if (Time.realtimeSinceStartup >= nextMove)
            {
                nextMove = Time.realtimeSinceStartup + 5; pass++;
                foreach (var unit in army)
                    if (unit != null && !unit.IsDead)
                        NetworkedActionRequest.Instance.ExecuteHostMoveValidation("Player1", unit.unitId,
                            unit.transform.position + Vector3.right * (pass % 2 == 0 ? -3 : 3));
            }
            yield return null;
        }
        sampling = false;
        float duration = Time.realtimeSinceStartup - started;
        string shot = Path.ChangeExtension(output, ".png");
        yield return new WaitForEndOfFrame();
        bool captured = false; Texture2D image = null;
        try
        {
            image = ScreenCapture.CaptureScreenshotAsTexture();
            if (image != null) { File.WriteAllBytes(shot, image.EncodeToPNG()); captured = true; }
        }
        catch (Exception exception) { Debug.LogError("[VisualBench] FAIL screenshot: " + exception.Message); }
        finally { if (image != null) Destroy(image); }
        var metrics = new List<Distribution> { Summarize("unscaled frame interval", "ms", frames) };
        metrics.AddRange(counters.Select(x => Summarize(x.name, x.unit, x.values)));
        var report = new Report { utc = DateTime.UtcNow.ToString("o"), unity = Application.unityVersion, version = Application.version,
            ssot = GameData.ContentFingerprint, cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
            api = SystemInfo.graphicsDeviceType.ToString(), os = SystemInfo.operatingSystem,
            quality = QualitySettings.names[QualitySettings.GetQualityLevel()], workload = "Small fixed-camera native mixed army, movement every 5s; no bot/combat", screenshot = shot,
            width = Screen.width, height = Screen.height, ramMb = SystemInfo.systemMemorySize, graphicsCapacityMb = SystemInfo.graphicsMemorySize,
            requestedUnits = count, startUnits = startUnits, endUnits = FogOfWarManager.RegisteredUnits.Count, seed = seed,
            frameCap = Application.targetFrameRate, vsync = QualitySettings.vSyncCount, msaa = QualitySettings.antiAliasing,
            seconds = duration, uiScale = GameSettings.UiScale, cameraPosition = Camera.main.transform.position,
            isEditor = Application.isEditor, focused = Application.isFocused, frameTimingEnabled = FrameTimingManager.IsFeatureEnabled(),
            screenshotCaptured = captured,
            cameraRotation = Camera.main.transform.eulerAngles, metrics = metrics.ToArray() };
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("[VisualBench] complete " + output);
        if (!captured) Debug.LogError("[VisualBench] FAIL no rendered screen capture; do not certify graphics performance.");
        if (!Application.isEditor) Application.Quit(captured ? 0 : 1);
    }
    public static Distribution Summarize(string name, string unit, List<double> values)
    {
        values.Sort();
        return new Distribution { name = name, unit = unit, samples = values.Count,
            mean = values.Count > 0 ? values.Average() : -1, p50 = Quantile(values, .5), p95 = Quantile(values, .95),
            p99 = Quantile(values, .99), max = values.Count > 0 ? values[values.Count - 1] : -1 };
    }
    // Nearest-rank percentiles; caller sorts once after the sample window. Empty metrics remain unavailable.
    public static double Quantile(List<double> sorted, double fraction) => sorted.Count == 0 ? -1
        : sorted[Mathf.Clamp((int)Math.Ceiling(fraction * sorted.Count) - 1, 0, sorted.Count - 1)];
    private void OnDestroy() { foreach (var metric in counters) metric.Dispose(); }
}
