using System;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using PrimeTween;

/// <summary>
/// LobbyNetworkUI: Professional RTS Match Lobby and Handshake Overlay.
/// Provides:
/// - Explicit Host (Player 1 - Blue) vs Client (Player 2 - Red) role selection.
/// - Photon Fusion room code: the host opens a room, the friend joins it by the same code.
/// - Mutual "Ready" handshake preventing premature game start or desynchronization.
/// - Synchronized 3-second match countdown.
/// </summary>
public class LobbyNetworkUI : MonoBehaviour
{
    public static LobbyNetworkUI Instance { get; private set; }

    // Set once the player left the main menu; a scene reload (back to lobby) then opens the lobby directly.
    private static bool menuDone;
    private static bool soloSetup;
    private GameObject roomCodeControls;
    private GameObject trainingChoices;
    private TextMeshProUGUI lobbyFooter;

    private GameObject lobbyPanel;
    private GameObject backdrop;
    private GameObject menuRoot;
    private float menuHeight = -1f;
    private Button backBtn;
    private Canvas hudCanvas;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI subtitleText;

    // Create/Join screen (room code entry + connection feedback)
    private GameObject connectRoot;
    private bool connectAsHost;
    private TextMeshProUGUI connectTitle;
    private TextMeshProUGUI connectHint;
    private TMP_InputField connectCodeInput;
    private Button connectGoBtn;
    private Button newCodeBtn;
    private TextMeshProUGUI connectGoLabel;
    private TextMeshProUGUI connectStatus;
    private TextMeshProUGUI connectPing;
    private float nextServerPing;
    private float serverPingMs = -1f;

    // Lobby: room code display and connection status
    private TextMeshProUGUI roomCodeText;
    private TextMeshProUGUI roomStatusText;
    private float nextLobbyRefresh;

    // Player slots
    private TextMeshProUGUI p1SlotText;
    private TextMeshProUGUI p1ReadyBadge;
    private TextMeshProUGUI p2SlotText;
    private TextMeshProUGUI p2ReadyBadge;

    // Ready action & Countdown & Fog
    private Button readyBtn;
    private TextMeshProUGUI readyBtnText;
    private Button botStartBtn;
    private Button hypoBtn, dailyBtn, proofsBtn;
    private GameObject hypoModal, proofsModal;
    private readonly System.Collections.Generic.List<Button> hypoCards = new System.Collections.Generic.List<Button>();
    private TextMeshProUGUI hypoHint, proofsList;
    private Button botDifficultyBtn;
    private TextMeshProUGUI botDifficultyBtnText;
    private Button soloStartBtn;
    private TextMeshProUGUI soloStartBtnText;
    private Button cheatsBtn;
    private TextMeshProUGUI cheatsBtnText;
    private Button fogToggleBtn;
    private TextMeshProUGUI fogToggleBtnText;
    private TextMeshProUGUI countdownText;
    private GameObject loadingScreen;

    // ── Dynamic Map Size & Preset Selection (Section 1, 108) ───────────────
    public static MapPresetId SelectedPresetId = MapPresetId.Small_1v1;
    public static uint SelectedSeed = 42;

    private GameObject mapPresetGroup;
    private Button mapSmallBtn;
    private Button mapMediumBtn;
    private Button mapLargeBtn;
    private TextMeshProUGUI mapSmallBtnText;
    private TextMeshProUGUI mapMediumBtnText;
    private TextMeshProUGUI mapLargeBtnText;
    private TextMeshProUGUI mapSizeInfoText;
    private TMP_InputField seedInputField;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        // Guarantee a dedicated ScreenSpaceOverlay Canvas so the lobby is NEVER parented to a 3D World Canvas (e.g. Town Center health bar)
        GameObject canvasObj = new GameObject("LobbyCanvas_ScreenOverlay");
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999; // Topmost overlay in front of all 3D objects and HUD

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        UiTheme.ConfigureScaler(scaler);

        canvasObj.AddComponent<GraphicRaycaster>();

        BuildLobbyUI(canvasObj);

        // The HUD is built with the scene; keep it hidden behind the menu/lobby until the match starts.
        var hud = GameObject.Find("RTS_Canvas");
        hudCanvas = hud != null ? hud.GetComponent<Canvas>() : null;
        if (hudCanvas != null) hudCanvas.enabled = false;

        if (menuDone || StartsWithRole()) ShowMenu(false);

        if (RTSNetworkManager.Instance != null)
        {
            RTSNetworkManager.Instance.OnLobbyStateChanged += RefreshUI;
            RTSNetworkManager.Instance.OnMatchStarted += OnMatchStarted;
        }

