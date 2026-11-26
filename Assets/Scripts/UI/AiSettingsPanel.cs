using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Ayarlar → Yapay Zekâ (A5): provider, model, masked key, "Kaydet ve test et". Host-local, never networked.</summary>
public static class AiSettingsPanel
{
    private sealed class Runner : MonoBehaviour
    {
        public TMP_Text Status, KeyHint, Note;
        public TMP_InputField Model, Key;
        public TMP_Dropdown Provider;
        private string shownOptions = "";
        public string TestLine = "";
        private bool rawTestLine;
        private float nextRefresh;

        private void OnEnable()
        {
            Provider.SetValueWithoutNotify(System.Array.IndexOf(AiSettings.Providers, AiSettings.Provider));
            Model.text = AiSettings.Model;
            Key.text = "";
            TestLine = "";
            rawTestLine=false;
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;
            Refresh();
        }

        public void Refresh()
        {
            var options = new List<string>();
            foreach (string p in AiSettings.Providers)
                options.Add(Unavailable(p) == null ? p : $"<color=#808080>{Unavailable(p)}</color>");
            string joined = string.Join("|", options);
            if (joined != shownOptions)
            {
                shownOptions = joined;
                Provider.ClearOptions();
                Provider.AddOptions(options);
                Provider.SetValueWithoutNotify(System.Array.IndexOf(AiSettings.Providers, AiSettings.Provider));
            }
            Note.text = AiSettings.IsFree ? FreeWarning + "\n" + KeyNote : KeyNote;
            KeyHint.text = AiSettings.HasKey ? UiText.Format("ai.key.saved",AiSettings.MaskedKey) : UiText.Translate("Kayıtlı anahtar yok");
            string service = AiServiceHost.Instance != null ? AiServiceHost.Instance.StatusText : "AI: kapalı";
            Status.text = TestLine.Length > 0 ? service + "\n" + (rawTestLine?TestLine:UiText.Translate(TestLine)) : service;
        }

        /// <summary>The gateway's /health verdict ("expired"); the date itself lives only in Python (agent_runner).</summary>
        private static string Unavailable(string provider)
        {
            var host = AiServiceHost.Instance;
            if (host == null) return null;
            foreach (var info in host.Providers)
                if (info.name == provider.ToLowerInvariant() && !info.available)
                    return provider == "Evren" ? "Evren — ücretsiz dönem 1 Aralık 2026'da bitti" : $"{provider} — kullanılamıyor";
            return null;
        }

        public void OnProvider(int index)
        {
            string p = AiSettings.Providers[Mathf.Clamp(index, 0, AiSettings.Providers.Length - 1)];
            if (Unavailable(p) is string why)
            {
                Provider.SetValueWithoutNotify(System.Array.IndexOf(AiSettings.Providers, AiSettings.Provider));
                TestLine = why;
                rawTestLine = true;
                Refresh();
                return;
            }
            AiSettings.Provider = p;
            Model.text = AiSettings.Model;
            Key.text = "";
            TestLine = "";
            Refresh();
        }

        public void SaveAndTest()
        {
            rawTestLine=false;
            AiSettings.Model = Model.text;
            if (Key.text.Trim().Length > 0) AiSettings.SetApiKey(Key.text);
            Key.text = "";
            var host = AiServiceHost.Instance;
            if (host == null || (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority))
            {
                TestLine = "Kaydedildi. Bu bilgisayar istemci; AI yalnızca host'ta çalışır.";
                Refresh();
                return;
            }
            bool applied = host.Restart();
            TestLine = applied ? "Servis yeni ayarlarla başlatılıyor…" : "Harici AI servisi çalışıyor; yeni ayarlar o kapanınca uygulanır.";
            Refresh();
            StopAllCoroutines();
            StartCoroutine(host.SelfTest((ok, msg) =>
            {
                TestLine = (ok ? "✔ " : "✖ ") + msg;
                rawTestLine=true;
                Refresh();
            }));
        }

        public void ClearKey()
        {
            rawTestLine=false;
            AiSettings.SetApiKey("");
            TestLine = "Anahtar silindi.";
            if (AiServiceHost.Instance != null) AiServiceHost.Instance.Restart();
            Refresh();
        }
    }

