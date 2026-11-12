using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// MatchScoreboardUI: Real-time in-game match scoreboard and telemetry table ("Oyun İçi Tablo").
/// Toggleable anytime via the [TAB] key or HUD button.
/// Displays:
/// - One card per player (age, population and resources as bars, army, score); the opponent's card stays "?".
/// - Weather conditions and army movement/range modifiers.
/// - Obelisk essence rate and arithmetic status.
/// Dynamic values derived directly from PlayerEconomy, WeatherManager, and authoritative gameState (Rule 21).
/// </summary>
public class MatchScoreboardUI : MonoBehaviour
{
    public static MatchScoreboardUI Instance { get; private set; }

    private GameObject tablePanel;
    private Card p1Card, p2Card;
    private TextMeshProUGUI weatherDetailsText;
    private TextMeshProUGUI matchTimeText;
    private float nextRefresh;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public void Initialize(GameObject canvasObj)
    {
        BuildScoreboardTable(canvasObj);
        if (tablePanel != null) tablePanel.SetActive(false);
    }

    private void Update()
    {
        // Toggle scoreboard table with TAB key
        if (Keyboard.current != null && !SelectionManager.IsTypingInField && Keyboard.current.tabKey.wasPressedThisFrame)
        {
            ToggleScoreboard();
        }

        if (tablePanel != null && tablePanel.activeSelf && Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.25f;
            RefreshTableData();
        }
    }

    public void ToggleScoreboard()
    {
        if (tablePanel == null) return;
        bool newState = !tablePanel.activeSelf;
        tablePanel.SetActive(newState);
        if (newState)
        {
            tablePanel.transform.SetAsLastSibling();
            RefreshTableData();
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
        }
    }

    private static readonly string[] Rows = { "score.population", "score.food", "score.wood", "score.gold", "score.essence" };

    private sealed class Card
    {
        public TextMeshProUGUI name, age, footer;
        public TextMeshProUGUI[] values = new TextMeshProUGUI[Rows.Length];
        public Slider[] bars = new Slider[Rows.Length];
    }

