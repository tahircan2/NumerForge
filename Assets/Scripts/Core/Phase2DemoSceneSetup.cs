using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase2DemoSceneSetup — Auto-populates a blank scene with 3D environment, camera, lights, UI, and game entities.
/// Allows instant testing when running standalone .exe or Unity Editor.
/// </summary>
public class Phase2DemoSceneSetup : MonoBehaviour
{
    public bool isStandaloneClient = false;

    private void Awake()
    {
        SetupCameraAndLighting();
        SetupArenaAndGrid();
        SetupGameManagers();
        SetupUI();
        SpawnDemoEntities();
        if (GridManager.Instance != null)
        {
            GridManager.Instance.RefreshGrid();
        }
    }

    private void SetupCameraAndLighting()
    {
        // 1. Camera setup
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            mainCam = camObj.AddComponent<Camera>();
            camObj.AddComponent<AudioListener>();
        }
        mainCam.transform.position = new Vector3(0, 22, -16);
        mainCam.transform.rotation = Quaternion.Euler(53, 0, 0);
        mainCam.farClipPlane = 1000f;
        mainCam.nearClipPlane = 0.1f;
        mainCam.fieldOfView = 60f;
        mainCam.useOcclusionCulling = false; // Disable occlusion culling to prevent edge-of-screen disappearing
        mainCam.backgroundColor = new Color(0.15f, 0.15f, 0.2f);

        if (mainCam.GetComponent<RTSCameraController>() == null)
        {
            mainCam.gameObject.AddComponent<RTSCameraController>();
        }

        // 2. Directional Light
        Light sun = FindAnyObjectByType<Light>();
        if (sun == null)
        {
            GameObject lightObj = new GameObject("Directional Light");
            sun = lightObj.AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        sun.transform.rotation = Quaternion.Euler(50, -30, 0);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.75f;
    }

    private void SetupArenaAndGrid()
    {
        // Grid Manager
        if (GridManager.Instance == null)
        {
            GameObject gridObj = new GameObject("GridManager");
            gridObj.AddComponent<GridManager>();
        }

        // Pathfinding
        if (Pathfinding.Instance == null)
        {
            GameObject pfObj = new GameObject("Pathfinding");
            pfObj.AddComponent<Pathfinding>();
        }
    }

    private void SetupGameManagers()
    {
        if (FindAnyObjectByType<PlayerEconomy>() == null && PlayerEconomy.Instance == null)
        {
            GameObject econObj = new GameObject("PlayerEconomy");
            econObj.AddComponent<PlayerEconomy>();
        }

        if (FindAnyObjectByType<RTSNetworkManager>() == null && RTSNetworkManager.Instance == null)
        {
            GameObject netObj = new GameObject("RTSNetworkManager");
            netObj.AddComponent<RTSNetworkManager>();
        }

        if (FindAnyObjectByType<NetworkedActionRequest>() == null && NetworkedActionRequest.Instance == null)
        {
            GameObject actObj = new GameObject("NetworkedActionRequest");
            actObj.AddComponent<NetworkedActionRequest>();
        }

        if (FindAnyObjectByType<ClientNetworkSync>() == null && ClientNetworkSync.Instance == null)
        {
            GameObject syncObj = new GameObject("ClientNetworkSync");
            syncObj.AddComponent<ClientNetworkSync>();
        }

        if (FindAnyObjectByType<SelectionManager>() == null && SelectionManager.Instance == null)
        {
            GameObject selObj = new GameObject("SelectionManager");
            selObj.AddComponent<SelectionManager>();
        }

        if (FindAnyObjectByType<GameManager>() == null && GameManager.Instance == null)
        {
            GameObject gmObj = new GameObject("GameManager");
            gmObj.AddComponent<GameManager>();
        }

        // Fog of War
        if (FindAnyObjectByType<FogOfWarManager>() == null && FogOfWarManager.Instance == null)
        {
            GameObject fogObj = new GameObject("FogOfWarManager");
            fogObj.AddComponent<FogOfWarManager>();
        }

        // Age of Empires Visual Polish (Selection rings and 3D architectural decoration)
        if (FindAnyObjectByType<SelectionVisualizer>() == null && SelectionVisualizer.Instance == null)
        {
            GameObject svObj = new GameObject("SelectionVisualizer");
            svObj.AddComponent<SelectionVisualizer>();
        }

        if (FindAnyObjectByType<WorldDecorator>() == null && WorldDecorator.Instance == null)
        {
            GameObject wdObj = new GameObject("WorldDecorator");
            wdObj.AddComponent<WorldDecorator>();
        }

        // World Click Feedback FX & Audio
        if (FindAnyObjectByType<WorldClickFeedback>() == null && WorldClickFeedback.Instance == null)
        {
            GameObject fbObj = new GameObject("WorldClickFeedback");
            fbObj.AddComponent<WorldClickFeedback>();
        }

        // Dynamic Environmental Weather Manager
        if (FindAnyObjectByType<WeatherManager>() == null && WeatherManager.Instance == null)
        {
            GameObject wmObj = new GameObject("WeatherManager");
            wmObj.AddComponent<WeatherManager>();
        }

        // Victory Condition Monitor
        if (FindAnyObjectByType<GameVictoryManager>() == null && GameVictoryManager.Instance == null)
        {
            GameObject vmObj = new GameObject("GameVictoryManager");
            vmObj.AddComponent<GameVictoryManager>();
        }

        // Building Placement Manager
        if (FindAnyObjectByType<BuildingPlacementManager>() == null && BuildingPlacementManager.Instance == null)
        {
            GameObject bpmObj = new GameObject("BuildingPlacementManager");
            bpmObj.AddComponent<BuildingPlacementManager>();
        }

        // Debug / Cheat Manager (Adım 0 / Master Spec Section 99)
        if (FindAnyObjectByType<DebugCheatManager>() == null && DebugCheatManager.Instance == null)
        {
            GameObject dcmObj = new GameObject("DebugCheatManager");
            dcmObj.AddComponent<DebugCheatManager>();
        }

        // Live State Bridge HTTP Server (Faz 4 Adım 4.1 / Master Spec Section 41, 46, 47)
        if (FindAnyObjectByType<UnityLiveStateBridge>() == null && UnityLiveStateBridge.Instance == null)
        {
            GameObject bridgeObj = new GameObject("UnityLiveStateBridge");
            bridgeObj.AddComponent<UnityLiveStateBridge>();
        }

        // Network Lobby UI (Role Selection, Remote IP, Ready Handshake)
        if (FindAnyObjectByType<LobbyNetworkUI>() == null && LobbyNetworkUI.Instance == null)
        {
            GameObject lobbyObj = new GameObject("LobbyNetworkUI");
            lobbyObj.AddComponent<LobbyNetworkUI>();
        }

        // Dynamic Map Lifecycle & Visual Builder (Section 106, 141)
        if (FindAnyObjectByType<MapLifecycleManager>() == null && MapLifecycleManager.Instance == null)
        {
            GameObject mlmObj = new GameObject("MapLifecycleManager");
            mlmObj.AddComponent<MapLifecycleManager>();
        }

        if (FindAnyObjectByType<MapVisualBuilder>() == null && MapVisualBuilder.Instance == null)
        {
            GameObject mvbObj = new GameObject("MapVisualBuilder");
            mvbObj.AddComponent<MapVisualBuilder>();
        }
    }

