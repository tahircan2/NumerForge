using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase2DemoSceneSetup — Auto-populates a blank scene with 3D environment, camera, lights, UI, and game entities.
/// Allows instant testing when running standalone .exe or Unity Editor.
/// </summary>
public class Phase2DemoSceneSetup : MonoBehaviour
{
    private void Awake()
    {
        SetupCameraAndLighting();
        SetupArenaAndGrid();
        SetupGameManagers();
        SetupUI();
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
        sun.color = new Color(1f, 0.95f, 0.84f);
        mainCam.clearFlags = CameraClearFlags.Skybox;
        RenderSettings.skybox = Resources.Load<Material>("Materials/Sky_Day");
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
        RenderSettings.fogColor = new Color(0.72f, 0.80f, 0.90f); // horizon tone of Sky_Day; fog itself is switched on in R3-04
        DynamicGI.UpdateEnvironment();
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

        if (FindAnyObjectByType<ProactiveAlertService>() == null)
            new GameObject("ProactiveAlertService").AddComponent<ProactiveAlertService>();

        if (FindAnyObjectByType<SoloBotController>() == null)
            new GameObject("SoloBotController").AddComponent<SoloBotController>();

        if (FindAnyObjectByType<ObeliskProofManager>() == null && ObeliskProofManager.Instance == null)
            new GameObject("ObeliskProofManager").AddComponent<ObeliskProofManager>();

        if (FindAnyObjectByType<EscMenuUI>() == null)
        {
            new GameObject("EscMenuUI").AddComponent<EscMenuUI>();
        }

        // Building Placement Manager
        if (FindAnyObjectByType<BuildingPlacementManager>() == null && BuildingPlacementManager.Instance == null)
        {
            GameObject bpmObj = new GameObject("BuildingPlacementManager");
            bpmObj.AddComponent<BuildingPlacementManager>();
        }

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

    private static TMP_Text Label(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, float size, Color color,
        string text, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool heading = false)
        => UiTheme.Text(parent, name, anchorMin, anchorMax, Vector2.zero, Vector2.zero, size, color, text, align, heading);

    private static TMP_Text ResourcePill(GameObject parent, string name, float xMin, float xMax, Color textCol, string text)
    {
        var pill = UiTheme.Panel(parent, $"{name}_Pill", new Vector2(xMin, 0.12f), new Vector2(xMax, 0.88f), UiTheme.WoodDark,
            card: true, raycast: false).gameObject;
        return UiTheme.Text(pill, name, Vector2.zero, Vector2.one, new Vector2(8, 2), new Vector2(-8, -2), UiTheme.SizeHud, textCol, text,
            TextAlignmentOptions.Center);
    }

    /// <summary>Square icon at the left of a ribbon pill; the pill's text moves right of it.</summary>
    private static Image PillIcon(TMP_Text text, string icon = null)
    {
        var pill = text.transform.parent.gameObject;
        var img = UiTheme.Rect(pill, "Icon", new Vector2(0.03f, 0.08f), new Vector2(0.22f, 0.92f)).gameObject.AddComponent<Image>();
        img.preserveAspect = true;
        img.raycastTarget = false;
        if (icon != null) { img.sprite = UiTheme.Icon(icon); img.color = text.color; }
        ((RectTransform)text.transform).offsetMin = new Vector2(40, 2);
        return img;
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
        UiTheme.ConfigureScaler(scaler);
        canvasObj.AddComponent<GraphicRaycaster>();

        AoEHUDManager aoeHud = canvasObj.AddComponent<AoEHUDManager>();

        // 1. Top resource bar
        GameObject top = UiTheme.Panel(canvasObj, "AoE_TopRibbon", new Vector2(0f, 0.93f), Vector2.one).gameObject;
        aoeHud.foodText = ResourcePill(top, "FoodText", 0.006f, 0.100f, new Color(1f, 0.80f, 0.62f), "Food: 200");
        aoeHud.woodText = ResourcePill(top, "WoodText", 0.103f, 0.197f, new Color(0.78f, 0.95f, 0.70f), "Wood: 200");
        aoeHud.goldText = ResourcePill(top, "GoldText", 0.200f, 0.294f, UiTheme.GoldText, "Gold: 100");
        aoeHud.essenceText = ResourcePill(top, "EssenceText", 0.297f, 0.393f, new Color(0.90f, 0.75f, 1f), "Essence: 0");
        aoeHud.popText = ResourcePill(top, "PopText", 0.396f, 0.484f, new Color(0.80f, 0.90f, 1f), "Pop: 1/20");
        aoeHud.ageText = ResourcePill(top, "AgeText", 0.487f, 0.614f, UiTheme.GoldText, "Age I");
        aoeHud.weatherText = ResourcePill(top, "WeatherText", 0.617f, 0.744f, new Color(0.75f, 0.92f, 1f), "Clear (1.0x)");
        PillIcon(aoeHud.foodText, "Res_Food");
        PillIcon(aoeHud.woodText, "Res_Wood");
        PillIcon(aoeHud.goldText, "Res_Gold");
        PillIcon(aoeHud.essenceText, "Res_Essence");
        PillIcon(aoeHud.popText, "Res_Pop");
        aoeHud.ageIcon = PillIcon(aoeHud.ageText);
        aoeHud.weatherIcon = PillIcon(aoeHud.weatherText);
        aoeHud.networkStatusText = ResourcePill(top, "NetStatusText", 0.747f, 0.879f, UiTheme.Ivory, "HOST");
        UiTheme.Button(top, "Scoreboard_TopBtn", new Vector2(0.883f, 0.10f), new Vector2(0.994f, 0.90f), "Tablo [TAB]",
            UiTheme.ButtonWood, () =>
            {
                if (MatchScoreboardUI.Instance != null) MatchScoreboardUI.Instance.ToggleScoreboard();
            });

        // 2. Bottom command deck: minimap | selection card | command grid
        GameObject deck = UiTheme.Panel(canvasObj, "AoE_BottomDeck", Vector2.zero, new Vector2(0.72f, 0.28f)).gameObject;

        GameObject mmFrame = UiTheme.Panel(deck, "MiniMap_Frame", new Vector2(0.014f, 0.06f), new Vector2(0.21f, 0.94f),
            UiTheme.WoodDark, card: true).gameObject;
        RectTransform mmRawRT = UiTheme.Rect(mmFrame, "MiniMap_RawImage", Vector2.zero, Vector2.one, new Vector2(7, 7), new Vector2(-7, -7));
        RawImage mmRaw = mmRawRT.gameObject.AddComponent<RawImage>();
        mmRaw.raycastTarget = true;
        // Viewport box must not block clicks on the minimap underneath.
        RectTransform vpRT = UiTheme.Rect(mmFrame, "CameraViewportBox", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        vpRT.sizeDelta = new Vector2(28, 28);
        Image vpImg = vpRT.gameObject.AddComponent<Image>();
        vpImg.color = Color.clear;
        foreach (var (min, max) in new[] { (new Vector2(0, 0), new Vector2(1, 0)), (new Vector2(0, 1), new Vector2(1, 1)),
                                           (new Vector2(0, 0), new Vector2(0, 1)), (new Vector2(1, 0), new Vector2(1, 1)) })
        {
            var edge = UiTheme.Rect(vpRT.gameObject, "Edge", min, max).gameObject.AddComponent<Image>();
            edge.rectTransform.sizeDelta = new Vector2(min.x == max.x ? 2f : 0f, min.y == max.y ? 2f : 0f);
            edge.color = Color.white;
            edge.raycastTarget = false;
        }
        vpImg.raycastTarget = false;
        MiniMapController mmCtrl = mmRawRT.gameObject.AddComponent<MiniMapController>();
        mmCtrl.miniMapRect = mmRawRT;
        mmCtrl.miniMapImage = mmRaw;
        mmCtrl.cameraViewportBox = vpRT;

        GameObject selCard = UiTheme.Panel(deck, "SelectionCard_Panel", new Vector2(0.22f, 0.06f), new Vector2(0.60f, 0.94f),
            UiTheme.WoodDark, card: true).gameObject;
        var portraitFrame = UiTheme.Panel(selCard, "Portrait", new Vector2(0.82f, 0.68f), new Vector2(0.96f, 0.97f), UiTheme.Wood,
            card: true, raycast: false);
        var portrait = UiTheme.Rect(portraitFrame.gameObject, "Image", Vector2.zero, Vector2.one, new Vector2(4, 4), new Vector2(-4, -4))
            .gameObject.AddComponent<Image>();
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;
        portrait.enabled = false;
        aoeHud.portraitImage = portrait;
        aoeHud.selectionTitleText = Label(selCard, "SelTitle", new Vector2(0.04f, 0.80f), new Vector2(0.80f, 0.96f), 19f,
            UiTheme.GoldText, "No Unit Selected", heading: true);
        aoeHud.selectionSubtitleText = Label(selCard, "SelSubtitle", new Vector2(0.04f, 0.67f), new Vector2(0.80f, 0.80f), 13f,
            UiTheme.Muted, "Click or drag units to command");
        aoeHud.healthSlider = UiTheme.Bar(selCard, "Sel_HealthBar", new Vector2(0.04f, 0.53f), new Vector2(0.68f, 0.64f),
            new Color(0.2f, 0.85f, 0.3f), out Image fillImg);
        aoeHud.healthFillImage = fillImg;
        aoeHud.healthStatsText = Label(selCard, "HPText", new Vector2(0.70f, 0.52f), new Vector2(0.96f, 0.65f), 13f, UiTheme.Ivory, "");
        aoeHud.combatStatsText = Label(selCard, "CombatStats", new Vector2(0.04f, 0.36f), new Vector2(0.96f, 0.49f), 14f,
            UiTheme.Ivory, "—");
        aoeHud.arithmeticValueText = Label(selCard, "ValueStats", new Vector2(0.04f, 0.21f), new Vector2(0.96f, 0.34f), 14f,
            UiTheme.GoldText, "—");
        aoeHud.unitStatusText = Label(selCard, "UnitStatus", new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.19f), 13f,
            new Color(0.62f, 0.92f, 0.62f), "Awaiting command");

        RectTransform gridRT = UiTheme.Rect(deck, "AoE_CommandGrid", new Vector2(0.612f, 0.07f), new Vector2(0.99f, 0.93f));
        GridLayoutGroup glg = gridRT.gameObject.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(168, 60);
        glg.spacing = new Vector2(6, 5);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 3;
        aoeHud.commandGridContainer = gridRT;

        // 3. Match scoreboard (TAB)
        canvasObj.AddComponent<MatchScoreboardUI>().Initialize(canvasObj);

        // 4. AI Commander HITL panel
        SetupAiCommanderUI(canvasObj);

        // 5. Toasts + tooltip (last, so they draw above the rest)
        canvasObj.AddComponent<HudOverlay>().Initialize(canvasObj);
    }

    private void SetupAiCommanderUI(GameObject canvasObj)
    {
        GameObject ai = UiTheme.Panel(canvasObj, "AICommander_Panel", new Vector2(0.73f, 0.30f), new Vector2(0.99f, 0.88f)).gameObject;

        Label(ai, "AI_Title", new Vector2(0.06f, 0.905f), new Vector2(0.50f, 0.975f), 18f, UiTheme.GoldText, "AI Commander",
            heading: true);
        TMP_Text stateText = Label(ai, "AI_State", new Vector2(0.50f, 0.905f), new Vector2(0.94f, 0.975f), 13f, UiTheme.Muted,
            "Hazır", TextAlignmentOptions.MidlineRight);
        TMP_InputField inputField = UiTheme.Input(ai, "AI_QueryInput", new Vector2(0.06f, 0.83f), new Vector2(0.72f, 0.895f),
            "Ask the AI Commander...");
        Button askBtn = UiTheme.Button(ai, "Ask_Button", new Vector2(0.74f, 0.83f), new Vector2(0.94f, 0.895f), "Ask", UiTheme.Arcane);

        // Scrollable chat history for this match (question echoes, replies, errors).
        GameObject chatCard = UiTheme.Panel(ai, "AI_ChatCard", new Vector2(0.06f, 0.57f), new Vector2(0.94f, 0.82f),
            UiTheme.WoodDark, card: true).gameObject;
        RectTransform viewport = UiTheme.Rect(chatCard, "Viewport", Vector2.zero, Vector2.one, new Vector2(8, 6), new Vector2(-8, -6));
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform chatContent = UiTheme.Rect(viewport.gameObject, "Content", new Vector2(0f, 1f), new Vector2(1f, 1f));
        chatContent.pivot = new Vector2(0.5f, 1f);
        chatContent.sizeDelta = Vector2.zero;
        VerticalLayoutGroup chatLayout = chatContent.gameObject.AddComponent<VerticalLayoutGroup>();
        chatLayout.spacing = 4f;
        chatLayout.childControlWidth = true;
        chatLayout.childControlHeight = true;
        chatLayout.childForceExpandWidth = true;
        chatLayout.childForceExpandHeight = false;
        chatContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect chatScroll = chatCard.AddComponent<ScrollRect>();
        chatScroll.viewport = viewport;
        chatScroll.content = chatContent;
        chatScroll.horizontal = false;
        chatScroll.movementType = ScrollRect.MovementType.Clamped;
        chatScroll.scrollSensitivity = 20f;

        // Applicability (host validator) is the main measure; the model's own estimate is the small label (D-AI-6).
        TMP_Text feasibilityText = Label(ai, "AI_Applicability", new Vector2(0.06f, 0.51f), new Vector2(0.62f, 0.565f), 13f,
            UiTheme.GoldText, "");
        TMP_Text confText = Label(ai, "AI_ModelEstimate", new Vector2(0.62f, 0.51f), new Vector2(0.94f, 0.565f), 12f, UiTheme.Muted,
            "", TextAlignmentOptions.MidlineRight);

        RectTransform actionsRT = UiTheme.Rect(ai, "AI_ActionsContainer", new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.50f));
        VerticalLayoutGroup layout = actionsRT.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        TMP_Text evidenceText = Label(ai, "AI_Evidence", new Vector2(0.06f, 0.145f), new Vector2(0.94f, 0.215f), 12f, UiTheme.Muted, "");

        Button approveBtn = UiTheme.Button(ai, "Approve_Button", new Vector2(0.04f, 0.03f), new Vector2(0.30f, 0.13f), "Onayla",
            UiTheme.Approve, null, 15f);
        Button rejectBtn = UiTheme.Button(ai, "Reject_Button", new Vector2(0.31f, 0.03f), new Vector2(0.53f, 0.13f), "Reddet",
            UiTheme.Reject, null, 15f);
        Button whyBtn = UiTheme.Button(ai, "Why_Button", new Vector2(0.54f, 0.03f), new Vector2(0.75f, 0.13f), "Neden?",
            UiTheme.ButtonWood, null, 15f);
        Button fixBtn = UiTheme.Button(ai, "Fix_Button", new Vector2(0.76f, 0.03f), new Vector2(0.96f, 0.13f), "Düzelt",
            UiTheme.Arcane, null, 15f);
        // Shown only in the error state, over the then-empty actions list.
        Button retryBtn = UiTheme.Button(ai, "Retry_Button", new Vector2(0.28f, 0.31f), new Vector2(0.72f, 0.41f), "Tekrar dene",
            UiTheme.Arcane, null, UiTheme.SizeBody);

        // Readiness badge left of the tab; it lives on the canvas, so it also runs the panel's requests (A3-02).
        TMP_Text badgeText = Label(canvasObj, "AI_StatusBadge", new Vector2(0.52f, 0.885f), new Vector2(0.725f, 0.925f), 12f,
            UiTheme.Muted, "AI: kontrol ediliyor…", TextAlignmentOptions.MidlineRight);
        AiStatusBadge badge = badgeText.gameObject.AddComponent<AiStatusBadge>();

        AiCommanderPanel panel = ai.AddComponent<AiCommanderPanel>();
        panel.Initialize(ai, null, confText, feasibilityText, actionsRT, approveBtn, rejectBtn, evidenceText, inputField, askBtn,
            stateText, retryBtn, chatContent, chatScroll, whyBtn, fixBtn, badge);
        badge.Initialize(badgeText, panel.gatewayUrl);

        // Header tab stays visible while the panel is collapsed; a new plan reopens it.
        ai.SetActive(false);
        UiTheme.Button(canvasObj, "AICommander_Tab", new Vector2(0.73f, 0.885f), new Vector2(0.99f, 0.925f), "AI Commander [F5]",
            UiTheme.Arcane, () => AiCommanderPanel.Instance?.TogglePanel(), UiTheme.SizeBody);
    }