    /// <summary>Builds the panel under <paramref name="parent"/>, inactive; the settings screen opens it.</summary>
    public static GameObject Build(GameObject parent)
    {
        var root = UiTheme.Panel(parent, "AiSettingsPanel", new Vector2(0.3f, 0.2f), new Vector2(0.7f, 0.8f), UiTheme.Wood).gameObject;
        root.AddComponent<PanelTween>();
        root.SetActive(false);
        UiTheme.Text(root, "Title", new Vector2(0f, 0.88f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -10f),
            UiTheme.SizeTitle, UiTheme.GoldText, "Yapay Zekâ", TextAlignmentOptions.Center, true);

        Label(root, 0.80f, "Sağlayıcı");
        var provider = Dropdown(root, new Vector2(0.38f, 0.76f), new Vector2(0.95f, 0.84f));

        Label(root, 0.70f, "Model");
        var model = UiTheme.Input(root, "Model", new Vector2(0.38f, 0.66f), new Vector2(0.95f, 0.74f), "Varsayılan (servisin modeli)", UiTheme.SizeBody);

        Label(root, 0.60f, "API anahtarı");
        var key = UiTheme.Input(root, "Key", new Vector2(0.38f, 0.56f), new Vector2(0.95f, 0.64f), "Yeni anahtar yapıştır", UiTheme.SizeBody);
        key.contentType = TMP_InputField.ContentType.Password;
        key.ForceLabelUpdate();
        var hint = UiTheme.Text(root, "KeyHint", new Vector2(0.38f, 0.49f), new Vector2(0.95f, 0.56f), Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, UiTheme.Muted, "");

        var status = UiTheme.Text(root, "Status", new Vector2(0.05f, 0.34f), new Vector2(0.95f, 0.47f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        status.textWrappingMode = TextWrappingModes.Normal;
        var note = UiTheme.Text(root, "Note", new Vector2(0.05f, 0.15f), new Vector2(0.95f, 0.34f), Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, UiTheme.Muted, KeyNote, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;

        var runner = root.AddComponent<Runner>();
        runner.Status = status;
        runner.KeyHint = hint;
        runner.Model = model;
        runner.Key = key;
        runner.Note = note;
        runner.Provider = provider;
        provider.onValueChanged.AddListener(runner.OnProvider);

        UiTheme.Button(root, "Test", new Vector2(0.05f, 0.04f), new Vector2(0.40f, 0.14f), "Kaydet ve test et", UiTheme.Gold,
            runner.SaveAndTest, UiTheme.SizeBody);
        UiTheme.Button(root, "ClearKey", new Vector2(0.42f, 0.04f), new Vector2(0.68f, 0.14f), "Anahtarı sil", UiTheme.ButtonWood,
            runner.ClearKey, UiTheme.SizeBody);
        UiTheme.Button(root, "Close", new Vector2(0.70f, 0.04f), new Vector2(0.95f, 0.14f), "Kapat", UiTheme.ButtonWood,
            () => root.SetActive(false), UiTheme.SizeBody);
        return root;
    }

    private const string KeyNote =
        "Anahtar yalnızca bu bilgisayarda, kullanıcı profilinde saklanır; repoya, Photon'a ve rakibe gitmez. AI yalnızca host'ta çalışır.";
    public const string FreeWarning =
        "Ücretsiz sağlayıcılar daha zayıf ve yavaştır (18 kararda Mistral 9, Gemini 10, Evren glm-5.3 10; OpenAI luna referans). " +
        "Anahtarınız faturalı bir projeye bağlıysa ücreti sağlayıcı keser; oyundaki bütçe sayacı bunu 0 gösterir.";

    // UiTheme has no dropdown helper: TMP's default control, themed with UiTheme colours.
    private static TMP_Dropdown Dropdown(GameObject root, Vector2 anchorMin, Vector2 anchorMax)
    {
        var go = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
        go.name = "Provider";
        go.transform.SetParent(root.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.GetComponent<Image>().color = UiTheme.WoodDark;
        var dd = go.GetComponent<TMP_Dropdown>();
        dd.template.GetComponent<Image>().color = UiTheme.Wood;
        foreach (var img in dd.template.GetComponentsInChildren<Image>(true)) if (img.name == "Item Background") img.color = UiTheme.WoodDark;
        foreach (var t in go.GetComponentsInChildren<TMP_Text>(true)) { t.color = UiTheme.GoldText; t.fontSize = UiTheme.SizeBody; }
        dd.ClearOptions();
        dd.AddOptions(new List<string>(AiSettings.Providers));
        return dd;
    }

    private static void Label(GameObject root, float y, string text) =>
        UiTheme.Text(root, text, new Vector2(0.05f, y - 0.04f), new Vector2(0.36f, y + 0.04f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.Ivory, text);
}
