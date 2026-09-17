using UnityEngine;
using UnityEngine.UI;
using System.Collections;

/// <summary>
/// Animasyonlu Victory / Defeat ekranı.
/// Static Show() metodu ile herhangi bir yerden çağrılabilir.
/// </summary>
public class VictoryScreenUI : MonoBehaviour
{
    public static VictoryScreenUI Instance { get; private set; }

    private Canvas canvas;
    private GameObject panel;
    private Text titleText;
    private Text subtitleText;
    private Text statsText;
    private Button restartButton;
    private Button quitButton;
    private Image bgImage;
    private Image glowImage;

    private float matchStartTime;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        matchStartTime = Time.time;
        BuildUI();
        panel.SetActive(false);
        DontDestroyOnLoad(gameObject);
    }

    private string currentWinner;
    private string currentLocalPlayer;

    private void Update()
    {
        if (panel != null && panel.activeSelf)
        {
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f2Key.wasPressedThisFrame)
            {
                string activeTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                ApplyTheme(currentWinner, activeTeam);
            }
        }
    }

    // ── Static entry point ───────────────────────────────────────────
    public static void Show(string winner, string localPlayer)
    {
        if (Instance == null)
        {
            GameObject go = new GameObject("VictoryScreenUI");
            Instance = go.AddComponent<VictoryScreenUI>();
        }
        Instance.StartCoroutine(Instance.ShowCoroutine(winner, localPlayer));
    }

    // ── Coroutine: fade in then show ─────────────────────────────────
    private IEnumerator ShowCoroutine(string winner, string localPlayer)
    {
        currentWinner = winner;
        currentLocalPlayer = localPlayer;

        yield return new WaitForSeconds(0.6f); // tiny drama delay

        ApplyTheme(winner, localPlayer);
        panel.SetActive(true);

        // Animate panel scale pop-in
        panel.transform.localScale = Vector3.one * 0.6f;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime * 3.5f;
            panel.transform.localScale = Vector3.Lerp(Vector3.one * 0.6f, Vector3.one, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        panel.transform.localScale = Vector3.one;
    }

    private void ApplyTheme(string winner, string localPlayer)
    {
        currentWinner = winner;
        currentLocalPlayer = localPlayer;

        bool iAmWinner = (winner == localPlayer) || (winner == "Draw");
        float matchDuration = Time.time - matchStartTime;
        int minutes = Mathf.FloorToInt(matchDuration / 60f);
        int seconds = Mathf.FloorToInt(matchDuration % 60f);

        // Colors
        Color panelColor, glowColor;
        string titleStr, subtitleStr;

        if (winner == "Draw")
        {
            panelColor = new Color(0.15f, 0.15f, 0.15f, 0.97f);
            glowColor  = new Color(0.9f, 0.75f, 0.2f, 0.4f);
            titleStr   = "⚖️  DRAW";
            subtitleStr = "Both Town Centers fell simultaneously!";
        }
        else if (iAmWinner)
        {
            panelColor = new Color(0.05f, 0.14f, 0.06f, 0.97f);
            glowColor  = new Color(0.25f, 1f, 0.35f, 0.35f);
            titleStr   = "🏆  VICTORY";
            subtitleStr = $"{winner} has conquered the battlefield! [F2 toggles view]";
        }
        else
        {
            panelColor = new Color(0.16f, 0.03f, 0.03f, 0.97f);
            glowColor  = new Color(1f, 0.15f, 0.15f, 0.3f);
            titleStr   = "💀  DEFEAT";
            subtitleStr = $"{winner} has destroyed your Town Center! [F2 toggles view]";
        }

        if (bgImage != null) bgImage.color = panelColor;
        if (glowImage != null) glowImage.color = glowColor;

        if (titleText != null) titleText.text = titleStr;
        if (subtitleText != null) subtitleText.text = subtitleStr;
        if (statsText != null)
        {
            statsText.text = $"Viewing As: <b>{localPlayer}</b>\n" +
                             $"Match Duration: {minutes:00}:{seconds:00}\n" +
                             $"Winner: {(winner == "Draw" ? "No one" : winner)}\n" +
                             $"Town Center Destroyed: {(winner == "Draw" ? "Both" : (winner == "Player1" ? "Player2" : "Player1"))}";
        }
    }

    // ── UI Builder ───────────────────────────────────────────────────
    private void BuildUI()
    {
        // Root canvas (overlay on top of everything)
        GameObject canvasObj = new GameObject("VictoryCanvas");
        canvasObj.transform.SetParent(transform, false);
        canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;
        canvasObj.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // Semi-transparent full-screen overlay
        GameObject overlay = new GameObject("Overlay");
        overlay.transform.SetParent(canvasObj.transform, false);
        RectTransform ort = overlay.AddComponent<RectTransform>();
        ort.anchorMin = Vector2.zero; ort.anchorMax = Vector2.one;
        ort.offsetMin = ort.offsetMax = Vector2.zero;
        Image overlayImg = overlay.AddComponent<Image>();
        overlayImg.color = new Color(0f, 0f, 0f, 0.55f);

        // Center panel
        panel = new GameObject("VictoryPanel");
        panel.transform.SetParent(canvasObj.transform, false);
        RectTransform pRT = panel.AddComponent<RectTransform>();
        pRT.anchorMin = new Vector2(0.25f, 0.2f);
        pRT.anchorMax = new Vector2(0.75f, 0.82f);
        pRT.offsetMin = pRT.offsetMax = Vector2.zero;

        // Glow background (slightly larger)
        GameObject glowObj = new GameObject("GlowBG");
        glowObj.transform.SetParent(panel.transform, false);
        RectTransform gRT = glowObj.AddComponent<RectTransform>();
        gRT.anchorMin = new Vector2(-0.04f, -0.04f);
        gRT.anchorMax = new Vector2(1.04f, 1.04f);
        gRT.offsetMin = gRT.offsetMax = Vector2.zero;
        glowImage = glowObj.AddComponent<Image>();

        // Panel background
        GameObject bgObj = new GameObject("PanelBG");
        bgObj.transform.SetParent(panel.transform, false);
        RectTransform bgRT = bgObj.AddComponent<RectTransform>();
        bgRT.anchorMin = Vector2.zero; bgRT.anchorMax = Vector2.one;
        bgRT.offsetMin = bgRT.offsetMax = Vector2.zero;
        bgImage = bgObj.AddComponent<Image>();

        // Golden top border
        GameObject border = new GameObject("TopBorder");
        border.transform.SetParent(panel.transform, false);
        RectTransform bRT = border.AddComponent<RectTransform>();
        bRT.anchorMin = new Vector2(0f, 0.93f); bRT.anchorMax = new Vector2(1f, 0.96f);
        bRT.offsetMin = bRT.offsetMax = Vector2.zero;
        Image borderImg = border.AddComponent<Image>();
        borderImg.color = new Color(0.85f, 0.72f, 0.28f, 1f);

        // Title
        titleText = CreateText(panel, "TitleText",
            new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.93f),
            60, new Color(1f, 0.95f, 0.7f), "🏆  VICTORY", TextAnchor.MiddleCenter, FontStyle.Bold);

        // Subtitle
        subtitleText = CreateText(panel, "SubtitleText",
            new Vector2(0.05f, 0.6f), new Vector2(0.95f, 0.72f),
            22, new Color(0.8f, 0.9f, 0.8f), "The battle is over", TextAnchor.MiddleCenter, FontStyle.Italic);

        // Decorative divider
        GameObject div = new GameObject("Divider");
        div.transform.SetParent(panel.transform, false);
        RectTransform divRT = div.AddComponent<RectTransform>();
        divRT.anchorMin = new Vector2(0.1f, 0.57f); divRT.anchorMax = new Vector2(0.9f, 0.585f);
        divRT.offsetMin = divRT.offsetMax = Vector2.zero;
        Image divImg = div.AddComponent<Image>();
        divImg.color = new Color(0.85f, 0.72f, 0.28f, 0.5f);

        // Stats text
        statsText = CreateText(panel, "StatsText",
            new Vector2(0.05f, 0.3f), new Vector2(0.95f, 0.57f),
            20, new Color(0.75f, 0.85f, 0.75f), "Calculating stats...", TextAnchor.MiddleCenter, FontStyle.Normal);

        // Restart button
        restartButton = CreateButton(panel, "RestartBtn",
            new Vector2(0.1f, 0.08f), new Vector2(0.48f, 0.25f),
            "🔄  Rematch", new Color(0.15f, 0.45f, 0.15f), () =>
            {
                panel.SetActive(false);
                string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (!string.IsNullOrEmpty(currentSceneName))
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(currentSceneName);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(0);
                }
            });

        // Quit button
        quitButton = CreateButton(panel, "QuitBtn",
            new Vector2(0.52f, 0.08f), new Vector2(0.9f, 0.25f),
            "🚪  Quit", new Color(0.45f, 0.1f, 0.1f), () =>
            {
                #if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
                #else
                Application.Quit();
                #endif
            });
    }

    private Text CreateText(GameObject parent, string name,
        Vector2 anchorMin, Vector2 anchorMax,
        int fontSize, Color color, string content, TextAnchor anchor, FontStyle style)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Text t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = anchor;
        t.fontStyle = style;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.resizeTextForBestFit = false;
        return t;
    }

    private Button CreateButton(GameObject parent, string name,
        Vector2 anchorMin, Vector2 anchorMax,
        string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        Image img = go.AddComponent<Image>();
        img.color = bgColor;

        Button btn = go.AddComponent<Button>();
        btn.onClick.AddListener(onClick);

        // Button label
        GameObject labelGO = new GameObject("Label");
        labelGO.transform.SetParent(go.transform, false);
        RectTransform lRT = labelGO.AddComponent<RectTransform>();
        lRT.anchorMin = Vector2.zero; lRT.anchorMax = Vector2.one;
        lRT.offsetMin = lRT.offsetMax = Vector2.zero;
        Text lText = labelGO.AddComponent<Text>();
        lText.text = label;
        lText.fontSize = 22;
        lText.color = Color.white;
        lText.alignment = TextAnchor.MiddleCenter;
        lText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        return btn;
    }
}
