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
        if (PlayerEconomy.Instance == null)
        {
            GameObject econObj = new GameObject("PlayerEconomy");
            econObj.AddComponent<PlayerEconomy>();
        }

        if (RTSNetworkManager.Instance == null)
        {
            GameObject netObj = new GameObject("RTSNetworkManager");
            var netManager = netObj.AddComponent<RTSNetworkManager>();
            #if !UNITY_EDITOR
            netManager.isHost = false; // Standalone .exe acts as Player 2 Client
            #endif
        }

        if (NetworkedActionRequest.Instance == null)
        {
            GameObject actObj = new GameObject("NetworkedActionRequest");
            actObj.AddComponent<NetworkedActionRequest>();
        }

        if (SelectionManager.Instance == null)
        {
            GameObject selObj = new GameObject("SelectionManager");
            selObj.AddComponent<SelectionManager>();
        }

        if (GameManager.Instance == null)
        {
            GameObject gmObj = new GameObject("GameManager");
            gmObj.AddComponent<GameManager>();
        }
    }

    private TMP_FontAsset GetDefaultTMPFont()
    {
        TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (font == null)
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts != null && fonts.Length > 0) font = fonts[0];
        }
        return font;
    }

    private TextMeshProUGUI CreateTextElement(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, int fontSize, Color color, string defaultText)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent.transform, false);

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = GetDefaultTMPFont();
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.text = defaultText;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        return tmp;
    }

    private void SetupUI()
    {
        if (FindAnyObjectByType<RTSUIManager>() != null) return;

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
        TextMeshProUGUI foodT = CreateTextElement(topPanel, "FoodText", new Vector2(0.02f, 0.1f), new Vector2(0.24f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(0.4f, 1f, 0.4f), "Food: 200");
        TextMeshProUGUI woodT = CreateTextElement(topPanel, "WoodText", new Vector2(0.26f, 0.1f), new Vector2(0.48f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(0.8f, 0.6f, 0.3f), "Wood: 200");
        TextMeshProUGUI goldT = CreateTextElement(topPanel, "GoldText", new Vector2(0.50f, 0.1f), new Vector2(0.72f, 0.9f), Vector2.zero, Vector2.zero, 18, new Color(1f, 0.85f, 0.2f), "Gold: 100");
        TextMeshProUGUI popT = CreateTextElement(topPanel, "PopText", new Vector2(0.74f, 0.1f), new Vector2(0.98f, 0.9f), Vector2.zero, Vector2.zero, 18, Color.cyan, "Pop: 0/20");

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

        TextMeshProUGUI selInfoT = CreateTextElement(btmPanel, "SelectionInfoText", new Vector2(0.05f, 0.1f), new Vector2(0.95f, 0.9f), Vector2.zero, Vector2.zero, 16, Color.white, "No units selected");

        // 4. Attach & Wire RTSUIManager
        RTSUIManager uiMgr = canvasObj.AddComponent<RTSUIManager>();
        uiMgr.foodText = foodT;
        uiMgr.woodText = woodT;
        uiMgr.goldText = goldT;
        uiMgr.popText = popT;
        uiMgr.selectionInfoText = selInfoT;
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
