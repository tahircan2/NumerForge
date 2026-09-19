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
        mainCam.transform.position = new Vector3(0, 24, -18);
        mainCam.transform.rotation = Quaternion.Euler(52, 0, 0);
        mainCam.farClipPlane = 1000f;
        mainCam.nearClipPlane = 0.1f;
        mainCam.fieldOfView = 60f;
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
        sun.intensity = 1.2f;
    }

    private void SetupArenaAndGrid()
    {
        // Ground Plane (28x28 grid visualization)
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "GroundArena";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(2.8f, 1f, 2.8f);

        Renderer r = ground.GetComponent<Renderer>();
        if (r != null)
        {
            r.material = GetColoredMaterial(new Color(0.25f, 0.35f, 0.2f)); // Forest green ground
        }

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
            var netManager = netObj.AddComponent<RTSNetworkManager>();
            #if !UNITY_EDITOR
            netManager.isHost = false; // Standalone .exe acts as Player 2 Client
            #endif
        }

        if (FindAnyObjectByType<NetworkedActionRequest>() == null && NetworkedActionRequest.Instance == null)
        {
            GameObject actObj = new GameObject("NetworkedActionRequest");
            actObj.AddComponent<NetworkedActionRequest>();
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
        txt.color = color;
        txt.text = defaultText;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = raycastTarget;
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

        RTSUIManager existingUI = FindAnyObjectByType<RTSUIManager>();
        if (existingUI != null) Destroy(existingUI.gameObject);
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

        // Resource Badges (Clean, readable text without broken emoji glyphs)
        Text foodT = CreateTextElement(topRibbon, "FoodText", new Vector2(0.01f, 0.1f), new Vector2(0.13f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(1f, 0.45f, 0.35f), "Food: 200", TextAnchor.MiddleCenter);
        Text woodT = CreateTextElement(topRibbon, "WoodText", new Vector2(0.135f, 0.1f), new Vector2(0.255f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(0.85f, 0.65f, 0.35f), "Wood: 200", TextAnchor.MiddleCenter);
        Text goldT = CreateTextElement(topRibbon, "GoldText", new Vector2(0.26f, 0.1f), new Vector2(0.38f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(1f, 0.85f, 0.2f), "Gold: 100", TextAnchor.MiddleCenter);
        Text essT = CreateTextElement(topRibbon, "EssenceText", new Vector2(0.385f, 0.1f), new Vector2(0.51f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(0.85f, 0.5f, 1f), "Essence: 0", TextAnchor.MiddleCenter);
        Text popT = CreateTextElement(topRibbon, "PopText", new Vector2(0.515f, 0.1f), new Vector2(0.635f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(0.9f, 0.95f, 1f), "Pop: 1/20", TextAnchor.MiddleCenter);
        Text ageT = CreateTextElement(topRibbon, "AgeText", new Vector2(0.64f, 0.1f), new Vector2(0.80f, 0.9f), Vector2.zero, Vector2.zero, 16, new Color(1f, 0.9f, 0.5f), "Age I (Ancient)", TextAnchor.MiddleCenter);
        Text weatherT = CreateTextElement(topRibbon, "WeatherText", new Vector2(0.805f, 0.1f), new Vector2(0.99f, 0.9f), Vector2.zero, Vector2.zero, 14, new Color(0.6f, 0.9f, 1f), "Weather: Clear", TextAnchor.MiddleRight);

        aoeHud.foodText = foodT;
        aoeHud.woodText = woodT;
        aoeHud.goldText = goldT;
        aoeHud.essenceText = essT;
        aoeHud.popText = popT;
        aoeHud.ageText = ageT;
        aoeHud.weatherText = weatherT;

        // ══════════════════════════════════════════════════════════════════
        // 2. BOTTOM COMMAND DECK (Age of Empires Console)
        // ══════════════════════════════════════════════════════════════════
        GameObject deckObj = new GameObject("AoE_BottomDeck");
        deckObj.transform.SetParent(canvasObj.transform, false);
        RectTransform deckRT = deckObj.AddComponent<RectTransform>();
        deckRT.anchorMin = new Vector2(0f, 0f);
        deckRT.anchorMax = new Vector2(0.71f, 0.23f);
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

        // ── A. Left: MiniMap Panel (0.01 to 0.24) ──
        GameObject mmFrame = new GameObject("MiniMap_Frame");
        mmFrame.transform.SetParent(deckObj.transform, false);
        RectTransform mmRT = mmFrame.AddComponent<RectTransform>();
        mmRT.anchorMin = new Vector2(0.015f, 0.08f);
        mmRT.anchorMax = new Vector2(0.24f, 0.92f);
        mmRT.offsetMin = Vector2.zero;
        mmRT.offsetMax = Vector2.zero;

        Image mmBg = mmFrame.AddComponent<Image>();
        mmBg.color = new Color(0.18f, 0.16f, 0.12f, 1f); // Parchment tone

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

        // ── B. Middle: Selection Card (0.25 to 0.66) ──
        GameObject selCard = new GameObject("SelectionCard_Panel");
        selCard.transform.SetParent(deckObj.transform, false);
        RectTransform scRT = selCard.AddComponent<RectTransform>();
        scRT.anchorMin = new Vector2(0.25f, 0.08f);
        scRT.anchorMax = new Vector2(0.66f, 0.92f);
        scRT.offsetMin = Vector2.zero;
        scRT.offsetMax = Vector2.zero;

        // Titles
        Text selTitle = CreateTextElement(selCard, "SelTitle", new Vector2(0.02f, 0.78f), new Vector2(0.98f, 0.98f), Vector2.zero, Vector2.zero, 17, new Color(1f, 0.92f, 0.6f), "No Unit Selected", TextAnchor.MiddleLeft);
        Text selSub = CreateTextElement(selCard, "SelSubtitle", new Vector2(0.02f, 0.62f), new Vector2(0.98f, 0.78f), Vector2.zero, Vector2.zero, 13, new Color(0.75f, 0.75f, 0.8f), "Click or drag units to command", TextAnchor.MiddleLeft);

        // Health Bar Slider
        GameObject hbObj = new GameObject("Sel_HealthBar");
        hbObj.transform.SetParent(selCard.transform, false);
        RectTransform hbRT = hbObj.AddComponent<RectTransform>();
        hbRT.anchorMin = new Vector2(0.02f, 0.46f);
        hbRT.anchorMax = new Vector2(0.70f, 0.58f);
        hbRT.offsetMin = Vector2.zero;
        hbRT.offsetMax = Vector2.zero;

        Image hbBg = hbObj.AddComponent<Image>();
        hbBg.color = new Color(0.05f, 0.05f, 0.05f, 0.9f);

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

        Text hpTxt = CreateTextElement(selCard, "HPText", new Vector2(0.72f, 0.46f), new Vector2(0.98f, 0.58f), Vector2.zero, Vector2.zero, 12, Color.white, "");

        // Telemetry lines
        Text statsTxt = CreateTextElement(selCard, "CombatStats", new Vector2(0.02f, 0.30f), new Vector2(0.98f, 0.44f), Vector2.zero, Vector2.zero, 13, new Color(0.9f, 0.85f, 0.7f), "—", TextAnchor.MiddleLeft);
        Text valTxt = CreateTextElement(selCard, "ValueStats", new Vector2(0.02f, 0.16f), new Vector2(0.98f, 0.30f), Vector2.zero, Vector2.zero, 13, new Color(1f, 0.85f, 0.35f), "—", TextAnchor.MiddleLeft);
        Text statTxt = CreateTextElement(selCard, "UnitStatus", new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.16f), Vector2.zero, Vector2.zero, 12, new Color(0.7f, 0.9f, 0.7f), "Awaiting command", TextAnchor.MiddleLeft);

        aoeHud.selectionTitleText = selTitle;
        aoeHud.selectionSubtitleText = selSub;
        aoeHud.healthSlider = hpSlider;
        aoeHud.healthFillImage = fillImg;
        aoeHud.healthStatsText = hpTxt;
        aoeHud.combatStatsText = statsTxt;
        aoeHud.arithmeticValueText = valTxt;
        aoeHud.unitStatusText = statTxt;

        // ── C. Right: 3x3 Production Grid (0.67 to 0.99) ──
        GameObject gridArea = new GameObject("AoE_CommandGrid");
        gridArea.transform.SetParent(deckObj.transform, false);
        RectTransform gridRT = gridArea.AddComponent<RectTransform>();
        gridRT.anchorMin = new Vector2(0.67f, 0.08f);
        gridRT.anchorMax = new Vector2(0.99f, 0.92f);
        gridRT.offsetMin = Vector2.zero;
        gridRT.offsetMax = Vector2.zero;

        GridLayoutGroup glg = gridArea.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(100, 64);
        glg.spacing = new Vector2(6, 6);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 3;

        aoeHud.commandGridContainer = gridArea.transform;

        // ══════════════════════════════════════════════════════════════════
        // 3. AI COMMANDER HITL PANEL (Positioned Mid-Right)
        // ══════════════════════════════════════════════════════════════════
        SetupAiCommanderUI(canvasObj);
    }

    private void SetupAiCommanderUI(GameObject canvasObj)
    {
        // AI Commander Container Panel (Mid-Right HUD card, completely non-overlapping)
        GameObject aiPanelObj = new GameObject("AICommander_Panel");
        aiPanelObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rt = aiPanelObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.72f, 0.32f);
        rt.anchorMax = new Vector2(0.99f, 0.91f);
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
        CreateTextElement(aiPanelObj, "AI_Title", new Vector2(0.04f, 0.88f), new Vector2(0.96f, 0.98f), Vector2.zero, Vector2.zero, 16, new Color(0.3f, 0.85f, 1f), "⚡ AI COMMANDER PLAN [HITL]", TextAnchor.MiddleLeft, false);

        // Summary Text
        Text summaryText = CreateTextElement(aiPanelObj, "AI_Summary", new Vector2(0.04f, 0.74f), new Vector2(0.96f, 0.88f), Vector2.zero, Vector2.zero, 13, Color.white, "No pending AI plan.", TextAnchor.MiddleLeft, false);

        // Confidence Text
        Text confText = CreateTextElement(aiPanelObj, "AI_Confidence", new Vector2(0.04f, 0.65f), new Vector2(0.48f, 0.73f), Vector2.zero, Vector2.zero, 12, Color.yellow, "Confidence: --", TextAnchor.MiddleLeft, false);

        // Threat Text
        Text threatText = CreateTextElement(aiPanelObj, "AI_Threat", new Vector2(0.50f, 0.65f), new Vector2(0.96f, 0.73f), Vector2.zero, Vector2.zero, 12, new Color(1f, 0.45f, 0.45f), "Threat: --", TextAnchor.MiddleLeft, false);

        // Actions Container (Scroll / Vertical area)
        GameObject actionsArea = new GameObject("AI_ActionsContainer");
        actionsArea.transform.SetParent(aiPanelObj.transform, false);
        RectTransform actionsRT = actionsArea.AddComponent<RectTransform>();
        actionsRT.anchorMin = new Vector2(0.04f, 0.18f);
        actionsRT.anchorMax = new Vector2(0.96f, 0.64f);
        actionsRT.offsetMin = Vector2.zero;
        actionsRT.offsetMax = Vector2.zero;

        VerticalLayoutGroup layout = actionsArea.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = false;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        // APPROVE Button
        GameObject approveBtnObj = new GameObject("Approve_Button");
        approveBtnObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform approveRT = approveBtnObj.AddComponent<RectTransform>();
        approveRT.anchorMin = new Vector2(0.04f, 0.03f);
        approveRT.anchorMax = new Vector2(0.48f, 0.15f);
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

        CreateTextElement(approveBtnObj, "ApproveText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 14, Color.white, "✔ APPROVE", TextAnchor.MiddleCenter, false);

        // REJECT Button
        GameObject rejectBtnObj = new GameObject("Reject_Button");
        rejectBtnObj.transform.SetParent(aiPanelObj.transform, false);
        RectTransform rejectRT = rejectBtnObj.AddComponent<RectTransform>();
        rejectRT.anchorMin = new Vector2(0.52f, 0.03f);
        rejectRT.anchorMax = new Vector2(0.96f, 0.15f);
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

        CreateTextElement(rejectBtnObj, "RejectText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 14, Color.white, "✖ REJECT", TextAnchor.MiddleCenter, false);

        // Attach and wire AiCommanderPanel component
        AiCommanderPanel panel = aiPanelObj.AddComponent<AiCommanderPanel>();
        panel.Initialize(aiPanelObj, summaryText, confText, threatText, actionsArea.transform, approveBtn, rejectBtn);

        // Show an initial demonstration plan for HITL approval
        var demoPlan = new ActionPlanData
        {
            summary = "Train 1 Worker at TownCenter & advance economic production.",
            confidence = 0.94f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = "Worker",
                    count = 1,
                    description = "Train 1 Worker unit (50 Food, 1 Pop)"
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
        w1.teamId = "Player1";
        w1Obj.AddComponent<NetworkedUnit>();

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
        enemyCavObj.transform.position = new Vector3(4.5f, 1, 4.5f);
        enemyCavObj.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.85f, 0.2f, 0.2f));

        Unit enemyCav = enemyCavObj.AddComponent<Unit>();
        enemyCav.teamId = "Player2";
        enemyCav.unitType = UnitType.Cavalry;
        enemyCav.counterType = CounterType.Cavalry;
        enemyCav.maxHealth = 180;
        enemyCav.currentHealth = 180;
        enemyCav.attackDamage = 18;
        enemyCav.armor = 3;
        enemyCav.unitValue = 8;
        enemyCavObj.AddComponent<NetworkedUnit>();

        // Resource Nodes
        CreateResourceNode("FoodNode_Farmland", new Vector3(-2, 0.5f, -2), ResourceType.Food, Color.yellow);
        CreateResourceNode("WoodNode_Forest", new Vector3(0, 0.5f, 3), ResourceType.Wood, new Color(0.4f, 0.25f, 0.1f));
        CreateResourceNode("GoldNode_Mine", new Vector3(3, 0.5f, -3), ResourceType.Gold, new Color(1f, 0.8f, 0.2f));

        // Arithmetic Obelisk (Contested Center)
        GameObject centerObelisk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        centerObelisk.name = "Center_Obelisk";
        centerObelisk.transform.position = new Vector3(0, 1.5f, 0);
        centerObelisk.transform.localScale = new Vector3(0.8f, 1.5f, 0.8f);
        centerObelisk.GetComponent<Renderer>().material = GetColoredMaterial(new Color(0.55f, 0.25f, 0.85f));
        centerObelisk.AddComponent<ArithmeticObelisk>();

        // Register TownCenters with victory manager
        if (GameVictoryManager.Instance != null)
        {
            GameVictoryManager.Instance.RegisterTownCenters(tc1, tc2);
        }
    }

    private Material GetColoredMaterial(Color col)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        
        Material mat = (shader != null) ? new Material(shader) : new Material(Shader.Find("Hidden/InternalErrorShader"));
        mat.color = col;
        return mat;
    }

    private void CreateResourceNode(string name, Vector3 pos, ResourceType type, Color col)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        obj.name = name;
        obj.transform.position = pos;
        obj.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);
        obj.GetComponent<Renderer>().material = GetColoredMaterial(col);

        ResourceNode res = obj.AddComponent<ResourceNode>();
        res.resourceType = type;
        res.amountRemaining = 500;
    }
}
