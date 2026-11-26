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
        if (TrainingFlow.Instance == null) new GameObject("TrainingFlow").AddComponent<TrainingFlow>();
    }

    private static TMP_Text Label(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, float size, Color color,
        string text, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool heading = false)
        => UiTheme.Text(parent, name, anchorMin, anchorMax, Vector2.zero, Vector2.zero, size, color, text, align, heading);

    private const float BarHeight = 68f;

    /// <summary>Top-bar chip: dark glass pill with an accent underline. <paramref name="x"/> is the offset from the bar's left (or right) edge.</summary>
    private static TMP_Text Chip(GameObject bar, string name, bool fromRight, float x, float width, Color accent, Color textCol, string text)
    {
        var anchor = new Vector2(fromRight ? 1f : 0f, 1f);
        var rt = UiTheme.Rect(bar, name + "_Chip", anchor, anchor);
        UiTheme.At(rt, anchor, anchor, new Vector2(fromRight ? -x : x, -8f), new Vector2(width, 52f));
        UiTheme.Sliced(rt.gameObject, "NF_Pill", new Color(0.035f, 0.05f, 0.085f, 0.9f), false);
        var line = UiTheme.Rect(rt.gameObject, "Accent", new Vector2(0.1f, 0f), new Vector2(0.9f, 0f), new Vector2(0f, 3f), new Vector2(0f, 5f))
            .gameObject.AddComponent<Image>();
        line.color = new Color(accent.r, accent.g, accent.b, 0.85f);
        line.raycastTarget = false;
        return UiTheme.Text(rt.gameObject, name, Vector2.zero, Vector2.one, new Vector2(10, 5), new Vector2(-10, -2), UiTheme.SizeHud, textCol, text,
            TextAlignmentOptions.Center);
    }

    /// <summary>Square icon at the left of a chip; the chip's text moves right of it.</summary>
    private static Image ChipIcon(TMP_Text text, string icon = null)
    {
        var chip = text.transform.parent.gameObject;
        var img = UiTheme.Rect(chip, "Icon", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f)).gameObject.AddComponent<Image>();
        UiTheme.At(img.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(11f, 1f), new Vector2(28f, 28f));
        img.preserveAspect = true;
        img.raycastTarget = false;
        if (icon != null) { img.sprite = UiTheme.Icon(icon); img.color = text.color; }
        ((RectTransform)text.transform).offsetMin = new Vector2(44f, 4f);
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
        UiMotion.Ensure();

        // 1. Top bar: shaded glass strip with a gold hairline, resource chips left, age plaque centre, status right
        GameObject top = UiTheme.Rect(canvasObj, "AoE_TopRibbon", new Vector2(0f, 1f), Vector2.one).gameObject;
        var topRt = (RectTransform)top.transform;
        topRt.anchorMin = new Vector2(0f, 1f); topRt.anchorMax = new Vector2(1f, 1f); topRt.pivot = new Vector2(0.5f, 1f);
        topRt.sizeDelta = new Vector2(0f, BarHeight); topRt.anchoredPosition = Vector2.zero;
        var shadow = UiTheme.Shade(top, "Shadow", new Vector2(0f, 0f), new Vector2(1f, 0f), "NF_GradV", new Color(0f, 0.01f, 0.03f, 0.55f), flipY: true).rectTransform;
        shadow.sizeDelta = new Vector2(0f, 46f); shadow.anchoredPosition = new Vector2(0f, -23f); // flipped about its centre, so it hangs below the bar
        var strip = UiTheme.Rect(top, "Strip", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
        strip.color = new Color(0.045f, 0.06f, 0.095f, 0.93f);
        strip.material = UiTheme.Mat("M_NF_Lattice");
        strip.raycastTarget = true;
        var hair = UiTheme.Rect(top, "Hairline", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 2f)).gameObject.AddComponent<Image>();
        hair.color = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.75f);
        hair.material = UiTheme.Mat("M_NF_Frame");
        hair.raycastTarget = false;

        float cx = 14f, cw = 134f, gap = 8f;
        var food = new Color(1f, 0.80f, 0.62f); var wood = new Color(0.78f, 0.95f, 0.70f); var gold = UiTheme.GoldText;
        var essence = new Color(0.90f, 0.75f, 1f); var pop = new Color(0.80f, 0.90f, 1f);
        aoeHud.foodText = Chip(top, "FoodText", false, cx, cw, food, food, "Food: 200");
        aoeHud.woodText = Chip(top, "WoodText", false, cx + (cw + gap), cw, wood, wood, "Wood: 200");
        aoeHud.goldText = Chip(top, "GoldText", false, cx + 2 * (cw + gap), cw, gold, gold, "Gold: 100");
        aoeHud.essenceText = Chip(top, "EssenceText", false, cx + 3 * (cw + gap), cw + 14f, essence, essence, "Essence: 0");
        aoeHud.popText = Chip(top, "PopText", false, cx + 4 * (cw + gap) + 14f, 200f, pop, pop, "Pop: 1/20");
        ChipIcon(aoeHud.foodText, "Res_Food");
        ChipIcon(aoeHud.woodText, "Res_Wood");
        ChipIcon(aoeHud.goldText, "Res_Gold");
        ChipIcon(aoeHud.essenceText, "Res_Essence");
        ChipIcon(aoeHud.popText, "Res_Pop");

        // age plaque hangs below the bar at the centre
        var plaque = UiTheme.Rect(top, "Age_Plaque", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        UiTheme.At(plaque, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(300f, 66f));
        UiTheme.Sliced(plaque.gameObject, "NF_TitlePlate", new Color(0.42f, 0.30f, 0.12f, 0.98f), false);
        var plaqueFrame = UiTheme.Sliced(UiTheme.Rect(plaque.gameObject, "Glow", Vector2.zero, Vector2.one).gameObject, "NF_TitlePlate", new Color(1f, 0.85f, 0.45f, 0.18f), false);
        plaqueFrame.material = UiTheme.Mat("M_NF_Frame");
        aoeHud.ageText = UiTheme.Text(plaque.gameObject, "AgeText", Vector2.zero, Vector2.one, new Vector2(62, 4), new Vector2(-40, -4), 21f,
            UiTheme.GoldGlow, "Age I", TextAlignmentOptions.Center, true);
        aoeHud.ageIcon = ChipIcon(aoeHud.ageText);
        ((RectTransform)aoeHud.ageIcon.transform).anchoredPosition = new Vector2(44f, 0f);
        ((RectTransform)aoeHud.ageIcon.transform).sizeDelta = new Vector2(40f, 40f);
        ((RectTransform)aoeHud.ageText.transform).offsetMin = new Vector2(76f, 4f);
        aoeHud.ageText.fontSizeMin = 17f;

        // right group (built from the right edge): AI button, scoreboard, network, weather
        float rx = 14f;
        var aiTab = UiTheme.Button(top, "AICommander_Tab", new Vector2(1f, 1f), new Vector2(1f, 1f), "AI Commander", UiTheme.Arcane,
            () => AiCommanderPanel.Instance?.TogglePanel(), UiTheme.SizeBody);
        UiTheme.At((RectTransform)aiTab.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-rx, -8f), new Vector2(190f, 52f));
        rx += 190f + gap;
        var board = UiTheme.Button(top, "Scoreboard_TopBtn", new Vector2(1f, 1f), new Vector2(1f, 1f), "Tablo", UiTheme.ButtonWood, () =>
        {
            if (MatchScoreboardUI.Instance != null) MatchScoreboardUI.Instance.ToggleScoreboard();
        }, UiTheme.SizeBody);
        UiTheme.At((RectTransform)board.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-rx, -8f), new Vector2(130f, 52f));
        rx += 130f + gap;
        rx += 44f + gap; // slot for NotificationCenter's bell (positioned from the Tablo button)
        aoeHud.networkStatusText = Chip(top, "NetStatusText", true, rx, 152f, UiTheme.ArcaneGlow, UiTheme.Ivory, "HOST");
        rx += 152f + gap;
        aoeHud.weatherText = Chip(top, "WeatherText", true, rx, 236f, new Color(0.75f, 0.92f, 1f), new Color(0.75f, 0.92f, 1f), "Clear (1.0x)");
        aoeHud.weatherIcon = ChipIcon(aoeHud.weatherText);

        // 2. Bottom dock: minimap | selection card | command grid, floating glass plates (pixel layout, 1920x1080 reference)
        GameObject deck = UiTheme.Rect(canvasObj, "AoE_BottomDeck", Vector2.zero, Vector2.zero).gameObject;
        UiTheme.At((RectTransform)deck.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(1400f, 280f));

        GameObject mmFrame = UiTheme.Panel(deck, "MiniMap_Frame", Vector2.zero, Vector2.zero, UiTheme.WoodDark).gameObject;
        UiTheme.At((RectTransform)mmFrame.transform, Vector2.zero, Vector2.zero, new Vector2(14f, 14f), new Vector2(264f, 264f));
        var mapArea = UiTheme.Rect(mmFrame,"MapArea",Vector2.zero,Vector2.one,new Vector2(10,10),new Vector2(-10,-10));
        mapArea.gameObject.AddComponent<RectMask2D>();
        RectTransform mmRawRT = UiTheme.Rect(mapArea.gameObject, "MiniMap_RawImage", Vector2.zero, Vector2.one);
        mmRawRT.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        RawImage mmRaw = mmRawRT.gameObject.AddComponent<RawImage>();
        mmRaw.raycastTarget = true;
        MiniMapController mmCtrl = mmRawRT.gameObject.AddComponent<MiniMapController>();
        mmCtrl.miniMapRect = mmRawRT;
        mmCtrl.miniMapImage = mmRaw;

        GameObject selCard = UiTheme.Panel(deck, "SelectionCard_Panel", Vector2.zero, Vector2.zero, UiTheme.Wood, pattern: "M_NF_Lattice").gameObject;
        UiTheme.At((RectTransform)selCard.transform, Vector2.zero, Vector2.zero, new Vector2(292f, 14f), new Vector2(560f, 264f));
        var portraitFrame = UiTheme.Panel(selCard, "Portrait", new Vector2(0.70f, 0.44f), new Vector2(0.97f, 0.96f), UiTheme.WoodDark,
            card: true, raycast: false);
        var portraitFit = portraitFrame.gameObject.AddComponent<AspectRatioFitter>();
        portraitFit.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        portraitFit.aspectRatio = 1f;
        portraitFrame.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var portrait = UiTheme.Rect(portraitFrame.gameObject, "Image", Vector2.zero, Vector2.one)
            .gameObject.AddComponent<Image>();
        portraitFrame.transform.Find("Frame").SetAsLastSibling();
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;
        portrait.enabled = false;
        aoeHud.portraitImage = portrait;
        aoeHud.selectionTitleText = Label(selCard, "SelTitle", new Vector2(0.05f, 0.81f), new Vector2(0.67f, 0.96f), 22f,
            UiTheme.GoldText, "No Unit Selected", heading: true);
        aoeHud.selectionSubtitleText = Label(selCard, "SelSubtitle", new Vector2(0.05f, 0.66f), new Vector2(0.67f, 0.81f), 15f,
            UiTheme.Muted, "Click or drag units to command");
        aoeHud.healthSlider = UiTheme.Bar(selCard, "Sel_HealthBar", new Vector2(0.05f, 0.55f), new Vector2(0.66f, 0.65f),
            new Color(0.2f, 0.85f, 0.3f), out Image fillImg);
        aoeHud.healthFillImage = fillImg;
        aoeHud.healthStatsText = Label(selCard, "HPText", new Vector2(0.05f, 0.43f), new Vector2(0.67f, 0.53f), 14f, UiTheme.Ivory, "");
        aoeHud.combatStatsText = Label(selCard, "CombatStats", new Vector2(0.05f, 0.30f), new Vector2(0.95f, 0.42f), 15f,
            UiTheme.Ivory, "—");
        aoeHud.arithmeticValueText = Label(selCard, "ValueStats", new Vector2(0.05f, 0.19f), new Vector2(0.95f, 0.30f), 15f,
            UiTheme.GoldText, "—");
        aoeHud.arithmeticValueText.raycastTarget = true;
        var mightHint = aoeHud.arithmeticValueText.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        var mightEnter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
        mightEnter.callback.AddListener(_ => aoeHud.ShowMightTip()); mightHint.triggers.Add(mightEnter);
        var mightExit = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit };
        mightExit.callback.AddListener(_ => HudOverlay.HideTip()); mightHint.triggers.Add(mightExit);
        aoeHud.unitStatusText = Label(selCard, "UnitStatus", new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.17f), 14f,
            new Color(0.62f, 0.92f, 0.62f), "Awaiting command");

        foreach (var text in new[] { aoeHud.foodText, aoeHud.woodText, aoeHud.goldText, aoeHud.essenceText, aoeHud.popText,
            aoeHud.ageText, aoeHud.weatherText, aoeHud.networkStatusText,
            aoeHud.selectionTitleText, aoeHud.selectionSubtitleText, aoeHud.healthStatsText,
            aoeHud.combatStatsText, aoeHud.arithmeticValueText, aoeHud.unitStatusText })
            HudTextReveal.Install(text);

        GameObject cmdPanel = UiTheme.Panel(deck, "CommandPanel", Vector2.zero, Vector2.zero, UiTheme.Wood, pattern: "M_NF_Lattice").gameObject;
        UiTheme.At((RectTransform)cmdPanel.transform, Vector2.zero, Vector2.zero, new Vector2(868f, 14f), new Vector2(548f, 264f));
        var viewport = UiTheme.Rect(cmdPanel, "CommandViewport", Vector2.zero, Vector2.one, new Vector2(16f, 14f), new Vector2(-16f, -14f));
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = cmdPanel.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        var track = UiTheme.Rect(cmdPanel, "CommandScroll", new Vector2(1, 0), Vector2.one, new Vector2(-11, 16), new Vector2(-5, -16));
        UiTheme.Sliced(track.gameObject, "NF_Pill", UiTheme.WoodDark, true);
        var bar = track.gameObject.AddComponent<Scrollbar>();
        var thumb = UiTheme.Rect(track.gameObject, "Thumb", Vector2.zero, Vector2.one);
        bar.targetGraphic = UiTheme.Sliced(thumb.gameObject, "NF_Pill", UiTheme.Gold, true);
        bar.handleRect = thumb;
        bar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        var gridRT = UiTheme.Rect(viewport.gameObject, "AoE_CommandGrid", new Vector2(0, 1), Vector2.one);
        gridRT.pivot = new Vector2(0.5f, 1);
        scroll.content = gridRT;
        GridLayoutGroup glg = gridRT.gameObject.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(168, 54);
        glg.spacing = new Vector2(6, 6);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 3;
        var fitter = gridRT.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        aoeHud.commandGridContainer = gridRT;

        // 3. Match scoreboard (TAB)
        canvasObj.AddComponent<MatchScoreboardUI>().Initialize(canvasObj);

        // 4. AI Commander HITL panel
        SetupAiCommanderUI(canvasObj);

        // 5. Toasts + tooltip (last, so they draw above the rest)
        canvasObj.AddComponent<HudOverlay>().Initialize(canvasObj);
        top.AddComponent<HudRibbonLayout>();
    }

    private void SetupAiCommanderUI(GameObject canvasObj)
    {
        GameObject ai = UiTheme.Panel(canvasObj, "AICommander_Panel", new Vector2(1f, 0f), new Vector2(1f, 1f), pattern: "M_NF_Lattice").gameObject;
        var aiRt = (RectTransform)ai.transform;
        aiRt.pivot = new Vector2(1f, 0.5f);
        float aiTop = BarHeight + 18f, aiBottom = 300f;
        aiRt.sizeDelta = new Vector2(500f, -(aiTop + aiBottom));
        aiRt.anchoredPosition = new Vector2(-14f, (aiBottom - aiTop) / 2f);

        TMP_Text titleText = Label(ai, "AI_Title", new Vector2(0.06f, 0.905f), new Vector2(0.50f, 0.975f), 18f, UiTheme.GoldText, "AI Commander",
            heading: true);
        TMP_Text stateText = Label(ai, "AI_State", new Vector2(0.50f, 0.905f), new Vector2(0.94f, 0.975f), 13f, UiTheme.Muted,
            "Hazır", TextAlignmentOptions.MidlineRight);
        TMP_InputField inputField = UiTheme.Input(ai, "AI_QueryInput", new Vector2(0.06f, 0.83f), new Vector2(0.50f, 0.895f),
            "Ask the AI Commander...");
        Button askBtn = UiTheme.Button(ai, "Ask_Button", new Vector2(0.74f, 0.83f), new Vector2(0.94f, 0.895f), "Ask", UiTheme.Arcane);
        Button cancelBtn = UiTheme.Button(ai, "Cancel_Query", new Vector2(0.74f, 0.83f), new Vector2(0.94f, 0.895f),
            GameSettings.Language == 0 ? "İptal" : "Cancel", UiTheme.Reject);
        Button layaBtn = UiTheme.Button(ai, "Laya_Toggle", new Vector2(0.52f, 0.83f), new Vector2(0.72f, 0.895f), "Laya kapalı", UiTheme.ButtonWood);
        TMP_Text hintText = Label(ai, "AI_PostureHint", new Vector2(0.06f, 1f), new Vector2(0.94f, 1f), 12f, UiTheme.Muted, "");
        hintText.rectTransform.offsetMin = new Vector2(0, -122); hintText.rectTransform.offsetMax = new Vector2(0, -90);
        hintText.textWrappingMode = TextWrappingModes.NoWrap;
        hintText.overflowMode = TextOverflowModes.Ellipsis;

        // Keep query controls readable when the drawer is short at the largest UI scale.
        foreach (var text in new[] { titleText, stateText })
        {
            var rt = text.rectTransform;
            rt.anchorMin = new Vector2(rt.anchorMin.x, 1); rt.anchorMax = new Vector2(rt.anchorMax.x, 1);
            rt.offsetMin = new Vector2(0, -38); rt.offsetMax = new Vector2(0, -8);
        }
        foreach (var rt in new[] { (RectTransform)inputField.transform, (RectTransform)askBtn.transform, (RectTransform)cancelBtn.transform, (RectTransform)layaBtn.transform })
        {
            rt.anchorMin = new Vector2(rt.anchorMin.x, 1); rt.anchorMax = new Vector2(rt.anchorMax.x, 1);
            rt.offsetMin = new Vector2(0, -88); rt.offsetMax = new Vector2(0, -48);
        }

        // Scrollable chat history for this match (question echoes, replies, errors).
        GameObject chatCard = UiTheme.Panel(ai, "AI_ChatCard", new Vector2(0.06f, 0.57f), new Vector2(0.94f, 0.82f),
            UiTheme.WoodDark, card: true).gameObject;
        var chatRt = (RectTransform)chatCard.transform;
        chatRt.anchorMax = new Vector2(.94f, 1);
        chatRt.offsetMax = new Vector2(0, -124);
        // It only scrolls the chat to the newest message: a small down chevron in the corner, not a labelled button over
        // the text (owner playtest 2026-11-11).
        Button latestBtn = UiTheme.GlyphButton(chatCard, "Latest_Message", "down", UiTheme.GoldText, 26f, plate: true);
        var latestRt = (RectTransform)latestBtn.transform;
        latestRt.anchorMin = latestRt.anchorMax = new Vector2(1f, 0f);
        latestRt.pivot = new Vector2(1f, 0f);
        latestRt.anchoredPosition = new Vector2(-8f, 6f);
        Button clearBtn = UiTheme.GlyphButton(chatCard, "Clear_Chat", "x", UiTheme.Muted, 18f, plate: false,
            () => AiCommanderPanel.Instance?.ClearChat());
        var clearRt = (RectTransform)clearBtn.transform;
        clearRt.anchorMin = clearRt.anchorMax = clearRt.pivot = Vector2.one;
        clearRt.anchoredPosition = new Vector2(-6f, -6f);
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

        RectTransform actionsViewport = (RectTransform)UiTheme.Panel(ai, "AI_ActionsViewport", new Vector2(0.06f, 0.22f), new Vector2(0.94f, 0.50f), UiTheme.WoodDark, raycast: true).transform;
        actionsViewport.gameObject.AddComponent<RectMask2D>();
        RectTransform actionsRT = UiTheme.Rect(actionsViewport.gameObject, "AI_ActionsContainer", new Vector2(0f, 1f), new Vector2(1f, 1f));
        actionsRT.pivot = new Vector2(0.5f, 1f);
        actionsRT.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = actionsRT.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        actionsRT.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var actionsScroll = actionsViewport.gameObject.AddComponent<ScrollRect>();
        actionsScroll.viewport = actionsViewport;
        actionsScroll.content = actionsRT;
        actionsScroll.horizontal = false;
        actionsScroll.movementType = ScrollRect.MovementType.Clamped;
        actionsScroll.scrollSensitivity = 20f;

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
        badgeText.overflowMode = TextOverflowModes.Ellipsis;
        HudTextReveal.Install(badgeText);
        AiStatusBadge badge = badgeText.gameObject.AddComponent<AiStatusBadge>();

        AiCommanderPanel panel = ai.AddComponent<AiCommanderPanel>();
        latestBtn.transform.SetAsLastSibling();
        panel.Initialize(ai, null, confText, feasibilityText, actionsRT, approveBtn, rejectBtn, evidenceText, inputField, askBtn,
            stateText, retryBtn, chatContent, chatScroll, whyBtn, fixBtn, badge, cancelBtn, latestBtn, layaBtn, hintText);
        badge.Initialize(badgeText, AiRequestRouter.GatewayUrl);

        // Collapsed by default; the header button (top bar) and F5 toggle it, a new plan reopens it.
        ai.SetActive(false);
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
        // Fixed ids: host and client spawn these independently, and client commands name buildings by id.
        Building.Create(BuildingType.TownCenter, "Player1", p1TcPos, "Player1_TownCenter_0");
        Building.Create(BuildingType.Barracks, "Player1", p1TcPos + new Vector3(-4f, 0, 3f), "Player1_Barracks_0");
        Unit.Create(UnitType.Worker, "Player1", p1TcPos + new Vector3(2f, 0, 2f)).unitId = "Player1_Worker";

        Building.Create(BuildingType.TownCenter, "Player2", p2TcPos, "Player2_TownCenter_0");
        Building.Create(BuildingType.Barracks, "Player2", p2TcPos + new Vector3(4f, 0, -3f), "Player2_Barracks_0");
        Unit.Create(UnitType.Worker, "Player2", p2TcPos + new Vector3(-2f, 0, -2f)).unitId = "Player2_Worker";
    }
}
