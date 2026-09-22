using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// LobbyNetworkUI: Professional RTS Match Lobby and Handshake Overlay.
/// Provides:
/// - Explicit Host (Player 1 - Blue) vs Client (Player 2 - Red) role selection.
/// - Dynamic IP/Port configuration for WAN/LAN/VPN (Hamachi, ZeroTier) remote play with friends.
/// - Mutual "Ready" handshake preventing premature game start or desynchronization.
/// - Synchronized 3-second match countdown.
/// </summary>
public class LobbyNetworkUI : MonoBehaviour
{
    public static LobbyNetworkUI Instance { get; private set; }

    private GameObject lobbyPanel;
    private GameObject backdrop;
    private Text titleText;
    private Text subtitleText;

    // Role selection buttons
    private Button hostModeBtn;
    private Button clientModeBtn;
    private Text hostBtnText;
    private Text clientBtnText;

    // Host info & Client input fields
    private GameObject hostConfigGroup;
    private GameObject clientConfigGroup;
    private Text hostIpDisplayText;
    private InputField ipInputField;
    private InputField portInputField;
    private Button connectBtn;
    private Text clientStatusText;

    // Player slots
    private Text p1SlotText;
    private Text p1ReadyBadge;
    private Text p2SlotText;
    private Text p2ReadyBadge;

    // Ready action & Countdown & Fog
    private Button readyBtn;
    private Text readyBtnText;
    private Button fogToggleBtn;
    private Text fogToggleBtnText;
    private Text countdownText;

    // ── Dynamic Map Size & Preset Selection (Section 1, 108) ───────────────
    public static MapPresetId SelectedPresetId = MapPresetId.Small_1v1;
    public static uint SelectedSeed = 42;

    private GameObject mapPresetGroup;
    private Button mapSmallBtn;
    private Button mapMediumBtn;
    private Button mapLargeBtn;
    private Text mapSmallBtnText;
    private Text mapMediumBtnText;
    private Text mapLargeBtnText;
    private Text mapSizeInfoText;
    private InputField seedInputField;

    private Font mainFont;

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
        mainFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (mainFont == null) mainFont = Font.CreateDynamicFontFromOSFont("Arial", 14);

        // Guarantee a dedicated ScreenSpaceOverlay Canvas so the lobby is NEVER parented to a 3D World Canvas (e.g. Town Center health bar)
        GameObject canvasObj = new GameObject("LobbyCanvas_ScreenOverlay");
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999; // Topmost overlay in front of all 3D objects and HUD

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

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
        // F4: Live Cycle Map Size Shortcut in-game or lobby (Section 108, 141)
        if (Input.GetKeyDown(KeyCode.F4))
        {
            CycleMapSizeInGame();
        }

        if (lobbyPanel == null || !lobbyPanel.activeSelf) return;

