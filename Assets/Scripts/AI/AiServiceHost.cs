using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

/// <summary>
/// A5: the game owns the host's AI service (gateway + agent + MCP). Host/offline only: starts it, polls /health,
/// restarts it after a crash (backoff, at most MaxCrashes in a row), stops it on quit or when this process becomes a
/// client (D-AI-2: a client runs no AI). A service someone already started on the port is used as is ("external").
/// Launcher order: packaged AiService/numerforge-ai next to the build (A5-02), else the repo's
/// ai/agent/agent_server.py with NUMERFORGE_PYTHON, the ai/, ai/mcp-server or repo-root .venv, or python on PATH.
/// </summary>
public class AiServiceHost : MonoBehaviour
{
    public enum State { Off, Starting, Ready, NotReady, External, Restarting, Failed }

    private const float PollSeconds = 3f;
    private const int MaxCrashes = 5;
    private const float StableSeconds = 60f;

    public static AiServiceHost Instance { get; private set; }
    public static event Action Changed;

    public State Current { get; private set; } = State.Off;
    public string Reason { get; private set; } = "";
    public string Model { get; private set; } = "";
    /// <summary>LLM-LAYA-TOGGLE B6: the gateway's own request limit + 5 s; 60 until /health says otherwise.</summary>
    public int RequestTimeoutSeconds { get; private set; } = 60;
    public ProviderInfo[] Providers { get; private set; } = Array.Empty<ProviderInfo>();
    public LayaInfo Laya { get; private set; } = new LayaInfo();
    public static string LogPath => Path.Combine(Application.persistentDataPath, "ai_service.log");

    private Process process;
    private StreamWriter log;
    private readonly object logLock = new object();
    private int crashes;
    private float restartAt;
    private float readySince = -1f;
    private float nextPoll;
    private bool polling;
    private int healthGeneration;
    private string healthUrl;
    private string selftestUrl;
    private int port;
    private volatile bool bound; // Set from our service's own output once it holds the port (output thread).
    // Laya toggle: the GPU sidecar the panel's "Laya" button starts. Source runs on the owner's PC only; a build
    // without the venv or the label file keeps the rule-table hint.
    private const string LayaUrl = "http://127.0.0.1:8791";
    private Process laya;
    private string layaPython, layaLabels, layaTeach;
    /// <summary>The panel's Laya toggle is on and our sidecar is still fitting (~2–6 min on GPU).</summary>
    public bool LayaPreparing => laya != null && !Laya.fitted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        // These checks own their local gateway process.
        if (NetworkCommandChecks.GatewayOutageCheck || NetworkCommandChecks.PanelFollowupCheck) return;
        if (Instance != null) return;
        var go = new GameObject("AiServiceHost");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<AiServiceHost>();
    }

    private void Awake()
    {
        var query = new Uri(AiRequestRouter.GatewayUrl);
        port = query.Port;
        healthUrl = new Uri(query, "/health").ToString();
        selftestUrl = new Uri(query, "/selftest").ToString();
        nextPoll = Time.unscaledTime + 1f; // let RTSNetworkManager read -client before deciding
        string root = RepoRoot();
        string python = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "laya-spike", ".venv-gpu", "Scripts", "python.exe");
        string labels = root == null ? null : Path.Combine(root, "evaluation", "logs", "laya_labels_clef.jsonl");
        if (root != null && File.Exists(python) && File.Exists(labels) && File.Exists(Path.Combine(root, "ai", "laya_sidecar", "laya_sidecar.py")))
        {
            layaPython = python;
            layaLabels = labels;
            layaTeach = Path.Combine(root, "evaluation", "logs", "laya_labels_game.jsonl");
        }
    }

#if UNITY_EDITOR
    // A script reload in Play Mode drops the Process handle and its stdout reader without OnDestroy; the orphaned
    // service then blocks on a full stdout pipe, hangs on the port and locks every later Editor or build out of AI.
    private void OnEnable() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += StopAll;
    private void OnDisable() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= StopAll;
