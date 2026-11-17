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
        public string utc, unity, version, ssot, cpu, gpu, api, os, quality, postAa, workload, screenshot;
        public int width, height, ramMb, graphicsCapacityMb, requestedUnits, startUnits, endUnits, frameCap, vsync, msaa, shadowCascades;
        public uint seed;
        public float seconds, uiScale, firstFiveSecondsMaxMs;
        public bool isEditor, focused, frameTimingEnabled, screenshotCaptured;
        public int unfocusedSamples, gcCollections;
        public string map, bots, qualityCycle;
        public double totalMemStartMb, totalMemEndMb; // release players report no Gfx memory; sample VRAM externally (nvidia-smi)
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
    [Serializable] private class GalleryShot
    {
        public string focus, weather, screenshot;
        public int width, height, units, zoom;
        public bool insideWeatherZone, transitioning, captured;
        public Vector3 target, cameraPosition, cameraRotation;
    }
    private readonly List<double> frames = new List<double>(32768);
    private readonly List<Metric> counters = new List<Metric>();
    private readonly List<Unit> army = new List<Unit>();
    private bool sampling, galleryFailed;
    private float firstFiveMax; // G4: worst frame in the first 5 s after match start (first-use shader/asset hitches)

    private IEnumerator TrackFirstSeconds()
    {
        // The frame that started the match carries map generation; it is skipped. The next one (army spawn and the first
        // render of the map) counts, since first-use shader loads land there.
        yield return null; yield return null;
        float end = Time.realtimeSinceStartup + 5f;
        var log = new System.Text.StringBuilder();
        for (int frame = 0; Time.realtimeSinceStartup < end; frame++)
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            firstFiveMax = Mathf.Max(firstFiveMax, ms);
            if (frame < 8 || ms > 33f) log.Append(frame).Append(':').Append(Mathf.RoundToInt(ms)).Append(' ');
            yield return null;
        }
        Debug.Log("[VisualBench] first 5 s frames (index:ms, first 8 and >33 ms): " + log);
    }
    private int unfocusedSamples;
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
    private static bool Has(string key) => Array.IndexOf(Environment.GetCommandLineArgs(), key) >= 0;
    private static int Number(string key, int fallback, int min, int max) =>
        int.TryParse(Arg(key, ""), out int value) ? Mathf.Clamp(value, min, max) : fallback;
    private void Update()
    {
        if (!sampling) return;
        if (!Application.isFocused) unfocusedSamples++;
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
        int count = Number("-bench-units", 42, 2, 200), seconds = Number("-bench-seconds", 60, 10, 3600);
        bool match = Has("-bench-match"); // real match: rule-based bot vs bot, no spawned army or scripted moves
        string mapArg = Arg("-bench-map", "small");
        var preset = mapArg switch { "small" => MapPresetId.Small_1v1, "medium" => MapPresetId.Medium_2v2, "large" => MapPresetId.Large_4v4,
            _ => throw new ArgumentException("Unknown diagnostic -bench-map") };
        string botLevel = Arg("-bench-bot", "Hard");
        int qualityCycle = Number("-bench-quality-cycle", 0, 0, 600);
        uint seed = (uint)Number("-bench-seed", 1001, 1, int.MaxValue);
        QualitySettings.SetQualityLevel(Number("-bench-quality", 5, 0, QualitySettings.names.Length - 1), true);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bench-cascades") >= 0)
            QualitySettings.shadowCascades = Number("-bench-cascades", QualitySettings.shadowCascades, 0, 4);
        QualitySettings.vSyncCount = 0; // The tier resets VSync; preserve the launch frame cap for a reproducible capture.
        foreach (var aa in FindObjectsByType<QualityAntiAliasing>()) aa.Apply();
        var post = Camera.main.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>();
        switch (Arg("-bench-aa", "auto"))
        {
            // auto = the tier's own AA, never the player's stored choice, so captures stay comparable across machines.
            case "auto": post.antialiasingMode = GameSettings.TierAa(QualitySettings.GetQualityLevel()); break;
            case "fxaa": post.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.FastApproximateAntialiasing; break;
            case "msaa": QualitySettings.antiAliasing = 4; post.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.None; break;
            case "smaa": post.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing; break;
            case "taa": post.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.TemporalAntialiasing; break;
            case "none": post.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.None; break;
            default: throw new ArgumentException("Unknown diagnostic -bench-aa mode");
        }
        LobbyNetworkUI.SelectedPresetId = preset; LobbyNetworkUI.SelectedSeed = seed;
        var net = RTSNetworkManager.Instance;
        if (match) net.botDifficulty = botLevel;
        net.ConfigureSolo();
        UnityEngine.Random.InitState(unchecked((int)seed)); // Opt-in diagnostic: identical cosmetic scatter, not just map topology.
        net.StartSoloMatch(match);
        StartCoroutine(TrackFirstSeconds());
        if (net.lobbyState != NetworkLobbyState.InGame) { Debug.LogError("[VisualBench] FAIL match start"); Application.Quit(1); yield break; }
        yield return null;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        Vector3 centre = home.transform.position + Vector3.back * 12;
        var types = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.NumericAdept, UnitType.Siege };
        // Diagnostic population uses the same native factory as NetBench; this is not earned army/economy acceptance.
        if (match)
        {
            var p1 = new GameObject("SoloBotController (Player1)").AddComponent<SoloBotController>();
            p1.Team = "Player1"; p1.DifficultyOverride = botLevel;
        }
        int toSpawn = match ? 0 : Mathf.Max(0, count - FogOfWarManager.RegisteredUnits.Count);
        for (int i = 0; i < toSpawn; i++)
        {
            var unit = Unit.Create(types[i % types.Length], "Player1", centre + new Vector3(i % 12 - 6, 0, i / 12 - 4) * 1.5f);
            unit.unitId = "VisualBench_" + i; unit.holdGround = true; army.Add(unit);
        }
        yield return null;
        if (army.Count > 0) SelectionManager.Instance.SelectUnits(army.Take(5));
        SelectionManager.Instance.enabled = false; // Diagnostic view/selection must not change with desktop input.
        string disabled = Arg("-bench-disable", "");
        foreach (string feature in disabled.Split(','))
        switch (feature)
        {
            case "silhouette": FindAnyObjectByType<UnitSilhouette>().enabled = false; break;
            case "unitshadows":
                foreach (var unit in FogOfWarManager.RegisteredUnits)
                    foreach (var renderer in unit.GetComponentsInChildren<Renderer>())
                        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                break;
            case "postfx": Camera.main.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>().enabled = false; break;
            case "skybox": Camera.main.clearFlags = CameraClearFlags.SolidColor; break;
            case "fog": FindAnyObjectByType<FogComposite>().enabled = false; break;
            case "grass": GrassRenderer.Instance.enabled = false; break;
            case "pointlights":
                foreach (var torch in FindObjectsByType<TorchLight>()) torch.enabled = false;
                foreach (var light in FindObjectsByType<Light>()) if (light.type == LightType.Point) light.enabled = false;
                break;
            case "trees":
                foreach (var root in FindObjectsByType<Transform>())
                    if (root.name == "Nature" && root.parent != null) root.gameObject.SetActive(false);
                break;
            case "badges":
                foreach (var bar in FindObjectsByType<WorldHealthBar>())
                    foreach (var canvas in bar.GetComponentsInChildren<Canvas>()) canvas.enabled = false;
                break;
            case "": break;
            default: throw new ArgumentException("Unknown diagnostic -bench-disable: " + feature);
        }
        var camera = RTSCameraController.Instance;
        camera.FocusOnPosition(centre); camera.enabled = false; // Fixed view, independent of desktop mouse focus.
        bool pan = Array.IndexOf(Environment.GetCommandLineArgs(), "-bench-pan") >= 0;
        var benchCamera = Camera.main;
        Vector3 cameraStart = benchCamera.transform.position;
        yield return new WaitForSecondsRealtime(10); // Warm-up: shader/asset loads and native entity registration.
        counters.Add(new Metric(ProfilerCategory.Render, "CPU Main Thread Frame Time", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "CPU Render Thread Frame Time", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "GPU Frame Time", "ms", 0.000001));
        var playerLoop = new ProfilerCategory("PlayerLoop");
        counters.Add(new Metric(playerLoop, "FixedUpdate.ScriptRunBehaviourFixedUpdate", "ms", 0.000001));
        counters.Add(new Metric(playerLoop, "FixedUpdate.PhysicsFixedUpdate", "ms", 0.000001));
        counters.Add(new Metric(playerLoop, "Update.ScriptRunBehaviourUpdate", "ms", 0.000001));
        counters.Add(new Metric(playerLoop, "PreLateUpdate.ScriptRunBehaviourLateUpdate", "ms", 0.000001));
        counters.Add(new Metric(playerLoop, "PostLateUpdate.UpdateAllRenderers", "ms", 0.000001));
        counters.Add(new Metric(playerLoop, "PostLateUpdate.PlayerUpdateCanvases", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "RenderLoop", "ms", 0.000001));
        counters.Add(new Metric(ProfilerCategory.Render, "Standard Draw Calls Count", "count", 1));
        counters.Add(new Metric(ProfilerCategory.Memory, "GC Allocated In Frame", "bytes", 1));
        counters.Add(new Metric(ProfilerCategory.Memory, "Total Used Memory", "MiB", 1d / (1024 * 1024)));
        counters.Add(new Metric(ProfilerCategory.Memory, "Gfx Used Memory", "MiB", 1d / (1024 * 1024)));
        int startUnits = FogOfWarManager.RegisteredUnits.Count, gcStart = GC.CollectionCount(0), nextTier = 0;
        float nextSwitch = Time.realtimeSinceStartup + qualityCycle;
        float started = Time.realtimeSinceStartup, nextMove = started; int pass = 0;
        // Development builds only: a short Profiler capture for script-level attribution (release has no script markers).
        string profileLog = Debug.isDebugBuild ? Arg("-bench-profile", "") : "";
        if (profileLog != "")
        {
            UnityEngine.Profiling.Profiler.maxUsedMemory = 256 * 1024 * 1024;
            UnityEngine.Profiling.Profiler.logFile = profileLog;
            UnityEngine.Profiling.Profiler.enableBinaryLog = true;
            UnityEngine.Profiling.Profiler.enabled = true;
        }
        sampling = true;
        Debug.Log("[VisualBench] sampling " + count + " units; disabled=" + disabled);
        while (Time.realtimeSinceStartup - started < seconds)
        {
            if (pan) benchCamera.transform.position = cameraStart + Vector3.right * (20f * Mathf.Sin((Time.realtimeSinceStartup - started) * 0.8f));
            if (qualityCycle > 0 && Time.realtimeSinceStartup >= nextSwitch)
            {
                // Same calls as GameSettings.Apply's quality branch, without writing player preferences.
                nextSwitch += qualityCycle; nextTier = (nextTier + 1) % QualitySettings.names.Length;
                QualitySettings.SetQualityLevel(nextTier, true); QualitySettings.vSyncCount = 0;
                foreach (var q in FindObjectsByType<QualityAntiAliasing>(FindObjectsInactive.Include)) q.Apply();
                Debug.Log("[VisualBench] quality -> " + QualitySettings.names[nextTier]);
            }
            if (!match && Time.realtimeSinceStartup >= nextMove)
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
        if (profileLog != "") { UnityEngine.Profiling.Profiler.enabled = false; UnityEngine.Profiling.Profiler.logFile = ""; }
        Debug.Log("[VisualBench] sampling finished; awaiting rendered capture");
        float duration = Time.realtimeSinceStartup - started;
        string shot = Path.ChangeExtension(output, ".png");
        yield return new WaitForEndOfFrame();
        bool captured = Capture(shot);
        var used = counters.First(x => x.name == "Total Used Memory").values;
        double totalStart = used.Count > 0 ? used[0] : -1, totalEnd = used.Count > 0 ? used[used.Count - 1] : -1;
        var metrics = new List<Distribution> { Summarize("unscaled frame interval", "ms", frames) };
        metrics.AddRange(counters.Select(x => Summarize(x.name, x.unit, x.values)));
        var report = new Report { utc = DateTime.UtcNow.ToString("o"), unity = Application.unityVersion, version = Application.version,
            ssot = GameData.ContentFingerprint, cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
            api = SystemInfo.graphicsDeviceType.ToString(), os = SystemInfo.operatingSystem,
            quality = QualitySettings.names[QualitySettings.GetQualityLevel()], postAa = post.antialiasingMode.ToString(), workload = match ? mapArg + " " + (pan ? "panning" : "fixed") + " camera, " + botLevel + " bot vs " + botLevel + " bot real match; disabled=" + disabled
                : "Small " + (pan ? "panning" : "fixed") + " camera native mixed army, movement every 5s; no bot/combat; disabled=" + disabled, screenshot = shot,
            width = Screen.width, height = Screen.height, ramMb = SystemInfo.systemMemorySize, graphicsCapacityMb = SystemInfo.graphicsMemorySize,
            requestedUnits = count, startUnits = startUnits, endUnits = FogOfWarManager.RegisteredUnits.Count, seed = seed,
            frameCap = Application.targetFrameRate, vsync = QualitySettings.vSyncCount, msaa = QualitySettings.antiAliasing, shadowCascades = QualitySettings.shadowCascades,
            seconds = duration, uiScale = GameSettings.UiScale, firstFiveSecondsMaxMs = firstFiveMax, cameraPosition = Camera.main.transform.position,
            isEditor = Application.isEditor, focused = Application.isFocused, frameTimingEnabled = FrameTimingManager.IsFeatureEnabled(),
            screenshotCaptured = captured,
            unfocusedSamples = unfocusedSamples, gcCollections = GC.CollectionCount(0) - gcStart, map = mapArg, bots = match ? botLevel : "",
            qualityCycle = qualityCycle > 0 ? qualityCycle + " s" : "", totalMemStartMb = totalStart, totalMemEndMb = totalEnd,
            cameraRotation = Camera.main.transform.eulerAngles, metrics = metrics.ToArray() };
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("[VisualBench] complete " + output);
        if (captured && Array.IndexOf(Environment.GetCommandLineArgs(), "-bench-gallery") >= 0)
            yield return Gallery(centre, types);
        captured &= !galleryFailed;
        if (!captured) Debug.LogError("[VisualBench] FAIL no rendered screen capture; do not certify graphics performance.");
        if (!Application.isEditor) Application.Quit(captured ? 0 : 1);
    }
    private static bool Capture(string shot)
    {
        Texture2D image = null;
        try
        {
            image = ScreenCapture.CaptureScreenshotAsTexture();
            if (image != null) { File.WriteAllBytes(shot, image.EncodeToPNG()); return true; }
        }
        catch (Exception exception) { Debug.LogError("[VisualBench] FAIL screenshot: " + exception.Message); }
        finally { if (image != null) Destroy(image); }
        return false;
    }
    private IEnumerator Gallery(Vector3 home, UnitType[] types)
    {
        // Opt-in art diagnostics after the timing window; factory placements are not earned gameplay.
        var context = GridManager.Instance.Context;
        var bounds = context.ContestedCenterBounds;
        Vector3 zone = CoordinateUtility.GridToWorld(new Vector2Int(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2),
            context.Width, context.Height, context.CellSize);
        var obelisk = FogOfWarManager.RegisteredObelisks.First(x => x != null);
        var weather = WeatherManager.Instance; weather.enabled = false; weather.timerRemaining = 120;
        var camera = RTSCameraController.Instance;
        string stem = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output));
        foreach (string focus in new[] { "home", "obelisk", "weather-zone" })
        {
            Vector3 target = focus == "home" ? home : focus == "obelisk" ? obelisk.transform.position : zone;
            if (focus != "home")
            {
                var group = new List<Unit>();
                for (int i = 0; i < types.Length; i++)
                {
                    var unit = Unit.Create(types[i], "Player1", target + new Vector3(i * 2 - 4, 0, -3));
                    unit.unitId = "Gallery_" + focus + "_" + i; unit.holdGround = true; group.Add(unit);
                }
                yield return null;
                SelectionManager.Instance.SelectUnits(group);
            }
            foreach (var condition in focus == "weather-zone" ? new[] { WeatherType.Clear, WeatherType.Rain, WeatherType.Storm, WeatherType.Heatwave } : new[] { WeatherType.Clear })
            {
                weather.SetWeather(condition);
                for (int zoom = 0; zoom < 3; zoom++)
                {
                    camera.FocusOnPosition(target);
                    float height = Mathf.Lerp(camera.minHeight, camera.maxHeight, zoom * .5f);
                    Vector3 ground = target; ground.y = MapVisualBuilder.GetTerrainHeightAtWorld(target);
                    float rise = Mathf.Max(.1f, height - ground.y);
                    Camera.main.transform.position = new Vector3(ground.x, height, ground.z - rise / Mathf.Tan(50 * Mathf.Deg2Rad));
                    Camera.main.transform.rotation = Quaternion.Euler(50, 0, 0);
                    yield return new WaitForSecondsRealtime(4); // Allow fog registration and weather/grade fades.
                    yield return new WaitForEndOfFrame();
                    string file = stem + "_" + focus + "_" + condition + "_" + zoom + ".png";
                    bool captured = Capture(file);
                    var shot = new GalleryShot { focus = focus, weather = weather.currentWeather.ToString(), screenshot = file,
                        width = Screen.width, height = Screen.height, units = FogOfWarManager.RegisteredUnits.Count, zoom = zoom,
                        insideWeatherZone = weather.IsInWeatherZone(target), transitioning = weather.IsTransitioning, captured = captured,
                        target = target, cameraPosition = Camera.main.transform.position, cameraRotation = Camera.main.transform.eulerAngles };
                    File.WriteAllText(Path.ChangeExtension(file, ".json"), JsonUtility.ToJson(shot, true));
                    if (!captured) { galleryFailed = true; yield break; }
                }
            }
        }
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
