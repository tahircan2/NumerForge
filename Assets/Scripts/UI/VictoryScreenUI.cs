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
        }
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

        panel = UiTheme.Rect(canvasObj, "VictoryPanel", new Vector2(0.27f, 0.2f), new Vector2(0.73f, 0.82f)).gameObject;
        glowImage = UiTheme.Light(panel, "GlowBG", new Vector2(-0.2f, -0.3f), new Vector2(1.2f, 1.3f), Color.clear);
        bgImage = UiTheme.Panel(panel, "PanelBG", Vector2.zero, Vector2.one);

        titleText = UiTheme.Text(panel, "TitleText", new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.93f), Vector2.zero, Vector2.zero,
            60f, UiTheme.GoldText, "ZAFER", TextAlignmentOptions.Center, true);
        subtitleText = UiTheme.Text(panel, "SubtitleText", new Vector2(0.05f, 0.6f), new Vector2(0.95f, 0.72f), Vector2.zero,
            Vector2.zero, 24f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        subtitleText.fontStyle = FontStyles.Italic;
        UiTheme.Divider(panel, "Divider", new Vector2(0.1f, 0.565f), new Vector2(0.9f, 0.595f));
        statsText = UiTheme.Text(panel, "StatsText", new Vector2(0.05f, 0.3f), new Vector2(0.95f, 0.57f), Vector2.zero, Vector2.zero,
            22f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        statsText.enableAutoSizing = true; // bot matches add up to two summary lines
        statsText.fontSizeMin = 14f;
        statsText.fontSizeMax = 22f;

        UiTheme.Button(panel, "RestartBtn", new Vector2(0.1f, 0.08f), new Vector2(0.48f, 0.25f), "Rövanş", UiTheme.Approve, () =>
        {
            panel.SetActive(false);
            RTSNetworkManager.Instance?.ReturnToLobby();
        }, 24f);
        UiTheme.Button(panel, "QuitBtn", new Vector2(0.52f, 0.08f), new Vector2(0.9f, 0.25f), "Çık", UiTheme.Reject, () =>
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }, 24f);
    }
}