#endif

    private static bool ShouldRun => RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.IsHostAuthority;
    private bool Owned => process != null && !process.HasExited;

    /// <summary>One line for the lobby, the settings panel and the HUD badge.</summary>
    public string StatusText => Current switch
    {
        State.Off => UiText.Translate("AI: kapalı (istemci — AI host'ta çalışır)"),
        State.Starting => UiText.Translate("AI: başlatılıyor…"),
        State.Ready => string.IsNullOrEmpty(Model) ? UiText.Translate("AI: hazır") : UiText.Format("ai.service.ready",Model),
        State.NotReady => UiText.Format("ai.service.notready",UiText.Translate(Reason)),
        State.External => string.IsNullOrEmpty(Model) ? UiText.Translate("AI: hazır (harici servis)") : UiText.Format("ai.service.external",Model),
        State.Restarting => UiText.Translate("AI: çöktü, yeniden başlatılıyor…"),
        _ => UiText.Format("ai.service.off",UiText.Translate(Reason)),
    };

    public bool IsReady => Current == State.Ready || Current == State.External;

    private void Update()
    {
        if (!ShouldRun)
        {
            if (process != null) Stop();
            KillTree(ref laya);
            layaWanted = false;
            Set(State.Off, "");
            return;
        }

        if (process != null && process.HasExited) OnCrash();
        SyncLaya();
        if (Current == State.Failed) return;
        if (Current == State.Restarting && Time.unscaledTime < restartAt) return;
        ResetCrashesIfStable(Time.unscaledTime);
        if (!polling && Time.unscaledTime >= nextPoll) StartCoroutine(Poll());
    }

    /// <summary>Starts or stops the sidecar to follow the panel toggle; our gateway restarts so AI_LAYA_URL follows it.</summary>
    private void SyncLaya()
    {
        if (laya != null && laya.HasExited)
        {
            Debug.LogWarning($"[AiServiceHost] Laya sidecar exited (code {laya.ExitCode}); hint falls back to the rule table. Log: {LogPath}");
            laya.Dispose();
            laya = null; // Not relaunched until the toggle is flipped again: no restart loop on a broken GPU venv.
            Changed?.Invoke();
        }
        bool want = AiCommanderPanel.LayaOn && layaPython != null;
        if (want == layaWanted) return;
        layaWanted = want;
        if (want) StartLaya(); else KillTree(ref laya);
        Laya = new LayaInfo();
        Changed?.Invoke();
        if (Owned) Restart();
    }

    private bool layaWanted;

    private void StartLaya()
    {
        string script = Path.Combine(RepoRoot(), "ai", "laya_sidecar", "laya_sidecar.py");
        // GPU only (owner): never --device cpu.
        var psi = new ProcessStartInfo(layaPython, $"-I \"{script}\" --labels \"{layaLabels}\" --teach-file \"{layaTeach}\" --device cuda --port 8791")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = RepoRoot(),
        };
        psi.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
        psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        try
        {
            laya = new Process { StartInfo = psi };
            laya.OutputDataReceived += (_, e) => WriteLog(e.Data);
            laya.ErrorDataReceived += (_, e) => WriteLog(e.Data);
            laya.Start();
            laya.BeginOutputReadLine();
            laya.BeginErrorReadLine();
            Debug.Log($"[AiServiceHost] Started Laya sidecar pid {laya.Id} on {LayaUrl}.");
        }
        catch (Exception e)
        {
            laya = null;
            Debug.LogWarning($"[AiServiceHost] Laya sidecar not started ({e.GetType().Name}).");
        }
    }

    private void ResetCrashesIfStable(float now)
    {
        if (Current == State.Ready && readySince >= 0f && now - readySince > StableSeconds) crashes = 0;
    }

    private IEnumerator Poll()
    {
        int generation = healthGeneration;
        polling = true;
        nextPoll = Time.unscaledTime + (Current == State.Ready || Current == State.External ? PollSeconds : 1f);
        // Until our service reports the port it bound, any answer there is someone else's, and a closed port only
        // waits out the timeout (Windows retries a refused localhost connect: Curl 28/7).
        if (Owned && !bound) { polling = false; if (Current != State.Starting) Set(State.Starting, ""); yield break; }
        if (!Owned && TryBindPort()) { polling = false; Launch(); yield break; }
        Health health = null;
        using (var req = UnityWebRequest.Get(healthUrl))
        {
            req.timeout = 2;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success) health = Parse<Health>(req.downloadHandler.text);
        }
        polling = false;
        // A pending health reply must not undo a crash limit or its restart backoff.
        if (generation != healthGeneration || !ShouldRun || Current == State.Failed
            || (Current == State.Restarting && Time.unscaledTime < restartAt)) yield break;

        if (health != null)
        {
            if (!string.IsNullOrEmpty(health.model)) Model = health.model;
            if (health.request_timeout_s > 0) RequestTimeoutSeconds = health.request_timeout_s + 5;
            Providers = health.providers ?? Providers;
            bool wasFitted = Laya.fitted;
            Laya = health.laya ?? Laya;
            if (Laya.fitted != wasFitted) Changed?.Invoke();
            if (!Owned) { Set(health.ready ? State.External : State.NotReady, ReasonLabel(health.reason)); yield break; }
            if (health.ready) { if (Current != State.Ready) readySince = Time.unscaledTime; Set(State.Ready, ""); }
            else Set(State.NotReady, ReasonLabel(health.reason));
            yield break;
        }

        // Nothing answers the port: start ours, unless ours is still booting.
        if (Owned) { if (Current != State.Starting) Set(State.Starting, ""); yield break; }
        Launch();
    }

    private bool TryBindPort()
    {
        try
        {
            using var probe = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
                System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            probe.ExclusiveAddressUse = true;
            probe.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));
            return true;
        }
        catch (System.Net.Sockets.SocketException) { return false; }
    }

    private bool CanBindPort()
    {
        if (TryBindPort()) return true;
        Debug.LogWarning($"[AiServiceHost] AI port unavailable: {port}; external listener left untouched.");
        Set(State.Failed, "AI bağlantı noktası kullanımda veya erişilemiyor");
        return false;
    }

    /// <summary>LLM-LAYA-TOGGLE B2/B3: only the selected provider's key reaches the process. OpenAI sends no AI_PROVIDER, so
    /// a source run keeps its AI_DEV_PROVIDER alias (eval/arena) and the packaged build stays on OpenAI; that arena keeps
    /// its provider's key from the caller's env, else from the in-game key file. Key values are never logged.</summary>
    private static void ApplyProviderEnv(System.Collections.Specialized.StringDictionary env)
    {
        string dev = AiSettings.IsFree ? null : AiSettings.FreeProviderNamed(env["AI_DEV_PROVIDER"]);
        foreach (string p in AiSettings.Providers)
            if (p != AiSettings.Provider && p != dev) env.Remove(AiSettings.KeyEnv(p));
        env.Remove("AI_PROVIDER");
        if (AiSettings.IsFree) env["AI_PROVIDER"] = AiSettings.Provider.ToLowerInvariant();
        if (AiSettings.HasKey) env[AiSettings.KeyEnv(AiSettings.Provider)] = AiSettings.ApiKey;
        if (dev != null && string.IsNullOrEmpty(env[AiSettings.KeyEnv(dev)]))
        {
            string devKey = AiSettings.ApiKeyFor(dev);
            if (devKey.Length > 0) env[AiSettings.KeyEnv(dev)] = devKey;
        }
    }

    private void Launch()
    {
        if (!TryResolveLauncher(out var psi, out string why)) { Set(State.Failed, why); return; }
        // A process name cannot prove ownership; never kill an unknown listener to take its port.
        if (!CanBindPort()) return;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.EnvironmentVariables["AGENT_SERVER_PORT"] = port.ToString();
        psi.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
        psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        psi.EnvironmentVariables["NUMERFORGE_PARENT_PID"] = Process.GetCurrentProcess().Id.ToString();
        ApplyProviderEnv(psi.EnvironmentVariables);
        // Editor and development builds keep a local question/answer record, so a playtest finding can be reproduced.
        if ((Application.isEditor || Debug.isDebugBuild) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AI_QA_LOG")))
            psi.EnvironmentVariables["AI_QA_LOG"] = Path.Combine(Application.persistentDataPath, "ai_qa.jsonl");
        // T4.L1 (owner 2026-11-25): every game keeps the bot's /strategy decisions, so playing collects Laya labels.
        // A caller's own path (BotArenaRunner, the user's env) wins.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AI_STRATEGY_LOG")))
            psi.EnvironmentVariables["AI_STRATEGY_LOG"] = Path.Combine(Application.persistentDataPath, "strategy.jsonl");
        if (AiSettings.Model.Length > 0)
            psi.EnvironmentVariables[AiSettings.IsFree ? "AI_DEV_MODEL" : "OPENAI_MODEL"] = AiSettings.Model;
        if (laya != null) psi.EnvironmentVariables["AI_LAYA_URL"] = LayaUrl;

        OpenLog();
        bound = false;
        try
        {
            process = new Process { StartInfo = psi };
            process.OutputDataReceived += (_, e) => WriteLog(e.Data);
            process.ErrorDataReceived += (_, e) => WriteLog(e.Data);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch (Exception e)
        {
            process = null;
            Set(State.Failed, $"başlatılamadı: {psi.FileName} ({e.GetType().Name})");
            return;
        }
        readySince = -1f;
        Debug.Log($"[AiServiceHost] Started AI service pid {process.Id} on port {port} (log: {LogPath}).");
        Set(State.Starting, "");
    }

    private void OnCrash()
    {
        int code = process.ExitCode;
        process.Dispose();
        process = null;
        readySince = -1f;
        crashes++;
        Debug.LogWarning($"[AiServiceHost] AI service exited (code {code}), crash {crashes}/{MaxCrashes}. Log: {LogPath}");
        if (crashes >= MaxCrashes) { Set(State.Failed, $"{MaxCrashes} kez çöktü, günlük: ai_service.log"); return; }
        restartAt = Time.unscaledTime + Mathf.Min(30f, Mathf.Pow(2f, crashes));
        nextPoll = restartAt;
        Set(State.Restarting, "");
    }

    /// <summary>Applies new settings: stops our service; the next poll starts it with them. False for an external one.</summary>
    public bool Restart()
    {
        if (!ShouldRun || (!Owned && (Current == State.External || Current == State.NotReady))) return false;
        Stop();
        crashes = 0;
        nextPoll = Time.unscaledTime;
        Set(State.Starting, "");
        return true;
    }

    /// <summary>Waits until the service is ready, then makes one tiny model call (gateway /selftest).</summary>
    public IEnumerator SelfTest(Action<bool, string> done)
    {
        float giveUp = Time.unscaledTime + 30f;
        while (!IsReady && Current != State.NotReady && Current != State.Failed && Time.unscaledTime < giveUp)
            yield return null;
        if (!IsReady) { done(false, StatusText); yield break; }

        using (var req = new UnityWebRequest(selftestUrl, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(new byte[] { (byte)'{', (byte)'}' });
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 40;
            yield return req.SendWebRequest();
            var r = Parse<SelfTestReply>(req.downloadHandler?.text);
            if (r == null) done(false, "AI servisine ulaşılamadı");
            else if (r.ok) done(true, UiText.Format("ai.selftest.ok",r.model,r.latency_ms/1000f));
            else done(false, ErrorLabel(r.error_code, r.error));
        }
    }

    private void Stop()
    {
        healthGeneration++; // Replies started before a stop/restart belong to the old service.
        if (process == null) return;
        KillTree(ref process);
        readySince = -1f;
        CloseLog();
    }

    private static void KillTree(ref Process p)
    {
        if (p == null) return;
        try
        {
            // A venv python.exe is a launcher whose child is the real server: killing only the launcher leaves the
            // child holding the port while the Editor (its watched parent) lives on, so kill the whole tree.
            if (!p.HasExited && (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer))
                using (var kill = Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {p.Id}") { UseShellExecute = false, CreateNoWindow = true }))
                    kill?.WaitForExit(3000);
            if (!p.HasExited) p.Kill();
        }
        catch (Exception) { }
        p.Dispose();
        p = null;
    }

    private void StopAll() { Stop(); KillTree(ref laya); layaWanted = false; }
    private void OnApplicationQuit() => StopAll();
    private void OnDestroy() { StopAll(); if (Instance == this) Instance = null; }

    private void Set(State s, string reason)
    {
        if (Current == s && Reason == reason) return;
        Current = s;
        Reason = reason;
        Changed?.Invoke();
    }

    private static bool TryResolveLauncher(out ProcessStartInfo psi, out string why)
    {
        psi = null;
        why = "";
        bool win = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
        string build = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string packaged = Path.Combine(build, "AiService", win ? "numerforge-ai.exe" : "numerforge-ai");
        if (File.Exists(packaged))
        {
            psi = new ProcessStartInfo(packaged) { WorkingDirectory = Path.GetDirectoryName(packaged) };
            return true;
        }

        string root = RepoRoot();
        if (root == null) { why = "AI servisi bulunamadı (AiService klasörü yok)"; return false; }
        string script = Path.Combine(root, "ai", "agent", "agent_server.py");

        string python = Environment.GetEnvironmentVariable("NUMERFORGE_PYTHON");
        // docs/setup.md: `uv sync` creates ai/.venv, the pip path ai/mcp-server/.venv.
        foreach (string dir in new[] { Path.Combine(root, "ai", ".venv"), Path.Combine(root, "ai", "mcp-server", ".venv"), Path.Combine(root, ".venv") })
            foreach (string venv in new[] { Path.Combine(dir, "Scripts", "python.exe"), Path.Combine(dir, "bin", "python") })
                if (string.IsNullOrEmpty(python) && File.Exists(venv)) python = venv;
        if (string.IsNullOrEmpty(python)) python = win ? "python" : "python3";

        psi = new ProcessStartInfo(python, "\"" + script + "\"") { WorkingDirectory = root };
        return true;
    }

    /// <summary>The source checkout holding ai/agent/agent_server.py, up to 4 levels above the project/build; null in a packaged build.</summary>
    private static string RepoRoot()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        for (int i = 0; i < 4 && root != null && !File.Exists(Path.Combine(root, "ai", "agent", "agent_server.py")); i++)
            root = Path.GetDirectoryName(root);
        return root != null && File.Exists(Path.Combine(root, "ai", "agent", "agent_server.py")) ? root : null;
    }

    private void OpenLog()
    {
        CloseLog();
        // Appends across sessions so a playtest can be read afterwards; starts over once the file passes 2 MB.
        try
        {
            bool append = File.Exists(LogPath) && new FileInfo(LogPath).Length < 2 * 1024 * 1024;
            lock (logLock) log = new StreamWriter(LogPath, append) { AutoFlush = true };
        }
        catch (Exception) { log = null; }
    }

    private void CloseLog()
    {
        lock (logLock) { log?.Dispose(); log = null; }
    }

    // Output threads. The gateway logs metadata only: no question text, no key (plan §7).
    private void WriteLog(string line)
    {
        if (line == null) return;
        // agent_server.run_server logs the address it actually bound; another process taking the port in the gap after
        // CanBindPort makes ours exit instead (no SO_REUSEADDR on Windows).
        if (line.Contains($"Gateway Server running at http://127.0.0.1:{port}/")) bound = true;
        lock (logLock) { try { log?.WriteLine(line); } catch (Exception) { } }
    }

    private static T Parse<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<T>(json); }
        catch (Exception) { return null; }
    }

    public static string ReasonLabel(string reason) => reason switch
    {
        "no_api_key" => "API anahtarı yok",
        "agent_unavailable" => "ajan yüklenemedi",
        "budget_exhausted" => "AI bütçesinde yeterli tutar yok",
        "budget_unavailable" => "AI bütçe kaydı doğrulanamadı",
        "provider_expired" => "Evren'in ücretsiz dönemi bitti",
        "unknown_provider" => "bilinmeyen sağlayıcı",
        _ => reason ?? "",
    };

    private static string ErrorLabel(string code, string fallback) => code switch
    {
        "no_api_key" => UiText.Translate("API anahtarı yok"),
        "invalid_key" => UiText.Translate("API anahtarı geçersiz"),
        "model_not_found" => UiText.Translate("Model bulunamadı (adını kontrol et)"),
        "rate_limited" => UiText.Translate("Sağlayıcı limiti/kotası doldu"),
        "provider_unreachable" => UiText.Translate("Sağlayıcıya ulaşılamadı (internet?)"),
        "agent_unavailable" => UiText.Translate("AI ajanı yüklenemedi"),
        "budget_exhausted" => UiText.Translate(ReasonLabel(code)),
        "budget_unavailable" => UiText.Translate(ReasonLabel(code)),
        _ => string.IsNullOrEmpty(fallback) ? UiText.Translate("Sağlayıcı hatası") : fallback,
    };

    [Serializable] private class Health
    {
        public bool ready; public string reason; public string model; public int request_timeout_s;
        public ProviderInfo[] providers; public LayaInfo laya;
    }
    [Serializable] public class ProviderInfo { public string name; public bool available = true; public string reason; }
    [Serializable] public class LayaInfo { public bool enabled; public bool fitted; public int labels; }
    [Serializable] private class SelfTestReply { public bool ok; public string model; public float latency_ms; public string error_code; public string error; }
}
