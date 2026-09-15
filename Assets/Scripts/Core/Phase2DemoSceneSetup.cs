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

    private void SetupUI()
    {
        if (FindAnyObjectByType<RTSUIManager>() != null) return;

        GameObject canvasObj = new GameObject("RTS_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObj.AddComponent<CanvasScaler>();
        canvasObj.AddComponent<GraphicRaycaster>();

        // Text HUD Panel
        GameObject hudTextObj = new GameObject("HUD_Text");
        hudTextObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rt = hudTextObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.02f, 0.92f);
        rt.anchorMax = new Vector2(0.5f, 0.98f);

        TextMeshProUGUI hudText = hudTextObj.AddComponent<TextMeshProUGUI>();
        hudText.fontSize = 20;
        hudText.color = Color.white;
        hudText.text = "CSE377 RTS — Food: 200 | Wood: 200 | Gold: 100 | Pop: 0/20";

        RTSUIManager uiMgr = canvasObj.AddComponent<RTSUIManager>();
        uiMgr.foodText = hudText;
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
