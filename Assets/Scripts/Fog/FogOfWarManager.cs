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
        if (fogMistCapObj != null)
        {
            Destroy(fogMistCapObj);
            fogMistCapObj = null;
        }
        Setup3DFogVisuals();
    }

    private Texture2D fog3DTexture;
    private Color32[] fog3DPixels;  // G8-2: Color32 (4 byte/px) vs Color (16 byte/px) = 4x smaller buffer
    private Material fogMaterial;
    private GameObject fogPlaneObj;

    // Volumetric-look upgrade: a second, terrain-hugging layer raised above the ground plane so
    // the fog reads as an actual mist volume (thickness + soft top fade) instead of a flat 2D
    // painted decal. Both layers are built ONCE per map (not per-frame) from the static terrain
    // heightmap, so the runtime cost stays identical to the old flat-quad approach.
    private GameObject fogMistCapObj;
    private Material fogMistMaterial;
    private const int FogMeshResolution = 48;   // Fixed vertex budget regardless of map size (2,401 verts/layer)
    private const float FogFloorHeightOffset = 0.15f;
    private const float FogMistCapHeight = 2.4f;

    // G8-2: Pre-computed Color32 fog constants — no float→byte conversion per tick
    private static readonly Color32 C32_UNEXPLORED = new Color32(5,  5,  7,  240);
    private static readonly Color32 C32_EXPLORED   = new Color32(15, 15, 20, 140);
    private static readonly Color32 C32_VISIBLE    = new Color32(0,  0,  0,  0);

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
        GameObject existingCap = GameObject.Find("FogOfWar_MistCap");
        if (existingCap != null) Destroy(existingCap);

        float extent = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX * GridManager.Instance.nodeRadius : 32f;

        fog3DTexture = new Texture2D(sizeX, sizeY, TextureFormat.RGBA32, false);
        fog3DTexture.filterMode = FilterMode.Bilinear;
        fog3DTexture.wrapMode = TextureWrapMode.Clamp;
        fog3DPixels = new Color32[sizeX * sizeY]; // G8-2: 4 bytes/pixel instead of 16

        // Layer 1: terrain-conforming "floor" — replaces the old single flat quad so the fog
        // hugs the real ground contour (hills/riverbanks) instead of a fixed world Y, and can be
        // depth-sorted like any other 3D surface instead of an always-on-top screen decal.
        fogPlaneObj = new GameObject("FogOfWar_3DPlaneOverlay");
        MeshFilter mf = fogPlaneObj.AddComponent<MeshFilter>();
        MeshRenderer mr = fogPlaneObj.AddComponent<MeshRenderer>();
        mf.sharedMesh = BuildTerrainConformingFogMesh(extent, FogFloorHeightOffset);

        Shader shader = Shader.Find("Custom/FogOfWarOverlay");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");

        fogMaterial = new Material(shader);
        fogMaterial.mainTexture = fog3DTexture;
        fogMaterial.renderQueue = 4100; // Overlay queue with ZTest Always for progressive masking over water & 3D objects
        mr.material = fogMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // Layer 2: raised, softly-fading "mist cap" — gives the fog actual vertical thickness
        // ("hacim") rather than a flat painted floor. It follows the same terrain contour, offset
        // upward, and uses a dedicated shader that fades alpha with a drifting noise so it reads
        // as a living mist volume instead of a second static decal.
        fogMistCapObj = new GameObject("FogOfWar_MistCap");
        MeshFilter capMf = fogMistCapObj.AddComponent<MeshFilter>();
        MeshRenderer capMr = fogMistCapObj.AddComponent<MeshRenderer>();
        capMf.sharedMesh = BuildTerrainConformingFogMesh(extent, FogMistCapHeight);

        Shader mistShader = Shader.Find("Custom/FogOfWarMistCap");
        if (mistShader == null) mistShader = shader;
        fogMistMaterial = new Material(mistShader);
        fogMistMaterial.mainTexture = fog3DTexture;
        fogMistMaterial.renderQueue = 4101;
        capMr.material = fogMistMaterial;
        capMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        capMr.receiveShadows = false;
    }

    /// <summary>
    /// Builds a subdivided quad (fixed FogMeshResolution regardless of map size, so cost stays
    /// bounded) whose vertices sample the real terrain height, offset vertically by
    /// heightOffset. Built once per map load — never per-frame — so this costs nothing at runtime.
    /// </summary>
    private Mesh BuildTerrainConformingFogMesh(float extent, float heightOffset)
    {
        int res = FogMeshResolution;
        var verts = new Vector3[(res + 1) * (res + 1)];
        var uvs = new Vector2[verts.Length];
        var tris = new int[res * res * 6];

        for (int zi = 0; zi <= res; zi++)
        {
            float tz = (float)zi / res;
            float wz = Mathf.Lerp(-extent, extent, tz);
            for (int xi = 0; xi <= res; xi++)
            {
                float tx = (float)xi / res;
                float wx = Mathf.Lerp(-extent, extent, tx);
                float groundY = MapVisualBuilder.GetTerrainHeightAtWorld(new Vector3(wx, 0, wz));
                int vi = zi * (res + 1) + xi;
                verts[vi] = new Vector3(wx, groundY + heightOffset, wz);
                uvs[vi] = new Vector2(tx, tz);
            }
        }

        int ti = 0;
        for (int zi = 0; zi < res; zi++)
        {
            for (int xi = 0; xi < res; xi++)
            {
                int i0 = zi * (res + 1) + xi;
                int i1 = i0 + 1;
                int i2 = i0 + (res + 1);
                int i3 = i2 + 1;
                tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
            }
        }

        Mesh mesh = new Mesh { name = "FogMesh_TerrainConforming" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void Render3DFogOverlay()
    {
        if (fogPlaneObj == null || fog3DTexture == null || fog3DPixels == null)
        {
            Setup3DFogVisuals();
        }
        else
        {
            if (fogMaterial != null && fogMaterial.renderQueue != 4100) fogMaterial.renderQueue = 4100;
            if (fogMistMaterial != null && fogMistMaterial.renderQueue != 4101) fogMistMaterial.renderQueue = 4101;
        }

        // G8-2: Pre-computed Color32 constants, no per-pixel float math
        int resX = sizeX;
        int resY = sizeY;
        float mapExtent = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX * GridManager.Instance.nodeRadius : 20f;
        float mapDiameter = mapExtent * 2f;

        for (int py = 0; py < resY; py++)
        {
            float wz = ((py + 0.5f) / resY - 0.5f) * mapDiameter;
            for (int px = 0; px < resX; px++)
            {
                float wx = ((px + 0.5f) / resX - 0.5f) * mapDiameter;

                FogState fs = GetTileStateAtWorldPos(localPlayerTeam, new Vector3(wx, 0, wz));
                int idx = py * resX + px;
                fog3DPixels[idx] = fs switch
                {
                    FogState.Unexplored => C32_UNEXPLORED,
                    FogState.Explored   => C32_EXPLORED,
                    _                   => C32_VISIBLE
                };
            }
        }

        fog3DTexture.SetPixels32(fog3DPixels);
        fog3DTexture.Apply(false); // false = skip mipmap update (fog texture has no mipmaps)

        Shader.SetGlobalTexture("_FogTex", fog3DTexture);
        Shader.SetGlobalVector("_FogMapBounds", new Vector4(-mapExtent, -mapExtent, mapDiameter, mapDiameter));
    }

    // ── P1-3 Entity Registry ────────────────────────────────────────────────
    // Instead of FindObjectsByType every frame (300+ scene searches/sec),
    // units/buildings/resources register/deregister themselves here.
    private static readonly System.Collections.Generic.HashSet<Unit> registeredUnits = new();
    private static readonly System.Collections.Generic.HashSet<Building> registeredBuildings = new();
    private static readonly System.Collections.Generic.HashSet<ResourceNode> registeredResources = new();
    private static readonly System.Collections.Generic.HashSet<ArithmeticObelisk> registeredObelisks = new();

    public class EnvironmentDecorationItem
    {
        public GameObject gameObject;
        public Vector3 position;
        public int gridX;
        public int gridY;
        public bool isRevealed;
    }
    private static readonly System.Collections.Generic.List<EnvironmentDecorationItem> registeredDecorations = new();

    public static System.Collections.Generic.HashSet<Unit> RegisteredUnits => registeredUnits;
    public static System.Collections.Generic.HashSet<Building> RegisteredBuildings => registeredBuildings;
    public static System.Collections.Generic.HashSet<ResourceNode> RegisteredResources => registeredResources;
    public static System.Collections.Generic.HashSet<ArithmeticObelisk> RegisteredObelisks => registeredObelisks;

    public static void RegisterUnit(Unit u)     { if (u != null) registeredUnits.Add(u); }
    public static void UnregisterUnit(Unit u)   { registeredUnits.Remove(u); }
    public static void RegisterBuilding(Building b)     { if (b != null) registeredBuildings.Add(b); }
    public static void UnregisterBuilding(Building b)   { registeredBuildings.Remove(b); }
    public static void RegisterResource(ResourceNode r)   { if (r != null) registeredResources.Add(r); }
    public static void UnregisterResource(ResourceNode r) { registeredResources.Remove(r); }
    public static void RegisterObelisk(ArithmeticObelisk o)   { if (o != null) registeredObelisks.Add(o); }
    public static void UnregisterObelisk(ArithmeticObelisk o) { registeredObelisks.Remove(o); }

    public static void ClearEnvironmentDecorations()
    {
        registeredDecorations.Clear();
    }

    public static void RegisterEnvironmentDecoration(GameObject go, Vector3 worldPos)
    {
        if (go == null) return;
        int gx = 0, gy = 0;
        if (GridManager.Instance != null)
        {
            var node = GridManager.Instance.NodeFromWorldPoint(worldPos);
            if (node != null) { gx = node.gridX; gy = node.gridY; }
        }

        go.SetActive(true); // Always keep active so 3D meshes render and mask progressively under FogOfWarOverlay

        registeredDecorations.Add(new EnvironmentDecorationItem
        {
            gameObject = go,
            position = worldPos,
            gridX = gx,
            gridY = gy,
            isRevealed = true
        });
    }

    /// <summary>Destroys registered decor whose XZ position lies inside <paramref name="footprint"/> (height ignored:
    /// decor sits on terrain, which may be above/below the building's pivot).</summary>
    public static void RemoveEnvironmentDecorationsInBounds(Bounds footprint)
    {
        Vector3 min = footprint.min, max = footprint.max;
        for (int i = registeredDecorations.Count - 1; i >= 0; i--)
        {
            var d = registeredDecorations[i];
            if (d.position.x < min.x || d.position.x > max.x || d.position.z < min.z || d.position.z > max.z) continue;
            if (d.gameObject != null) Destroy(d.gameObject);
            registeredDecorations.RemoveAt(i);
        }
    }

    // ── P1-3: 10 Hz Ticker & Dirty Flag ────────────────────────────────────
    private const float FogUpdateInterval = 0.1f; // 10 Hz
    private float fogUpdateTimer = 0f;
    private bool fogDirty = true;

    public void MarkFogDirty() { fogDirty = true; }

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

        // P1-3: Only recalculate fog at 10 Hz (or when marked dirty) to avoid CPU+GPU cost
        fogUpdateTimer += Time.deltaTime;
        if (!fogDirty && fogUpdateTimer < FogUpdateInterval) return;
        fogUpdateTimer = 0f;
        fogDirty = false;

        UpdateFogForTeam("Player1", player1Fog);
        UpdateFogForTeam("Player2", player2Fog);

        UpdateDecorationVisibility();
        ApplyEntityVisibility();
        Render3DFogOverlay();
    }

    private void UpdateDecorationVisibility()
    {
        if (registeredDecorations.Count == 0) return;
        for (int i = registeredDecorations.Count - 1; i >= 0; i--)
        {
            var d = registeredDecorations[i];
            if (d.gameObject == null)
            {
                registeredDecorations.RemoveAt(i);
                continue;
            }
            if (!d.gameObject.activeSelf)
            {
                d.gameObject.SetActive(true);
            }
        }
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

        // Units grant vision — use registry, NO FindObjectsByType
        foreach (var u in registeredUnits)
        {
            if (u == null || !string.Equals(u.teamId, team, StringComparison.OrdinalIgnoreCase) || u.IsDead) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(u.transform.position);
            if (centerNode == null) continue;

            float weather = WeatherManager.Instance != null ? WeatherManager.Instance.GetVisionMultiplier(u.transform.position) : 1f;
            int uRadius = Mathf.RoundToInt(u.visionRange * weather); // units.json visionRadius (tiles)
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, uRadius, fogGrid);
        }

        // Buildings grant vision — use registry
        foreach (var b in registeredBuildings)
        {
            if (b == null || !string.Equals(b.teamId, team, StringComparison.OrdinalIgnoreCase) || b.IsDestroyed) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(b.transform.position);
            if (centerNode == null) continue;

            int bRadius = GameData.GetBuilding(b.buildingType).visionRadius; // buildings.json (tiles)
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, bRadius, fogGrid);
        }
    }

    private void ApplyEntityVisibility()
    {
        // 1. Enemy Units: visible ONLY if tile is FogState.Visible (current line-of-sight)
        foreach (var u in registeredUnits)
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

        // 2. Enemy Buildings: visible ONLY if currently in line-of-sight vision (FogState.Visible)
        // Hard Rule 10: Enemy towers/buildings under fog of war (Unexplored or Explored) are hidden from view
        foreach (var b in registeredBuildings)
        {
            if (b == null) continue;
            bool isFriendly = !string.IsNullOrEmpty(b.teamId) && string.Equals(b.teamId, localPlayerTeam, StringComparison.OrdinalIgnoreCase);
            if (isFriendly)
            {
                SetEntityVisible(b.gameObject, true);
            }
            else
            {
                bool isVisible = IsTileVisible(localPlayerTeam, b.transform.position);
                SetEntityVisible(b.gameObject, isVisible);
            }
        }

        // 3. Resource Nodes: visible once discovered (Explored or Visible)
        foreach (var r in registeredResources)
        {
            if (r == null) continue;
            FogState fs = GetTileStateAtWorldPos(localPlayerTeam, r.transform.position);
            bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
            SetEntityVisible(r.gameObject, isDiscovered);
        }

        // 4. Arithmetic Obelisks: visible once discovered (Explored or Visible)
        foreach (var o in registeredObelisks)
        {
            if (o == null) continue;
            FogState fs = GetTileStateAtWorldPos(localPlayerTeam, o.transform.position);
            bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
            SetEntityVisible(o.gameObject, isDiscovered);
        }
    }


    // Shared scratch lists and a per-object name verdict: the per-tick walk used to allocate three arrays per
    // entity plus a string per renderer (Object.name allocates). Main thread only, never reentrant.
    private static readonly System.Collections.Generic.List<Renderer> RendererScratch = new System.Collections.Generic.List<Renderer>(16);
    private static readonly System.Collections.Generic.List<Canvas> CanvasScratch = new System.Collections.Generic.List<Canvas>(4);
    private static readonly System.Collections.Generic.List<CanvasGroup> GroupScratch = new System.Collections.Generic.List<CanvasGroup>(4);
    private static readonly System.Collections.Generic.Dictionary<EntityId, bool> SkipByName = new System.Collections.Generic.Dictionary<EntityId, bool>();

    private static bool NameSkip(UnityEngine.Object o, string part)
    {
        EntityId id = o.GetEntityId();
        if (!SkipByName.TryGetValue(id, out bool skip)) SkipByName[id] = skip = o.name.Contains(part);
        return skip;
    }

    private void SetEntityVisible(GameObject go, bool visible)
    {
        if (go == null) return;

        // 1. Toggle VisualRoot GameObject if present (Hard Rule 8 / 10)
        Transform vr = go.transform.Find("VisualRoot");
        if (vr != null && vr.gameObject.activeSelf != visible)
        {
            vr.gameObject.SetActive(visible);
        }

        // 2. Comprehensive renderer toggle across root and all children (SkinnedMeshRenderer, MeshRenderer)
        go.GetComponentsInChildren(true, RendererScratch);
        for (int i = 0; i < RendererScratch.Count; i++)
        {
            var r = RendererScratch[i];
            if (r != null && r.enabled != visible && !NameSkip(r.gameObject, "UCX"))
            {
                r.enabled = visible;
            }
        }

        // 3. Canvases (Overhead HealthBar, billboard UI)
        go.GetComponentsInChildren(true, CanvasScratch);
        for (int i = 0; i < CanvasScratch.Count; i++)
        {
            if (CanvasScratch[i] != null && CanvasScratch[i].enabled != visible)
            {
                CanvasScratch[i].enabled = visible;
            }
        }

        // 4. CanvasGroups (Exclude HealthBar_Container so WorldHealthBar auto-fade controls alpha smoothly)
        go.GetComponentsInChildren(true, GroupScratch);
        for (int i = 0; i < GroupScratch.Count; i++)
        {
            if (GroupScratch[i] != null && !NameSkip(GroupScratch[i].gameObject, "HealthBar_Container"))
            {
                GroupScratch[i].alpha = visible ? 1f : 0f;
            }
        }

        // 5. Special root-attached accessories (CarryBasket, Weapons, Shields)
        Transform basket = go.transform.Find("Worker_CarryBasket");
        if (basket != null && basket.gameObject.activeSelf != visible)
        {
            basket.gameObject.SetActive(visible);
        }

        // Note: Colliders are deliberately NOT disabled here.
        // Physical obstacles (buildings, units) must remain active in PhysX so raycasts,
        // pathfinding clearance, and unit separation steering work correctly in all fog states.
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
