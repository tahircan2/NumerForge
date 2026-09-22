using System;
using UnityEngine;

public class FogOfWarManager : MonoBehaviour
{
    private static FogOfWarManager instance;
    public static FogOfWarManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<FogOfWarManager>();
            return instance;
        }
        private set => instance = value;
    }

    public int visionRadiusTiles = 4;
    public string localPlayerTeam = "Player1";
    public bool revealAllMap = false;

    private FogState[,] player1Fog;
    private FogState[,] player2Fog;

    private int sizeX = 40;
    private int sizeY = 40;

    public int SizeX => sizeX;
    public int SizeY => sizeY;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }
        instance = this;

        InitializeFog();
    }

    private void InitializeFog()
    {
        if (GridManager.Instance != null)
        {
            sizeX = GridManager.Instance.gridSizeX;
            sizeY = GridManager.Instance.gridSizeY;
        }
        else
        {
            sizeX = 40;
            sizeY = 40;
        }

        player1Fog = new FogState[sizeX, sizeY];
        player2Fog = new FogState[sizeX, sizeY];

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                player1Fog[x, y] = FogState.Unexplored;
                player2Fog[x, y] = FogState.Unexplored;
            }
        }
    }

    public void InitializeForDynamicMap(int width, int height, float cellSize)
    {
        sizeX = width;
        sizeY = height;
        player1Fog = new FogState[sizeX, sizeY];
        player2Fog = new FogState[sizeX, sizeY];

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                player1Fog[x, y] = FogState.Unexplored;
                player2Fog[x, y] = FogState.Unexplored;
            }
        }

        if (fogPlaneObj != null)
        {
            Destroy(fogPlaneObj);
            fogPlaneObj = null;
        }
        Setup3DFogVisuals();
    }

    private Texture2D fog3DTexture;
    private Color[] fog3DPixels;
    private Material fogMaterial;
    private GameObject fogPlaneObj;

    private void Start()
    {
        if (RTSNetworkManager.Instance != null)
        {
            localPlayerTeam = RTSNetworkManager.Instance.localPlayerId;
        }
        Setup3DFogVisuals();
    }

    private void Setup3DFogVisuals()
    {
        if (fogPlaneObj != null) return;

        GameObject existing = GameObject.Find("FogOfWar_3DPlaneOverlay");
        if (existing != null) Destroy(existing);

        fogPlaneObj = new GameObject("FogOfWar_3DPlaneOverlay");
        fogPlaneObj.transform.position = new Vector3(0, 0.08f, 0);

        MeshFilter mf = fogPlaneObj.AddComponent<MeshFilter>();
        MeshRenderer mr = fogPlaneObj.AddComponent<MeshRenderer>();

        float extent = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX * GridManager.Instance.nodeRadius : 32f;
        Mesh fogMesh = new Mesh();
        fogMesh.name = "FogPlaneMesh_ExplicitWorldCoords";

        Vector3[] vertices = new Vector3[]
        {
            new Vector3(-extent, 0, -extent), // 0: Bottom-Left
            new Vector3( extent, 0, -extent), // 1: Bottom-Right
            new Vector3(-extent, 0,  extent), // 2: Top-Left
            new Vector3( extent, 0,  extent)  // 3: Top-Right
        };

        Vector2[] uvs = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };

        int[] triangles = new int[]
        {
            0, 2, 1,
            2, 3, 1
        };

        fogMesh.vertices = vertices;
        fogMesh.uv = uvs;
        fogMesh.triangles = triangles;
        fogMesh.RecalculateNormals();

        mf.mesh = fogMesh;

        fog3DTexture = new Texture2D(sizeX, sizeY, TextureFormat.RGBA32, false);
        fog3DTexture.filterMode = FilterMode.Bilinear;
        fog3DTexture.wrapMode = TextureWrapMode.Clamp;
        fog3DPixels = new Color[sizeX * sizeY];

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

        fogMaterial = new Material(shader);
        fogMaterial.mainTexture = fog3DTexture;
        fogMaterial.renderQueue = 3000; // Render as transparent overlay (Queue 3000) over ground (Queue 2000)
        mr.material = fogMaterial;
    }

    private void Render3DFogOverlay()
    {
        if (fogPlaneObj == null || fog3DTexture == null || fog3DPixels == null)
        {
            Setup3DFogVisuals();
        }
        else if (fogMaterial != null && fogMaterial.renderQueue != 3000)
        {
            fogMaterial.renderQueue = 3000;
        }

        Color unexploredCol = new Color(0.02f, 0.02f, 0.03f, 0.94f);
        Color exploredCol = new Color(0.06f, 0.06f, 0.08f, 0.55f);
        Color visibleCol = new Color(0.0f, 0.0f, 0.0f, 0.0f);

        int resX = sizeX;
        int resY = sizeY;
        float mapExtent = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX * GridManager.Instance.nodeRadius : 20f;
        float mapDiameter = mapExtent * 2f;

        for (int py = 0; py < resY; py++)
        {
            // Sample world Z coordinate for this row (-mapExtent to +mapExtent)
            float wz = ((py + 0.5f) / resY - 0.5f) * mapDiameter;
            for (int px = 0; px < resX; px++)
            {
                // Sample world X coordinate for this column (-mapExtent to +mapExtent)
                float wx = ((px + 0.5f) / resX - 0.5f) * mapDiameter;

                FogState fs = GetTileStateAtWorldPos(localPlayerTeam, new Vector3(wx, 0, wz));
                int idx = py * resX + px;
                if (fs == FogState.Unexplored)
                {
                    fog3DPixels[idx] = unexploredCol;
                }
                else if (fs == FogState.Explored)
                {
                    fog3DPixels[idx] = exploredCol;
                }
                else
                {
                    fog3DPixels[idx] = visibleCol;
                }
            }
        }

        fog3DTexture.SetPixels(fog3DPixels);
        fog3DTexture.Apply();
    }

    private void Update()
    {
        // Dynamic Player Team Synchronization (AGENTS.md Rule 21: Never hardcode or desync)
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
        {
            localPlayerTeam = SelectionManager.Instance.playerTeam;
        }
        else if (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.localPlayerId))
        {
            localPlayerTeam = RTSNetworkManager.Instance.localPlayerId;
        }

        if (player1Fog == null || player2Fog == null)
        {
            InitializeFog();
        }

        UpdateFogForTeam("Player1", player1Fog);
        UpdateFogForTeam("Player2", player2Fog);

        ApplyEntityVisibility();
        Render3DFogOverlay();
    }

    private void UpdateFogForTeam(string team, FogState[,] fogGrid)
    {
        if (fogGrid == null) return;

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                if (fogGrid[x, y] == FogState.Visible)
                {
                    fogGrid[x, y] = FogState.Explored;
                }
            }
        }

        // Units grant vision
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null || !string.Equals(u.teamId, team, StringComparison.OrdinalIgnoreCase) || u.IsDead) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(u.transform.position);
            if (centerNode == null) continue;

            int uRadius = (u.visionRange > 0) ? (int)u.visionRange : visionRadiusTiles;
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, uRadius, fogGrid);
        }

        // Buildings grant vision
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || !string.Equals(b.teamId, team, StringComparison.OrdinalIgnoreCase) || b.IsDestroyed) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(b.transform.position);
            if (centerNode == null) continue;

            int bRadius = (b is TownCenter) ? 7 : 5;
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, bRadius, fogGrid);
        }
    }

    private void ApplyEntityVisibility()
    {
        // 1. Enemy Units: strictly visible ONLY if tile is FogState.Visible to localPlayerTeam
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null) continue;
            bool isFriendly = !string.IsNullOrEmpty(u.teamId) && string.Equals(u.teamId, localPlayerTeam, StringComparison.OrdinalIgnoreCase);
            if (isFriendly)
            {
                SetEntityVisible(u.gameObject, true);
            }
            else
            {
                bool isVisible = IsTileVisible(localPlayerTeam, u.transform.position);
                SetEntityVisible(u.gameObject, isVisible);
            }
        }

        // 2. Enemy Buildings: visible if Explored or Visible (discovered by scout), hidden if Unexplored
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null) continue;
            bool isFriendly = !string.IsNullOrEmpty(b.teamId) && string.Equals(b.teamId, localPlayerTeam, StringComparison.OrdinalIgnoreCase);
            if (isFriendly)
            {
                SetEntityVisible(b.gameObject, true);
            }
            else
            {
                FogState fs = GetTileStateAtWorldPos(localPlayerTeam, b.transform.position);
                bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
                SetEntityVisible(b.gameObject, isDiscovered);
            }
        }

        // 3. Resource Nodes: visible if Explored or Visible (discovered by scout), hidden if Unexplored
        ResourceNode[] resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            if (r == null) continue;
            FogState fs = GetTileStateAtWorldPos(localPlayerTeam, r.transform.position);
            bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
            SetEntityVisible(r.gameObject, isDiscovered);
        }

        // 4. Arithmetic Obelisk: visible if Explored or Visible (discovered by scout), hidden if Unexplored
        ArithmeticObelisk[] obelisks = FindObjectsByType<ArithmeticObelisk>();
        foreach (var o in obelisks)
        {
            if (o == null) continue;
            FogState fs = GetTileStateAtWorldPos(localPlayerTeam, o.transform.position);
            bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
            SetEntityVisible(o.gameObject, isDiscovered);
        }
    }

    private void SetEntityVisible(GameObject go, bool visible)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].enabled != visible)
            {
                renderers[i].enabled = visible;
            }
        }

        Canvas[] canvases = go.GetComponentsInChildren<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
        {
            if (canvases[i] != null && canvases[i].enabled != visible)
            {
                canvases[i].enabled = visible;
            }
        }

        Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null && colliders[i].enabled != visible)
            {
                colliders[i].enabled = visible;
            }
        }
    }

    private void RevealVisionRadius(int cx, int cy, int radius, FogState[,] fogGrid)
    {
        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                if (x * x + y * y <= radius * radius)
                {
                    int tx = cx + x;
                    int ty = cy + y;

                    if (tx >= 0 && tx < sizeX && ty >= 0 && ty < sizeY)
                    {
                        fogGrid[tx, ty] = FogState.Visible;
                    }
                }
            }
        }
    }

    public FogState GetTileState(string team, int gridX, int gridY)
    {
        if (revealAllMap) return FogState.Visible;
        if (player1Fog == null || player2Fog == null) InitializeFog();
        if (gridX < 0 || gridX >= sizeX || gridY < 0 || gridY >= sizeY) return FogState.Unexplored;
        FogState[,] grid = team == "Player1" ? player1Fog : player2Fog;
        if (grid == null) return FogState.Unexplored;
        return grid[gridX, gridY];
    }

    public FogState GetTileStateAtWorldPos(string team, Vector3 worldPos)
    {
        if (GridManager.Instance == null) return FogState.Unexplored;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node == null) return FogState.Unexplored;
        return GetTileState(team, node.gridX, node.gridY);
    }

    public bool IsTileVisible(string team, Vector3 worldPos)
    {
        if (GridManager.Instance == null) return false;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node == null) return false;
        return GetTileState(team, node.gridX, node.gridY) == FogState.Visible;
    }
}
