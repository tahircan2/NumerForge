using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;

/// <summary>
/// MatchScoreboardUI: Real-time in-game match scoreboard and telemetry table ("Oyun İçi Tablo").
/// Toggleable anytime via the [TAB] key or HUD button.
/// Displays:
/// - Player 1 vs Player 2 live comparative metrics (Age, Pop, Food, Wood, Gold, Essence, Army Size, Total Score).
/// - Weather conditions and army movement/range modifiers.
/// - Obelisk essence rate and arithmetic status.
/// Dynamic values derived directly from PlayerEconomy, WeatherManager, and authoritative gameState (Rule 21).
/// </summary>
public class MatchScoreboardUI : MonoBehaviour
{
    public static MatchScoreboardUI Instance { get; private set; }

    private GameObject tablePanel;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI[] p1Cells, p2Cells;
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

    private static readonly string[] Columns = { "OYUNCU", "ÇAĞ", "NÜFUS", "YİYECEK", "ODUN", "ALTIN", "ESANS", "ORDU", "PUAN" };
    private static readonly float[] ColEdges = { 0f, 0.24f, 0.34f, 0.45f, 0.56f, 0.66f, 0.76f, 0.86f, 0.93f, 1f };

    private void BuildScoreboardTable(GameObject canvasObj)
    {
        tablePanel = UiTheme.Panel(canvasObj, "MatchScoreboard_Table", new Vector2(0.20f, 0.22f), new Vector2(0.80f, 0.88f)).gameObject;

        titleText = UiTheme.Text(tablePanel, "TitleText", new Vector2(0f, 0.88f), new Vector2(0.68f, 0.98f), new Vector2(28f, 0f), Vector2.zero,
            24f, UiTheme.GoldText, "İKİ MASA — MAÇ TABLOSU", TextAlignmentOptions.MidlineLeft, true);
        matchTimeText = UiTheme.Text(tablePanel, "TimeText", new Vector2(0.68f, 0.88f), new Vector2(0.92f, 0.98f), Vector2.zero, Vector2.zero,
            18f, UiTheme.Ivory, "Süre: 00:00", TextAlignmentOptions.MidlineRight);
        UiTheme.Button(tablePanel, "CloseBtn", new Vector2(0.93f, 0.90f), new Vector2(0.98f, 0.97f), "X", UiTheme.Reject, ToggleScoreboard, 16f);

        var bar = UiTheme.Panel(tablePanel, "ColumnsBar", new Vector2(0.02f, 0.77f), new Vector2(0.98f, 0.86f), UiTheme.WoodDark, true, false);
        BuildCells(bar.gameObject, 15f, UiTheme.Gold, Columns);
        p1Cells = BuildRow("Player1_Row", 0.61f, 0.74f, new Color(0.08f, 0.16f, 0.28f, 0.95f), new Color(0.6f, 0.85f, 1f));
        p2Cells = BuildRow("Player2_Row", 0.46f, 0.59f, new Color(0.28f, 0.10f, 0.10f, 0.95f), new Color(1f, 0.65f, 0.65f));

        var card = UiTheme.Panel(tablePanel, "TelemetryCard", new Vector2(0.02f, 0.10f), new Vector2(0.98f, 0.42f), UiTheme.WoodDark, true, false);
        weatherDetailsText = UiTheme.Text(card.gameObject, "TelemetryDetails", Vector2.zero, Vector2.one, new Vector2(20f, 10f), new Vector2(-20f, -10f),
            16f, UiTheme.Ivory, "");
        weatherDetailsText.textWrappingMode = TextWrappingModes.Normal;

        UiTheme.Text(tablePanel, "FooterHint", new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.08f), Vector2.zero, Vector2.zero, 13f,
            UiTheme.Muted, "CSE-377 NumerForge • Kapatmak için [TAB]", TextAlignmentOptions.Center);
    }

    private TextMeshProUGUI[] BuildRow(string name, float y0, float y1, Color plate, Color text)
    {
        var row = UiTheme.Panel(tablePanel, name, new Vector2(0.02f, y0), new Vector2(0.98f, y1), plate, true, false);
        return BuildCells(row.gameObject, 17f, text, null);
    }

    private static TextMeshProUGUI[] BuildCells(GameObject row, float size, Color color, string[] labels)
    {
        var cells = new TextMeshProUGUI[Columns.Length];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = UiTheme.Text(row, "Cell" + i, new Vector2(ColEdges[i], 0f), new Vector2(ColEdges[i + 1], 1f),
                new Vector2(i == 0 ? 14f : 0f, 0f), Vector2.zero, size, color, labels != null ? labels[i] : "",
                i == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
        return cells;
    }

    private static void SetRow(TextMeshProUGUI[] cells, string label, string age, string[] values)
    {
        cells[0].text = label;
        cells[1].text = age;
        for (int i = 0; i < values.Length; i++) cells[i + 2].text = values[i];
    }

    private void RefreshTableData()
    {
        // 1. Elapsed Time
        float elapsed = RTSNetworkManager.MatchElapsed;
        int mins = Mathf.FloorToInt(elapsed / 60f);
        int secs = Mathf.FloorToInt(elapsed % 60f);
        if (matchTimeText != null) matchTimeText.text = $"Süre: {mins:00}:{secs:00}";

        int p1Military = 0, p2Military = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u is WorkerUnit) continue;
            if (u.teamId == "Player1") p1Military++;
            else if (u.teamId == "Player2") p2Military++;
        }

        // 3. Player 1 & Player 2 Economy metrics
        TeamEconomyData p1Eco = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy("Player1") : null;
        int p1Food = p1Eco != null ? p1Eco.food : 200;
        int p1Wood = p1Eco != null ? p1Eco.wood : 200;
        int p1Gold = p1Eco != null ? p1Eco.gold : 100;
        int p1Ess = p1Eco != null ? p1Eco.numberEssence : 0;
        string p1Age = p1Eco != null ? (p1Eco.currentAge == 1 ? "Çağ I" : (p1Eco.currentAge == 2 ? "Çağ II" : "Çağ III")) : "Çağ I";
        int p1Score = (p1Food + p1Wood + p1Gold + p1Ess * 2) / 2 + (p1Military * 150);

        TeamEconomyData p2Eco = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy("Player2") : null;
        int p2Food = p2Eco != null ? p2Eco.food : 200;
        int p2Wood = p2Eco != null ? p2Eco.wood : 200;
        int p2Gold = p2Eco != null ? p2Eco.gold : 100;
        int p2Ess = p2Eco != null ? p2Eco.numberEssence : 0;
        string p2Age = p2Eco != null ? (p2Eco.currentAge == 1 ? "Çağ I" : (p2Eco.currentAge == 2 ? "Çağ II" : "Çağ III")) : "Çağ I";
        int p2Score = (p2Food + p2Wood + p2Gold + p2Ess * 2) / 2 + (p2Military * 150);

        int p1Pop = p1Eco != null ? p1Eco.currentPopulation : 0;
        int p2Pop = p2Eco != null ? p2Eco.currentPopulation : 0;
        int p1MaxPop = p1Eco != null ? p1Eco.maxPopulation : 20;
        int p2MaxPop = p2Eco != null ? p2Eco.maxPopulation : 20;

        string localTeam = SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1";

        var hidden = new[] { "?/?", "?", "?", "?", "?", "?", "?" };
        SetRow(p1Cells, "Oyuncu 1 (Mavi)", p1Age, localTeam != "Player1" ? hidden :
            new[] { $"{p1Pop}/{p1MaxPop}", $"{p1Food}", $"{p1Wood}", $"{p1Gold}", $"{p1Ess}", $"{p1Military}", $"{p1Score}" });
        SetRow(p2Cells, "Oyuncu 2 (Kırmızı)", p2Age, localTeam != "Player2" ? hidden :
            new[] { $"{p2Pop}/{p2MaxPop}", $"{p2Food}", $"{p2Wood}", $"{p2Gold}", $"{p2Ess}", $"{p2Military}", $"{p2Score}" });

        // 4. Weather & Arithmetic Status
        if (weatherDetailsText != null)
        {
            string weatherStr = (WeatherManager.Instance != null) ? WeatherManager.Instance.GetWeatherDisplayBadge() : "Açık (1.0x)";
            weatherDetailsText.text = TelemetryExplanation(weatherStr);
        }
    }

    public static string TelemetryExplanation(string weather) => $"Hava: {weather}\n" +
        $"Merkez Dikilitaşı: işçi başına {GameData.Constants.obeliskEssenceIntervalSeconds:0.#} saniyede +{GameData.Constants.obeliskEssenceAmount} Esans\n" +
        $"Aritmetik: V:0={GameData.ValueMultiplier(0):0.##}x, V:2={GameData.ValueMultiplier(2):0.##}x, V:5={GameData.ValueMultiplier(5):0.##}x, V:10={GameData.ValueMultiplier(10):0.##}x\n" +
        "İpucu: [TAB] ile kapat.";

}
