#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AiServiceLifecycleChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>no_api_key fix: on OpenAI an AI_DEV_PROVIDER arena keeps its free provider's key; others are dropped.</summary>
    [MenuItem("NumerForge/Checks/AI provider env")]
    public static string ProviderEnv()
    {
        var apply = typeof(AiServiceHost).GetMethod("ApplyProviderEnv", BindingFlags.Static | BindingFlags.NonPublic);
        void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        System.Collections.Specialized.StringDictionary Env(params string[] kv)
        {
            var d = new System.Collections.Specialized.StringDictionary();
            for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            apply.Invoke(null, new object[] { d });
            return d;
        }
        string previous = AiSettings.Provider;
        string keyFile = System.IO.Path.Combine(Application.persistentDataPath, "ai_key_evren.txt");
        bool wroteKey = false;
        try
        {
            AiSettings.Provider = "OpenAI";
            var e = Env("AI_DEV_PROVIDER", "MISTRAL", "MISTRAL_API_KEY", "fixture-m", "EVREN_API_KEY", "fixture-e", "AI_PROVIDER", "x");
            Require(e["MISTRAL_API_KEY"] == "fixture-m" && !e.ContainsKey("EVREN_API_KEY") && !e.ContainsKey("AI_PROVIDER"),
                    "OpenAI + AI_DEV_PROVIDER kept the wrong keys");
            e = Env("MISTRAL_API_KEY", "fixture-m");
            Require(!e.ContainsKey("MISTRAL_API_KEY"), "Free key leaked without AI_DEV_PROVIDER");
            string fileCase = "skipped (owner key file present)";
            if (!System.IO.File.Exists(keyFile))
            {
                System.IO.File.WriteAllText(keyFile, "fixture-file"); wroteKey = true;
                Require(Env("AI_DEV_PROVIDER", "evren")["EVREN_API_KEY"] == "fixture-file", "Key file not passed to AI_DEV_PROVIDER arena");
                fileCase = "ok";
            }
            AiSettings.Provider = "Mistral";
            e = Env("AI_DEV_PROVIDER", "evren", "EVREN_API_KEY", "fixture-e");
            Require(!e.ContainsKey("EVREN_API_KEY") && e["AI_PROVIDER"] == "mistral", "Free selection kept another provider's key");
            Require(AiSettings.FreeProviderNamed("openai") == null && AiSettings.FreeProviderNamed(" gemini ") == "Gemini",
                    "Provider name mapping");
            string result = "[AiProviderEnv] PASS: dev arena key kept/passed (file case " + fileCase + "); others dropped. No model.";
            Debug.Log(result);
            return result;
        }
        finally
        {
            if (wroteKey) System.IO.File.Delete(keyFile);
            AiSettings.Provider = previous;
        }
    }

    [MenuItem("NumerForge/Checks/AI service lifecycle")]
    public static void Run()
    {
        if (Application.isPlaying || SceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Run outside Play Mode with a clean scene.");
        var previous = SceneManager.GetActiveScene();
        var networkField = typeof(RTSNetworkManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousNetwork = networkField.GetValue(null);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var go = new GameObject("AiLifecycleCheck");
        var netGo = new GameObject("AiLifecycleNetwork");
        try
        {
            var net = netGo.AddComponent<RTSNetworkManager>();
            networkField.SetValue(null, net);
            net.isHost = true;
            var host = go.AddComponent<AiServiceHost>();
            var type = typeof(AiServiceHost);
            void Field(string name, object value) => type.GetField(name, Private).SetValue(host, value);
            object Get(string name) => type.GetField(name, Private).GetValue(host);
            void Set(AiServiceHost.State state) => type.GetMethod("Set", Private).Invoke(host, new object[] { state, "fixture" });
            void Update() => type.GetMethod("Update", Private).Invoke(host, null);
            void Tick(float now) => type.GetMethod("ResetCrashesIfStable", Private).Invoke(host, new object[] { now });
            void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            Field("nextPoll", float.MaxValue); // No coroutine/launcher runs in these state-boundary checks.
            // A regressed poll must fail safely before launching a real configured service.
            using var portBlocker = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
                System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            portBlocker.ExclusiveAddressUse = true;
            portBlocker.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
            portBlocker.Listen(1);
            Field("port", ((System.Net.IPEndPoint)portBlocker.LocalEndPoint).Port);
            foreach (var state in new[] { AiServiceHost.State.Starting, AiServiceHost.State.NotReady,
                         AiServiceHost.State.External, AiServiceHost.State.Off })
            {
                Set(state);
                Field("crashes", 4);
                Field("readySince", 100f);
                Tick(161f);
                Require((int)Get("crashes") == 4, "Stale readiness reset crash count in " + state);
            }
            Set(AiServiceHost.State.Ready);
            Field("readySince", 100f);
            Tick(130f);
            Require((int)Get("crashes") == 4, "Short healthy interval reset crash count");
            Tick(160f);
            Require((int)Get("crashes") == 4, "Boundary healthy interval reset crash count");
            Tick(161f);
            Require((int)Get("crashes") == 0, "Stable ready service did not reset crash count");

            Field("healthUrl", "http://127.0.0.1:9/health");
            foreach (var state in new[] { AiServiceHost.State.Failed, AiServiceHost.State.Restarting })
            {
                Set(AiServiceHost.State.Starting);
                var poll = (IEnumerator)type.GetMethod("Poll", Private).Invoke(host, null);
                try
                {
                    Require(poll.MoveNext(), "Poll did not suspend");
                    Set(state);
                    Field("restartAt", Time.unscaledTime + 60f);
                    Require(!poll.MoveNext() && host.Current == state && Get("process") == null,
                            "Late poll bypassed " + state);
                }
                finally { (poll as IDisposable)?.Dispose(); }
            }
            Set(AiServiceHost.State.Starting);
            var clientPoll = (IEnumerator)type.GetMethod("Poll", Private).Invoke(host, null);
            try
            {
                Require(clientPoll.MoveNext(), "Client transition poll did not suspend");
                net.isHost = false;
                Update();
                Require(host.Current == AiServiceHost.State.Off && !host.Restart(), "Client admitted restart");
                Require(!clientPoll.MoveNext() && host.Current == AiServiceHost.State.Off && Get("process") == null,
                        "Late poll launched a client service");
            }
            finally { (clientPoll as IDisposable)?.Dispose(); }
            net.isHost = true;
            Set(AiServiceHost.State.Starting);
            var restartedPoll = (IEnumerator)type.GetMethod("Poll", Private).Invoke(host, null);
            try
            {
                Require(restartedPoll.MoveNext(), "Restart poll did not suspend");
                Require(host.Restart(), "Owned/startup restart rejected");
                Require(!restartedPoll.MoveNext() && host.Current == AiServiceHost.State.Starting && host.Model == ""
                        && Get("process") == null, "Old health response survived restart");
            }
            finally { (restartedPoll as IDisposable)?.Dispose(); }
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                net.isHost = true;
                using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "powershell.exe", "-NoProfile -NonInteractive -Command Start-Sleep -Seconds 60")
                    { UseShellExecute = false, CreateNoWindow = true });
                using var observer = System.Diagnostics.Process.GetProcessById(child.Id);
                Field("process", child);
                Field("bound", false);
                Set(AiServiceHost.State.NotReady);
                var bootPoll = (IEnumerator)type.GetMethod("Poll", Private).Invoke(host, null);
                Require(!bootPoll.MoveNext() && host.Current == AiServiceHost.State.Starting,
                        "Health polled before the owned service reported its bound port");
                type.GetMethod("WriteLog", Private).Invoke(host, new object[] {
                    $"[INFO] AI Agent Gateway Server running at http://127.0.0.1:{Get("port")}/" });
                Require((bool)Get("bound"), "Bound-port line not recognised");
                Set(AiServiceHost.State.Ready);
                net.isHost = false;
                Update();
                Require(observer.WaitForExit(4000) && Get("process") == null && host.Current == AiServiceHost.State.Off,
                        "Host-to-client did not stop its owned fixture child");
                Require(!host.Restart(), "Client restarted after stopping owned process");
            }
            Debug.Log("[AiServiceLifecycleChecks] PASS: stale/short/stable readiness; no poll before bound port; late failed/backoff/client polls; client restart denied; Windows owned fixture stopped on role change. No model.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(netGo);
            networkField.SetValue(null, previousNetwork);
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
#endif
