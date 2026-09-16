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

        // Phase 3 automated tests
        if (FindAnyObjectByType<Phase3TestRunner>() == null)
        {
            GameObject p3Obj = new GameObject("Phase3TestRunner");
            p3Obj.AddComponent<Phase3TestRunner>();
        }

        // Phase 5 automated tests
        if (FindAnyObjectByType<Phase5TestRunner>() == null)
        {
            GameObject p5Obj = new GameObject("Phase5TestRunner");
            p5Obj.AddComponent<Phase5TestRunner>();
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
        if (existingUI != null)
        {
            Destroy(existingUI.gameObject);
        }
        GameObject existingCanvas = GameObject.Find("RTS_Canvas");
        if (existingCanvas != null)
        {
            Destroy(existingCanvas);
        }

        GameObject canvasObj = new GameObject("RTS_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // 1. Top HUD Background Panel
        GameObject topPanel = new GameObject("TopHUD_Panel");
        topPanel.transform.SetParent(canvasObj.transform, false);

        RectTransform panelRT = topPanel.AddComponent<RectTransform>();
        panelRT.anchorMin = new Vector2(0.01f, 0.92f);
        panelRT.anchorMax = new Vector2(0.45f, 0.98f);
        panelRT.offsetMin = Vector2.zero;
        panelRT.offsetMax = Vector2.zero;

        Image panelImg = topPanel.AddComponent<Image>();
        panelImg.color = new Color(0.08f, 0.08f, 0.12f, 0.85f); // Dark translucent panel

        // 2. Resource & Pop Text Fields inside Top Panel
        Text foodT = CreateTextElement(topPanel, "FoodText", new Vector2(0.02f, 0.1f), new Vector2(0.24f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(0.4f, 1f, 0.4f), "Food: 200");
        Text woodT = CreateTextElement(topPanel, "WoodText", new Vector2(0.26f, 0.1f), new Vector2(0.48f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(0.8f, 0.6f, 0.3f), "Wood: 200");
        Text goldT = CreateTextElement(topPanel, "GoldText", new Vector2(0.50f, 0.1f), new Vector2(0.72f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(1f, 0.85f, 0.2f), "Gold: 100");
        Text popT = CreateTextElement(topPanel, "PopText", new Vector2(0.74f, 0.1f), new Vector2(0.98f, 0.9f), Vector2.zero, Vector2.zero, 18, Color.cyan, "Pop: 0/20");

        // 3. Bottom Selection Info Panel
        GameObject btmPanel = new GameObject("BottomSelection_Panel");
        btmPanel.transform.SetParent(canvasObj.transform, false);

        RectTransform btmRT = btmPanel.AddComponent<RectTransform>();
        btmRT.anchorMin = new Vector2(0.01f, 0.02f);
        btmRT.anchorMax = new Vector2(0.35f, 0.12f);
        btmRT.offsetMin = Vector2.zero;
        btmRT.offsetMax = Vector2.zero;

        Image btmImg = btmPanel.AddComponent<Image>();
        btmImg.color = new Color(0.08f, 0.08f, 0.12f, 0.85f);

        Text selInfoT = CreateTextElement(btmPanel, "SelectionInfoText", new Vector2(0.05f, 0.1f), new Vector2(0.95f, 0.9f), Vector2.zero, Vector2.zero, 16, Color.white, "No units selected");

        // 4. Attach & Wire RTSUIManager
        RTSUIManager uiMgr = canvasObj.AddComponent<RTSUIManager>();
        uiMgr.foodText = foodT;
        uiMgr.woodText = woodT;
        uiMgr.goldText = goldT;
        uiMgr.popText = popT;
        uiMgr.selectionInfoText = selInfoT;

        // 5. Setup AI Commander HITL Panel
        SetupAiCommanderUI(canvasObj);
    }

    private void SetupAiCommanderUI(GameObject canvasObj)
    {
        // AI Commander Container Panel (Top-Right HUD card)
        GameObject aiPanelObj = new GameObject("AICommander_Panel");
        aiPanelObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rt = aiPanelObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.68f, 0.48f);
        rt.anchorMax = new Vector2(0.99f, 0.98f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image bg = aiPanelObj.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.09f, 0.15f, 0.92f); // Deep navy translucent
        bg.raycastTarget = true;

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

        // Player 2 TownCenter (Red)
        GameObject tc2Obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tc2Obj.name = "Player2_TownCenter";
        tc2Obj.transform.position = new Vector3(8, 1, 8);
        tc2Obj.transform.localScale = new Vector3(3, 2, 3);
        tc2Obj.GetComponent<Renderer>().material = GetColoredMaterial(Color.red);

        TownCenter tc2 = tc2Obj.AddComponent<TownCenter>();
        tc2.teamId = "Player2";
        tc2Obj.AddComponent<NetworkedBuilding>();

        // Resource Nodes
        CreateResourceNode("FoodNode_Farmland", new Vector3(-2, 0.5f, -2), ResourceType.Food, Color.yellow);
        CreateResourceNode("WoodNode_Forest", new Vector3(0, 0.5f, 3), ResourceType.Wood, new Color(0.4f, 0.25f, 0.1f));
        CreateResourceNode("GoldNode_Mine", new Vector3(3, 0.5f, -3), ResourceType.Gold, new Color(1f, 0.8f, 0.2f));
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