    private Text CreateTextElement(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, int fontSize, Color color, string defaultText, TextAnchor alignment = TextAnchor.MiddleLeft, bool raycastTarget = false)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        Text txt = obj.AddComponent<Text>();
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", fontSize);
        txt.fontSize = fontSize;
        txt.fontStyle = FontStyle.Bold;
        txt.color = color;
        txt.text = defaultText;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Truncate;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize = Mathf.Max(9, fontSize - 4);
        txt.resizeTextMaxSize = fontSize;
        txt.raycastTarget = raycastTarget;

        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        return txt;
    }

    private Text CreateResourcePill(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color pillBorderCol, Color textCol, string defaultText)
    {
        GameObject pill = new GameObject($"{name}_Pill");
        pill.transform.SetParent(parent.transform, false);
        RectTransform prt = pill.AddComponent<RectTransform>();
        prt.anchorMin = anchorMin;
        prt.anchorMax = anchorMax;
        prt.offsetMin = new Vector2(2, 3);
        prt.offsetMax = new Vector2(-2, -3);

        Image pBg = pill.AddComponent<Image>();
        pBg.color = new Color(0.08f, 0.07f, 0.06f, 0.92f); // Dark slate plate

        Outline pOut = pill.AddComponent<Outline>();
        pOut.effectColor = pillBorderCol;
        pOut.effectDistance = new Vector2(1f, -1f);

        Text txt = CreateTextElement(pill, name, Vector2.zero, Vector2.one, new Vector2(4, 1), new Vector2(-4, -1), 13, textCol, defaultText, TextAnchor.MiddleCenter);
        return txt;
    }

    private void SetupUI()
    {
        // 0. Ensure EventSystem with InputSystemUIInputModule exists for UI button clicking
        if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<UnityEngine.EventSystems.EventSystem>();
            esObj.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        AoEHUDManager existingAoE = FindAnyObjectByType<AoEHUDManager>();
        if (existingAoE != null) Destroy(existingAoE.gameObject);
        GameObject existingCanvas = GameObject.Find("RTS_Canvas");
        if (existingCanvas != null) Destroy(existingCanvas);

        GameObject canvasObj = new GameObject("RTS_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        AoEHUDManager aoeHud = canvasObj.AddComponent<AoEHUDManager>();

        // ══════════════════════════════════════════════════════════════════
        // 1. TOP MEDIEVAL RESOURCE RIBBON (Age of Empires Style)
        // ══════════════════════════════════════════════════════════════════
        GameObject topRibbon = new GameObject("AoE_TopRibbon");
        topRibbon.transform.SetParent(canvasObj.transform, false);
        RectTransform topRT = topRibbon.AddComponent<RectTransform>();
        topRT.anchorMin = new Vector2(0f, 0.93f);
        topRT.anchorMax = new Vector2(1f, 1f);
        topRT.offsetMin = Vector2.zero;
        topRT.offsetMax = Vector2.zero;

        Image topBg = topRibbon.AddComponent<Image>();
        topBg.color = new Color(0.11f, 0.08f, 0.05f, 0.95f); // Dark oak wood

        // Golden bottom edge
        GameObject topBorder = new GameObject("TopBorderLine");
        topBorder.transform.SetParent(topRibbon.transform, false);
        RectTransform tbRT = topBorder.AddComponent<RectTransform>();
        tbRT.anchorMin = new Vector2(0f, 0f);
        tbRT.anchorMax = new Vector2(1f, 0.05f);
        tbRT.offsetMin = Vector2.zero;
        tbRT.offsetMax = Vector2.zero;
        Image tbImg = topBorder.AddComponent<Image>();
        tbImg.color = new Color(0.85f, 0.72f, 0.35f, 0.9f); // Gold filigree trim

        // High-contrast, bordered resource pill cards
        Text foodT = CreateResourcePill(topRibbon, "FoodText", new Vector2(0.005f, 0.08f), new Vector2(0.100f, 0.92f), new Color(0.95f, 0.5f, 0.3f, 0.8f), new Color(1f, 0.85f, 0.75f), "Food: 200");
        Text woodT = CreateResourcePill(topRibbon, "WoodText", new Vector2(0.103f, 0.08f), new Vector2(0.198f, 0.92f), new Color(0.45f, 0.85f, 0.45f, 0.8f), new Color(0.85f, 1f, 0.85f), "Wood: 200");
        Text goldT = CreateResourcePill(topRibbon, "GoldText", new Vector2(0.201f, 0.08f), new Vector2(0.296f, 0.92f), new Color(1f, 0.85f, 0.2f, 0.8f), new Color(1f, 0.92f, 0.55f), "Gold: 100");
        Text essT = CreateResourcePill(topRibbon, "EssenceText", new Vector2(0.299f, 0.08f), new Vector2(0.394f, 0.92f), new Color(0.85f, 0.45f, 1f, 0.8f), new Color(0.95f, 0.75f, 1f), "Essence: 0");
        Text popT = CreateResourcePill(topRibbon, "PopText", new Vector2(0.397f, 0.08f), new Vector2(0.485f, 0.92f), new Color(0.4f, 0.75f, 1f, 0.8f), new Color(0.85f, 0.95f, 1f), "Pop: 1/20");
        Text ageT = CreateResourcePill(topRibbon, "AgeText", new Vector2(0.488f, 0.08f), new Vector2(0.615f, 0.92f), new Color(1f, 0.8f, 0.3f, 0.9f), new Color(1f, 0.9f, 0.6f), "Age I (Ancient)");
        Text weatherT = CreateResourcePill(topRibbon, "WeatherText", new Vector2(0.618f, 0.08f), new Vector2(0.745f, 0.92f), new Color(0.3f, 0.85f, 1f, 0.8f), new Color(0.75f, 0.95f, 1f), "☀️ Clear (1.0x)");
        Text netT = CreateResourcePill(topRibbon, "NetStatusText", new Vector2(0.748f, 0.08f), new Vector2(0.880f, 0.92f), new Color(0.2f, 0.6f, 0.8f, 0.8f), new Color(0.85f, 0.95f, 1f), "👑 HOST :8765");

        // Interactive Scoreboard Table Button [ 📊 Tablo (TAB) ]
        GameObject tableBtnObj = new GameObject("Scoreboard_TopBtn");
        tableBtnObj.transform.SetParent(topRibbon.transform, false);
        RectTransform tbtnRT = tableBtnObj.AddComponent<RectTransform>();
        tbtnRT.anchorMin = new Vector2(0.883f, 0.08f);
        tbtnRT.anchorMax = new Vector2(0.995f, 0.92f);
        tbtnRT.offsetMin = new Vector2(2, 3);
        tbtnRT.offsetMax = new Vector2(-2, -3);

        Image tbtnBg = tableBtnObj.AddComponent<Image>();
        tbtnBg.color = new Color(0.20f, 0.16f, 0.10f, 0.95f);
        Outline tbtnOut = tableBtnObj.AddComponent<Outline>();
        tbtnOut.effectColor = new Color(0.85f, 0.72f, 0.35f, 0.9f);
        tbtnOut.effectDistance = new Vector2(1f, -1f);

        Button tbtn = tableBtnObj.AddComponent<Button>();
        tbtn.targetGraphic = tbtnBg;
        ColorBlock tcb = tbtn.colors;
        tcb.normalColor = Color.white;
        tcb.highlightedColor = new Color(1.2f, 1.1f, 0.8f);
        tcb.pressedColor = new Color(0.6f, 0.5f, 0.3f);
        tbtn.colors = tcb;
        tbtn.onClick.AddListener(() =>
        {
            if (MatchScoreboardUI.Instance != null) MatchScoreboardUI.Instance.ToggleScoreboard();
        });
        CreateTextElement(tableBtnObj, "BtnText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 13, new Color(1f, 0.9f, 0.5f), "📊 Tablo [TAB]", TextAnchor.MiddleCenter);

        aoeHud.foodText = foodT;
        aoeHud.woodText = woodT;
        aoeHud.goldText = goldT;
        aoeHud.essenceText = essT;
        aoeHud.popText = popT;
        aoeHud.ageText = ageT;
        aoeHud.weatherText = weatherT;
        aoeHud.networkStatusText = netT;

        // ══════════════════════════════════════════════════════════════════
        // 2. BOTTOM COMMAND DECK (Age of Empires Console)
        // ══════════════════════════════════════════════════════════════════
        GameObject deckObj = new GameObject("AoE_BottomDeck");
        deckObj.transform.SetParent(canvasObj.transform, false);
        RectTransform deckRT = deckObj.AddComponent<RectTransform>();
        deckRT.anchorMin = new Vector2(0f, 0f);
        deckRT.anchorMax = new Vector2(0.72f, 0.28f);
        deckRT.offsetMin = Vector2.zero;
        deckRT.offsetMax = Vector2.zero;

        Image deckBg = deckObj.AddComponent<Image>();
        deckBg.color = new Color(0.10f, 0.08f, 0.06f, 0.96f); // Medieval dark iron/wood

        // Golden top border
        GameObject deckBorder = new GameObject("DeckBorderLine");
        deckBorder.transform.SetParent(deckObj.transform, false);
        RectTransform dbRT = deckBorder.AddComponent<RectTransform>();
        dbRT.anchorMin = new Vector2(0f, 0.97f);
        dbRT.anchorMax = new Vector2(1f, 1f);
        dbRT.offsetMin = Vector2.zero;
        dbRT.offsetMax = Vector2.zero;
        Image dbImg = deckBorder.AddComponent<Image>();
        dbImg.color = new Color(0.85f, 0.72f, 0.35f, 0.9f);

        // ── A. Left: MiniMap Panel (0.012 to 0.21) ──
        GameObject mmFrame = new GameObject("MiniMap_Frame");
        mmFrame.transform.SetParent(deckObj.transform, false);
        RectTransform mmRT = mmFrame.AddComponent<RectTransform>();
        mmRT.anchorMin = new Vector2(0.012f, 0.05f);
        mmRT.anchorMax = new Vector2(0.21f, 0.95f);
        mmRT.offsetMin = Vector2.zero;
        mmRT.offsetMax = Vector2.zero;

        Image mmBg = mmFrame.AddComponent<Image>();
        mmBg.color = new Color(0.18f, 0.16f, 0.12f, 1f); // Parchment tone
        Outline mmOut = mmFrame.AddComponent<Outline>();
        mmOut.effectColor = new Color(0.85f, 0.72f, 0.35f, 0.8f);
        mmOut.effectDistance = new Vector2(1.5f, -1.5f);

        GameObject mmRawObj = new GameObject("MiniMap_RawImage");
        mmRawObj.transform.SetParent(mmFrame.transform, false);
        RectTransform mmRawRT = mmRawObj.AddComponent<RectTransform>();
        mmRawRT.anchorMin = Vector2.zero;
        mmRawRT.anchorMax = Vector2.one;
        mmRawRT.offsetMin = new Vector2(4, 4);
        mmRawRT.offsetMax = new Vector2(-4, -4);
        RawImage mmRaw = mmRawObj.AddComponent<RawImage>();
        mmRaw.raycastTarget = true;

        // Viewport box (disable raycastTarget so clicks pass through to minimap)
        GameObject vpBox = new GameObject("CameraViewportBox");
        vpBox.transform.SetParent(mmFrame.transform, false);
        RectTransform vpRT = vpBox.AddComponent<RectTransform>();
        vpRT.sizeDelta = new Vector2(28, 28);
        Image vpImg = vpBox.AddComponent<Image>();
        vpImg.color = new Color(1f, 1f, 1f, 0.45f);
        vpImg.raycastTarget = false;

        MiniMapController mmCtrl = mmRawObj.AddComponent<MiniMapController>();
        mmCtrl.miniMapRect = mmRawRT;
        mmCtrl.miniMapImage = mmRaw;
        mmCtrl.cameraViewportBox = vpRT;

        // ── B. Middle: Selection Card (0.22 to 0.64) ──
        GameObject selCard = new GameObject("SelectionCard_Panel");
        selCard.transform.SetParent(deckObj.transform, false);
        RectTransform scRT = selCard.AddComponent<RectTransform>();
        scRT.anchorMin = new Vector2(0.22f, 0.05f);
        scRT.anchorMax = new Vector2(0.64f, 0.95f);
        scRT.offsetMin = Vector2.zero;
        scRT.offsetMax = Vector2.zero;

        Image scBg = selCard.AddComponent<Image>();
        scBg.color = new Color(0.12f, 0.10f, 0.08f, 0.96f);
        Outline scOut = selCard.AddComponent<Outline>();
        scOut.effectColor = new Color(0.75f, 0.62f, 0.35f, 0.85f);
        scOut.effectDistance = new Vector2(1.5f, -1.5f);

        // Titles (0.76 to 0.98)
        Text selTitle = CreateTextElement(selCard, "SelTitle", new Vector2(0.03f, 0.81f), new Vector2(0.97f, 0.98f), Vector2.zero, Vector2.zero, 16, new Color(1f, 0.92f, 0.55f), "No Unit Selected", TextAnchor.MiddleLeft);
        Text selSub = CreateTextElement(selCard, "SelSubtitle", new Vector2(0.03f, 0.68f), new Vector2(0.97f, 0.81f), Vector2.zero, Vector2.zero, 12, new Color(0.85f, 0.85f, 0.9f), "Click or drag units to command", TextAnchor.MiddleLeft);

        // Health Bar Slider (0.52 to 0.65)
        GameObject hbObj = new GameObject("Sel_HealthBar");
        hbObj.transform.SetParent(selCard.transform, false);
        RectTransform hbRT = hbObj.AddComponent<RectTransform>();
        hbRT.anchorMin = new Vector2(0.03f, 0.52f);
        hbRT.anchorMax = new Vector2(0.68f, 0.65f);
        hbRT.offsetMin = Vector2.zero;
        hbRT.offsetMax = Vector2.zero;

        Image hbBg = hbObj.AddComponent<Image>();
        hbBg.color = new Color(0.05f, 0.05f, 0.05f, 0.9f);
        Outline hbOut = hbObj.AddComponent<Outline>();
        hbOut.effectColor = new Color(0.3f, 0.3f, 0.3f, 0.8f);
        hbOut.effectDistance = new Vector2(1f, -1f);

        GameObject fillArea = new GameObject("FillArea");
        fillArea.transform.SetParent(hbObj.transform, false);
        RectTransform faRT = fillArea.AddComponent<RectTransform>();
        faRT.anchorMin = Vector2.zero;
        faRT.anchorMax = Vector2.one;
        faRT.offsetMin = Vector2.zero;
        faRT.offsetMax = Vector2.zero;

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fRT = fill.AddComponent<RectTransform>();
        fRT.sizeDelta = Vector2.zero;
        Image fillImg = fill.AddComponent<Image>();
        fillImg.color = new Color(0.2f, 0.85f, 0.3f);

        Slider hpSlider = hbObj.AddComponent<Slider>();
        hpSlider.targetGraphic = fillImg;
        hpSlider.fillRect = fRT;

        Text hpTxt = CreateTextElement(selCard, "HPText", new Vector2(0.70f, 0.52f), new Vector2(0.97f, 0.65f), Vector2.zero, Vector2.zero, 12, Color.white, "");

        // Telemetry lines (distinct, non-overlapping rows)
        Text statsTxt = CreateTextElement(selCard, "CombatStats", new Vector2(0.03f, 0.35f), new Vector2(0.97f, 0.49f), Vector2.zero, Vector2.zero, 13, new Color(0.95f, 0.92f, 0.80f), "—", TextAnchor.MiddleLeft);
        Text valTxt = CreateTextElement(selCard, "ValueStats", new Vector2(0.03f, 0.19f), new Vector2(0.97f, 0.33f), Vector2.zero, Vector2.zero, 13, new Color(1f, 0.85f, 0.35f), "—", TextAnchor.MiddleLeft);
        Text statTxt = CreateTextElement(selCard, "UnitStatus", new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.17f), Vector2.zero, Vector2.zero, 12, new Color(0.6f, 0.95f, 0.65f), "Awaiting command", TextAnchor.MiddleLeft);

        aoeHud.selectionTitleText = selTitle;
        aoeHud.selectionSubtitleText = selSub;
        aoeHud.healthSlider = hpSlider;
        aoeHud.healthFillImage = fillImg;
        aoeHud.healthStatsText = hpTxt;
        aoeHud.combatStatsText = statsTxt;
        aoeHud.arithmeticValueText = valTxt;
        aoeHud.unitStatusText = statTxt;

        // ── C. Right: 3x3 Production Grid (0.65 to 0.99) ──
        GameObject gridArea = new GameObject("AoE_CommandGrid");
        gridArea.transform.SetParent(deckObj.transform, false);
        RectTransform gridRT = gridArea.AddComponent<RectTransform>();
        gridRT.anchorMin = new Vector2(0.65f, 0.05f);
        gridRT.anchorMax = new Vector2(0.99f, 0.95f);
        gridRT.offsetMin = Vector2.zero;
        gridRT.offsetMax = Vector2.zero;

        GridLayoutGroup glg = gridArea.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(96, 56);
        glg.spacing = new Vector2(6, 6);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 3;

        aoeHud.commandGridContainer = gridArea.transform;

        // ══════════════════════════════════════════════════════════════════
        // 3. REAL-TIME MATCH SCOREBOARD TABLE (Toggleable with TAB)
        // ══════════════════════════════════════════════════════════════════
        canvasObj.AddComponent<MatchScoreboardUI>().Initialize(canvasObj);

        // ══════════════════════════════════════════════════════════════════
        // 4. AI COMMANDER HITL PANEL (Positioned Mid-Right)
        // ══════════════════════════════════════════════════════════════════
        SetupAiCommanderUI(canvasObj);
    }

    private void SetupAiCommanderUI(GameObject canvasObj)
    {
        // AI Commander Container Panel (Mid-Right HUD card, completely non-overlapping)
        GameObject aiPanelObj = new GameObject("AICommander_Panel");
        aiPanelObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rt = aiPanelObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.73f, 0.30f);
        rt.anchorMax = new Vector2(0.99f, 0.92f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image bg = aiPanelObj.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.09f, 0.15f, 0.94f); // Deep navy translucent
        bg.raycastTarget = true;

        // Golden top border
        GameObject aiBorder = new GameObject("AIBorderLine");
        aiBorder.transform.SetParent(aiPanelObj.transform, false);
        RectTransform aibRT = aiBorder.AddComponent<RectTransform>();
        aibRT.anchorMin = new Vector2(0f, 0.98f);
        aibRT.anchorMax = new Vector2(1f, 1f);
        aibRT.offsetMin = Vector2.zero;
        aibRT.offsetMax = Vector2.zero;
        Image aibImg = aiBorder.AddComponent<Image>();
        aibImg.color = new Color(0.3f, 0.85f, 1f, 0.9f);

        // Header Title
        CreateTextElement(aiPanelObj, "AI_Title", new Vector2(0.04f, 0.91f), new Vector2(0.96f, 0.98f), Vector2.zero, Vector2.zero, 14, new Color(0.3f, 0.85f, 1f), "⚡ AI COMMANDER PLAN [HITL]", TextAnchor.MiddleLeft, false);

        // Query Input Field (Adım 4.3)
        GameObject inputObj = new GameObject("AI_QueryInput");
        inputObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform inputRT = inputObj.AddComponent<RectTransform>();
        inputRT.anchorMin = new Vector2(0.04f, 0.81f);
        inputRT.anchorMax = new Vector2(0.74f, 0.89f);
        inputRT.offsetMin = Vector2.zero;
        inputRT.offsetMax = Vector2.zero;

        Image inputBg = inputObj.AddComponent<Image>();
        inputBg.color = new Color(0.04f, 0.07f, 0.12f, 0.95f);
        Outline inputOut = inputObj.AddComponent<Outline>();
        inputOut.effectColor = new Color(0.25f, 0.55f, 0.85f, 0.6f);
        inputOut.effectDistance = new Vector2(1f, -1f);

        InputField inputField = inputObj.AddComponent<InputField>();

        GameObject phObj = new GameObject("Placeholder");
        phObj.transform.SetParent(inputObj.transform, false);
        RectTransform phRT = phObj.AddComponent<RectTransform>();
        phRT.anchorMin = Vector2.zero;
        phRT.anchorMax = Vector2.one;
        phRT.offsetMin = new Vector2(8, 2);
        phRT.offsetMax = new Vector2(-8, -2);
        Text phText = phObj.AddComponent<Text>();
        phText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (phText.font == null) phText.font = Font.CreateDynamicFontFromOSFont("Arial", 11);
        phText.fontSize = 11;
        phText.color = new Color(0.5f, 0.6f, 0.7f, 0.8f);
        phText.text = "Ask AI Commander...";
        phText.alignment = TextAnchor.MiddleLeft;

        GameObject itObj = new GameObject("Text");
        itObj.transform.SetParent(inputObj.transform, false);
        RectTransform itRT = itObj.AddComponent<RectTransform>();
        itRT.anchorMin = Vector2.zero;
        itRT.anchorMax = Vector2.one;
        itRT.offsetMin = new Vector2(8, 2);
        itRT.offsetMax = new Vector2(-8, -2);
        Text itText = itObj.AddComponent<Text>();
        itText.font = phText.font;
        itText.fontSize = 11;
        itText.color = Color.white;
        itText.alignment = TextAnchor.MiddleLeft;

        inputField.textComponent = itText;
        inputField.placeholder = phText;

        // Ask Button (Adım 4.3)
        GameObject askBtnObj = new GameObject("Ask_Button");
        askBtnObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform askRT = askBtnObj.AddComponent<RectTransform>();
        askRT.anchorMin = new Vector2(0.76f, 0.81f);
        askRT.anchorMax = new Vector2(0.96f, 0.89f);
        askRT.offsetMin = Vector2.zero;
        askRT.offsetMax = Vector2.zero;

        Image askImg = askBtnObj.AddComponent<Image>();
        askImg.color = new Color(0.2f, 0.5f, 0.85f, 1f); // Vibrant tactical blue
        askImg.raycastTarget = true;

        Button askBtn = askBtnObj.AddComponent<Button>();
        askBtn.targetGraphic = askImg;
        CreateTextElement(askBtnObj, "AskText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 11, Color.white, "⚡ ASK", TextAnchor.MiddleCenter, false);

        // Summary Text Card
        GameObject sumCard = new GameObject("AI_SummaryCard");
        sumCard.transform.SetParent(aiPanelObj.transform, false);
        RectTransform sumRT = sumCard.AddComponent<RectTransform>();
        sumRT.anchorMin = new Vector2(0.04f, 0.66f);
        sumRT.anchorMax = new Vector2(0.96f, 0.79f);
        sumRT.offsetMin = Vector2.zero;
        sumRT.offsetMax = Vector2.zero;
        Image sumBg = sumCard.AddComponent<Image>();
        sumBg.color = new Color(0.03f, 0.05f, 0.09f, 0.85f);
        Outline sumOut = sumCard.AddComponent<Outline>();
        sumOut.effectColor = new Color(0.2f, 0.4f, 0.6f, 0.5f);
        sumOut.effectDistance = new Vector2(1f, -1f);

        Text summaryText = CreateTextElement(sumCard, "AI_Summary", Vector2.zero, Vector2.one, new Vector2(8, 4), new Vector2(-8, -4), 11, Color.white, "Ask AI Commander a tactical question above.", TextAnchor.MiddleLeft, false);

        // Status Indicators (Confidence & Threat)
        Text confText = CreateTextElement(aiPanelObj, "AI_Confidence", new Vector2(0.04f, 0.58f), new Vector2(0.48f, 0.64f), Vector2.zero, Vector2.zero, 11, Color.yellow, "Confidence: --", TextAnchor.MiddleLeft, false);
        Text threatText = CreateTextElement(aiPanelObj, "AI_Threat", new Vector2(0.52f, 0.58f), new Vector2(0.96f, 0.64f), Vector2.zero, Vector2.zero, 11, new Color(1f, 0.45f, 0.45f), "Threat: --", TextAnchor.MiddleLeft, false);

        // Actions Container (Scroll / Vertical area)
        GameObject actionsArea = new GameObject("AI_ActionsContainer");
        actionsArea.transform.SetParent(aiPanelObj.transform, false);
        RectTransform actionsRT = actionsArea.AddComponent<RectTransform>();
        actionsRT.anchorMin = new Vector2(0.04f, 0.17f);
        actionsRT.anchorMax = new Vector2(0.96f, 0.56f);
        actionsRT.offsetMin = Vector2.zero;
        actionsRT.offsetMax = Vector2.zero;

        VerticalLayoutGroup layout = actionsArea.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        // APPROVE Button
        GameObject approveBtnObj = new GameObject("Approve_Button");
        approveBtnObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform approveRT = approveBtnObj.AddComponent<RectTransform>();
        approveRT.anchorMin = new Vector2(0.04f, 0.03f);
        approveRT.anchorMax = new Vector2(0.48f, 0.14f);
        approveRT.offsetMin = Vector2.zero;
        approveRT.offsetMax = Vector2.zero;

        Image approveImg = approveBtnObj.AddComponent<Image>();
        approveImg.color = new Color(0.18f, 0.65f, 0.28f, 1f); // Emerald green
        approveImg.raycastTarget = true;

        Button approveBtn = approveBtnObj.AddComponent<Button>();
        approveBtn.targetGraphic = approveImg;
        ColorBlock aColors = approveBtn.colors;
        aColors.normalColor = Color.white;
        aColors.highlightedColor = new Color(0.3f, 0.85f, 0.4f, 1f);
        aColors.pressedColor = new Color(0.12f, 0.5f, 0.2f, 1f);
        aColors.selectedColor = Color.white;
        approveBtn.colors = aColors;

        CreateTextElement(approveBtnObj, "ApproveText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 13, Color.white, "✔ APPROVE", TextAnchor.MiddleCenter, false);

        // REJECT Button
        GameObject rejectBtnObj = new GameObject("Reject_Button");
        rejectBtnObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform rejectRT = rejectBtnObj.AddComponent<RectTransform>();
        rejectRT.anchorMin = new Vector2(0.52f, 0.03f);
        rejectRT.anchorMax = new Vector2(0.96f, 0.14f);
        rejectRT.offsetMin = Vector2.zero;
        rejectRT.offsetMax = Vector2.zero;

        Image rejectImg = rejectBtnObj.AddComponent<Image>();
        rejectImg.color = new Color(0.75f, 0.2f, 0.2f, 1f); // Crimson red
        rejectImg.raycastTarget = true;

        Button rejectBtn = rejectBtnObj.AddComponent<Button>();
        rejectBtn.targetGraphic = rejectImg;
        ColorBlock rColors = rejectBtn.colors;
        rColors.normalColor = Color.white;
        rColors.highlightedColor = new Color(0.95f, 0.35f, 0.35f, 1f);
        rColors.pressedColor = new Color(0.55f, 0.1f, 0.1f, 1f);
        rColors.selectedColor = Color.white;
        rejectBtn.colors = rColors;

        CreateTextElement(rejectBtnObj, "RejectText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 13, Color.white, "✖ REJECT", TextAnchor.MiddleCenter, false);

        // Attach and wire AiCommanderPanel component
        AiCommanderPanel panel = aiPanelObj.AddComponent<AiCommanderPanel>();
        panel.Initialize(aiPanelObj, summaryText, confText, threatText, actionsArea.transform, approveBtn, rejectBtn, null, inputField, askBtn, null);

        // Ensure Player 1 starts with ample resources so BUILD, RESEARCH, and CAST_OPERATION are immediately testable
        if (PlayerEconomy.Instance != null)
        {
            PlayerEconomy.Instance.player1Economy.food = 400;
            PlayerEconomy.Instance.player1Economy.wood = 400;
            PlayerEconomy.Instance.player1Economy.gold = 250;
            PlayerEconomy.Instance.player1Economy.numberEssence = 60;
            PlayerEconomy.Instance.NotifyResourcesChanged();
        }

        // Show initial demonstration plan for HITL approval (Faz 3 Adım 3.2: CAST_OPERATION DERIVATIVE)
        var demoPlan = new ActionPlanData
        {
            summary = "Cast DERIVATIVE on hostile Cavalry to neutralize high combat damage.",
            confidence = 0.95f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "CAST_OPERATION",
                    operationType = "DERIVATIVE",
                    operationValue = 0,
                    targetUnitId = "Player2_Cavalry",
                    description = "Cast DERIVATIVE on enemy Cavalry (Resets Value 8 -> 0, reducing damage to 0.5x)"
                }
            }
        };
        panel.ShowPlan(demoPlan, "Player1");
    }

    private void SpawnDemoEntities()
    {
        // Player 1 TownCenter (Blue)
        GameObject tc1Obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tc1Obj.name = "Player1_TownCenter";
        tc1Obj.transform.position = new Vector3(-8, 1, -8);
        tc1Obj.transform.localScale = new Vector3(3, 2, 3);
        tc1Obj.GetComponent<Renderer>().material = GetColoredMaterial(Color.blue);

        TownCenter tc1 = tc1Obj.AddComponent<TownCenter>();
        tc1.teamId = "Player1";
        tc1Obj.AddComponent<NetworkedBuilding>();

        // Player 1 Worker
        GameObject w1Obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        w1Obj.name = "Player1_Worker";
        w1Obj.transform.position = new Vector3(-6, 1, -6);
        w1Obj.GetComponent<Renderer>().material = GetColoredMaterial(Color.cyan);

        WorkerUnit w1 = w1Obj.AddComponent<WorkerUnit>();
        w1.unitId = "Player1_Worker";
        w1.teamId = "Player1";
        w1Obj.AddComponent<NetworkedUnit>();

        // Player 1 Spearman (Contesting the Center Obelisk and providing line-of-sight)
        GameObject sp1Obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        sp1Obj.name = "Player1_Spearman";
        sp1Obj.transform.position = new Vector3(-1.8f, 1, -1.8f);
        sp1Obj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.2f, 0.6f, 0.95f));

        Unit sp1 = sp1Obj.AddComponent<Unit>();
        sp1.unitId = "Player1_Spearman";
        sp1.teamId = "Player1";
        sp1.unitType = UnitType.Spearman;
        sp1.counterType = CounterType.Spear;
        sp1.maxHealth = 120;
        sp1.currentHealth = 120;
        sp1.attackDamage = 12;
        sp1.armor = 2;
        sp1.unitValue = 5;
        sp1Obj.AddComponent<NetworkedUnit>();

        // Player 1 Barracks (Blue)
        GameObject bk1Obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bk1Obj.name = "Player1_Barracks";
        bk1Obj.transform.position = new Vector3(-3.5f, 1, -8f);
        bk1Obj.transform.localScale = new Vector3(2.5f, 2f, 2.5f);
        bk1Obj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.2f, 0.4f, 0.8f));

        Barracks bk1 = bk1Obj.AddComponent<Barracks>();
        bk1.teamId = "Player1";
        bk1Obj.AddComponent<NetworkedBuilding>();

        // Player 2 TownCenter (Red)
        GameObject tc2Obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tc2Obj.name = "Player2_TownCenter";
        tc2Obj.transform.position = new Vector3(8, 1, 8);
        tc2Obj.transform.localScale = new Vector3(3, 2, 3);
        tc2Obj.GetComponent<Renderer>().material = GetColoredMaterial(Color.red);

        TownCenter tc2 = tc2Obj.AddComponent<TownCenter>();
        tc2.teamId = "Player2";
        tc2Obj.AddComponent<NetworkedBuilding>();

        // Player 2 Worker (Red)
        GameObject w2Obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        w2Obj.name = "Player2_Worker";
        w2Obj.transform.position = new Vector3(6, 1, 6);
        w2Obj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.95f, 0.4f, 0.3f));

        WorkerUnit w2 = w2Obj.AddComponent<WorkerUnit>();
        w2.unitId = "Player2_Worker";
        w2.teamId = "Player2";
        w2Obj.AddComponent<NetworkedUnit>();

        // Player 2 Barracks (Red)
        GameObject bk2Obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bk2Obj.name = "Player2_Barracks";
        bk2Obj.transform.position = new Vector3(8f, 1, 4f);
        bk2Obj.transform.localScale = new Vector3(2.5f, 2f, 2.5f);
        bk2Obj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.85f, 0.3f, 0.3f));

        Barracks bk2 = bk2Obj.AddComponent<Barracks>();
        bk2.teamId = "Player2";
        bk2Obj.AddComponent<NetworkedBuilding>();

        // Player 2 Enemy Hostile Unit (Cavalry for combat & counter-multiplier testing)
        GameObject enemyCavObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        enemyCavObj.name = "Player2_Cavalry";
        enemyCavObj.transform.position = new Vector3(2.2f, 1, 2.2f);
        enemyCavObj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.85f, 0.2f, 0.2f));

        Unit enemyCav = enemyCavObj.AddComponent<Unit>();
        enemyCav.unitId = "Player2_Cavalry";
        enemyCav.teamId = "Player2";
        enemyCav.unitType = UnitType.Cavalry;
        enemyCav.counterType = CounterType.Cavalry;
        enemyCav.maxHealth = 180;
        enemyCav.currentHealth = 180;
        enemyCav.attackDamage = 18;
        enemyCav.armor = 3;
        enemyCav.unitValue = 8;
        enemyCavObj.AddComponent<NetworkedUnit>();

        // Resource Nodes & Obelisk (Spawn in demo scene if procedural map generator is not active)
        if (MapLifecycleManager.Instance == null || MapLifecycleManager.Instance.ActiveContext == null)
        {
            CreateResourceNode("FoodNode_Farmland", new Vector3(-8f, 0.5f, 2f), ResourceType.Food, Color.yellow);
            CreateResourceNode("WoodNode_Forest", new Vector3(0, 0.5f, 4.5f), ResourceType.Wood, new Color(0.4f, 0.25f, 0.1f));
            CreateResourceNode("GoldNode_Mine", new Vector3(4f, 0.5f, -4f), ResourceType.Gold, new Color(1f, 0.8f, 0.2f));

            GameObject centerObelisk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            centerObelisk.name = "Center_Obelisk";
            centerObelisk.transform.position = new Vector3(0, 1.5f, 0);
            centerObelisk.transform.localScale = new Vector3(0.8f, 1.5f, 0.8f);
            centerObelisk.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.55f, 0.25f, 0.85f));
            centerObelisk.AddComponent<ArithmeticObelisk>();
            var obCol = centerObelisk.GetComponent<Collider>();
            if (obCol != null) DestroyImmediate(obCol);
            var boxCol = centerObelisk.AddComponent<BoxCollider>();
            boxCol.size = new Vector3(2.4f, 4.5f, 2.4f);
            boxCol.center = new Vector3(0f, 2.0f, 0f);
        }

        // Register TownCenters with victory manager
        if (GameVictoryManager.Instance != null)
        {
            GameVictoryManager.Instance.RegisterTownCenters(tc1, tc2);
        }
    }

    private Material GetColoredMaterial(Color col)
    {
        Material baseMat = Resources.Load<Material>("DefaultOpaque");
        Material mat;
        if (baseMat != null)
        {
            mat = new Material(baseMat);
        }
        else
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            mat = (shader != null) ? new Material(shader) : new Material(Shader.Find("Hidden/InternalErrorShader"));
        }
        mat.color = col;
        mat.renderQueue = 2000; // Standard Opaque Geometry Queue (Ground at Y=0, Units/Buildings at Y=1.0 with ZWrite On)
        return mat;
    }

    private void CreateResourceNode(string name, Vector3 pos, ResourceType type, Color col)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        obj.name = name;
        obj.transform.position = pos;
        obj.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);
        obj.GetComponent<Renderer>().material = GetColoredMaterial(col);

        // Replace small primitive collider with generous box/capsule collider for effortless selection (Issue 5)
        var defCol = obj.GetComponent<Collider>();
        if (defCol != null) DestroyImmediate(defCol);

        if (type == ResourceType.Wood)
        {
            var cc = obj.AddComponent<CapsuleCollider>();
            cc.radius = 1.4f; cc.height = 5.5f; cc.center = new Vector3(0f, 2.5f, 0f);
        }
        else if (type == ResourceType.Food)
        {
            var bc = obj.AddComponent<BoxCollider>();
            bc.size = new Vector3(3.8f, 1.8f, 3.8f); bc.center = new Vector3(0f, 0.9f, 0f);
        }
        else
        {
            var bc = obj.AddComponent<BoxCollider>();
            bc.size = new Vector3(3.0f, 2.4f, 3.0f); bc.center = new Vector3(0f, 1.2f, 0f);
        }

        ResourceNode res = obj.AddComponent<ResourceNode>();
        res.resourceType = type;
        res.amountRemaining = 500;
        res.maxAmount = 500;
    }
}