    private void BuildScoreboardTable(GameObject canvasObj)
    {
        tablePanel = UiTheme.Panel(canvasObj, "MatchScoreboard_Table", new Vector2(0.20f, 0.27f), new Vector2(0.80f, 0.875f)).gameObject;

        UiTheme.Text(tablePanel, "TitleText", new Vector2(0f, 0.88f), new Vector2(0.68f, 0.98f), new Vector2(28f, 0f), Vector2.zero,
            24f, UiTheme.GoldText, UiText.Format("score.title"), TextAlignmentOptions.MidlineLeft, true);
        matchTimeText = UiTheme.Text(tablePanel, "TimeText", new Vector2(0.68f, 0.88f), new Vector2(0.92f, 0.98f), Vector2.zero, Vector2.zero,
            18f, UiTheme.Ivory, "", TextAlignmentOptions.MidlineRight);
        UiTheme.Button(tablePanel, "CloseBtn", new Vector2(0.93f, 0.90f), new Vector2(0.98f, 0.97f), "X", UiTheme.Reject, ToggleScoreboard, 16f);

        p1Card = BuildCard("Player1_Card", 0.02f, 0.49f, new Color(0.08f, 0.16f, 0.28f, 0.95f), new Color(0.6f, 0.85f, 1f), UiTheme.ArcaneGlow);
        p2Card = BuildCard("Player2_Card", 0.51f, 0.98f, new Color(0.28f, 0.10f, 0.10f, 0.95f), new Color(1f, 0.65f, 0.65f), new Color(0.92f, 0.38f, 0.34f));

        var info = UiTheme.Panel(tablePanel, "TelemetryCard", new Vector2(0.02f, 0.03f), new Vector2(0.98f, 0.22f), UiTheme.WoodDark, true, false);
        weatherDetailsText = UiTheme.Text(info.gameObject, "TelemetryDetails", Vector2.zero, Vector2.one, new Vector2(20f, 6f), new Vector2(-64f, -6f),
            16f, UiTheme.Ivory, "");
        weatherDetailsText.textWrappingMode = TextWrappingModes.Normal;
        var help = UiTheme.Button(info.gameObject, "MightHelp", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), "i", UiTheme.ButtonWood, null, 16f);
        UiTheme.At((RectTransform)help.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(36f, 36f));
        var trigger = help.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => HudOverlay.ShowTip(MightTip()));
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => HudOverlay.HideTip());
        trigger.triggers.Add(enter); trigger.triggers.Add(exit);
    }

    private Card BuildCard(string name, float x0, float x1, Color plate, Color text, Color barFill)
    {
        var go = UiTheme.Panel(tablePanel, name, new Vector2(x0, 0.25f), new Vector2(x1, 0.86f), plate, true, false).gameObject;
        var c = new Card
        {
            name = UiTheme.Text(go, "Name", new Vector2(0f, 0.85f), new Vector2(0.65f, 0.98f), new Vector2(16f, 0f), Vector2.zero, 20f, text, "", TextAlignmentOptions.MidlineLeft, true),
            age = UiTheme.Text(go, "Age", new Vector2(0.65f, 0.85f), new Vector2(1f, 0.98f), Vector2.zero, new Vector2(-16f, 0f), 17f, UiTheme.GoldText, "", TextAlignmentOptions.MidlineRight),
            footer = UiTheme.Text(go, "Footer", new Vector2(0f, 0.03f), new Vector2(1f, 0.16f), new Vector2(16f, 0f), new Vector2(-16f, 0f), 17f, UiTheme.Ivory, "", TextAlignmentOptions.Center),
        };
        const float top = 0.82f, step = 0.13f;
        for (int i = 0; i < Rows.Length; i++)
        {
            float y1 = top - i * step, y0 = y1 - step + 0.025f;
            UiTheme.Text(go, "Label" + i, new Vector2(0f, y0), new Vector2(0.30f, y1), new Vector2(16f, 0f), Vector2.zero, 15f, UiTheme.Muted, UiText.Format(Rows[i]), TextAlignmentOptions.MidlineLeft);
            c.bars[i] = UiTheme.Bar(go, "Bar" + i, new Vector2(0.31f, y0 + 0.025f), new Vector2(0.76f, y1 - 0.025f), barFill, out _);
            c.values[i] = UiTheme.Text(go, "Value" + i, new Vector2(0.77f, y0), new Vector2(1f, y1), Vector2.zero, new Vector2(-16f, 0f), 16f, text, "", TextAlignmentOptions.MidlineRight);
        }
        return c;
    }

    private static string AgeName(TeamEconomyData eco) =>
        UiText.Format(eco == null || eco.currentAge <= 1 ? "score.age.i" : eco.currentAge == 2 ? "score.age.ii" : "score.age.iii");

    private static void Fill(Card c, string team, string localTeam, TeamEconomyData eco, int military)
    {
        bool own = team == localTeam;
        string side = UiText.Format(team == "Player1" ? "score.blue" : "score.red");
        string who = own ? "score.you" : "score.foe";
        c.name.text = UiText.Format(who, side);
        c.age.text = AgeName(eco);
        if (!own || eco == null)
        {
            for (int i = 0; i < Rows.Length; i++) { c.values[i].text = "?"; c.bars[i].value = 0f; }
            c.footer.text = UiText.Format("score.summary", "?", "?");
            return;
        }
        int[] res = { eco.food, eco.wood, eco.gold, eco.numberEssence };
        float peak = Mathf.Max(1, Mathf.Max(res));
        c.values[0].text = $"{eco.currentPopulation}/{eco.maxPopulation}";
        c.bars[0].value = eco.maxPopulation > 0 ? (float)eco.currentPopulation / eco.maxPopulation : 0f;
        for (int i = 0; i < res.Length; i++) { c.values[i + 1].text = res[i].ToString(); c.bars[i + 1].value = res[i] / peak; }
        int score = (eco.food + eco.wood + eco.gold + eco.numberEssence * 2) / 2 + military * 150;
        c.footer.text = UiText.Format("score.summary", military, score);
    }

    private void RefreshTableData()
    {
        float elapsed = RTSNetworkManager.MatchElapsed;
        if (matchTimeText != null) matchTimeText.text = UiText.Format("match.time", Mathf.FloorToInt(elapsed / 60f), Mathf.FloorToInt(elapsed % 60f));

        int p1Military = 0, p2Military = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u is WorkerUnit) continue;
            if (u.teamId == "Player1") p1Military++;
            else if (u.teamId == "Player2") p2Military++;
        }

        var economy = PlayerEconomy.Instance;
        string localTeam = SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1";
        Fill(p1Card, "Player1", localTeam, economy != null ? economy.GetEconomy("Player1") : null, p1Military);
        Fill(p2Card, "Player2", localTeam, economy != null ? economy.GetEconomy("Player2") : null, p2Military);

        if (weatherDetailsText != null)
            weatherDetailsText.text = TelemetryExplanation(WeatherManager.Instance != null ? WeatherManager.Instance.GetWeatherDisplayBadge() : "-");
    }

    public static string TelemetryExplanation(string weather) => UiText.Format("score.telemetry",weather,
        GameData.Constants.obeliskEssenceIntervalSeconds,GameData.Constants.obeliskEssenceAmount);

    public static string MightTip() => UiText.Format("score.might.tip",
        GameData.ValueMultiplier(0),GameData.ValueMultiplier(2),GameData.ValueMultiplier(5),GameData.ValueMultiplier(10));

}