        // Space / Return / F1: Quick start game in singleplayer or when host is ready
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.F1))
        {
            if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority)
            {
                OnToggleReady();
            }
        }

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
        lobbyPanel = new GameObject("Lobby_CenterPanel");
        lobbyPanel.transform.SetParent(backdrop.transform, false);
        RectTransform pRt = lobbyPanel.AddComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0.5f, 0.5f);
        pRt.anchorMax = new Vector2(0.5f, 0.5f);
        pRt.sizeDelta = new Vector2(680, 680);
        Image pImg = lobbyPanel.AddComponent<Image>();
        pImg.color = new Color(0.10f, 0.12f, 0.15f, 0.98f); // Dark slate
        Outline pOut = lobbyPanel.AddComponent<Outline>();
        pOut.effectColor = new Color(0.78f, 0.62f, 0.25f, 0.95f); // Rich gold border
        pOut.effectDistance = new Vector2(2f, -2f);

        // 3. Header Title
        titleText = CreateText(lobbyPanel, "Title", new Vector2(0, 295), new Vector2(640, 36), 21, FontStyle.Bold, new Color(1f, 0.85f, 0.35f), "⚔️ İKİ MASA — RTS ÇOK OYUNCULU LOBİ ⚔️", TextAnchor.MiddleCenter);
        subtitleText = CreateText(lobbyPanel, "Subtitle", new Vector2(0, 266), new Vector2(640, 20), 12, FontStyle.Normal, new Color(0.75f, 0.78f, 0.82f), "Uzak Bilgisayar (LAN/WAN/VPN) Bağlantısı ve Eş Zamanlı Başlama", TextAnchor.MiddleCenter);

        // 4. Role Selection Buttons Row
        hostModeBtn = CreateButton(lobbyPanel, "HostModeBtn", new Vector2(-155, 222), new Vector2(280, 38), new Color(0.18f, 0.35f, 0.65f), () => OnSelectHostMode());
        hostBtnText = hostModeBtn.GetComponentInChildren<Text>();
        hostBtnText.text = "👑 HOST OL (Player 1 - Mavi)";

        clientModeBtn = CreateButton(lobbyPanel, "ClientModeBtn", new Vector2(155, 222), new Vector2(280, 38), new Color(0.55f, 0.22f, 0.22f), () => OnSelectClientMode());
        clientBtnText = clientModeBtn.GetComponentInChildren<Text>();
        clientBtnText.text = "⚔️ KATIL (Player 2 - Kırmızı)";

        // 5. Host Config Group
        hostConfigGroup = new GameObject("HostConfigGroup");
        hostConfigGroup.transform.SetParent(lobbyPanel.transform, false);
        RectTransform hcRt = hostConfigGroup.AddComponent<RectTransform>();
        hcRt.anchorMin = new Vector2(0.5f, 0.5f);
        hcRt.anchorMax = new Vector2(0.5f, 0.5f);
        hcRt.anchoredPosition = new Vector2(0, 160);
        hcRt.sizeDelta = new Vector2(620, 52);

        hostIpDisplayText = CreateText(hostConfigGroup, "HostIpDisplay", new Vector2(0, 10), new Vector2(600, 26), 14, FontStyle.Bold, new Color(0.35f, 0.9f, 0.5f), "Yerel IP: 127.0.0.1:8765 | Arkadaşınızla bu IP'yi paylaşın", TextAnchor.MiddleCenter);
        CreateText(hostConfigGroup, "HostStatus", new Vector2(0, -14), new Vector2(600, 20), 12, FontStyle.Italic, new Color(0.8f, 0.85f, 0.9f), "İstemci (Player 2) bağlantısı bekleniyor...", TextAnchor.MiddleCenter);

        // 6. Client Config Group
        clientConfigGroup = new GameObject("ClientConfigGroup");
        clientConfigGroup.transform.SetParent(lobbyPanel.transform, false);
        RectTransform ccRt = clientConfigGroup.AddComponent<RectTransform>();
        ccRt.anchorMin = new Vector2(0.5f, 0.5f);
        ccRt.anchorMax = new Vector2(0.5f, 0.5f);
        ccRt.anchoredPosition = new Vector2(0, 160);
        ccRt.sizeDelta = new Vector2(620, 52);

        CreateText(clientConfigGroup, "IpLabel", new Vector2(-210, 8), new Vector2(80, 26), 13, FontStyle.Bold, Color.white, "Host IP:", TextAnchor.MiddleRight);
        ipInputField = CreateInputField(clientConfigGroup, "IpInput", new Vector2(-70, 8), new Vector2(170, 30), "127.0.0.1");

        CreateText(clientConfigGroup, "PortLabel", new Vector2(40, 8), new Vector2(50, 26), 13, FontStyle.Bold, Color.white, "Port:", TextAnchor.MiddleRight);
        portInputField = CreateInputField(clientConfigGroup, "PortInput", new Vector2(105, 8), new Vector2(65, 30), "8765");

        connectBtn = CreateButton(clientConfigGroup, "ConnectBtn", new Vector2(210, 8), new Vector2(110, 32), new Color(0.2f, 0.55f, 0.35f), () => OnConnectClicked());
        Text cbt = connectBtn.GetComponentInChildren<Text>();
        cbt.text = "🔌 Bağlan";

        clientStatusText = CreateText(clientConfigGroup, "ClientStatus", new Vector2(0, -18), new Vector2(600, 20), 12, FontStyle.Italic, new Color(0.9f, 0.8f, 0.3f), "Host IP ve Port girip 'Bağlan' butonuna basın.", TextAnchor.MiddleCenter);

        // 7. Dynamic Map Preset Selection Card (1v1 Support)
        mapPresetGroup = new GameObject("MapPresetCard");
        mapPresetGroup.transform.SetParent(lobbyPanel.transform, false);
        RectTransform mpgRt = mapPresetGroup.AddComponent<RectTransform>();
        mpgRt.anchorMin = new Vector2(0.5f, 0.5f);
        mpgRt.anchorMax = new Vector2(0.5f, 0.5f);
        mpgRt.anchoredPosition = new Vector2(0, 62);
        mpgRt.sizeDelta = new Vector2(620, 120);
        Image mpgImg = mapPresetGroup.AddComponent<Image>();
        mpgImg.color = new Color(0.06f, 0.08f, 0.12f, 0.95f);
        Outline mpgOut = mapPresetGroup.AddComponent<Outline>();
        mpgOut.effectColor = new Color(0.25f, 0.65f, 0.85f, 0.7f);
        mpgOut.effectDistance = new Vector2(1.2f, -1.2f);

        CreateText(mapPresetGroup, "MapCardTitle", new Vector2(0, 42), new Vector2(600, 22), 13, FontStyle.Bold, new Color(0.35f, 0.85f, 1f), "🗺️ HARİTA BOYUTU VE ÖLÇEĞİ (1v1 DİNAMİK SEÇİM)", TextAnchor.MiddleCenter);

        mapSmallBtn = CreateButton(mapPresetGroup, "PresetSmallBtn", new Vector2(-205, 12), new Vector2(195, 34), new Color(0.15f, 0.35f, 0.22f), () => OnSelectPreset(MapPresetId.Small_1v1));
        mapSmallBtnText = mapSmallBtn.GetComponentInChildren<Text>();
        mapSmallBtnText.text = "🟢 KÜÇÜK (112×112)";
        mapSmallBtnText.fontSize = 12;

        mapMediumBtn = CreateButton(mapPresetGroup, "PresetMedBtn", new Vector2(0, 12), new Vector2(195, 34), new Color(0.25f, 0.25f, 0.15f), () => OnSelectPreset(MapPresetId.Medium_2v2));
        mapMediumBtnText = mapMediumBtn.GetComponentInChildren<Text>();
        mapMediumBtnText.text = "🟡 ORTA (176×176)";
        mapMediumBtnText.fontSize = 12;

        mapLargeBtn = CreateButton(mapPresetGroup, "PresetLargeBtn", new Vector2(205, 12), new Vector2(195, 34), new Color(0.22f, 0.15f, 0.30f), () => OnSelectPreset(MapPresetId.Large_4v4));
        mapLargeBtnText = mapLargeBtn.GetComponentInChildren<Text>();
        mapLargeBtnText.text = "🟣 BÜYÜK (256×256)";
        mapLargeBtnText.fontSize = 12;

        mapSizeInfoText = CreateText(mapPresetGroup, "MapInfoText", new Vector2(0, -20), new Vector2(600, 22), 11, FontStyle.Normal, new Color(0.4f, 0.9f, 0.6f), "📐 112×112 (12.544 Kare) | 🏰 Üs Mesafesi: ~77m | ⚔️ Erken Temas & Hızlı Akıncı Modu", TextAnchor.MiddleCenter);

        CreateText(mapPresetGroup, "SeedLabel", new Vector2(-120, -42), new Vector2(80, 22), 12, FontStyle.Bold, Color.white, "🎲 Seed:", TextAnchor.MiddleRight);
        seedInputField = CreateInputField(mapPresetGroup, "SeedInput", new Vector2(-30, -42), new Vector2(90, 24), SelectedSeed.ToString());
        seedInputField.onValueChanged.AddListener(OnSeedChanged);
        CreateText(mapPresetGroup, "SeedHint", new Vector2(110, -42), new Vector2(180, 22), 11, FontStyle.Italic, new Color(0.7f, 0.75f, 0.8f), "(0 = Rastgele Harita)", TextAnchor.MiddleLeft);

        // 8. Player Slots Card
        GameObject slotsCard = new GameObject("SlotsCard");
        slotsCard.transform.SetParent(lobbyPanel.transform, false);
        RectTransform scRt = slotsCard.AddComponent<RectTransform>();
        scRt.anchorMin = new Vector2(0.5f, 0.5f);
        scRt.anchorMax = new Vector2(0.5f, 0.5f);
        scRt.anchoredPosition = new Vector2(0, -42);
        scRt.sizeDelta = new Vector2(620, 72);
        Image scImg = slotsCard.AddComponent<Image>();
        scImg.color = new Color(0.06f, 0.08f, 0.10f, 0.95f);
        Outline scOut = slotsCard.AddComponent<Outline>();
        scOut.effectColor = new Color(0.25f, 0.3f, 0.38f, 0.6f);

        // Slot 1 (Player 1 - Blue)
        p1SlotText = CreateText(slotsCard, "P1Slot", new Vector2(-90, 14), new Vector2(370, 24), 13, FontStyle.Bold, new Color(0.4f, 0.7f, 1f), "👑 Player 1 (Mavi - Host): BAĞLI", TextAnchor.MiddleLeft);
        p1ReadyBadge = CreateText(slotsCard, "P1Badge", new Vector2(210, 14), new Vector2(120, 24), 13, FontStyle.Bold, Color.yellow, "[ BEKLİYOR ]", TextAnchor.MiddleCenter);

        // Slot 2 (Player 2 - Red)
        p2SlotText = CreateText(slotsCard, "P2Slot", new Vector2(-90, -14), new Vector2(370, 24), 13, FontStyle.Bold, new Color(1f, 0.45f, 0.45f), "⚔️ Player 2 (Kırmızı - Client): BEKLENİYOR...", TextAnchor.MiddleLeft);
        p2ReadyBadge = CreateText(slotsCard, "P2Badge", new Vector2(210, -14), new Vector2(120, 24), 13, FontStyle.Bold, Color.gray, "[ BAĞLANMADI ]", TextAnchor.MiddleCenter);

        // 9. Ready Toggle Button
        readyBtn = CreateButton(lobbyPanel, "ReadyBtn", new Vector2(0, -118), new Vector2(340, 44), new Color(0.75f, 0.45f, 0.15f), () => OnToggleReady());
        readyBtnText = readyBtn.GetComponentInChildren<Text>();
        readyBtnText.text = "⚔️ HAZIR OL";
        readyBtnText.fontSize = 16;

        // 10. Fog of War Toggle Button (For Testing / Multiplayer Verification)
        fogToggleBtn = CreateButton(lobbyPanel, "FogToggleBtn", new Vector2(0, -170), new Vector2(340, 30), new Color(0.22f, 0.26f, 0.35f), () => OnToggleFog());
        fogToggleBtnText = fogToggleBtn.GetComponentInChildren<Text>();
        fogToggleBtnText.text = "🌫️ Savaş Sisi: NORMAL";
        fogToggleBtnText.fontSize = 12;

        // 11. Countdown Display Banner
        countdownText = CreateText(lobbyPanel, "CountdownText", new Vector2(0, -215), new Vector2(600, 32), 19, FontStyle.Bold, new Color(1f, 0.3f, 0.2f), "🔥 OYUN BAŞLIYOR: 3...", TextAnchor.MiddleCenter);
        countdownText.gameObject.SetActive(false);

        // Footer hint
        CreateText(lobbyPanel, "FooterHint", new Vector2(0, -260), new Vector2(640, 20), 11, FontStyle.Normal, new Color(0.5f, 0.55f, 0.6f), "İki oyuncu da hazır verdiğinde oyun başlar. (F4: Harita Boyutu Değiştir | F3: Sis Aç/Kapat)", TextAnchor.MiddleCenter);
    }

    public void RefreshUI()
    {
        if (lobbyPanel == null || RTSNetworkManager.Instance == null) return;

        bool isHost = RTSNetworkManager.Instance.IsHostAuthority;
        bool isClientConn = RTSNetworkManager.Instance.isClientConnected;
        bool hReady = RTSNetworkManager.Instance.isHostReady;
        bool cReady = RTSNetworkManager.Instance.isClientReady;

        // Smart Port & Role Detection: Is port 8765 occupied by another process?
        bool portInUseByOther = RTSNetworkManager.Instance.IsPortInUse(8765) &&
                                (UnityLiveStateBridge.Instance == null || !UnityLiveStateBridge.Instance.isServerRunning);

        if (portInUseByOther && isHost)
        {
            // Auto-correct to client mode if port is held by another process
            RTSNetworkManager.Instance.ConfigureClient("127.0.0.1", 8765);
            isHost = false;
        }

        // Header Title reflects process identity
        if (titleText != null)
        {
            titleText.text = isHost ? "⚔️ İKİ MASA — HOST (Player 1 - Mavi) ⚔️" : "⚔️ İKİ MASA — İSTEMCİ (Player 2 - Kırmızı) ⚔️";
        }

        // Toggle role config panels
        if (hostConfigGroup != null) hostConfigGroup.SetActive(isHost);
        if (clientConfigGroup != null) clientConfigGroup.SetActive(!isHost);

        // Update Host IP display
        if (hostIpDisplayText != null && isHost)
        {
            string localIp = RTSNetworkManager.Instance.GetLocalIPAddress();
            int port = RTSNetworkManager.Instance.networkPort;
            hostIpDisplayText.text = $"🌐 Yerel/LAN IP: {localIp}:{port}  (Aynı PC: 127.0.0.1:{port})";
        }

        // Update Role Buttons Highlight & Lock status
        if (hostModeBtn != null && clientModeBtn != null)
        {
            if (portInUseByOther)
            {
                hostModeBtn.interactable = false;
                if (hostBtnText != null) hostBtnText.text = "🔒 HOST MEŞGUL (Port 8765)";
                hostModeBtn.image.color = new Color(0.2f, 0.2f, 0.25f);
            }
            else
            {
                hostModeBtn.interactable = true;
                if (hostBtnText != null) hostBtnText.text = isHost ? "👑 HOST AKTİF (Player 1)" : "👑 HOST OL (Player 1 - Mavi)";
                hostModeBtn.image.color = isHost ? new Color(0.15f, 0.45f, 0.95f) : new Color(0.15f, 0.22f, 0.32f);
            }

            if (clientBtnText != null) clientBtnText.text = !isHost ? "⚔️ İSTEMCİ AKTİF (Player 2)" : "⚔️ KATIL (Player 2 - Kırmızı)";
            clientModeBtn.image.color = !isHost ? new Color(0.95f, 0.25f, 0.25f) : new Color(0.32f, 0.15f, 0.15f);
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

        // Update Ready Button
        if (readyBtn != null && readyBtnText != null)
        {
            bool myReady = isHost ? hReady : cReady;
            if (isHost && !isClientConn)
            {
                readyBtnText.text = "⚔️ OYUNU BAŞLAT (Tek Başına / Space)";
                readyBtn.image.color = new Color(0.2f, 0.65f, 0.3f);
            }
            else
            {
                readyBtnText.text = myReady ? "✔ HAZIR (İptal Et)" : "⚔️ HAZIR OL";
                readyBtn.image.color = myReady ? new Color(0.2f, 0.65f, 0.3f) : new Color(0.85f, 0.45f, 0.15f);
            }
        }

        // Update Fog Toggle Button
        if (fogToggleBtn != null && fogToggleBtnText != null && FogOfWarManager.Instance != null)
        {
            bool revealAll = FogOfWarManager.Instance.revealAllMap;
            fogToggleBtnText.text = revealAll ? "👁️ Savaş Sisi: TÜM HARİTA AÇIK (Test Modu)" : "🌫️ Savaş Sisi: NORMAL (Fog of War)";
            fogToggleBtn.image.color = revealAll ? new Color(0.18f, 0.55f, 0.4f) : new Color(0.22f, 0.25f, 0.32f);
        }

        // Client Connection Status
        if (clientStatusText != null && !isHost)
        {
            if (ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost)
            {
                clientStatusText.text = $"🟢 Host'a Bağlandı! ({RTSNetworkManager.Instance.remoteHostIp}:{RTSNetworkManager.Instance.networkPort} - {ClientNetworkSync.Instance.currentPingMs:F0}ms)";
                clientStatusText.color = new Color(0.3f, 1f, 0.4f);
            }
            else
            {
                clientStatusText.text = "🔴 Host aranıyor / bağlanamadı...";
                clientStatusText.color = new Color(1f, 0.4f, 0.4f);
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

    public void CycleMapSizeInGame()
    {
        if (SelectedPresetId == MapPresetId.Small_1v1)
            SelectedPresetId = MapPresetId.Medium_2v2;
        else if (SelectedPresetId == MapPresetId.Medium_2v2)
            SelectedPresetId = MapPresetId.Large_4v4;
        else
            SelectedPresetId = MapPresetId.Small_1v1;

        Debug.Log($"[LobbyNetworkUI] 🔄 F4 pressed: Map preset switched to {SelectedPresetId}");

        if (MapLifecycleManager.Instance != null)
        {
            uint activeSeed = SelectedSeed == 0 ? 42 : SelectedSeed;
            MatchMapConfig config = new MatchMapConfig
            {
                mapPresetId = SelectedPresetId,
                seed = activeSeed,
                playerCount = 2,
                gameModeId = GameModeId.Mode_1v1
            };
            MapLifecycleManager.Instance.InitializeMap(config);
        }

        RefreshUI();
    }

    private void OnSelectHostMode()
    {
        if (RTSNetworkManager.Instance != null)
        {
            bool portInUseByOther = RTSNetworkManager.Instance.IsPortInUse(8765) &&
                                    (UnityLiveStateBridge.Instance == null || !UnityLiveStateBridge.Instance.isServerRunning);
            if (portInUseByOther)
            {
                Debug.LogWarning("[LobbyNetworkUI] ⚠️ Port 8765 başka bir uygulama (Host) tarafından kullanılıyor. Bu instance istemci olmalıdır.");
                return;
            }

            RTSNetworkManager.Instance.ConfigureHost(8765);
            RefreshUI();
        }
    }

    private void OnSelectClientMode()
    {
        if (RTSNetworkManager.Instance != null)
        {
            string ip = (ipInputField != null && !string.IsNullOrWhiteSpace(ipInputField.text)) ? ipInputField.text : "127.0.0.1";
            int port = (portInputField != null && int.TryParse(portInputField.text, out int p)) ? p : 8765;
            RTSNetworkManager.Instance.ConfigureClient(ip, port);
            if (ClientNetworkSync.Instance != null)
            {
                ClientNetworkSync.Instance.SendJoinRequest();
            }
            RefreshUI();
        }
    }

    private void OnConnectClicked()
    {
        if (RTSNetworkManager.Instance != null)
        {
            string ip = (ipInputField != null && !string.IsNullOrWhiteSpace(ipInputField.text)) ? ipInputField.text : "127.0.0.1";
            int port = (portInputField != null && int.TryParse(portInputField.text, out int p)) ? p : 8765;
            RTSNetworkManager.Instance.ConfigureClient(ip, port);
            if (ClientNetworkSync.Instance != null)
            {
                ClientNetworkSync.Instance.SendJoinRequest();
            }
            RefreshUI();
        }
    }

    private void OnToggleReady()
    {
        if (RTSNetworkManager.Instance == null) return;

        bool isHost = RTSNetworkManager.Instance.IsHostAuthority;
        bool curReady = isHost ? RTSNetworkManager.Instance.isHostReady : RTSNetworkManager.Instance.isClientReady;
        RTSNetworkManager.Instance.SetLocalReady(!curReady);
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
        if (backdrop != null)
        {
            backdrop.SetActive(false);
        }
        Debug.Log($"[LobbyNetworkUI] 🎮 Lobby dismissed. Starting match with Preset: {SelectedPresetId}, Seed: {SelectedSeed}");

        uint activeSeed = SelectedSeed;
        if (activeSeed == 0)
        {
            activeSeed = (uint)UnityEngine.Random.Range(1, 999999);
            SelectedSeed = activeSeed;
        }

        MatchMapConfig matchConfig = new MatchMapConfig
        {
            mapPresetId = SelectedPresetId,
            seed = activeSeed,
            playerCount = 2,
            gameModeId = GameModeId.Mode_1v1
        };

        if (MapLifecycleManager.Instance != null)
        {
            MapLifecycleManager.Instance.InitializeMap(matchConfig);
        }
    }

    // ── UI Factory Helpers ────────────────────────────────────────────────

    private Text CreateText(GameObject parent, string name, Vector2 pos, Vector2 size, int fontSize, FontStyle style, Color col, string text, TextAnchor alignment)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Text t = obj.AddComponent<Text>();
        t.font = mainFont;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = col;
        t.text = text;
        t.alignment = alignment;
        t.raycastTarget = false;

        Outline outl = obj.AddComponent<Outline>();
        outl.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outl.effectDistance = new Vector2(1f, -1f);

        return t;
    }

    private Button CreateButton(GameObject parent, string name, Vector2 pos, Vector2 size, Color bgCol, Action onClick)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = obj.AddComponent<Image>();
        img.color = bgCol;

        Outline outl = obj.AddComponent<Outline>();
        outl.effectColor = new Color(0.9f, 0.8f, 0.4f, 0.8f);
        outl.effectDistance = new Vector2(1.5f, -1.5f);

        Button btn = obj.AddComponent<Button>();
        btn.onClick.AddListener(() => onClick?.Invoke());

        GameObject textObj = new GameObject("Text");
        textObj.transform.SetParent(obj.transform, false);
        RectTransform trt = textObj.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        Text t = textObj.AddComponent<Text>();
        t.font = mainFont;
        t.fontSize = 14;
        t.fontStyle = FontStyle.Bold;
        t.color = Color.white;
        t.alignment = TextAnchor.MiddleCenter;

        Outline tout = textObj.AddComponent<Outline>();
        tout.effectColor = Color.black;
        tout.effectDistance = new Vector2(1f, -1f);

        return btn;
    }

    private InputField CreateInputField(GameObject parent, string name, Vector2 pos, Vector2 size, string defaultText)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = obj.AddComponent<Image>();
        img.color = new Color(0.05f, 0.06f, 0.08f, 0.95f);

        Outline outl = obj.AddComponent<Outline>();
        outl.effectColor = new Color(0.4f, 0.5f, 0.6f, 0.8f);
        outl.effectDistance = new Vector2(1f, -1f);

        InputField input = obj.AddComponent<InputField>();

        GameObject textObj = new GameObject("Text");
        textObj.transform.SetParent(obj.transform, false);
        RectTransform trt = textObj.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(6, 2);
        trt.offsetMax = new Vector2(-6, -2);

        Text t = textObj.AddComponent<Text>();
        t.font = mainFont;
        t.fontSize = 13;
        t.color = Color.white;
        t.alignment = TextAnchor.MiddleLeft;

        input.textComponent = t;
        input.text = defaultText;

        return input;
    }
}
