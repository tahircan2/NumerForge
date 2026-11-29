using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

// Opt-in development Player check. Never touches the owner's normal product profile or a model provider.
public sealed class AiServiceAcceptanceCheck : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string FakeKey = "cp15-test-key-never-real-1234";
    const string FakeModelInput = "  gpt-6-luna  ";
    [Serializable] class Report { public bool passed; public string error; public List<string> checks = new List<string>(); }
    readonly Report report = new Report();
    string output, url;
    static string Arg(string name) => Environment.GetCommandLineArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!Debug.isDebugBuild || !Environment.GetCommandLineArgs().Contains("-cp15service")) return;
        if (!Application.productName.Contains("CP15") || !Environment.GetCommandLineArgs().Contains("-noaudio"))
        { Debug.LogError("[CP15] Isolated product and -noaudio required"); Application.Quit(2); return; }
        var go = new GameObject("CP15ServiceAcceptance");
        DontDestroyOnLoad(go);
        go.AddComponent<AiServiceAcceptanceCheck>();
    }

    IEnumerator Start()
    {
        output = Arg("-cp15result");
        url = "http://127.0.0.1:" + Arg("-cp15mockport");
        var test = Scenario();
        while (true)
        {
            bool next;
            try { next = test.MoveNext(); }
            catch (Exception e) { report.error = e.GetType().Name + ": " + e.Message; Finish(false); yield break; }
            if (!next) { Finish(true); yield break; }
            yield return test.Current;
        }
    }

    void Check(bool value, string name)
    { if (!value) throw new InvalidOperationException(name); report.checks.Add(name); }
    void Finish(bool passed)
    {
        report.passed = passed;
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("[CP15] " + (passed ? "PASS" : "FAIL: " + report.error));
        Application.Quit(passed ? 0 : 1);
    }

    IEnumerator Scenario()
    {
        var deadline = Time.realtimeSinceStartup + 8;
        while (AiServiceHost.Instance == null && Time.realtimeSinceStartup < deadline) yield return null;
        var host = AiServiceHost.Instance;
        Check(host != null, "Host booted");
        var type = typeof(AiServiceHost);
        void Set(string name, object value) => type.GetField(name, Private).SetValue(host, value);
        object Get(string name) => type.GetField(name, Private).GetValue(host);
        Set("healthUrl", url + "/health"); Set("selftestUrl", url + "/selftest");
        Set("nextPoll", Time.unscaledTime);
        // The mock holds the port, so the host never takes it for a real service; `bound` stands in for the owned
        // service's own "running at" line (AiServiceHost polls an owned service only after it).
        Set("port", int.Parse(Arg("-cp15mockport")));
        var net = RTSNetworkManager.Instance;
        Check(net != null && net.IsHostAuthority, "Isolated host authority");
        using var sleeper = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "powershell.exe", "-NoProfile -NonInteractive -Command Start-Sleep -Seconds 180")
            { UseShellExecute = false, CreateNoWindow = true });
        using var observer = System.Diagnostics.Process.GetProcessById(sleeper.Id);
        Set("process", sleeper); Set("bound", true); Set("crashes", 4);
        deadline = Time.realtimeSinceStartup + 10;
        while (host.Current != AiServiceHost.State.Ready && Time.realtimeSinceStartup < deadline) yield return null;
        Check(host.Current == AiServiceHost.State.Ready, "Owned fixture ready through actual health polling");
        var since = Time.realtimeSinceStartup;
        yield return new WaitForSecondsRealtime(30);
        Check((int)Get("crashes") == 4, "Crash history retained after real 30 seconds");
        yield return new WaitForSecondsRealtime(33);
        Check(Time.realtimeSinceStartup - since >= 63 && (int)Get("crashes") == 0,
              "Crash history resets after real 63 healthy seconds");
        net.isHost = false;
        yield return null; yield return null;
        Check(observer.WaitForExit(4000) && Get("process") == null && host.Current == AiServiceHost.State.Off,
              "Player host-to-client stops owned fixture");
        Check(!host.Restart(), "Player client cannot restart service");
        net.isHost = true; host.Restart();
        deadline = Time.realtimeSinceStartup + 8;
        while (!host.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
        Check(host.Current == AiServiceHost.State.External && Get("process") == null, "External fixture remains unowned");

        GameSettings.Language = 0;
        var canvas = new GameObject("CP15SettingsCanvas", typeof(Canvas));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var panel = AiSettingsPanel.Build(canvas); panel.SetActive(true);
        var fields = panel.GetComponentsInChildren<TMP_InputField>(true);
        var model = fields.First(x => x.name == "Model"); var key = fields.First(x => x.name == "Key");
        var runner = panel.GetComponents<MonoBehaviour>().First(x => x.GetType().Name == "Runner");
        var lineField = runner.GetType().GetField("TestLine");
        var button = panel.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(x => x.name == "Test");
        // LLM-LAYA-TOGGLE A9: provider dropdown, per-provider key file, free warning, expired option greyed.
        var dd = panel.GetComponentsInChildren<TMP_Dropdown>(true).First(x => x.name == "Provider");
        var note = panel.GetComponentsInChildren<TMP_Text>(true).First(x => x.name == "Note");
        Check(dd.options.Count == 4 && AiSettings.Provider == "OpenAI" && dd.value == 0 && !note.text.Contains(AiSettingsPanel.FreeWarning),
              "Provider dropdown lists 4 options with OpenAI default and no free warning");
        dd.value = 1;
        Check(AiSettings.Provider == "Mistral" && note.text.Contains(AiSettingsPanel.FreeWarning), "Free provider shows the fixed warning");
        AiSettings.SetApiKey(FakeKey);
        Check(File.Exists(Path.Combine(Application.persistentDataPath, "ai_key_mistral.txt"))
              && !File.Exists(Path.Combine(Application.persistentDataPath, "ai_key.txt")), "Free provider key has its own file");
        AiSettings.SetApiKey("");
        dd.value = 0;
        type.GetProperty("Providers").SetValue(host, new[] { new AiServiceHost.ProviderInfo { name = "evren", available = false, reason = "expired" } });
        runner.GetType().GetMethod("Refresh").Invoke(runner, null);
        dd.value = 3;
        Check(dd.options[3].text.Contains("1 Aralık 2026") && AiSettings.Provider == "OpenAI", "Expired Evren is grey and cannot be selected");
        type.GetProperty("Providers").SetValue(host, new AiServiceHost.ProviderInfo[0]);
        model.text = FakeModelInput; key.text = FakeKey;
        button.onClick.Invoke();
        Check(AiSettings.Model == "gpt-6-luna" && AiSettings.ApiKey == FakeKey && key.text == "",
              "Actual Save-and-test listener persists trimmed model and clears input");
        Check(key.contentType == TMP_InputField.ContentType.Password && AiSettings.MaskedKey != FakeKey,
              "Key input password-masked and saved hint redacted");
        Check(File.ReadAllText(Path.Combine(Application.persistentDataPath, "ai_key.txt")) == FakeKey,
              "Fake key stored only in isolated product key file");
        deadline = Time.realtimeSinceStartup + 6;
        while (!((string)lineField.GetValue(runner)).StartsWith("✔") && Time.realtimeSinceStartup < deadline) yield return null;
        Check(((string)lineField.GetValue(runner)).StartsWith("✔"), "Save-and-test success callback reaches actual panel");
        foreach (var pair in new[] { new[]{"invalid_key", "API anahtarı geçersiz"},
                     new[]{"model_not_found", "Model bulunamadı (adını kontrol et)"},
                     new[]{"rate_limited", "Sağlayıcı limiti/kotası doldu"},
                     new[]{"provider_unreachable", "Sağlayıcıya ulaşılamadı (internet?)"} })
        {
            using (var req = UnityWebRequest.Get(url + "/mode/" + pair[0])) yield return req.SendWebRequest();
            button.onClick.Invoke(); deadline = Time.realtimeSinceStartup + 6;
            while (!((string)lineField.GetValue(runner)).StartsWith("✖") && Time.realtimeSinceStartup < deadline) yield return null;
            Check(((string)lineField.GetValue(runner)).Contains(UiText.Translate(pair[1])), "Panel code mapped: " + pair[0]);
        }
        var clear = panel.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(x => x.name == "ClearKey");
        clear.onClick.Invoke();
        Check(!AiSettings.HasKey && !File.Exists(Path.Combine(Application.persistentDataPath, "ai_key.txt")),
              "Actual clear-key listener removes isolated key file");
        Check(PlayerPrefs.GetString("set.ai.key", "") == "" && PlayerPrefs.GetString("OPENAI_API_KEY", "") == "",
              "No fake key in known key preference slots");
        Check(!panel.GetComponentsInChildren<TMP_Text>(true).Any(x => x.text.Contains(FakeKey)), "No full key in panel text");
        using (var req = UnityWebRequest.Get(url + "/mode/no_api_key")) yield return req.SendWebRequest();
        Set("nextPoll", Time.unscaledTime);
        deadline = Time.realtimeSinceStartup + 6;
        while (host.Current != AiServiceHost.State.NotReady && Time.realtimeSinceStartup < deadline) yield return null;
        button.onClick.Invoke();
        yield return null;
        Check(((string)lineField.GetValue(runner)).Contains(UiText.Translate("API anahtarı yok")),
              "Missing-key readiness reaches actual panel without provider test");
        Destroy(canvas);
    }
}
