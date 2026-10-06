using TMPro;
using UnityEngine;

/// <summary>Ayarlar → Yapay Zekâ (A5): provider, model, masked key, "Kaydet ve test et". Host-local, never networked.</summary>
public static class AiSettingsPanel
{
    private sealed class Runner : MonoBehaviour
    {
        public TMP_Text Status, KeyHint;
        public TMP_InputField Model, Key;
        public string TestLine = "";
        private bool rawTestLine;
        private float nextRefresh;

        private void OnEnable()
        {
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
            KeyHint.text = AiSettings.HasKey ? UiText.Format("ai.key.saved",AiSettings.MaskedKey) : UiText.Translate("Kayıtlı anahtar yok");
            string service = AiServiceHost.Instance != null ? AiServiceHost.Instance.StatusText : "AI: kapalı";
            Status.text = TestLine.Length > 0 ? service + "\n" + (rawTestLine?TestLine:UiText.Translate(TestLine)) : service;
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
        UiTheme.Text(root, "Provider", new Vector2(0.38f, 0.76f), new Vector2(0.95f, 0.84f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.GoldText, AiSettings.Provider);

        Label(root, 0.70f, "Model");
        var model = UiTheme.Input(root, "Model", new Vector2(0.38f, 0.66f), new Vector2(0.95f, 0.74f), "Varsayılan (servisin modeli)", UiTheme.SizeBody);

        Label(root, 0.60f, "API anahtarı");
        var key = UiTheme.Input(root, "Key", new Vector2(0.38f, 0.56f), new Vector2(0.95f, 0.64f), "Yeni anahtar yapıştır (sk-…)", UiTheme.SizeBody);
        key.contentType = TMP_InputField.ContentType.Password;
        key.ForceLabelUpdate();
        var hint = UiTheme.Text(root, "KeyHint", new Vector2(0.38f, 0.49f), new Vector2(0.95f, 0.56f), Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, UiTheme.Muted, "");

        var status = UiTheme.Text(root, "Status", new Vector2(0.05f, 0.30f), new Vector2(0.95f, 0.47f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        status.textWrappingMode = TextWrappingModes.Normal;
        var note = UiTheme.Text(root, "Note", new Vector2(0.05f, 0.18f), new Vector2(0.95f, 0.30f), Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, UiTheme.Muted,
            "Anahtar yalnızca bu bilgisayarda, kullanıcı profilinde saklanır; repoya, Photon'a ve rakibe gitmez. AI yalnızca host'ta çalışır.",
            TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;

        var runner = root.AddComponent<Runner>();
        runner.Status = status;
        runner.KeyHint = hint;
        runner.Model = model;
        runner.Key = key;

        UiTheme.Button(root, "Test", new Vector2(0.05f, 0.04f), new Vector2(0.40f, 0.14f), "Kaydet ve test et", UiTheme.Gold,
            runner.SaveAndTest, UiTheme.SizeBody);
        UiTheme.Button(root, "ClearKey", new Vector2(0.42f, 0.04f), new Vector2(0.68f, 0.14f), "Anahtarı sil", UiTheme.ButtonWood,
            runner.ClearKey, UiTheme.SizeBody);
        UiTheme.Button(root, "Close", new Vector2(0.70f, 0.04f), new Vector2(0.95f, 0.14f), "Kapat", UiTheme.ButtonWood,
            () => root.SetActive(false), UiTheme.SizeBody);
        return root;
    }

    private static void Label(GameObject root, float y, string text) =>
        UiTheme.Text(root, text, new Vector2(0.05f, y - 0.04f), new Vector2(0.36f, y + 0.04f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.Ivory, text);
}
