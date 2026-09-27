using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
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
    private Text titleText;
    private Text p1RowText;
    private Text p2RowText;
    private Text weatherDetailsText;
    private Text matchTimeText;
    private float matchStartTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        matchStartTime = Time.time;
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

        if (tablePanel != null && tablePanel.activeSelf)
        {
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
            RefreshTableData();
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
        }
    }

    private void BuildScoreboardTable(GameObject canvasObj)
    {
        // Container Panel (Centered semi-translucent modal)
        tablePanel = new GameObject("MatchScoreboard_Table");
        tablePanel.transform.SetParent(canvasObj.transform, false);

        RectTransform rt = tablePanel.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.20f, 0.22f);
        rt.anchorMax = new Vector2(0.80f, 0.88f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image bg = tablePanel.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.07f, 0.05f, 0.96f); // Rich dark medieval oak

        // Golden Outer Filigree Border
        Outline outline = tablePanel.AddComponent<Outline>();
        outline.effectColor = new Color(0.85f, 0.72f, 0.35f, 0.95f);
        outline.effectDistance = new Vector2(2f, -2f);

        // Header Title Bar
        GameObject headerObj = new GameObject("TableHeader");
        headerObj.transform.SetParent(tablePanel.transform, false);
        RectTransform headerRT = headerObj.AddComponent<RectTransform>();
        headerRT.anchorMin = new Vector2(0f, 0.88f);
        headerRT.anchorMax = new Vector2(1f, 1f);
        headerRT.offsetMin = Vector2.zero;
        headerRT.offsetMax = Vector2.zero;

        Image headerBg = headerObj.AddComponent<Image>();
        headerBg.color = new Color(0.16f, 0.12f, 0.08f, 1f);

        titleText = CreateStyledText(headerObj, "TitleText", new Vector2(0.03f, 0f), new Vector2(0.70f, 1f), 17, new Color(1f, 0.9f, 0.5f), "🏛️ IKI MASA — MATCH TELEMETRY & ECONOMY", TextAnchor.MiddleLeft);
        matchTimeText = CreateStyledText(headerObj, "TimeText", new Vector2(0.72f, 0f), new Vector2(0.92f, 1f), 14, new Color(0.85f, 0.95f, 1f), "Time: 00:00", TextAnchor.MiddleRight);

        // Close Button [X]
        GameObject closeBtnObj = new GameObject("CloseBtn");
        closeBtnObj.transform.SetParent(headerObj.transform, false);
        RectTransform cRT = closeBtnObj.AddComponent<RectTransform>();
        cRT.anchorMin = new Vector2(0.94f, 0.15f);
        cRT.anchorMax = new Vector2(0.985f, 0.85f);
        cRT.offsetMin = Vector2.zero;
        cRT.offsetMax = Vector2.zero;

        Image closeImg = closeBtnObj.AddComponent<Image>();
        closeImg.color = new Color(0.75f, 0.2f, 0.2f, 1f);

        Button closeBtn = closeBtnObj.AddComponent<Button>();
        closeBtn.targetGraphic = closeImg;
        closeBtn.onClick.AddListener(ToggleScoreboard);
        CreateStyledText(closeBtnObj, "CloseText", Vector2.zero, Vector2.one, 14, Color.white, "✕", TextAnchor.MiddleCenter);

        // Column Headers Bar
        GameObject colBar = new GameObject("ColumnsBar");
        colBar.transform.SetParent(tablePanel.transform, false);
        RectTransform cbRT = colBar.AddComponent<RectTransform>();
        cbRT.anchorMin = new Vector2(0.02f, 0.77f);
        cbRT.anchorMax = new Vector2(0.98f, 0.86f);
        cbRT.offsetMin = Vector2.zero;
        cbRT.offsetMax = Vector2.zero;

        Image cbBg = colBar.AddComponent<Image>();
        cbBg.color = new Color(0.22f, 0.18f, 0.12f, 0.9f);

        CreateStyledText(colBar, "ColHeaders", new Vector2(0.02f, 0f), new Vector2(0.98f, 1f), 13, new Color(1f, 0.85f, 0.35f),
            "PLAYER / TEAM          AGE       POP       FOOD     WOOD     GOLD    ESSENCE   ARMY   SCORE", TextAnchor.MiddleLeft);

        // Player 1 Row (Azure Blue Plate)
        GameObject p1Row = new GameObject("Player1_Row");
        p1Row.transform.SetParent(tablePanel.transform, false);
        RectTransform p1RT = p1Row.AddComponent<RectTransform>();
        p1RT.anchorMin = new Vector2(0.02f, 0.61f);
        p1RT.anchorMax = new Vector2(0.98f, 0.74f);
        p1RT.offsetMin = Vector2.zero;
        p1RT.offsetMax = Vector2.zero;

        Image p1Bg = p1Row.AddComponent<Image>();
        p1Bg.color = new Color(0.08f, 0.16f, 0.28f, 0.9f); // Dark Azure
        p1RowText = CreateStyledText(p1Row, "P1_Text", new Vector2(0.02f, 0f), new Vector2(0.98f, 1f), 14, new Color(0.6f, 0.85f, 1f), "Player 1 — Loading...", TextAnchor.MiddleLeft);

        // Player 2 Row (Crimson Red Plate)
        GameObject p2Row = new GameObject("Player2_Row");
        p2Row.transform.SetParent(tablePanel.transform, false);
        RectTransform p2RT = p2Row.AddComponent<RectTransform>();
        p2RT.anchorMin = new Vector2(0.02f, 0.46f);
        p2RT.anchorMax = new Vector2(0.98f, 0.59f);
        p2RT.offsetMin = Vector2.zero;
        p2RT.offsetMax = Vector2.zero;

        Image p2Bg = p2Row.AddComponent<Image>();
        p2Bg.color = new Color(0.28f, 0.10f, 0.10f, 0.9f); // Dark Crimson
        p2RowText = CreateStyledText(p2Row, "P2_Text", new Vector2(0.02f, 0f), new Vector2(0.98f, 1f), 14, new Color(1f, 0.65f, 0.65f), "Player 2 — Loading...", TextAnchor.MiddleLeft);

        // Divider Line
        GameObject divLine = new GameObject("DividerLine");
        divLine.transform.SetParent(tablePanel.transform, false);
        RectTransform dlRT = divLine.AddComponent<RectTransform>();
        dlRT.anchorMin = new Vector2(0.02f, 0.42f);
        dlRT.anchorMax = new Vector2(0.98f, 0.43f);
        dlRT.offsetMin = Vector2.zero;
        dlRT.offsetMax = Vector2.zero;
        Image dlImg = divLine.AddComponent<Image>();
        dlImg.color = new Color(0.85f, 0.72f, 0.35f, 0.5f);

        // Lower Card: Atmospheric Weather & Arithmetic Relic Telemetry
        GameObject telemetryCard = new GameObject("TelemetryCard");
        telemetryCard.transform.SetParent(tablePanel.transform, false);
        RectTransform tcRT = telemetryCard.AddComponent<RectTransform>();
        tcRT.anchorMin = new Vector2(0.02f, 0.10f);
        tcRT.anchorMax = new Vector2(0.98f, 0.39f);
        tcRT.offsetMin = Vector2.zero;
        tcRT.offsetMax = Vector2.zero;

        Image tcBg = telemetryCard.AddComponent<Image>();
        tcBg.color = new Color(0.12f, 0.14f, 0.18f, 0.85f);

        weatherDetailsText = CreateStyledText(telemetryCard, "TelemetryDetails", new Vector2(0.03f, 0.08f), new Vector2(0.97f, 0.92f), 13, new Color(0.9f, 0.92f, 0.85f),
            "🌦️ Weather: Clear (1.0x) | ⚛️ Center Obelisk: Active (+10 Essence)\n⚔️ Military Arithmetic: Standard Multipliers Active\nℹ️ Tip: Press [TAB] to toggle this scoreboard anytime.", TextAnchor.MiddleLeft);

        // Bottom Footer Hint
        CreateStyledText(tablePanel, "FooterHint", new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.08f), 12, new Color(0.7f, 0.7f, 0.65f),
            "CSE-377 Iki Masa RTS • Authoritative Photon State • Press [TAB] to Close", TextAnchor.MiddleCenter);
    }

    private void RefreshTableData()
    {
        // 1. Elapsed Time
        float elapsed = Time.time - matchStartTime;
        int mins = Mathf.FloorToInt(elapsed / 60f);
        int secs = Mathf.FloorToInt(elapsed % 60f);
        if (matchTimeText != null) matchTimeText.text = $"Time: {mins:00}:{secs:00}";

        // 2. Count alive units dynamically (Rule 21)
        Unit[] allUnits = FindObjectsByType<Unit>();
        int p1Military = 0, p2Military = 0;
        int p1Pop = 0, p2Pop = 0;

        foreach (var u in allUnits)
        {
            if (u == null || u.IsDead) continue;
            int popCost = (u.unitType == UnitType.Cavalry || u.unitType == UnitType.NumericAdept) ? 2 : (u.unitType == UnitType.Siege ? 3 : 1);
            if (u.teamId == "Player1")
            {
                p1Pop += popCost;
                if (!(u is WorkerUnit)) p1Military++;
            }
            else if (u.teamId == "Player2")
            {
                p2Pop += popCost;
                if (!(u is WorkerUnit)) p2Military++;
            }
        }

        // 3. Player 1 & Player 2 Economy metrics
        TeamEconomyData p1Eco = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy("Player1") : null;
        int p1Food = p1Eco != null ? p1Eco.food : 200;
        int p1Wood = p1Eco != null ? p1Eco.wood : 200;
        int p1Gold = p1Eco != null ? p1Eco.gold : 100;
        int p1Ess = p1Eco != null ? p1Eco.numberEssence : 0;
        string p1Age = p1Eco != null ? (p1Eco.currentAge == 1 ? "Age I" : (p1Eco.currentAge == 2 ? "Age II" : "Age III")) : "Age I";
        int p1Score = (p1Food + p1Wood + p1Gold + p1Ess * 2) / 2 + (p1Military * 150);

        TeamEconomyData p2Eco = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy("Player2") : null;
        int p2Food = p2Eco != null ? p2Eco.food : 200;
        int p2Wood = p2Eco != null ? p2Eco.wood : 200;
        int p2Gold = p2Eco != null ? p2Eco.gold : 100;
        int p2Ess = p2Eco != null ? p2Eco.numberEssence : 0;
        string p2Age = p2Eco != null ? (p2Eco.currentAge == 1 ? "Age I" : (p2Eco.currentAge == 2 ? "Age II" : "Age III")) : "Age I";
        int p2Score = (p2Food + p2Wood + p2Gold + p2Ess * 2) / 2 + (p2Military * 150);

        int p1MaxPop = p1Eco != null ? p1Eco.maxPopulation : 20;
        int p2MaxPop = p2Eco != null ? p2Eco.maxPopulation : 20;

        string localTeam = SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1";

        if (p1RowText != null)
        {
            p1RowText.text = localTeam != "Player1" ? HiddenRow("👑 Player 1 (Blue)     ", p1Age) : string.Format("👑 Player 1 (Blue)     {0,-8} {1,2}/{2,-2}   {3,4}     {4,4}     {5,4}     {6,4}        {7,2}      {8,5}",
                p1Age, p1Pop, p1MaxPop, p1Food, p1Wood, p1Gold, p1Ess, p1Military, p1Score);
        }

        if (p2RowText != null)
        {
            p2RowText.text = localTeam != "Player2" ? HiddenRow("⚔️ Player 2 (Red)      ", p2Age) : string.Format("⚔️ Player 2 (Red)      {0,-8} {1,2}/{2,-2}   {3,4}     {4,4}     {5,4}     {6,4}        {7,2}      {8,5}",
                p2Age, p2Pop, p2MaxPop, p2Food, p2Wood, p2Gold, p2Ess, p2Military, p2Score);
        }

        // 4. Weather & Arithmetic Status
        if (weatherDetailsText != null)
        {
            string weatherStr = (WeatherManager.Instance != null) ? WeatherManager.Instance.GetWeatherDisplayBadge() : "Weather: Clear (1.0x)";
            weatherDetailsText.text = $"🌦️ Weather: {weatherStr}\n" +
                $"⚛️ Center Obelisk: Active (Worker Harvest: +10 Essence | Farming & Wood: Normal)\n" +
                $"📐 Arithmetic Multiplier: Unit values scale combat damage (V:0=0.5x, V:2=1.0x, V:5=2.0x, V:10=3.0x)\n" +
                $"💡 Tip: Press [TAB] or click [✕] to close.";
        }
    }

    // Enemy economy, population and army are fog-hidden; age stays public.
    private static string HiddenRow(string label, string age) =>
        string.Format("{0}{1,-8}  ?/?       ?        ?        ?        ?         ?          ?", label, age);

    private Text CreateStyledText(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, int fontSize, Color color, string defaultText, TextAnchor alignment)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Text txt = obj.AddComponent<Text>();
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", fontSize);
        txt.fontSize = fontSize;
        txt.fontStyle = FontStyle.Bold;
        txt.color = color;
        txt.text = defaultText;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;

        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        return txt;
    }
}