        RefreshUI();
    }

    private void OnDestroy()
    {
        if (RTSNetworkManager.Instance != null)
        {
            RTSNetworkManager.Instance.OnLobbyStateChanged -= RefreshUI;
            RTSNetworkManager.Instance.OnMatchStarted -= OnMatchStarted;
        }
    }

    private void Update()
    {
        RefreshMainMenuLayout();
        if (profileLanguage != GameSettings.Language && menuRoot != null && menuRoot.activeSelf) RefreshMenuEntries();
        if (connectRoot != null && connectRoot.activeSelf && Time.unscaledTime >= nextServerPing)
        {
            nextServerPing = Time.unscaledTime + 5f;
            RefreshServerPing();
        }
        if (lobbyPanel != null && lobbyPanel.activeInHierarchy && Time.unscaledTime >= nextLobbyRefresh)
        {
            nextLobbyRefresh = Time.unscaledTime + 1f; // pings move without any lobby event
            RefreshUI();
            if (aiStatusText != null)
            {
                var profile=GameData.GetBotDifficulty(RTSNetworkManager.Instance.botDifficulty);
                aiStatusText.text = soloSetup && profile!=null && !profile.llmStrategist ? UiText.Translate("Local bot • no API key required")
                    : AiServiceHost.Instance!=null ? AiServiceHost.Instance.StatusText : UiText.Translate("AI: kapalı");
            }
        }
        if (lobbyPanel == null || !lobbyPanel.activeInHierarchy) return;
        if (menuRoot != null && menuRoot.activeSelf) return;

        // Space / Return: Quick start game in singleplayer or when host is ready
        if ((Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) && !SelectionManager.IsTypingInField)
        {
            if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority
                && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
            {
                if(soloSetup) OnBotStartClicked(); else OnToggleReady();
            }
        }

        // The host generates the map when the countdown ends and the frame stalls; this covers it.
        if (loadingScreen != null && RTSNetworkManager.Instance != null && !curtainOpening)
            SetLoading(soloLoading || RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.StartingCountdown
                                    && RTSNetworkManager.Instance.countdownTimer <= 1f);

        // Continuously refresh countdown timer during countdown state
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.StartingCountdown)
        {
            if (countdownText != null)
            {
                countdownText.gameObject.SetActive(true);
                int sec = Mathf.CeilToInt(RTSNetworkManager.Instance.countdownTimer);
                countdownText.text = UiText.Format("network.countdown",sec);
            }
        }
        else if (countdownText != null && countdownText.gameObject.activeSelf)
        {
            countdownText.gameObject.SetActive(false);
        }
    }

    public void BuildLobbyUI(GameObject canvasObj)
    {
        if (lobbyPanel != null) return;

        // 1. Fullscreen Backdrop (Dim background)
        backdrop = new GameObject("Lobby_Backdrop");
        backdrop.transform.SetParent(canvasObj.transform, false);
        RectTransform bRt = backdrop.AddComponent<RectTransform>();
        bRt.anchorMin = Vector2.zero;
        bRt.anchorMax = Vector2.one;
        bRt.offsetMin = Vector2.zero;
        bRt.offsetMax = Vector2.zero;
        Image bImg = backdrop.AddComponent<Image>();
        bImg.color = new Color(0.02f, 0.03f, 0.05f, 1f);
        BuildAtmosphere(backdrop);

        // 2. Lobby card: header, room row, two columns (map | players), actions
        lobbyPanel = CardAt(backdrop, "Lobby_CenterPanel", new Vector2(0, -20), new Vector2(1120, 740), UiTheme.Wood, false);
        lobbyPanel.AddComponent<UiEntrance>().from = new Vector2(0f, -30f);

        titleText = CreateText(lobbyPanel, "Title", new Vector2(0, 310), new Vector2(1000, 44), 24, FontStyle.Bold, UiTheme.GoldText, "NUMERFORGE — LOBİ", TextAnchor.MiddleCenter);
        UiTheme.Spaced(titleText, 5f);
        subtitleText = CreateText(lobbyPanel, "Subtitle", new Vector2(0, 274), new Vector2(1000, 26), 14, FontStyle.Normal, UiTheme.Muted, "Photon Fusion · oda kodu ile bağlantı", TextAnchor.MiddleCenter);
        var rule = UiTheme.Divider(lobbyPanel, "Rule", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        UiTheme.At(rule.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 248), new Vector2(620, 22));

        // 3. Room code (copyable) and connection status
        roomCodeControls=UiTheme.Rect(lobbyPanel,"RoomCodeControls",Vector2.zero,Vector2.one).gameObject;
        var roomLabel = CreateText(roomCodeControls, "RoomLabel", new Vector2(-290, 206), new Vector2(190, 36), 15, FontStyle.Bold, UiTheme.Muted, "ODA KODU", TextAnchor.MiddleRight);
        UiTheme.Spaced(roomLabel, 8f);
        roomCodeText = CreateText(roomCodeControls, "RoomCode", new Vector2(-10, 206), new Vector2(330, 40), 22, FontStyle.Bold, UiTheme.GoldText, "", TextAnchor.MiddleLeft);
        UiTheme.PreserveContent(roomCodeText);
        var copyBtn = CreateButton(roomCodeControls, "CopyCodeBtn", new Vector2(250, 206), new Vector2(190, 42), UiTheme.ButtonWood, CopyRoomCode);
        copyBtn.GetComponentInChildren<TextMeshProUGUI>().text = "Kopyala";
        roomStatusText = CreateText(lobbyPanel, "RoomStatus", new Vector2(0, 166), new Vector2(1000, 30), 14, FontStyle.Italic, UiTheme.Gold, "", TextAnchor.MiddleCenter);
        roomStatusText.textWrappingMode = TextWrappingModes.Normal;
        trainingChoices=UiTheme.Rect(lobbyPanel,"TrainingChoices",Vector2.zero,Vector2.one).gameObject;
        foreach(var lesson in new[]{TrainingFlow.Lesson.Economy,TrainingFlow.Lesson.Operations,TrainingFlow.Lesson.Proof})
        {
            var chosen=lesson;
            var button=CreateButton(trainingChoices,"Training_"+lesson,new Vector2(((int)lesson-2)*280,206),new Vector2(260,42),UiTheme.ButtonWood,()=>TrainingFlow.Launch(chosen));
            button.GetComponentInChildren<TextMeshProUGUI>().text=UiText.Format("training.entry",(int)lesson,UiText.Format("training.name."+lesson));
            button.GetComponentInChildren<TextMeshProUGUI>().fontSize=14;
        }

        // 4. Map column
        mapPresetGroup = CardAt(lobbyPanel, "MapPresetCard", new Vector2(-275, 12), new Vector2(520, 270), UiTheme.WoodDark, true);
        var mapTitle = CreateText(mapPresetGroup, "MapCardTitle", new Vector2(0, 110), new Vector2(480, 30), 13, FontStyle.Bold, UiTheme.ArcaneGlow, "HARİTA", TextAnchor.MiddleCenter);
        UiTheme.Spaced(mapTitle, 10f);

        mapSmallBtn = CreateButton(mapPresetGroup, "PresetSmallBtn", new Vector2(-165, 62), new Vector2(150, 48), new Color(0.2f, 0.24f, 0.34f), () => OnSelectPreset(MapPresetId.Small_1v1));
        mapSmallBtnText = mapSmallBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapMediumBtn = CreateButton(mapPresetGroup, "PresetMedBtn", new Vector2(0, 62), new Vector2(150, 48), new Color(0.2f, 0.24f, 0.34f), () => OnSelectPreset(MapPresetId.Medium_2v2));
        mapMediumBtnText = mapMediumBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapLargeBtn = CreateButton(mapPresetGroup, "PresetLargeBtn", new Vector2(165, 62), new Vector2(150, 48), new Color(0.2f, 0.24f, 0.34f), () => OnSelectPreset(MapPresetId.Large_4v4));
        mapLargeBtnText = mapLargeBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapSmallBtnText.text = "KÜÇÜK 112×112";
        mapMediumBtnText.text = "ORTA 176×176";
        mapLargeBtnText.text = "BÜYÜK 256×256";

        mapSizeInfoText = CreateText(mapPresetGroup, "MapInfoText", new Vector2(0, -22), new Vector2(480, 62), 13, FontStyle.Normal, UiTheme.Ivory, "", TextAnchor.MiddleCenter);
        mapSizeInfoText.textWrappingMode = TextWrappingModes.Normal;
        mapSizeInfoText.enableAutoSizing = false;
        mapSizeInfoText.overflowMode = TextOverflowModes.Overflow;

        CreateText(mapPresetGroup, "SeedLabel", new Vector2(-225, -98), new Vector2(70, 36), 13, FontStyle.Bold, UiTheme.Muted, "SEED", TextAnchor.MiddleRight);
        seedInputField = CreateInputField(mapPresetGroup, "SeedInput", new Vector2(-140, -98), new Vector2(100, 40), SelectedSeed.ToString());
        seedInputField.onValueChanged.AddListener(OnSeedChanged);
        hypoBtn = CreateButton(mapPresetGroup, "HypothesesBtn", new Vector2(70, -98), new Vector2(210, 40), UiTheme.Arcane, OpenHypotheses);

        // 5. Players column
        GameObject slotsCard = CardAt(lobbyPanel, "SlotsCard", new Vector2(275, 12), new Vector2(520, 270), UiTheme.WoodDark, true);
        var slotsTitle = CreateText(slotsCard, "SlotsTitle", new Vector2(0, 110), new Vector2(480, 30), 13, FontStyle.Bold, UiTheme.ArcaneGlow, "OYUNCULAR", TextAnchor.MiddleCenter);
        UiTheme.Spaced(slotsTitle, 10f);
        var slotRule = UiTheme.Divider(slotsCard, "SlotRule", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        UiTheme.At(slotRule.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(460, 20));

        TeamBar(slotsCard, "P1Bar", new Vector2(-228, 52), new Color(0.35f, 0.65f, 1f));
        TeamBar(slotsCard, "P2Bar", new Vector2(-228, -52), new Color(1f, 0.38f, 0.38f));
        p1SlotText = CreateText(slotsCard, "P1Slot", new Vector2(-53, 52), new Vector2(310, 40), 15, FontStyle.Bold, new Color(0.45f, 0.72f, 1f), "Player 1 (Mavi - Host): BAĞLI", TextAnchor.MiddleLeft);
        p1ReadyBadge = CreateText(slotsCard, "P1Badge", new Vector2(190, 52), new Vector2(130, 40), 14, FontStyle.Bold, Color.yellow, "BEKLİYOR", TextAnchor.MiddleCenter);
        p2SlotText = CreateText(slotsCard, "P2Slot", new Vector2(-53, -52), new Vector2(310, 40), 15, FontStyle.Bold, new Color(1f, 0.5f, 0.5f), "Player 2 (Kırmızı - Client): BEKLENİYOR...", TextAnchor.MiddleLeft);
        p2ReadyBadge = CreateText(slotsCard, "P2Badge", new Vector2(190, -52), new Vector2(130, 40), 14, FontStyle.Bold, Color.gray, "BAĞLANMADI", TextAnchor.MiddleCenter);

        // 6. Actions: ready is the one big button; solo/bot/cheats/fog are secondary
        readyBtn = CreateButton(lobbyPanel, "ReadyBtn", new Vector2(0, -172), new Vector2(560, 72), UiTheme.ButtonBronze, () => OnToggleReady());
        readyBtnText = readyBtn.GetComponentInChildren<TextMeshProUGUI>();
        readyBtnText.fontSize = 28f; readyBtnText.fontSizeMax = 28f; readyBtnText.fontSizeMin = 24f;
        UiTheme.Spaced(readyBtnText, 8f);
        readyBtnText.text = "HAZIR OL";

        soloStartBtn = CreateButton(lobbyPanel, "SoloStartBtn", new Vector2(-285, -262), new Vector2(260, 48), UiTheme.ButtonWood, () => OnSoloStartClicked());
        soloStartBtnText = soloStartBtn.GetComponentInChildren<TextMeshProUGUI>();
        soloStartBtnText.text = "Tek Başına Başlat (Solo Test)";

        botStartBtn = CreateButton(lobbyPanel, "BotStartBtn", new Vector2(-65, -262), new Vector2(160, 48), UiTheme.Arcane, () => OnBotStartClicked());
        botStartBtn.GetComponentInChildren<TextMeshProUGUI>().text = "Bota Karşı";

        botDifficultyBtn = CreateButton(lobbyPanel, "BotDifficultyBtn", new Vector2(100, -262), new Vector2(150, 48), UiTheme.ButtonWood, () => OnCycleBotDifficulty());
        botDifficultyBtnText = botDifficultyBtn.GetComponentInChildren<TextMeshProUGUI>();

        cheatsBtn = CreateButton(lobbyPanel, "CheatsBtn", new Vector2(285, -262), new Vector2(200, 48), UiTheme.ButtonWood, () => OnToggleCheats());
        cheatsBtnText = cheatsBtn.GetComponentInChildren<TextMeshProUGUI>();

        if (Debug.isDebugBuild)
        {
            fogToggleBtn = CreateButton(lobbyPanel, "FogToggleBtn", new Vector2(-250, -312), new Vector2(330, 34), UiTheme.ButtonWood, () => OnToggleFog());
            fogToggleBtnText = fogToggleBtn.GetComponentInChildren<TextMeshProUGUI>();
            fogToggleBtnText.text = "Savaş Sisi: NORMAL";
        }

        countdownText = CreateText(lobbyPanel, "CountdownText", new Vector2(250, -312), new Vector2(380, 40), 20, FontStyle.Bold, new Color(1f, 0.4f, 0.25f), "OYUN BAŞLIYOR: 3...", TextAnchor.MiddleCenter);
        countdownText.gameObject.SetActive(false);

        aiStatusText = CreateText(lobbyPanel, "AiStatus", new Vector2(-300, -312), new Vector2(460, 30), 14, FontStyle.Normal, UiTheme.Muted, "", TextAnchor.MiddleLeft);
        lobbyFooter=CreateText(lobbyPanel, "FooterHint", new Vector2(0, -352), new Vector2(900, 22), 12, FontStyle.Normal, UiTheme.Muted * 0.8f, "İki oyuncu da hazır verdiğinde oyun başlar.", TextAnchor.MiddleCenter);

        dailyBtn = CreateButton(lobbyPanel, "DailyBtn", new Vector2(430, 310), new Vector2(220, 40), UiTheme.ButtonBronze, StartDaily);
        proofsBtn = CreateButton(lobbyPanel, "ProofsBtn", new Vector2(-430, 310), new Vector2(220, 40), UiTheme.ButtonWood, OpenProofs);
        BuildHypothesisModal(backdrop);
        BuildProofsModal(backdrop);

        BuildBranding(backdrop); // last: credits and loading cover the lobby card
        SyncScreens();
        if (CoverNextLoad)
        {
            CoverNextLoad = false;
            SetLoading(true);
            loadingStep.text = loadingName.text = "";
            OpenCurtain(loadingScreen, null);
        }
    }

    // V12: emblem above the lobby card, main menu, credits card, and the loading screen (last child, covers the lobby).
    private void BuildBranding(GameObject root)
    {
        var logo = UiTheme.Icon("Logo");
        var top = UiTheme.Rect(root, "Logo", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        topLogo = top.gameObject;
        top.pivot = new Vector2(0.5f, 1f);
        top.sizeDelta = new Vector2(120f, 120f);
        top.anchoredPosition = new Vector2(0f, -8f);
        var topImg = top.gameObject.AddComponent<Image>();
        topImg.sprite = logo;
        topImg.raycastTarget = false;

        backBtn = UiTheme.Button(root, "BackBtn", new Vector2(0f, 1f), new Vector2(0f, 1f), "‹ Ana Menü", UiTheme.ButtonWood,
            () => { if (RTSNetworkManager.Instance != null) RTSNetworkManager.Instance.LeaveSession(); ShowMenu(true); });
        Place(backBtn, new Vector2(0f, 1f), new Vector2(200f, 44f), new Vector2(24f, -24f));

        GameObject credits = null, settings = null;
        BuildMainMenu(root, logo, () => credits.SetActive(true), () => settings.SetActive(true));

        BuildConnectScreen(root, logo);

        credits = UiTheme.Panel(root, "Credits", new Vector2(0.25f, 0.1f), new Vector2(0.75f, 0.9f), UiTheme.WoodDark).gameObject;
        credits.SetActive(false);
        var body = Resources.Load<TextAsset>("UI/Credits");
        var text = UiTheme.Text(credits, "Text", Vector2.zero, Vector2.one, new Vector2(30f, 72f), new Vector2(-30f, -30f),
            15f, UiTheme.Ivory, body != null ? body.text : "", TextAlignmentOptions.TopLeft);
        text.enableAutoSizing = true;
        text.fontSizeMin = 9f;
        text.fontSizeMax = 15f;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        var closeCredits = credits;
        Place(UiTheme.Button(credits, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "Kapat", UiTheme.ButtonWood,
            () => closeCredits.SetActive(false)), new Vector2(0.5f, 0f), new Vector2(160f, 38f), new Vector2(0f, 24f));

        settings = SettingsPanel.Build(root);

        loadingScreen = UiTheme.Rect(root, "Loading", Vector2.zero, Vector2.one).gameObject;
        loadingScreen.AddComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 1f);
        // A real match frame behind the cover, graded down so the emblem and text stay readable.
        var shot = UiTheme.Rect(loadingScreen, "Shot", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var shotImg = shot.gameObject.AddComponent<Image>();
        shotImg.sprite = Resources.Load<Sprite>("UI/NF_BgLoading");
        shotImg.raycastTarget = false;
        shotImg.color = shotImg.sprite != null ? new Color(0.78f, 0.82f, 0.9f) : Color.clear;
        var shotFit = shot.gameObject.AddComponent<AspectRatioFitter>();
        shotFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        shotFit.aspectRatio = 16f / 9f;
        var shotDrift = shot.gameObject.AddComponent<UiDrift>();
        shotDrift.parallaxPixels = 0f;
        UiTheme.Shade(loadingScreen, "ShotGrade", Vector2.zero, Vector2.one, "NF_Vignette", new Color(0.01f, 0.02f, 0.05f, 0.9f));
        var centre = UiTheme.Shade(loadingScreen, "ShotCentre", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "NF_Glow", new Color(0.01f, 0.02f, 0.05f, 0.85f));
        centre.rectTransform.sizeDelta = new Vector2(1500f, 1100f);
        UiTheme.Shade(loadingScreen, "ShotBottom", Vector2.zero, new Vector2(1f, 0.25f), "NF_GradV", new Color(0.01f, 0.02f, 0.04f, 0.9f));
        var ring = UiTheme.Light(loadingScreen, "Ring", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.45f, 0.72f, 1f, 0.28f), "NF_RuneRing");
        ring.rectTransform.sizeDelta = new Vector2(820f, 820f);
        ring.rectTransform.anchoredPosition = new Vector2(0f, 70f);
        ring.gameObject.AddComponent<UiSpin>().degreesPerSecond = 6f;
        var mark = UiTheme.Rect(loadingScreen, "Logo", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        mark.sizeDelta = new Vector2(300f, 300f);
        mark.anchoredPosition = new Vector2(0f, 70f);
        var markImg = mark.gameObject.AddComponent<Image>();
        markImg.sprite = logo;
        markImg.raycastTarget = false;
        loadingName = UiTheme.Text(loadingScreen, "MapName", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -150f), new Vector2(0f, -104f),
            30f, UiTheme.GoldText, "", TextAlignmentOptions.Center);
        UiTheme.Spaced(loadingName, 4f);
        loadingStep = UiTheme.Text(loadingScreen, "Label", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -196f), new Vector2(0f, -160f),
            20f, UiTheme.Muted, "Harita hazırlanıyor...", TextAlignmentOptions.Center, true);
        loadingTip = UiTheme.Text(loadingScreen, "Tip", new Vector2(0.2f, 0f), new Vector2(0.8f, 0f), new Vector2(0f, 56f), new Vector2(0f, 120f),
            18f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        loadingTip.textWrappingMode = TextWrappingModes.Normal;
        loadingScreen.AddComponent<CanvasGroup>();
        loadingScreen.SetActive(false);
    }

    private TextMeshProUGUI aiStatusText, loadingName, loadingStep, loadingTip;
    private bool curtainOpening;
    public const int LoadingTipCount = 6;
    // Set by RTSNetworkManager.ReloadLobbyScene: the reloaded lobby opens from the loading cover instead of cutting in.
    public static bool CoverNextLoad;

    // Fills the cover only when it appears, so the tip does not change under the player mid-load.
    private void SetLoading(bool on)
    {
        if (loadingScreen == null || loadingScreen.activeSelf == on) return;
        if (on)
        {
            var net = RTSNetworkManager.Instance;
            bool host = net != null && net.IsHostAuthority;
            string size = SelectedPresetId == MapPresetId.Medium_2v2 ? "ORTA 176×176" : SelectedPresetId == MapPresetId.Large_4v4 ? "BÜYÜK 256×256" : "KÜÇÜK 112×112";
            loadingName.text = !host ? "" : SelectedSeed != 0 ? UiText.Format("loading.map.seed", UiText.Translate(size), SelectedSeed) : UiText.Translate(size);
            loadingStep.text = UiText.Translate("Harita hazırlanıyor...");
            loadingTip.text = UiText.Format("loading.tip." + UnityEngine.Random.Range(0, LoadingTipCount));
        }
        loadingScreen.SetActive(on);
    }

    // One transition everywhere: the cover (or the whole lobby layer over a starting match) fades out, then deactivates.
    private void OpenCurtain(GameObject layer, Action done)
    {
        curtainOpening = true;
        var group = layer.GetComponent<CanvasGroup>();
        if (group == null) group = layer.AddComponent<CanvasGroup>();
        void Finish() { curtainOpening = false; layer.SetActive(false); group.alpha = 1f; done?.Invoke(); }
        Tween.StopAll(onTarget: group);
        if (GameSettings.ReducedMotion) { Finish(); return; }
        group.alpha = 1f;
        var settings = PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiSlow, Ease.InOutQuad);
        settings.startDelay = PrimeTweenDefaults.UiNormal; // let "Maç başlıyor" register before the world shows
        Tween.Custom(group, new TweenSettings<float>(1f, 0f, settings), (g, a) => g.alpha = a).OnComplete(Finish);
    }
    private Image leftShade, lobbyShade;
    private GameObject topLogo;

    // One live backdrop under every screen (menu, create/join, lobby): hero render with slow zoom + mouse parallax, grade
    // shades, light shafts, a rune seal over the landscape and drifting embers.
    private void BuildAtmosphere(GameObject root)
    {
        var hero = UiTheme.Rect(root, "Hero", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var heroImg = hero.gameObject.AddComponent<Image>();
        heroImg.sprite = Resources.Load<Sprite>("UI/NF_BgMenu");
        heroImg.raycastTarget = false;
        heroImg.color = heroImg.sprite != null ? new Color(0.92f, 0.95f, 1f) : Color.clear;
        var fit = hero.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = 16f / 9f;
        hero.pivot = new Vector2(0.5f, 0f); // wide screens and the slow zoom crop the cave ceiling, not the soldiers' legs
        hero.gameObject.AddComponent<UiDrift>().bottomPinned = true;

        // cool grade over the whole render, then darken the left (text side), the bottom and the corners
        UiTheme.Shade(root, "Grade", Vector2.zero, Vector2.one, "NF_Vignette", new Color(0.02f, 0.05f, 0.12f, 0.55f));
        leftShade = UiTheme.Shade(root, "LeftShade", Vector2.zero, new Vector2(0.64f, 1f), "NF_GradH", new Color(0.015f, 0.025f, 0.055f, 0.96f), flipX: true);
        lobbyShade = UiTheme.Rect(root, "LobbyShade", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
        lobbyShade.color = new Color(0.01f, 0.02f, 0.05f, 0.62f);
        lobbyShade.raycastTarget = false;
        UiTheme.Shade(root, "BottomShade", Vector2.zero, new Vector2(1f, 0.35f), "NF_GradV", new Color(0.01f, 0.02f, 0.04f, 0.85f));

        // god rays from the upper right
        for (int i = 0; i < 3; i++)
        {
            var ray = UiTheme.Light(root, "Ray" + i, new Vector2(0.55f + i * 0.12f, 1.02f), new Vector2(0.55f + i * 0.12f, 1.02f),
                new Color(1f, 0.86f, 0.58f, 0.10f), "NF_Ray");
            var rt = ray.rectTransform;
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(300f + i * 80f, 1500f);
            rt.localRotation = Quaternion.Euler(0f, 0f, 14f + i * 11f);
            var br = ray.gameObject.AddComponent<UiBreath>();
            br.alphaMin = 0.25f; br.alphaMax = 1f; br.period = 8f + i * 3.5f; br.phase = i * 0.33f;
        }

        // arcane seal over the landscape
        var seal = UiTheme.Light(root, "Seal", new Vector2(0.69f, 0.46f), new Vector2(0.69f, 0.46f), new Color(0.45f, 0.72f, 1f, 0.04f), "NF_RuneRing");
        seal.rectTransform.sizeDelta = new Vector2(1060f, 1060f);
        seal.gameObject.AddComponent<UiSpin>().degreesPerSecond = 2.4f;
        var seal2 = UiTheme.Light(root, "Seal2", new Vector2(0.69f, 0.46f), new Vector2(0.69f, 0.46f), new Color(0.9f, 0.75f, 0.4f, 0.03f), "NF_RuneRing");
        seal2.rectTransform.sizeDelta = new Vector2(1500f, 1500f);
        seal2.gameObject.AddComponent<UiSpin>().degreesPerSecond = -1.1f;

        var embers = UiTheme.Rect(root, "Embers", Vector2.zero, Vector2.one);
        embers.gameObject.AddComponent<UiEmbers>();
    }

    // Menu and create/join cover the lobby card and show the left shade; the lobby shows the centred shade instead.
    private void SyncScreens()
    {
        bool front = (menuRoot != null && menuRoot.activeSelf) || (connectRoot != null && connectRoot.activeSelf);
        if (lobbyPanel != null) lobbyPanel.SetActive(!front);
        if (topLogo != null) topLogo.SetActive(!front);
        if (backBtn != null) backBtn.gameObject.SetActive(!front);
        if (leftShade != null) leftShade.enabled = front;
        if (lobbyShade != null) lobbyShade.enabled = !front;
    }

    // Left column (emblem, title, glass menu entries) over the live hero backdrop.
    private void BuildMainMenu(GameObject root, Sprite logo, Action openCredits, Action openSettings)
    {
        menuRoot = UiTheme.Rect(root, "MainMenu", Vector2.zero, Vector2.one).gameObject;

        var emblem = UiTheme.Rect(menuRoot, "Emblem", Vector2.up, Vector2.up);
        UiTheme.At(emblem, Vector2.up, Vector2.up, new Vector2(150f, -44f), new Vector2(236f, 236f));
        var emblemImg = emblem.gameObject.AddComponent<Image>();
        emblemImg.sprite = logo;
        emblemImg.preserveAspect = true;
        emblemImg.raycastTarget = false;
        var halo = UiTheme.Light(menuRoot, "EmblemHalo", Vector2.up, Vector2.up, new Color(0.35f, 0.62f, 1f, 0.28f));
        UiTheme.At(halo.rectTransform, Vector2.up, Vector2.up, new Vector2(78f, 28f), new Vector2(380f, 380f));
        halo.transform.SetSiblingIndex(emblem.GetSiblingIndex());
        halo.gameObject.AddComponent<UiBreath>().period = 6f;

        var title = UiTheme.Rect(menuRoot, "Title", Vector2.up, Vector2.up);
        UiTheme.At(title, Vector2.up, Vector2.up, new Vector2(128f, -262f), new Vector2(780f, 175f));
        var titleImg = title.gameObject.AddComponent<Image>();
        titleImg.sprite = Resources.Load<Sprite>("UI/NF_Logo");
        titleImg.preserveAspect = true;
        titleImg.raycastTarget = false;
        var tagline = UiTheme.Text(menuRoot, "Tagline", Vector2.up, Vector2.up, Vector2.zero, Vector2.zero, UiTheme.SizeBody, UiTheme.Muted,
            "GERÇEK ZAMANLI STRATEJİ", TextAlignmentOptions.MidlineLeft);
        UiTheme.At(tagline.rectTransform, Vector2.up, Vector2.up, new Vector2(150f, -414f), new Vector2(640f, 34f));
        UiTheme.Spaced(tagline, 18f);
        var rule = UiTheme.Divider(menuRoot, "Rule", Vector2.up, Vector2.up);
        UiTheme.At(rule.rectTransform, Vector2.up, Vector2.up, new Vector2(140f, -456f), new Vector2(520f, 22f));

        var items = new (string label, Action act)[]
        {
            ("DEVAM ET", ContinueLastSolo),
            ("NASIL OYNANIR", HowToPlay),
            ("OYUN KUR", () => ShowConnect(true)),
            ("OYUNA KATIL", () => ShowConnect(false)),
            ("YAPAY ZEKÂYA KARŞI", ShowSoloSetup),
            ("AYARLAR", openSettings),
            ("ÇIKIŞ", QuitGame),
        };
        var menuItems = UiTheme.Rect(menuRoot, "MenuItems", Vector2.up, Vector2.up);
        UiTheme.At(menuItems, Vector2.up, Vector2.up, new Vector2(140f, -496f), new Vector2(560f, 444f));
        for (int i = 0; i < items.Length; i++)
        {
            var b = UiTheme.MenuItem(menuItems.gameObject, "Menu_" + i, Vector2.up, Vector2.up, items[i].label,
                new UnityEngine.Events.UnityAction(items[i].act), i <= 2, 26f, null);
            ((RectTransform)b.transform).sizeDelta = new Vector2(560f, 64f);
            b.gameObject.AddComponent<UiEntrance>().delay = 0.15f + i * 0.07f;
        }
        continueItem = menuItems.Find("Menu_0").gameObject;

        var ver = UiTheme.Text(menuRoot, "Version", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, UiTheme.SizeSmall,
            UiTheme.Muted * 0.85f, "NumerForge  ·  v" + Application.version, TextAlignmentOptions.MidlineLeft);
        UiTheme.At(ver.rectTransform, Vector2.zero, Vector2.zero, new Vector2(144f, 36f), new Vector2(260f, 30f));
        // Credits leave the main column so seven large entries still fit the 864-unit compact height.
        var credits = UiTheme.Text(menuRoot, "CreditsLink", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, UiTheme.SizeSmall,
            UiTheme.GoldText, "Emeği geçenler", TextAlignmentOptions.MidlineLeft, true);
        UiTheme.At(credits.rectTransform, Vector2.zero, Vector2.zero, new Vector2(410f, 36f), new Vector2(240f, 30f));
        credits.raycastTarget = true;
        var creditsButton = credits.gameObject.AddComponent<NfButton>();
        creditsButton.Bind(null, credits);
        creditsButton.onClick.AddListener(() => openCredits());

        // Profile corner (bottom right): also covers the knight the hero render cuts at its own edge.
        var shade = UiTheme.Shade(menuRoot, "ProfileShade", Vector2.right, Vector2.right, "NF_Glow", new Color(0.01f, 0.02f, 0.04f, 1f));
        UiTheme.At(shade.rectTransform, Vector2.right, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 1100f));
        var label = UiTheme.Text(menuRoot, "ProfileLabel", Vector2.right, Vector2.right, Vector2.zero, Vector2.zero, UiTheme.SizeSmall,
            UiTheme.GoldText, "PROFİL", TextAlignmentOptions.MidlineRight, true);
        UiTheme.At(label.rectTransform, Vector2.right, Vector2.right, new Vector2(-48f, 66f), new Vector2(560f, 26f));
        UiTheme.Spaced(label, 6f);
        profileText = UiTheme.Text(menuRoot, "Profile", Vector2.right, Vector2.right, Vector2.zero, Vector2.zero, UiTheme.SizeSmall,
            UiTheme.Ivory, "", TextAlignmentOptions.MidlineRight);
        UiTheme.At(profileText.rectTransform, Vector2.right, Vector2.right, new Vector2(-48f, 36f), new Vector2(560f, 30f));
    }

    private GameObject continueItem;
    private TextMeshProUGUI profileText;
    private int profileLanguage = -1;
    private const string LastPresetKey = "menu.lastPreset", LastBotKey = "menu.lastBot";

    private void RefreshMenuEntries()
    {
        if (continueItem == null) return;
        continueItem.SetActive(PlayerPrefs.HasKey(LastPresetKey));
        var items = continueItem.transform.parent;
        float top = menuHeight >= 1080f || menuHeight < 1f ? -496f : -290f;
        int n = 0;
        for (int i = 0; i < items.childCount; i++) if (items.GetChild(i).gameObject.activeSelf) n++;
        // Fill the space between the header and the version line, never more than the original 76-unit rhythm.
        float step = Mathf.Min(76f, (Mathf.Max(menuHeight, 864f) + top - 78f - 64f) / Mathf.Max(1, n - 1));
        int row = 0;
        for (int i = 0; i < items.childCount; i++)
        {
            var item = (RectTransform)items.GetChild(i);
            if (!item.gameObject.activeSelf) continue;
            UiTheme.At(item, Vector2.up, Vector2.up, new Vector2(0f, -row++ * step), new Vector2(560f, 64f));
        }
        var p = PlayerProfile.Current;
        profileText.text = UiText.Format("menu.profile", p.matches, p.wins, p.unlocked.Count);
        profileLanguage = GameSettings.Language;
    }

    private void ContinueLastSolo()
    {
        var net = RTSNetworkManager.Instance;
        if (net == null || soloLoading) return;
        ShowSoloSetup();
        int preset = PlayerPrefs.GetInt(LastPresetKey, (int)MapPresetId.Small_1v1);
        if (Enum.IsDefined(typeof(MapPresetId), preset)) SelectedPresetId = (MapPresetId)preset;
        string bot = PlayerPrefs.GetString(LastBotKey, "");
        AutoDifficulty = bot == "Auto";
        if (Array.Exists(GameData.BotProfiles.difficulties, d => d.name == bot)) net.botDifficulty = bot;
        DailyChallenge.ArmedDate = null;
        RefreshUI();
        BeginSolo();
    }

    private void HowToPlay()
    {
        if (RTSNetworkManager.Instance == null || soloLoading) return;
        ShowSoloSetup();
        StartCoroutine(LaunchBehindCover());
    }

    private System.Collections.IEnumerator LaunchBehindCover()
    {
        soloLoading = true;
        SetLoading(true);
        yield return null;
        yield return null;
        TrainingFlow.Launch(TrainingFlow.Lesson.Economy);
        soloLoading = false;
    }

    private void RefreshMainMenuLayout()
    {
        if (menuRoot == null) return;
        var menu = (RectTransform)menuRoot.transform;
        float height = menu.rect.height;
        if (height < 1f || Mathf.Abs(height - menuHeight) < .1f) return;
        menuHeight = height;
        bool compact = height < 1080f; // seven 64-unit entries need the full 1080 below the tall header
        // Keep the original logo beside the compact header while preserving the menu targets.
        var emblem=(RectTransform)menu.Find("Emblem");
        emblem.gameObject.SetActive(true);
        UiTheme.At(emblem,compact?Vector2.one:Vector2.up,compact?Vector2.one:Vector2.up,
            compact?new Vector2(-80,-32):new Vector2(150,-44),new Vector2(236,236));
        var halo=(RectTransform)menu.Find("EmblemHalo");halo.gameObject.SetActive(true);
        UiTheme.At(halo,compact?Vector2.one:Vector2.up,compact?Vector2.one:Vector2.up,
            compact?new Vector2(-8,40):new Vector2(78,28),new Vector2(380,380));
        ((RectTransform)menu.Find("Title")).anchoredPosition = new Vector2(144f, compact ? -48f : -270f);
        ((RectTransform)menu.Find("Tagline")).anchoredPosition = new Vector2(150f, compact ? -208f : -414f);
        ((RectTransform)menu.Find("Rule")).anchoredPosition = new Vector2(140f, compact ? -250f : -456f);
        ((RectTransform)menu.Find("MenuItems")).anchoredPosition = new Vector2(140f, compact ? -290f : -496f);
        RefreshMenuEntries();
    }

    private void ShowMenu(bool show)
    {
        if(show) soloSetup=false;
        menuDone = !show;
        if (show) RefreshMenuEntries();
        if (menuRoot != null) menuRoot.SetActive(show);
        if (show && connectRoot != null) connectRoot.SetActive(false);
        if (backBtn != null) backBtn.gameObject.SetActive(!show && !(connectRoot != null && connectRoot.activeSelf));
        SyncScreens();
    }

    public static void OpenMenuOnReload() { menuDone=false; soloSetup=false; }

    private void ShowSoloSetup()
    {
        if(RTSNetworkManager.Instance==null) return;
        soloSetup=true;
        RTSNetworkManager.Instance.ConfigureSolo();
        ShowMenu(false);
        RefreshUI();
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Command-line role or an auto-detected second process is a test/automation start: no menu.
    private static bool StartsWithRole()
    {
        foreach (var a in Environment.GetCommandLineArgs())
            if (a.Equals("-host", StringComparison.OrdinalIgnoreCase) || a.Equals("-client", StringComparison.OrdinalIgnoreCase)
                || a.Equals("-player1", StringComparison.OrdinalIgnoreCase) || a.Equals("-player2", StringComparison.OrdinalIgnoreCase)
                || a.Equals("-offline", StringComparison.OrdinalIgnoreCase)) return true;
        return RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.isHost;
    }

    private static void Place(Button b, Vector2 pivot, Vector2 size, Vector2 pos)
    {
        var rt = (RectTransform)b.transform;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
    }

    public void RefreshUI()
    {
        if (lobbyPanel == null || RTSNetworkManager.Instance == null) return;

        bool isHost = RTSNetworkManager.Instance.IsHostAuthority;
        bool isClientConn = RTSNetworkManager.Instance.isClientConnected;
        bool hReady = RTSNetworkManager.Instance.isHostReady;
        bool cReady = RTSNetworkManager.Instance.isClientReady;

        // Header Title reflects process identity
        if (titleText != null)
        {
            titleText.text = soloSetup ? "PLAY VS AI" : isHost ? "NUMERFORGE — HOST · MAVİ" : "NUMERFORGE — İSTEMCİ · KIRMIZI";
        }
        if(subtitleText!=null) subtitleText.text=soloSetup ? "Local bot • no API needed. LLM: optional paid API; rule-based fallback." : "Photon Fusion · oda kodu ile bağlantı";
        if(roomCodeControls!=null) roomCodeControls.SetActive(!soloSetup);
        if(trainingChoices!=null)
        {
            trainingChoices.SetActive(soloSetup);
            foreach(var lesson in new[]{TrainingFlow.Lesson.Economy,TrainingFlow.Lesson.Operations,TrainingFlow.Lesson.Proof})
                trainingChoices.transform.Find("Training_"+lesson).GetComponentInChildren<TextMeshProUGUI>().text=UiText.Format("training.entry",(int)lesson,UiText.Format("training.name."+lesson));
        }
        string notice=RTSNetworkManager.Instance!=null ? RTSNetworkManager.Instance.lobbyNotice : null;
        if(lobbyFooter!=null) lobbyFooter.text=soloSetup ? "Choose difficulty and map • Start match / Enter"
            : !string.IsNullOrEmpty(notice) ? UiText.Format("lobby.start_failed",notice) : "İki oyuncu da hazır verdiğinde oyun başlar.";

        // Dynamic Map Preset Buttons & Telemetry
        bool canHostChangeMap = isHost;
        if (mapSmallBtn != null && mapMediumBtn != null && mapLargeBtn != null)
        {
            mapSmallBtn.interactable = canHostChangeMap;
            mapMediumBtn.interactable = canHostChangeMap;
            mapLargeBtn.interactable = canHostChangeMap;
            if (seedInputField != null) seedInputField.interactable = canHostChangeMap;

            // Small Preset
            bool isSmall = SelectedPresetId == MapPresetId.Small_1v1;
            mapSmallBtn.image.color = isSmall ? new Color(0.18f, 0.55f, 0.32f, 1f) : new Color(0.20f, 0.24f, 0.34f);
            if (mapSmallBtnText != null)
            {
                mapSmallBtnText.text = "KÜÇÜK 112×112";
                mapSmallBtnText.color = isSmall ? Color.white : new Color(0.7f, 0.75f, 0.8f);
            }

            // Medium Preset
            bool isMed = SelectedPresetId == MapPresetId.Medium_2v2;
            mapMediumBtn.image.color = isMed ? new Color(0.65f, 0.50f, 0.15f, 1f) : new Color(0.20f, 0.24f, 0.34f);
            if (mapMediumBtnText != null)
            {
                mapMediumBtnText.text = "ORTA 176×176";
                mapMediumBtnText.color = isMed ? Color.white : new Color(0.7f, 0.75f, 0.8f);
            }

            // Large Preset
            bool isLarge = SelectedPresetId == MapPresetId.Large_4v4;
            mapLargeBtn.image.color = isLarge ? new Color(0.45f, 0.20f, 0.65f, 1f) : new Color(0.20f, 0.24f, 0.34f);
            if (mapLargeBtnText != null)
            {
                mapLargeBtnText.text = "BÜYÜK 256×256";
                mapLargeBtnText.color = isLarge ? Color.white : new Color(0.7f, 0.75f, 0.8f);
            }

            // Telemetry Text
            if (mapSizeInfoText != null)
            {
                if (isSmall)
                {
                    mapSizeInfoText.text = "📐 112×112 (12.544 Kare) | 🏰 Üs Mesafesi: ~77m | ⚔️ Erken Temas & Hızlı Akıncı Modu";
                    mapSizeInfoText.color = new Color(0.4f, 0.9f, 0.6f);
                }
                else if (isMed)
                {
                    mapSizeInfoText.text = "📐 176×176 (30.976 Kare) | 🏰 Üs Mesafesi: ~120m | ⚖️ Makro Genişleme, Çoklu Köprü & Nehir Kontrolü";
                    mapSizeInfoText.color = new Color(1f, 0.85f, 0.35f);
                }
                else
                {
                    mapSizeInfoText.text = "📐 256×256 (65.536 Kare) | 🏰 Üs Mesafesi: ~180m | 🛡️ Devasa Kuşatma, Geniş Ekonomi & Derin Strateji";
                    mapSizeInfoText.color = new Color(0.85f, 0.65f, 1f);
                }

                if (!canHostChangeMap)
                {
                    mapSizeInfoText.text += "  [🔒 Host Belirler]";
                }
            }
        }

        // Update Player 1 Slot
        if (p1SlotText != null && p1ReadyBadge != null)
        {
            float ping = FusionSession.Instance != null ? FusionSession.Instance.PeerPingMs() : -1f;
            string pingTag = ping >= 0f ? $"  ·  {ping:F0} ms" : "";
            p1SlotText.text = UiText.Translate("👑 Player 1 (Mavi - Host): BAĞLI") + (isHost ? "" : pingTag);
            p1ReadyBadge.text = hReady ? "✔ HAZIR" : "⏳ BEKLİYOR";
            p1ReadyBadge.color = hReady ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.3f);
            if(soloSetup) { p1SlotText.text="You"; p1ReadyBadge.text="READY"; p1ReadyBadge.color=new Color(0.2f,0.8f,0.4f); }
        }

        // Update Player 2 Slot
        if (p2SlotText != null && p2ReadyBadge != null)
        {
            bool p2Connected = isClientConn || (!isHost && ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost);
            if (p2Connected)
            {
                float ping2 = FusionSession.Instance != null ? FusionSession.Instance.PeerPingMs() : -1f;
                p2SlotText.text = UiText.Translate("⚔️ Player 2 (Kırmızı - Client): BAĞLI") + (ping2 >= 0f ? $"  ·  {ping2:F0} ms" : "");
                p2ReadyBadge.text = cReady ? "✔ HAZIR" : "⏳ BEKLİYOR";
                p2ReadyBadge.color = cReady ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.3f);
            }
            else
            {
                p2SlotText.text = "⚔️ Player 2 (Kırmızı - Client): BEKLENİYOR...";
                p2ReadyBadge.text = "BAĞLANMADI";
                p2ReadyBadge.color = new Color(0.6f, 0.6f, 0.6f);
            }
            if(soloSetup)
            {
                var profile=GameData.GetBotDifficulty(RTSNetworkManager.Instance.botDifficulty);
                p2SlotText.text=UiText.Format("solo.opponent",UiText.Translate(profile!=null?profile.label:RTSNetworkManager.Instance.botDifficulty));
                p2ReadyBadge.text="LOCAL";
            }
        }

        // Update Ready Button (Always dedicated to multiplayer ready toggle)
        if (readyBtn != null && readyBtnText != null)
        {
            readyBtn.gameObject.SetActive(!soloSetup);
            bool myReady = isHost ? hReady : cReady;
            readyBtnText.text = myReady ? "✔ HAZIR (İptal Et)" : "⚔️ HAZIR OL";
            readyBtn.image.color = myReady ? new Color(0.2f, 0.65f, 0.3f) : new Color(0.85f, 0.45f, 0.15f);
        }

        // Update Solo Start Button (Only visible to Host when no second player has connected yet)
        if (soloStartBtn != null)
        {
            soloStartBtn.gameObject.SetActive(!soloSetup && isHost && !isClientConn);
        }
        if (botStartBtn != null)
        {
            botStartBtn.gameObject.SetActive(isHost && !isClientConn);
            botStartBtn.GetComponentInChildren<TextMeshProUGUI>().text=soloSetup ? "Start match" : "Bota Karşı";
            Place(botStartBtn,new Vector2(0.5f,0.5f),soloSetup?new Vector2(300,48):new Vector2(160,48),soloSetup?new Vector2(-160,-262):new Vector2(-65,-262));
        }
        if (botDifficultyBtn != null)
        {
            botDifficultyBtn.gameObject.SetActive(isHost && !isClientConn);
            Place(botDifficultyBtn,new Vector2(0.5f,0.5f),soloSetup?new Vector2(240,48):new Vector2(150,48),soloSetup?new Vector2(140,-262):new Vector2(100,-262));
            var d = GameData.GetBotDifficulty(RTSNetworkManager.Instance.botDifficulty);
            if (AutoDifficulty)
            {
                var pick = GameData.GetBotDifficulty(AdaptiveDifficulty.Pick(PlayerProfile.Current.botResults));
                botDifficultyBtnText.text = UiText.Format("bot.auto", UiText.Translate(pick != null ? pick.label : "Normal"));
            }
            else botDifficultyBtnText.text = UiText.Format("bot.difficulty",UiText.Translate(d!=null?d.label:RTSNetworkManager.Instance.botDifficulty));
        }

        if (cheatsBtn != null)
        {
            cheatsBtn.gameObject.SetActive(true);
            Place(cheatsBtn,new Vector2(0.5f,0.5f),soloSetup?new Vector2(240,34):new Vector2(200,48),soloSetup?new Vector2(0,-312):new Vector2(285,-262));
            bool cheatsOn = DebugCheatManager.CheatsAvailable;
            cheatsBtnText.text = cheatsOn ? "🛠️ Hileler: AÇIK" : "🛠️ Hileler: KAPALI";
            cheatsBtn.image.color = cheatsOn ? new Color(0.65f, 0.3f, 0.2f) : new Color(0.3f, 0.3f, 0.35f);
            cheatsBtn.interactable = isHost;
        }

        // Update Fog Toggle Button
        if (fogToggleBtn != null && fogToggleBtnText != null && FogOfWarManager.Instance != null)
        {
            fogToggleBtn.gameObject.SetActive(!soloSetup);
            bool revealAll = FogOfWarManager.Instance.revealAllMap;
            fogToggleBtnText.text = revealAll ? "👁️ Savaş Sisi: TÜM HARİTA AÇIK (Test Modu)" : "🌫️ Savaş Sisi: NORMAL (Fog of War)";
            fogToggleBtn.image.color = revealAll ? new Color(0.18f, 0.55f, 0.4f) : new Color(0.22f, 0.25f, 0.32f);
        }

        if (hypoBtn != null) hypoBtn.GetComponentInChildren<TextMeshProUGUI>().text = UiText.Format("hypo.button", MatchModifiers.Count(MatchModifiers.Mask), MatchModifiers.MaxActive);
        if (dailyBtn != null)
        {
            dailyBtn.gameObject.SetActive(isHost && !isClientConn);
            bool done = PlayerProfile.DailyDone(DailyChallenge.Today);
            dailyBtn.GetComponentInChildren<TextMeshProUGUI>().text = done ? UiText.Format("daily.button.done", PlayerProfile.DailyStreak(DailyChallenge.Today)) : UiText.Format("daily.button");
        }
        if (proofsBtn != null) proofsBtn.GetComponentInChildren<TextMeshProUGUI>().text = UiText.Format("ach.button", PlayerProfile.Current.unlocked.Count, Achievements.Ids.Length);

        RefreshConnectionTexts(isHost, isClientConn);
    }

    // One place that turns the Photon link state into player-facing feedback (lobby line and Create/Join screen).
    private void RefreshConnectionTexts(bool isHost, bool isClientConn)
    {
        var net = RTSNetworkManager.Instance;
        var fs = FusionSession.Instance;
        var link = fs != null ? fs.State : FusionSession.Link.Idle;
        string room = net.roomName;
        string msg; Color col;
        var warn = new Color(1f, 0.85f, 0.3f); var bad = new Color(1f, 0.45f, 0.4f); var good = new Color(0.35f, 0.9f, 0.5f);
        if (soloSetup) { msg="Local match • no online room • your opponent follows the same rules"; col=UiTheme.GoldText; }
        else if (net.offline) { msg = "Çevrimdışı mod (-offline): Photon kullanılmıyor."; col = UiTheme.Muted; }
        else switch (link)
        {
            case FusionSession.Link.Connecting: msg = UiText.Format("network.connecting",room); col = warn; break;
            case FusionSession.Link.SearchingRoom: msg = UiText.Format("network.searching",room); col = warn; break;
            case FusionSession.Link.Joining: msg = UiText.Format("network.joining",room); col = good; break;
            case FusionSession.Link.RoomNotFound: msg = UiText.Format("network.notfound",room); col = bad; break;
            case FusionSession.Link.RoomTaken: msg = UiText.Format("network.taken",room); col = bad; break;
            case FusionSession.Link.Failed: msg = UiText.Format("network.failed",fs.StateDetail); col = bad; break;
            case FusionSession.Link.InRoom:
                if (isHost) msg = UiText.Format(isClientConn ? "network.full" : "network.open",room);
                else msg = UiText.Format("network.joined",room);
                col = good; break;
            default: msg = "Henüz bir odada değilsin."; col = UiTheme.Muted; break;
        }
        if (roomStatusText != null) { roomStatusText.text = msg; roomStatusText.color = col; }
        if (roomCodeText != null) roomCodeText.text = room;
        if (connectRoot != null && connectRoot.activeSelf)
        {
            bool busy = link == FusionSession.Link.Connecting || link == FusionSession.Link.SearchingRoom || link == FusionSession.Link.Joining;
            connectStatus.text = link == FusionSession.Link.Idle ? "" : msg;
            connectStatus.color = col;
            connectGoLabel.text = busy ? "İPTAL" : (connectAsHost ? "ODAYI OLUŞTUR" : "KATIL");
            connectCodeInput.interactable = !busy;
            if (link == FusionSession.Link.InRoom) { connectRoot.SetActive(false); ShowMenu(false); }
        }
    }

    private void OnSelectPreset(MapPresetId preset)
    {
        SelectedPresetId = preset;
        Debug.Log($"[LobbyNetworkUI] 🗺️ Map Preset selected: {preset}");
        RefreshUI();
    }

    private void OnSeedChanged(string val)
    {
        if (string.IsNullOrWhiteSpace(val))
        {
            SelectedSeed = 0; // 0 = random seed
            return;
        }

        string trimmed = val.Trim();
        if (trimmed.StartsWith("-"))
        {
            // Negative input handled gracefully
            SelectedSeed = 0;
            return;
        }

        if (uint.TryParse(trimmed, out uint s))
        {
            SelectedSeed = s;
        }
        else if (ulong.TryParse(trimmed, out ulong bigVal))
        {
            // Overflow handling: clamp to uint.MaxValue
            SelectedSeed = uint.MaxValue;
        }
        else
        {
            // Non-numeric text: fallback to default 42
            SelectedSeed = 42;
        }
    }

    private void CopyRoomCode()
    {
        if (RTSNetworkManager.Instance == null) return;
        GUIUtility.systemCopyBuffer = RTSNetworkManager.Instance.roomName;
        if (roomStatusText != null) roomStatusText.text = "📋 Oda kodu panoya kopyalandı.";
    }

    // ── Create / Join screen ──────────────────────────────────────────────

    private static string RandomCode()
    {
        const string chars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // no 0/O/1/I/L lookalikes
        var c = new char[5];
        for (int i = 0; i < c.Length; i++) c[i] = chars[UnityEngine.Random.Range(0, chars.Length)];
        return new string(c);
    }

    private static bool CodeValid(string code) => code.Length >= 3 && code.Length <= 24 && System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9_-]+$");

    // Create/join screen: the same live backdrop with one glass card on the left holding the form.
    private void BuildConnectScreen(GameObject root, Sprite logo)
    {
        connectRoot = UiTheme.Rect(root, "ConnectScreen", Vector2.zero, Vector2.one).gameObject;

        var card = UiTheme.Panel(connectRoot, "Card", Vector2.up, Vector2.up).rectTransform;
        UiTheme.At(card, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(120f, 0f), new Vector2(760f, 820f));
        card.gameObject.AddComponent<UiEntrance>().from = new Vector2(-50f, 0f);
        var cg = card.gameObject;

        var emblem = UiTheme.Rect(cg, "Emblem", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        UiTheme.At(emblem, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(150f, 150f));
        var emblemImg = emblem.gameObject.AddComponent<Image>();
        emblemImg.sprite = logo;
        emblemImg.preserveAspect = true;
        emblemImg.raycastTarget = false;

        connectTitle = UiTheme.Text(cg, "Title", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, -236f), new Vector2(-40f, -150f),
            64f, UiTheme.GoldText, "", TextAlignmentOptions.Center, true);
        UiTheme.Spaced(connectTitle, 8f);
        var cardRule = UiTheme.Divider(cg, "Rule", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        UiTheme.At(cardRule.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(520f, 22f));

        connectHint = UiTheme.Text(cg, "Hint", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(60f, -380f), new Vector2(-60f, -280f),
            UiTheme.SizeBody, UiTheme.Muted, "", TextAlignmentOptions.Top);
        connectHint.textWrappingMode = TextWrappingModes.Normal;
        connectHint.enableAutoSizing = false;

        var codeLabel = UiTheme.Text(cg, "CodeLabel", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(70f, -430f), new Vector2(-70f, -396f),
            UiTheme.SizeBody, UiTheme.GoldText, "ODA KODU", TextAlignmentOptions.MidlineLeft);
        UiTheme.Spaced(codeLabel, 10f);
        connectCodeInput = UiTheme.Input(cg, "CodeInput", new Vector2(0f, 1f), new Vector2(1f, 1f), "örn. K7M2Q", 34f);
        var inRt = (RectTransform)connectCodeInput.transform;
        inRt.offsetMin = new Vector2(70f, -520f); inRt.offsetMax = new Vector2(-250f, -440f);
        connectCodeInput.characterLimit = 24;
        connectCodeInput.onValidateInput = (_, __, ch) => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? char.ToUpperInvariant(ch) : '\0';
        connectCodeInput.onSubmit.AddListener(_ => OnConnectGo());
        newCodeBtn = UiTheme.Button(cg, "NewCodeBtn", new Vector2(1f, 1f), new Vector2(1f, 1f), "Yeni Kod", UiTheme.ButtonWood,
            () => connectCodeInput.text = RandomCode(), UiTheme.SizeBody);
        UiTheme.At((RectTransform)newCodeBtn.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f, -440f), new Vector2(160f, 80f));

        connectGoBtn = UiTheme.Button(cg, "GoBtn", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), "", UiTheme.ButtonBronze, OnConnectGo, 30f);
        UiTheme.At((RectTransform)connectGoBtn.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -560f), new Vector2(620f, 92f));
        connectGoLabel = connectGoBtn.GetComponentInChildren<TextMeshProUGUI>();
        UiTheme.Spaced(connectGoLabel, 8f);

        connectStatus = UiTheme.Text(cg, "Status", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(70f, -730f), new Vector2(-70f, -680f),
            UiTheme.SizeBody, UiTheme.Muted, "", TextAlignmentOptions.Top);
        connectStatus.textWrappingMode = TextWrappingModes.Normal;
        connectStatus.enableAutoSizing = false;

        connectPing = UiTheme.Text(cg, "Ping", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(70f, 90f), new Vector2(-70f, 126f),
            UiTheme.SizeSmall, UiTheme.Muted, "", TextAlignmentOptions.Center);

        var back = UiTheme.Button(cg, "BackBtn", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "‹  GERİ", UiTheme.ButtonWood, OnConnectBack, UiTheme.SizeBody);
        UiTheme.At((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(240f, 56f));
        connectRoot.SetActive(false);
    }

    private void ShowConnect(bool asHost)
    {
        connectAsHost = asHost;
        menuDone = true;
        if (menuRoot != null) menuRoot.SetActive(false);
        connectRoot.SetActive(true);
        SyncScreens();
        if (backBtn != null) backBtn.gameObject.SetActive(false);
        connectTitle.text = asHost ? "ODA KUR" : "ODAYA KATIL";
        connectHint.text = asHost
            ? "Bir oda kodu belirle ve odayı oluştur. Kodu arkadaşına ilet; o \"Oyuna Katıl\" ekranından aynı kodu girerek bağlanır."
            : "Host'un sana ilettiği oda kodunu yaz ve Enter'a bas (veya Katıl'a tıkla). Host odayı henüz açmadıysa kod bulunamaz.";
        connectCodeInput.text = asHost ? RandomCode() : "";
        newCodeBtn.gameObject.SetActive(asHost);
        connectStatus.text = "";
        connectCodeInput.ActivateInputField();
        nextServerPing = 0f;
        RefreshUI();
    }

    private void OnConnectGo()
    {
        var net = RTSNetworkManager.Instance;
        var fs = FusionSession.Instance;
        if (net == null) return;
        var link = fs != null ? fs.State : FusionSession.Link.Idle;
        bool busy = link == FusionSession.Link.Connecting || link == FusionSession.Link.SearchingRoom || link == FusionSession.Link.Joining;
        if (busy)
        {
            net.LeaveSession();
            connectStatus.text = "İptal edildi.";
            connectStatus.color = UiTheme.Muted;
            return;
        }
        string code = connectCodeInput.text.Trim().ToUpperInvariant();
        if (!CodeValid(code))
        {
            connectStatus.text = "⚠ Oda kodu 3–24 karakter olmalı (harf, rakam, - veya _).";
            connectStatus.color = new Color(1f, 0.85f, 0.3f);
            return;
        }
        connectCodeInput.text = code;
        if (connectAsHost) net.ConfigureHost(code); else net.ConfigureClient(code);
        RefreshUI();
    }

    private void OnConnectBack()
    {
        if (RTSNetworkManager.Instance != null) RTSNetworkManager.Instance.LeaveSession();
        ShowMenu(true);
    }

    // Round trip to the Photon name server (ICMP); shown so a player can tell a bad connection before creating or joining.
    private async void RefreshServerPing()
    {
        try
        {
            using var ping = new System.Net.NetworkInformation.Ping();
            var reply = await ping.SendPingAsync("ns.photonengine.io", 2000);
            serverPingMs = reply.Status == System.Net.NetworkInformation.IPStatus.Success ? reply.RoundtripTime : -1f;
        }
        catch (Exception) { serverPingMs = -1f; }
        if (connectPing != null)
            connectPing.text = serverPingMs >= 0f ? UiText.Format("network.ping",serverPingMs) : UiText.Translate("📶 Photon sunucu gecikmesi ölçülemedi (ICMP engelli olabilir)");
    }

    private void OnToggleReady()
    {
        if (RTSNetworkManager.Instance == null) return;

        bool isHost = RTSNetworkManager.Instance.IsHostAuthority;
        bool curReady = isHost ? RTSNetworkManager.Instance.isHostReady : RTSNetworkManager.Instance.isClientReady;
        RTSNetworkManager.Instance.SetLocalReady(!curReady);
        RefreshUI();
    }

    private void OnSoloStartClicked()
    {
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority)
        {
            RTSNetworkManager.Instance.StartSoloMatch();
        }
    }

    private bool soloLoading;

    private void OnBotStartClicked()
    {
        DailyChallenge.ArmedDate = null;
        BeginSolo();
    }

    private void StartDaily()
    {
        var net = RTSNetworkManager.Instance;
        if (net == null || !net.IsHostAuthority || net.isClientConnected || soloLoading) return;
        net.botDifficulty = "Normal";
        DailyChallenge.Prepare();
        if (seedInputField != null) seedInputField.SetTextWithoutNotify(SelectedSeed.ToString());
        RefreshUI();
        BeginSolo();
    }

    public static bool AutoDifficulty;

    private void BeginSolo()
    {
        if (AutoDifficulty && !DailyChallenge.ArmedDate.HasValue && RTSNetworkManager.Instance != null)
            RTSNetworkManager.Instance.botDifficulty = AdaptiveDifficulty.Pick(PlayerProfile.Current.botResults);
        if (soloLoading || RTSNetworkManager.Instance == null || !RTSNetworkManager.Instance.IsHostAuthority) return;
        if (!DailyChallenge.ArmedDate.HasValue)
        {
            PlayerPrefs.SetInt(LastPresetKey, (int)SelectedPresetId);
            PlayerPrefs.SetString(LastBotKey, AutoDifficulty ? "Auto" : RTSNetworkManager.Instance.botDifficulty);
            PlayerPrefs.Save();
        }
        StartCoroutine(StartSoloBehindCover());
    }

    // Map generation stalls the frame: draw the loading cover first, or the lobby just freezes under the click.
    private System.Collections.IEnumerator StartSoloBehindCover()
    {
        soloLoading = true;
        SetLoading(true);
        yield return null;
        yield return null;
        if (RTSNetworkManager.Instance != null) RTSNetworkManager.Instance.StartSoloMatch(withBot: true);
        if (RTSNetworkManager.Instance?.lobbyState != NetworkLobbyState.InGame) DailyChallenge.ArmedDate = null;
        soloLoading = false;
    }

    private void OnCycleBotDifficulty()
    {
        var net = RTSNetworkManager.Instance;
        if (net == null || !net.IsHostAuthority) return;
        var list = GameData.BotProfiles.difficulties;
        int i = System.Array.FindIndex(list, d => d.name == net.botDifficulty);
        if (AutoDifficulty) { AutoDifficulty = false; net.botDifficulty = list[0].name; }
        else if (i == list.Length - 1) { AutoDifficulty = true; net.botDifficulty = AdaptiveDifficulty.Pick(PlayerProfile.Current.botResults); } // the cycle ends with "Auto" before it wraps to the easiest level
        else net.botDifficulty = list[i + 1].name;
        RefreshUI();
    }

    private void OnToggleCheats()
    {
        if (RTSNetworkManager.Instance == null || !RTSNetworkManager.Instance.IsHostAuthority) return;
        DebugCheatManager.CheatsAvailable = !DebugCheatManager.CheatsAvailable;
        RefreshUI();
    }

    private void OnToggleFog()
    {
        if (FogOfWarManager.Instance != null)
        {
            FogOfWarManager.Instance.revealAllMap = !FogOfWarManager.Instance.revealAllMap;
            RefreshUI();
        }
    }

    private void OnMatchStarted()
    {
        if (backdrop == null) { if (hudCanvas != null) hudCanvas.enabled = true; return; }
        SetLoading(true);
        loadingStep.text = UiText.Translate("Maç başlıyor");
        OpenCurtain(backdrop, () => { if (hudCanvas != null) hudCanvas.enabled = true; });
    }

    // Host only: the client never builds a config, it regenerates from the host's (F7-12 handshake).
    public static MatchMapConfig BuildMatchConfig()
    {
        if (SelectedSeed == 0)
        {
            SelectedSeed = (uint)UnityEngine.Random.Range(1, 999999);
        }
        Debug.Log($"[LobbyNetworkUI] Match map: Preset {SelectedPresetId}, Seed {SelectedSeed}");
        return new MatchMapConfig
        {
            mapPresetId = SelectedPresetId,
            seed = SelectedSeed,
            playerCount = 2,
            gameModeId = GameModeId.Mode_1v1
        };
    }

    // ── UI Factory Helpers ────────────────────────────────────────────────

    private static void TeamBar(GameObject parent, string name, Vector2 pos, Color color)
    {
        var c = new Vector2(0.5f, 0.5f);
        var img = UiTheme.Rect(parent, name, c, c).gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        UiTheme.At(img.rectTransform, c, c, pos, new Vector2(6f, 44f));
    }

    // ---- Hypotheses and proofs (modals) ----------------------------------------------------------------------------

    private void BuildHypothesisModal(GameObject parent)
    {
        hypoModal = UiTheme.ModalBackdrop(parent, "HypothesisModal", 0.8f);
        var hypoCard = CardAt(hypoModal, "Card", Vector2.zero, new Vector2(860, 560), UiTheme.Wood, false);
        CreateText(hypoCard, "HypoTitle", new Vector2(0, 232), new Vector2(760, 40), 26, FontStyle.Bold, UiTheme.GoldText, "", TextAnchor.MiddleCenter);
        hypoHint = CreateText(hypoCard, "Hint", new Vector2(0, 192), new Vector2(780, 30), 14, FontStyle.Italic, UiTheme.Muted, "", TextAnchor.MiddleCenter);
        for (int i = 0; i < GameData.Hypotheses.Count; i++)
        {
            int index = i;
            var card = CreateButton(hypoCard, "Hypo" + i, new Vector2(i % 2 == 0 ? -205 : 205, 100 - (i / 2) * 118), new Vector2(390, 106), UiTheme.ButtonWood, () => ToggleHypothesis(index));
            var label = card.GetComponentInChildren<TextMeshProUGUI>();
            label.richText = true; label.textWrappingMode = TextWrappingModes.Normal; label.enableAutoSizing = true; label.fontSizeMin = 11f; label.fontSizeMax = 16f;
            hypoCards.Add(card);
        }
        var close = CreateButton(hypoCard, "HypoClose", new Vector2(0, -232), new Vector2(240, 46), UiTheme.Approve, () => hypoModal.SetActive(false));
        close.GetComponentInChildren<TextMeshProUGUI>().text = UiText.Translate("Kapat");
        hypoModal.SetActive(false);
    }

    private void BuildProofsModal(GameObject parent)
    {
        proofsModal = UiTheme.ModalBackdrop(parent, "ProofsModal", 0.8f);
        var proofsCard = CardAt(proofsModal, "Card", Vector2.zero, new Vector2(900, 640), UiTheme.Wood, false);
        CreateText(proofsCard, "ProofsTitle", new Vector2(0, 280), new Vector2(760, 40), 26, FontStyle.Bold, UiTheme.GoldText, "", TextAnchor.MiddleCenter);
        proofsList = CreateText(proofsCard, "List", new Vector2(0, 10), new Vector2(820, 500), 15, FontStyle.Normal, UiTheme.Ivory, "", TextAnchor.UpperLeft);
        proofsList.alignment = TextAlignmentOptions.TopLeft; proofsList.richText = true; proofsList.textWrappingMode = TextWrappingModes.Normal; proofsList.lineSpacing = 8f;
        var close = CreateButton(proofsCard, "ProofsClose", new Vector2(0, -280), new Vector2(240, 46), UiTheme.Approve, () => proofsModal.SetActive(false));
        close.GetComponentInChildren<TextMeshProUGUI>().text = UiText.Translate("Kapat");
        proofsModal.SetActive(false);
    }

    private void OpenHypotheses()
    {
        RefreshHypothesisModal();
        hypoModal.SetActive(true);
    }

    private void OpenProofs()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(UiText.Format("ach.hint")).Append("\n\n");
        foreach (string id in Achievements.Ids)
        {
            bool done = PlayerProfile.Current.unlocked.Contains(id);
            sb.Append(done ? "<color=#9BE6A8><b>" : "<color=#8E8E8E><b>").Append(Achievements.Name(id)).Append("</b> - ").Append(Achievements.Description(id)).Append("</color>\n");
        }
        proofsList.text = sb.ToString();
        proofsModal.transform.Find("Card/ProofsTitle").GetComponent<TextMeshProUGUI>().text = UiText.Format("ach.title");
        proofsModal.SetActive(true);
    }

    private void ToggleHypothesis(int index)
    {
        var net = RTSNetworkManager.Instance;
        if (net == null || !net.IsHostAuthority) return;
        int bit = 1 << index;
        int next = (MatchModifiers.Mask & bit) != 0 ? MatchModifiers.Mask & ~bit : MatchModifiers.Mask | bit;
        if (MatchModifiers.Count(next) > MatchModifiers.MaxActive) return;
        DailyChallenge.ArmedDate = null; // a hand-picked setup is not the daily challenge
        MatchModifiers.Set(next);
        RefreshHypothesisModal();
        RefreshUI();
    }

    private void RefreshHypothesisModal()
    {
        var net = RTSNetworkManager.Instance;
        bool host = net != null && net.IsHostAuthority;
        hypoModal.transform.Find("Card/HypoTitle").GetComponent<TextMeshProUGUI>().text = UiText.Format("hypo.title");
        hypoHint.text = host ? UiText.Format("hypo.hint") : UiText.Format("hypo.host");
        for (int i = 0; i < hypoCards.Count; i++)
        {
            var d = GameData.Hypotheses[i];
            bool on = (MatchModifiers.Mask & (1 << i)) != 0;
            string body = "<b>" + MatchModifiers.Name(d) + "</b>\n<size=78%>" + MatchModifiers.Description(d) + "</size>";
            hypoCards[i].GetComponentInChildren<TextMeshProUGUI>().text = body;
            hypoCards[i].image.color = on ? UiTheme.ButtonBronze : UiTheme.ButtonWood;
            hypoCards[i].interactable = host;
        }
    }

    private static GameObject CardAt(GameObject parent, string name, Vector2 pos, Vector2 size, Color fill, bool card)
    {
        var rt = (RectTransform)UiTheme.Panel(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), fill, card).transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt.gameObject;
    }

    private static TextAlignmentOptions Align(TextAnchor a) =>
        a == TextAnchor.MiddleLeft ? TextAlignmentOptions.MidlineLeft :
        a == TextAnchor.MiddleRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.Center;

    private TextMeshProUGUI CreateText(GameObject parent, string name, Vector2 pos, Vector2 size, int fontSize, FontStyle style, Color col, string text, TextAnchor alignment)
    {
        var c = new Vector2(0.5f, 0.5f);
        var t = UiTheme.Text(parent, name, c, c, pos - size / 2f, pos + size / 2f, fontSize + 2f, col, text, Align(alignment),
            fontSize >= 19);
        t.fontStyle = style == FontStyle.Italic ? FontStyles.Italic : FontStyles.Normal;
        return t;
    }

    private Button CreateButton(GameObject parent, string name, Vector2 pos, Vector2 size, Color bgCol, Action onClick)
    {
        var c = new Vector2(0.5f, 0.5f);
        var b = UiTheme.Button(parent, name, c, c, "", bgCol, () => onClick?.Invoke(), 16f);
        var rt = (RectTransform)b.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return b;
    }

    private TMP_InputField CreateInputField(GameObject parent, string name, Vector2 pos, Vector2 size, string defaultText)
    {
        var c = new Vector2(0.5f, 0.5f);
        var input = UiTheme.Input(parent, name, c, c, "", 16f);
        var rt = (RectTransform)input.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        input.text = defaultText;
        return input;
    }
}
