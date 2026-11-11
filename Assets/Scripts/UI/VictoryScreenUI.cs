using UnityEngine;
using TMPro;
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
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI subtitleText;
    private TextMeshProUGUI statsText;
    private Image bgImage;
    private Image glowImage;
    private RawImage gatherGraph, armyGraph;
    private TextMeshProUGUI gatherCaption, armyCaption, coachText;
    private TextMeshProUGUI pageButtonLabel;
    private bool coachPage;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildUI();
        panel.SetActive(false);
        DontDestroyOnLoad(gameObject);
    }

    // ── Static entry point ───────────────────────────────────────────
    public static void Show(string winner, string localPlayer, bool bySurrender = false, bool opponentLeft = false, bool byProof = false)
    {
        if (Instance == null)
        {
            GameObject go = new GameObject("VictoryScreenUI");
            Instance = go.AddComponent<VictoryScreenUI>();
        }
        Instance.StartCoroutine(Instance.ShowCoroutine(winner, localPlayer, bySurrender, opponentLeft, byProof));
    }

    // ── Coroutine: fade in then show ─────────────────────────────────
    private IEnumerator ShowCoroutine(string winner, string localPlayer, bool bySurrender, bool opponentLeft, bool byProof)
    {

        if (!GameSettings.ReducedMotion) yield return new WaitForSeconds(0.6f);

        ApplyTheme(winner, localPlayer, bySurrender, opponentLeft, byProof);
        var animation = AnimatePanel();
        while (animation.MoveNext()) yield return animation.Current;
    }

    // Kept separate so comfort checks exercise animation without recording a synthetic match result.
    private IEnumerator AnimatePanel()
    {
        panel.SetActive(true);
        if (GameSettings.ReducedMotion) { panel.transform.localScale=Vector3.one; yield break; }

        // Animate panel scale pop-in
        panel.transform.localScale = Vector3.one * 0.6f;
        float t = 0f;
        while (t < 1f && !GameSettings.ReducedMotion)
        {
            t += Time.unscaledDeltaTime * 3.5f;
            panel.transform.localScale = Vector3.Lerp(Vector3.one * 0.6f, Vector3.one, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        panel.transform.localScale = Vector3.one;
    }

    private void ApplyTheme(string winner, string localPlayer, bool bySurrender, bool opponentLeft, bool byProof)
    {

        bool iAmWinner = (winner == localPlayer) || (winner == "Draw");
        string loser = winner == "Player1" ? "Player2" : "Player1";
        float matchDuration = RTSNetworkManager.MatchElapsed;
        int minutes = Mathf.FloorToInt(matchDuration / 60f);
        int seconds = Mathf.FloorToInt(matchDuration % 60f);

        // Colors
        Color panelColor, glowColor;
        string titleStr, subtitleStr;

        if (winner == "Draw")
        {
            panelColor = UiTheme.Wood;
            glowColor  = new Color(0.9f, 0.75f, 0.2f, 0.4f);
            titleStr   = "BERABERE";
            subtitleStr = "İki Şehir Merkezi aynı anda yıkıldı!";
        }
        else if (iAmWinner)
        {
            panelColor = new Color(0.045f, 0.15f, 0.11f, 0.97f);
            glowColor  = new Color(0.25f, 1f, 0.55f, 0.32f);
            titleStr   = "ZAFER";
            subtitleStr = byProof ? UiText.Translate("Obelisk'in İspatını tamamladın!") : opponentLeft ? UiText.Translate("Rakip maçtan ayrıldı.") : bySurrender ? UiText.Format("victory.surrender",loser) : UiText.Format("victory.conquered",winner);
        }
        else
        {
            panelColor = new Color(0.17f, 0.05f, 0.07f, 0.97f);
            glowColor  = new Color(1f, 0.15f, 0.15f, 0.3f);
            titleStr   = "YENİLGİ";
            subtitleStr = byProof ? UiText.Format("victory.proof.enemy",winner) : bySurrender ? UiText.Translate("Teslim oldun.") : UiText.Format("victory.destroyed",winner);
        }

        if (bgImage != null) bgImage.color = panelColor;
        if (glowImage != null) glowImage.color = glowColor;

        if (titleText != null) titleText.text = titleStr;
        if (subtitleText != null) subtitleText.text = subtitleStr;
        if (statsText != null)
        {
            statsText.text = UiText.Format("victory.stats",localPlayer,minutes,seconds,winner=="Draw"?UiText.Translate("Yok"):winner) + "\n" +
                             (byProof ? UiText.Translate("Zafer yolu: İspat") : opponentLeft ? UiText.Format("victory.left",loser) : bySurrender ? UiText.Format("victory.surrendered",loser) : UiText.Format("victory.tc",winner=="Draw"?UiText.Translate("İkisi"):loser));
            var bot = RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.soloBot ? FindAnyObjectByType<SoloBotController>() : null;
            if (bot != null) statsText.text += "\n" + bot.Summary;
            var ms = MatchStats.Current;
            statsText.text += "\n" + UiText.Format("victory.summary", ms.kills[0], ms.kills[1], ms.lost[0], ms.lost[1], ms.gathered[0], ms.gathered[1]);
        }
        DrawGraph(gatherGraph, MatchStats.Current.gatherSamples);
        DrawGraph(armyGraph, MatchStats.Current.armySamples);
        if (gatherCaption != null) gatherCaption.text = UiText.Format("victory.graph.gather");
        if (armyCaption != null) armyCaption.text = UiText.Format("victory.graph.army");

        MatchReport.Build(winner, localPlayer, byProof);
        if (coachText != null) coachText.text = MatchReport.Text();
        SetPage(MatchReport.NewAchievements.Count > 0 || !string.IsNullOrEmpty(MatchReport.DailyLine));
    }

    // Two pages in the same slot: the two graphs, or the coach notes with new achievements and the daily result.
    private void SetPage(bool coach)
    {
        coachPage = coach;
        if (gatherGraph != null) gatherGraph.gameObject.SetActive(!coach);
        if (armyGraph != null) armyGraph.gameObject.SetActive(!coach);
        if (gatherCaption != null) gatherCaption.gameObject.SetActive(!coach);
        if (armyCaption != null) armyCaption.gameObject.SetActive(!coach);
        if (coachText != null) coachText.gameObject.SetActive(coach);
        if (pageButtonLabel != null) pageButtonLabel.text = coach ? UiText.Format("victory.page.graphs") : UiText.Format("victory.page.coach");
    }

    // Two polylines (P1, P2 team colours) on one CPU-drawn texture; `samples` is interleaved P1,P2. Under two samples stays empty.
    private static void DrawGraph(RawImage target, System.Collections.Generic.List<int> samples)
    {
        if (target == null) return;
        const int W = 256, H = 96;
        var tex = target.texture as Texture2D;
        if (tex == null) { tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear }; target.texture = tex; }
        var px = new Color32[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 110);
        int n = samples.Count / 2, max = 1;
        foreach (int v in samples) max = Mathf.Max(max, v);
        for (int team = 0; team < 2 && n >= 2; team++)
        {
            Color32 c = TeamColors.Of(team == 0 ? "Player1" : "Player2");
            int x0 = 0, y0 = 0;
            for (int k = 0; k < n; k++)
            {
                int x = Mathf.RoundToInt(k * (W - 1f) / (n - 1)), y = Mathf.RoundToInt(samples[k * 2 + team] * (H - 3f) / max) + 1;
                if (k > 0)
                {
                    int steps = Mathf.Max(Mathf.Abs(x - x0), Mathf.Abs(y - y0), 1);
                    for (int st = 0; st <= steps; st++)
                    {
                        int lx = x0 + (x - x0) * st / steps, ly = y0 + (y - y0) * st / steps;
                        for (int dy = 0; dy < 2; dy++) px[Mathf.Clamp(ly + dy, 0, H - 1) * W + lx] = c;
                    }
                }
                x0 = x; y0 = y;
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false);
    }

    // ── UI Builder ───────────────────────────────────────────────────
    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("VictoryCanvas");
        canvasObj.transform.SetParent(transform, false);
        canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;
        var scaler = canvasObj.AddComponent<CanvasScaler>();
        UiTheme.ConfigureScaler(scaler);
        canvasObj.AddComponent<GraphicRaycaster>();

        UiTheme.ModalBackdrop(canvasObj, "Overlay", 0.5f);

        panel = UiTheme.Rect(canvasObj, "VictoryPanel", new Vector2(0.25f, 0.12f), new Vector2(0.75f, 0.9f)).gameObject;
        glowImage = UiTheme.Light(panel, "GlowBG", new Vector2(-0.2f, -0.3f), new Vector2(1.2f, 1.3f), Color.clear);
        bgImage = UiTheme.Panel(panel, "PanelBG", Vector2.zero, Vector2.one);

        titleText = UiTheme.Text(panel, "TitleText", new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.97f), Vector2.zero, Vector2.zero,
            60f, UiTheme.GoldText, "ZAFER", TextAlignmentOptions.Center, true);
        subtitleText = UiTheme.Text(panel, "SubtitleText", new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.85f), Vector2.zero,
            Vector2.zero, 24f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        subtitleText.fontStyle = FontStyles.Italic;
        UiTheme.Divider(panel, "Divider", new Vector2(0.1f, 0.745f), new Vector2(0.9f, 0.76f));
        statsText = UiTheme.Text(panel, "StatsText", new Vector2(0.05f, 0.57f), new Vector2(0.95f, 0.74f), Vector2.zero, Vector2.zero,
            22f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        statsText.enableAutoSizing = true; // bot matches add up to two summary lines
        statsText.fontSizeMin = 14f;
        statsText.fontSizeMax = 22f;

        gatherCaption = UiTheme.Text(panel, "GatherCaption", new Vector2(0.04f, 0.51f), new Vector2(0.49f, 0.57f), Vector2.zero, Vector2.zero, 16f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        armyCaption = UiTheme.Text(panel, "ArmyCaption", new Vector2(0.51f, 0.51f), new Vector2(0.96f, 0.57f), Vector2.zero, Vector2.zero, 16f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        gatherGraph = UiTheme.Rect(panel, "GatherGraph", new Vector2(0.04f, 0.25f), new Vector2(0.49f, 0.51f)).gameObject.AddComponent<RawImage>();
        armyGraph = UiTheme.Rect(panel, "ArmyGraph", new Vector2(0.51f, 0.25f), new Vector2(0.96f, 0.51f)).gameObject.AddComponent<RawImage>();

        coachText = UiTheme.Text(panel, "CoachText", new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.57f), Vector2.zero, Vector2.zero,
            18f, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        coachText.enableAutoSizing = true; coachText.fontSizeMin = 12f; coachText.fontSizeMax = 18f;
        coachText.textWrappingMode = TextWrappingModes.Normal;
        coachText.gameObject.SetActive(false);
        var page = UiTheme.Button(panel, "PageBtn", new Vector2(0.33f, 0.185f), new Vector2(0.67f, 0.24f), "Koç Notları", UiTheme.ButtonWood, () => SetPage(!coachPage), 16f);
        pageButtonLabel = page.GetComponentInChildren<TextMeshProUGUI>();

        UiTheme.Button(panel, "RestartBtn", new Vector2(0.1f, 0.04f), new Vector2(0.48f, 0.17f), "Rövanş", UiTheme.Approve, () =>
        {
            panel.SetActive(false);
            RTSNetworkManager.Instance?.ReturnToLobby();
        }, 24f);
        UiTheme.Button(panel, "QuitBtn", new Vector2(0.52f, 0.04f), new Vector2(0.9f, 0.17f), "Çık", UiTheme.Reject, () =>
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }, 24f);
    }
}