    /// <summary>
    /// Creates each player's starting Town Center, Worker and Barracks directly at the map's real, dynamically-generated
    /// spawn position. Called once by MapLifecycleManager after the dynamic map (terrain, river,
    /// bridges, economy) has been built for the match — never at scene load — so no placeholder
    /// layout is ever visible behind the lobby, and no separate reposition pass is needed.
    /// </summary>
    public void SpawnStartingPlayerEntities(Vector3 p1TcPos, Vector3 p2TcPos)
    {
        float p1Y = MapVisualBuilder.GetTerrainHeightAtWorld(p1TcPos);
        float p2Y = MapVisualBuilder.GetTerrainHeightAtWorld(p2TcPos);
        p1TcPos.y = p1Y;
        p2TcPos.y = p2Y;

        // Final positions come from MapLifecycleManager.RepositionStartingEntities before the grid bakes.
        Building.Create(BuildingType.TownCenter, "Player1", p1TcPos);
        Building.Create(BuildingType.Barracks, "Player1", p1TcPos + new Vector3(-4f, 0, 3f));
        Unit.Create(UnitType.Worker, "Player1", p1TcPos + new Vector3(2f, 0, 2f)).unitId = "Player1_Worker";

        Building.Create(BuildingType.TownCenter, "Player2", p2TcPos);
        Building.Create(BuildingType.Barracks, "Player2", p2TcPos + new Vector3(4f, 0, -3f));
        Unit.Create(UnitType.Worker, "Player2", p2TcPos + new Vector3(-2f, 0, -2f)).unitId = "Player2_Worker";
    }
}
