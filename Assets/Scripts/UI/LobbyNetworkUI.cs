using System;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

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

    private GameObject lobbyPanel;
    private GameObject backdrop;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI subtitleText;

    // Role selection buttons
    private Button hostModeBtn;
    private Button clientModeBtn;
    private TextMeshProUGUI hostBtnText;
    private TextMeshProUGUI clientBtnText;

    // Photon room code (both roles)
    private TMP_InputField roomInputField;
    private TextMeshProUGUI roomStatusText;

    // Player slots
    private TextMeshProUGUI p1SlotText;
    private TextMeshProUGUI p1ReadyBadge;
    private TextMeshProUGUI p2SlotText;
    private TextMeshProUGUI p2ReadyBadge;

    // Ready action & Countdown & Fog
    private Button readyBtn;
    private TextMeshProUGUI readyBtnText;
    private Button soloStartBtn;
    private TextMeshProUGUI soloStartBtnText;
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
        if (lobbyPanel == null || !lobbyPanel.activeInHierarchy) return;

        // Space / Return: Quick start game in singleplayer or when host is ready
        if ((Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) && !SelectionManager.IsTypingInField)
        {
            if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority
                && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
            {
                OnToggleReady();
            }
        }

        // The host generates the map when the countdown ends and the frame stalls; this covers it.
        if (loadingScreen != null && RTSNetworkManager.Instance != null)
            loadingScreen.SetActive(RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.StartingCountdown
                                    && RTSNetworkManager.Instance.countdownTimer <= 1f);

        // Continuously refresh countdown timer during countdown state
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.StartingCountdown)
        {
            if (countdownText != null)
            {
                countdownText.gameObject.SetActive(true);
                int sec = Mathf.CeilToInt(RTSNetworkManager.Instance.countdownTimer);
                countdownText.text = $"🔥 OYUN BAŞLIYOR: {sec}...";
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
        bImg.color = new Color(0.04f, 0.05f, 0.07f, 0.88f);

        // 2. Center Modal Card (680x680)
        lobbyPanel = CardAt(backdrop, "Lobby_CenterPanel", Vector2.zero, new Vector2(680, 680), UiTheme.Wood, false);

        // 3. Header Title
        titleText = CreateText(lobbyPanel, "Title", new Vector2(0, 295), new Vector2(640, 36), 21, FontStyle.Bold, new Color(1f, 0.85f, 0.35f), "⚔️ İKİ MASA — RTS ÇOK OYUNCULU LOBİ ⚔️", TextAnchor.MiddleCenter);
        subtitleText = CreateText(lobbyPanel, "Subtitle", new Vector2(0, 266), new Vector2(640, 20), 12, FontStyle.Normal, new Color(0.75f, 0.78f, 0.82f), "Photon Fusion ile İnternet Üzerinden Bağlantı — Oda Kodu ile Katıl", TextAnchor.MiddleCenter);

        // 4. Role Selection Buttons Row
        hostModeBtn = CreateButton(lobbyPanel, "HostModeBtn", new Vector2(-155, 222), new Vector2(280, 38), new Color(0.18f, 0.35f, 0.65f), () => OnSelectHostMode());
        hostBtnText = hostModeBtn.GetComponentInChildren<TextMeshProUGUI>();
        hostBtnText.text = "👑 ODA KUR (Player 1 - Mavi)";

        clientModeBtn = CreateButton(lobbyPanel, "ClientModeBtn", new Vector2(155, 222), new Vector2(280, 38), new Color(0.55f, 0.22f, 0.22f), () => OnSelectClientMode());
        clientBtnText = clientModeBtn.GetComponentInChildren<TextMeshProUGUI>();
        clientBtnText.text = "⚔️ ODAYA KATIL (Player 2 - Kırmızı)";

        // 5. Room code (Photon session name)
        GameObject roomGroup = new GameObject("RoomGroup");
        roomGroup.transform.SetParent(lobbyPanel.transform, false);
        RectTransform rgRt = roomGroup.AddComponent<RectTransform>();
        rgRt.anchorMin = new Vector2(0.5f, 0.5f);
        rgRt.anchorMax = new Vector2(0.5f, 0.5f);
        rgRt.anchoredPosition = new Vector2(0, 160);
        rgRt.sizeDelta = new Vector2(620, 52);

        CreateText(roomGroup, "RoomLabel", new Vector2(-150, 8), new Vector2(120, 26), 13, FontStyle.Bold, Color.white, "🔑 Oda Kodu:", TextAnchor.MiddleRight);
        string room = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.roomName : "IkiMasa_Room_1";
        roomInputField = CreateInputField(roomGroup, "RoomInput", new Vector2(20, 8), new Vector2(210, 30), room);
        roomInputField.characterLimit = 32;

        roomStatusText = CreateText(roomGroup, "RoomStatus", new Vector2(0, -18), new Vector2(600, 20), 12, FontStyle.Italic, new Color(0.9f, 0.8f, 0.3f), "Oda kodunu girip Oda Kur veya Odaya Katıl'a basın.", TextAnchor.MiddleCenter);

        // 7. Dynamic Map Preset Selection Card (1v1 Support)
        mapPresetGroup = CardAt(lobbyPanel, "MapPresetCard", new Vector2(0, 62), new Vector2(620, 120), UiTheme.WoodDark, true);

        CreateText(mapPresetGroup, "MapCardTitle", new Vector2(0, 42), new Vector2(600, 22), 13, FontStyle.Bold, new Color(0.35f, 0.85f, 1f), "🗺️ HARİTA BOYUTU VE ÖLÇEĞİ (1v1 DİNAMİK SEÇİM)", TextAnchor.MiddleCenter);

        mapSmallBtn = CreateButton(mapPresetGroup, "PresetSmallBtn", new Vector2(-205, 12), new Vector2(195, 34), new Color(0.15f, 0.35f, 0.22f), () => OnSelectPreset(MapPresetId.Small_1v1));
        mapSmallBtnText = mapSmallBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapSmallBtnText.text = "🟢 KÜÇÜK (112×112)";

        mapMediumBtn = CreateButton(mapPresetGroup, "PresetMedBtn", new Vector2(0, 12), new Vector2(195, 34), new Color(0.25f, 0.25f, 0.15f), () => OnSelectPreset(MapPresetId.Medium_2v2));
        mapMediumBtnText = mapMediumBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapMediumBtnText.text = "🟡 ORTA (176×176)";

        mapLargeBtn = CreateButton(mapPresetGroup, "PresetLargeBtn", new Vector2(205, 12), new Vector2(195, 34), new Color(0.22f, 0.15f, 0.30f), () => OnSelectPreset(MapPresetId.Large_4v4));
        mapLargeBtnText = mapLargeBtn.GetComponentInChildren<TextMeshProUGUI>();
        mapLargeBtnText.text = "🟣 BÜYÜK (256×256)";

        mapSizeInfoText = CreateText(mapPresetGroup, "MapInfoText", new Vector2(0, -20), new Vector2(600, 22), 11, FontStyle.Normal, new Color(0.4f, 0.9f, 0.6f), "📐 112×112 (12.544 Kare) | 🏰 Üs Mesafesi: ~77m | ⚔️ Erken Temas & Hızlı Akıncı Modu", TextAnchor.MiddleCenter);

        CreateText(mapPresetGroup, "SeedLabel", new Vector2(-120, -42), new Vector2(80, 22), 12, FontStyle.Bold, Color.white, "🎲 Seed:", TextAnchor.MiddleRight);
        seedInputField = CreateInputField(mapPresetGroup, "SeedInput", new Vector2(-30, -42), new Vector2(90, 24), SelectedSeed.ToString());
        seedInputField.onValueChanged.AddListener(OnSeedChanged);
        CreateText(mapPresetGroup, "SeedHint", new Vector2(110, -42), new Vector2(180, 22), 11, FontStyle.Italic, new Color(0.7f, 0.75f, 0.8f), "(0 = Rastgele Harita)", TextAnchor.MiddleLeft);

        // 8. Player Slots Card
        GameObject slotsCard = CardAt(lobbyPanel, "SlotsCard", new Vector2(0, -42), new Vector2(620, 72), UiTheme.WoodDark, true);

        // Slot 1 (Player 1 - Blue)
        p1SlotText = CreateText(slotsCard, "P1Slot", new Vector2(-90, 14), new Vector2(370, 24), 13, FontStyle.Bold, new Color(0.4f, 0.7f, 1f), "👑 Player 1 (Mavi - Host): BAĞLI", TextAnchor.MiddleLeft);
        p1ReadyBadge = CreateText(slotsCard, "P1Badge", new Vector2(210, 14), new Vector2(120, 24), 13, FontStyle.Bold, Color.yellow, "[ BEKLİYOR ]", TextAnchor.MiddleCenter);

        // Slot 2 (Player 2 - Red)
        p2SlotText = CreateText(slotsCard, "P2Slot", new Vector2(-90, -14), new Vector2(370, 24), 13, FontStyle.Bold, new Color(1f, 0.45f, 0.45f), "⚔️ Player 2 (Kırmızı - Client): BEKLENİYOR...", TextAnchor.MiddleLeft);
        p2ReadyBadge = CreateText(slotsCard, "P2Badge", new Vector2(210, -14), new Vector2(120, 24), 13, FontStyle.Bold, Color.gray, "[ BAĞLANMADI ]", TextAnchor.MiddleCenter);

        // 9. Ready Toggle Button (Always dedicated to multiplayer ready toggle)
        readyBtn = CreateButton(lobbyPanel, "ReadyBtn", new Vector2(0, -98), new Vector2(340, 42), new Color(0.85f, 0.45f, 0.15f), () => OnToggleReady());
        readyBtnText = readyBtn.GetComponentInChildren<TextMeshProUGUI>();
        readyBtnText.text = "⚔️ HAZIR OL";

        // 10. Solo Start Button (Dedicated separate button for Host solo testing)
        soloStartBtn = CreateButton(lobbyPanel, "SoloStartBtn", new Vector2(0, -144), new Vector2(300, 30), new Color(0.18f, 0.40f, 0.28f), () => OnSoloStartClicked());
        soloStartBtnText = soloStartBtn.GetComponentInChildren<TextMeshProUGUI>();
        soloStartBtnText.text = "⚡ Tek Başına Başlat (Solo Test Modu)";

        // 11. Fog of War Toggle Button (For Testing / Multiplayer Verification)
        if (Debug.isDebugBuild)
        {
            fogToggleBtn = CreateButton(lobbyPanel, "FogToggleBtn", new Vector2(0, -180), new Vector2(300, 26), new Color(0.22f, 0.26f, 0.35f), () => OnToggleFog());
            fogToggleBtnText = fogToggleBtn.GetComponentInChildren<TextMeshProUGUI>();
            fogToggleBtnText.text = "🌫️ Savaş Sisi: NORMAL";
        }

        // 12. Countdown Display Banner
        countdownText = CreateText(lobbyPanel, "CountdownText", new Vector2(0, -218), new Vector2(600, 32), 19, FontStyle.Bold, new Color(1f, 0.3f, 0.2f), "🔥 OYUN BAŞLIYOR: 3...", TextAnchor.MiddleCenter);
        countdownText.gameObject.SetActive(false);

        // Footer hint
        CreateText(lobbyPanel, "FooterHint", new Vector2(0, -260), new Vector2(640, 20), 11, FontStyle.Normal, new Color(0.5f, 0.55f, 0.6f), "İki oyuncu da hazır verdiğinde oyun başlar.", TextAnchor.MiddleCenter);

        BuildBranding(backdrop); // last: credits and loading cover the lobby card
    }

    // V12: emblem above the lobby card, credits card, and the loading screen (last child, covers the lobby).
    private void BuildBranding(GameObject root)
    {
        var logo = UiTheme.Icon("Logo");
        var top = UiTheme.Rect(root, "Logo", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        top.pivot = new Vector2(0.5f, 1f);
        top.sizeDelta = new Vector2(120f, 120f);
        top.anchoredPosition = new Vector2(0f, -8f);
        var topImg = top.gameObject.AddComponent<Image>();
        topImg.sprite = logo;
        topImg.raycastTarget = false;

        var credits = UiTheme.Panel(root, "Credits", new Vector2(0.25f, 0.1f), new Vector2(0.75f, 0.9f), UiTheme.WoodDark);
        credits.gameObject.SetActive(false);
        var body = Resources.Load<TextAsset>("UI/Credits");
        var text = UiTheme.Text(credits.gameObject, "Text", Vector2.zero, Vector2.one, new Vector2(30f, 50f), new Vector2(-30f, -30f),
            15f, UiTheme.Ivory, body != null ? body.text : "", TextAlignmentOptions.TopLeft);
        text.enableAutoSizing = false;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        Place(UiTheme.Button(credits.gameObject, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "Kapat", UiTheme.ButtonWood,
            () => credits.gameObject.SetActive(false)), new Vector2(0.5f, 0f), new Vector2(160f, 38f), new Vector2(0f, 24f));
        Place(UiTheme.Button(root, "CreditsBtn", new Vector2(1f, 0f), new Vector2(1f, 0f), "Emeği Geçenler", UiTheme.ButtonWood,
            () => credits.gameObject.SetActive(true)), new Vector2(1f, 0f), new Vector2(180f, 38f), new Vector2(-24f, 24f));

        var settings = SettingsPanel.Build(root);
        Place(UiTheme.Button(root, "SettingsBtn", new Vector2(0f, 0f), new Vector2(0f, 0f), "Ayarlar", UiTheme.ButtonWood,
            () => settings.SetActive(true)), new Vector2(0f, 0f), new Vector2(180f, 38f), new Vector2(24f, 24f));

        var load = UiTheme.Panel(root, "Loading", Vector2.zero, Vector2.one, UiTheme.WoodDark);
        loadingScreen = load.gameObject;
        var mark = UiTheme.Rect(loadingScreen, "Logo", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        mark.sizeDelta = new Vector2(300f, 300f);
        mark.anchoredPosition = new Vector2(0f, 70f);
        var markImg = mark.gameObject.AddComponent<Image>();
        markImg.sprite = logo;
        markImg.raycastTarget = false;
        UiTheme.Text(loadingScreen, "Label", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -170f), new Vector2(0f, -110f),
            28f, UiTheme.GoldText, "Harita hazırlanıyor...", TextAlignmentOptions.Center, true);
        loadingScreen.SetActive(false);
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
            titleText.text = isHost ? "⚔️ İKİ MASA — HOST (Player 1 - Mavi) ⚔️" : "⚔️ İKİ MASA — İSTEMCİ (Player 2 - Kırmızı) ⚔️";
        }

        // Update Role Buttons Highlight
        if (hostModeBtn != null && clientModeBtn != null)
        {
            hostModeBtn.interactable = true;
            if (hostBtnText != null) hostBtnText.text = isHost ? "👑 ODA SAHİBİ (Player 1)" : "👑 ODA KUR (Player 1 - Mavi)";
            hostModeBtn.image.color = isHost ? new Color(0.15f, 0.45f, 0.95f) : new Color(0.15f, 0.22f, 0.32f);

            clientModeBtn.interactable = true;
            if (clientBtnText != null) clientBtnText.text = !isHost ? "⚔️ ODADA (Player 2)" : "⚔️ ODAYA KATIL (Player 2 - Kırmızı)";
            clientModeBtn.image.color = !isHost ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.32f, 0.15f, 0.15f);
        }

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
            mapSmallBtn.image.color = isSmall ? new Color(0.18f, 0.55f, 0.32f, 1f) : new Color(0.12f, 0.15f, 0.20f, 0.95f);
            if (mapSmallBtnText != null)
            {
                mapSmallBtnText.text = isSmall ? "✔ KÜÇÜK (112×112)" : "🟢 KÜÇÜK (112×112)";
                mapSmallBtnText.color = isSmall ? Color.white : new Color(0.7f, 0.75f, 0.8f);
            }

            // Medium Preset
            bool isMed = SelectedPresetId == MapPresetId.Medium_2v2;
            mapMediumBtn.image.color = isMed ? new Color(0.65f, 0.50f, 0.15f, 1f) : new Color(0.12f, 0.15f, 0.20f, 0.95f);
            if (mapMediumBtnText != null)
            {
                mapMediumBtnText.text = isMed ? "✔ ORTA (176×176)" : "🟡 ORTA (176×176)";
                mapMediumBtnText.color = isMed ? Color.white : new Color(0.7f, 0.75f, 0.8f);
            }

            // Large Preset
            bool isLarge = SelectedPresetId == MapPresetId.Large_4v4;
            mapLargeBtn.image.color = isLarge ? new Color(0.45f, 0.20f, 0.65f, 1f) : new Color(0.12f, 0.15f, 0.20f, 0.95f);
            if (mapLargeBtnText != null)
            {
                mapLargeBtnText.text = isLarge ? "✔ BÜYÜK (256×256)" : "🟣 BÜYÜK (256×256)";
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
            p1SlotText.text = "👑 Player 1 (Mavi - Host): BAĞLI";
            p1ReadyBadge.text = hReady ? "✔ HAZIR" : "⏳ BEKLİYOR";
            p1ReadyBadge.color = hReady ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.3f);
        }

        // Update Player 2 Slot
        if (p2SlotText != null && p2ReadyBadge != null)
        {
            bool p2Connected = isClientConn || (!isHost && ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost);
            if (p2Connected)
            {
                p2SlotText.text = "⚔️ Player 2 (Kırmızı - Client): BAĞLI";
                p2ReadyBadge.text = cReady ? "✔ HAZIR" : "⏳ BEKLİYOR";
                p2ReadyBadge.color = cReady ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.3f);
            }
            else
            {
                p2SlotText.text = "⚔️ Player 2 (Kırmızı - Client): BEKLENİYOR...";
                p2ReadyBadge.text = "[ BAĞLANMADI ]";
                p2ReadyBadge.color = new Color(0.6f, 0.6f, 0.6f);
            }
        }

        // Update Ready Button (Always dedicated to multiplayer ready toggle)
        if (readyBtn != null && readyBtnText != null)
        {
            bool myReady = isHost ? hReady : cReady;
            readyBtnText.text = myReady ? "✔ HAZIR (İptal Et)" : "⚔️ HAZIR OL";
            readyBtn.image.color = myReady ? new Color(0.2f, 0.65f, 0.3f) : new Color(0.85f, 0.45f, 0.15f);
        }

        // Update Solo Start Button (Only visible to Host when no second player has connected yet)
        if (soloStartBtn != null)
        {
            soloStartBtn.gameObject.SetActive(isHost && !isClientConn);
        }

        // Update Fog Toggle Button
        if (fogToggleBtn != null && fogToggleBtnText != null && FogOfWarManager.Instance != null)
        {
            bool revealAll = FogOfWarManager.Instance.revealAllMap;
            fogToggleBtnText.text = revealAll ? "👁️ Savaş Sisi: TÜM HARİTA AÇIK (Test Modu)" : "🌫️ Savaş Sisi: NORMAL (Fog of War)";
            fogToggleBtn.image.color = revealAll ? new Color(0.18f, 0.55f, 0.4f) : new Color(0.22f, 0.25f, 0.32f);
        }

        // Photon connection status
        if (roomStatusText != null)
        {
            string room = RTSNetworkManager.Instance.roomName;
            bool photonUp = FusionSession.Instance != null && FusionSession.Instance.Runner != null && FusionSession.Instance.Runner.IsRunning;
            if (RTSNetworkManager.Instance.offline)
            {
                roomStatusText.text = "Çevrimdışı mod (-offline): Photon kullanılmıyor.";
                roomStatusText.color = new Color(0.7f, 0.75f, 0.8f);
            }
            else if (isHost)
            {
                roomStatusText.text = photonUp
                    ? (isClientConn ? $"🟢 '{room}' odası açık — Player 2 bağlandı." : $"🌐 '{room}' odası açık — arkadaşın bu kodla katılsın.")
                    : $"🔄 Photon'a bağlanılıyor ('{room}')...";
                roomStatusText.color = photonUp ? new Color(0.35f, 0.9f, 0.5f) : new Color(1f, 0.85f, 0.3f);
            }
            else if (ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost)
            {
                roomStatusText.text = $"🟢 '{room}' odasına bağlandı ({ClientNetworkSync.Instance.currentPingMs:F0} ms)";
                roomStatusText.color = new Color(0.3f, 1f, 0.4f);
            }
            else
            {
                roomStatusText.text = $"🔄 '{room}' odası aranıyor (host henüz açmadıysa bekleniyor)...";
                roomStatusText.color = new Color(1f, 0.85f, 0.3f);
            }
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

    private string EnteredRoom() => roomInputField != null ? roomInputField.text : null;

    private void OnSelectHostMode()
    {
        if (RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.ConfigureHost(EnteredRoom());
        RefreshUI();
    }

    private void OnSelectClientMode()
    {
        if (RTSNetworkManager.Instance == null) return;
        RTSNetworkManager.Instance.ConfigureClient(EnteredRoom());
        RefreshUI();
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
        if (backdrop != null)
        {
            backdrop.SetActive(false);
        }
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
