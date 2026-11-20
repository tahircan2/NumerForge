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

        ForgetLastSeen(lastSeenP1);
        ForgetLastSeen(lastSeenP2);
        seenStockP1.Clear();
        seenStockP2.Clear();
        seenUnitsP1.Clear();
        seenUnitsP2.Clear();
        ClearResourceGhosts();
        DestroyFogVisuals();
        Setup3DFogVisuals();
    }

    private void OnDestroy()
    {
        ClearResourceGhosts();
        if (instance == this) DestroyFogVisuals();
    }

    private void DestroyFogVisuals()
    {
        if (fogPlaneObj != null)
        {
            Destroy(fogPlaneObj.GetComponent<MeshFilter>().sharedMesh);
            Destroy(fogPlaneObj);
        }
        if (fogMaterial != null) Destroy(fogMaterial);
        if (fog3DTexture != null) Destroy(fog3DTexture);
        ReleaseMaskRTs();
        Shader.SetGlobalTexture(FowMaskId, Texture2D.whiteTexture); // fail closed: no stale mask from the previous map
        fogPlaneObj = null;
        fogMaterial = null;
        fog3DTexture = null;
        fog3DPixels = null;
    }

    private Texture2D fog3DTexture;
    private ushort[] fog3DPixels;
    private RenderTexture maskTemp, maskA, maskB;   // x4 upsample RG; A/B ping-pong for temporal smoothing
    private Material blurMat;
    private bool maskPrimed;
    private const int MaskUpsample = 4;
    private const float MaskOpenTime = 0.15f, MaskCloseTime = 0.6f;
    private Material fogMaterial;
    private GameObject fogPlaneObj;

    // One terrain-conforming layer. The raised "mist cap" was removed: it sampled the mask by its own UV 2.4 m above
    // the ground, so from the tilted camera its fog edge sat off the real tile edge (parallax), and it was a second
    // full-screen ZTest Always transparent pass (overdraw).
    private const int FogMeshResolution = 48;   // Fixed vertex budget regardless of map size (2,401 verts)
    private const float FogFloorHeightOffset = 0.15f;

    // Raw mask per tile, two independent channels: R unexplored, G not visible (visible 0/0, explored 0/1, unexplored 1/1).
    private const ushort MaskVisible = 0x0000, MaskExplored = 0xFF00, MaskUnexplored = 0xFFFF;
    private static readonly int FowMaskId = Shader.PropertyToID("_FowMask");
    private static readonly int FowMapBoundsId = Shader.PropertyToID("_FowMapBounds");
    private static readonly int PrevTexId = Shader.PropertyToID("_PrevTex");
    private static readonly int TileUVId = Shader.PropertyToID("_TileUV");
    private static readonly int RatesId = Shader.PropertyToID("_Rates");

    private void Start()
    {
        if (RTSNetworkManager.Instance != null)
        {
            localPlayerTeam = RTSNetworkManager.Instance.localPlayerId;
        }
        Setup3DFogVisuals();
    }

    private float CellSize => GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;
    private float HalfWorldX => sizeX * CellSize * 0.5f;
    private float HalfWorldZ => sizeY * CellSize * 0.5f;

    private void Setup3DFogVisuals()
    {
        if (fogPlaneObj != null) return;

        GameObject existing = GameObject.Find("FogOfWar_3DPlaneOverlay");
        if (existing != null) Destroy(existing);

        // One texel per fog tile: pixel (x, y) is fogGrid[x, y]; the mesh UV spans the grid's world rect.
        fog3DTexture = new Texture2D(sizeX, sizeY, TextureFormat.RG16, false, true);
        fog3DTexture.filterMode = FilterMode.Bilinear;
        fog3DTexture.wrapMode = TextureWrapMode.Clamp;
        fog3DPixels = new ushort[sizeX * sizeY];
        CreateMaskRTs();
        Shader.SetGlobalVector(FowMapBoundsId, new Vector4(-HalfWorldX, -HalfWorldZ, HalfWorldX * 2f, HalfWorldZ * 2f));

        fogPlaneObj = new GameObject("FogOfWar_3DPlaneOverlay");
        MeshFilter mf = fogPlaneObj.AddComponent<MeshFilter>();
        MeshRenderer mr = fogPlaneObj.AddComponent<MeshRenderer>();
        mf.sharedMesh = BuildTerrainConformingFogMesh(HalfWorldX, HalfWorldZ, FogFloorHeightOffset);

        Shader shader = Shader.Find("Custom/FogOfWarOverlay");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");

        fogMaterial = new Material(shader);
        fogMaterial.renderQueue = 4100; // Overlay queue with ZTest Always for progressive masking over water & 3D objects
        mr.sharedMaterial = fogMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Camera main = Camera.main;
        if (main != null && main.GetComponent<FogComposite>() == null) main.gameObject.AddComponent<FogComposite>();
    }

    /// <summary>
    /// Builds a subdivided quad (fixed FogMeshResolution regardless of map size, so cost stays
    /// bounded) whose vertices sample the real terrain height, offset vertically by
    /// heightOffset. Built once per map load — never per-frame — so this costs nothing at runtime.
    /// </summary>
    private Mesh BuildTerrainConformingFogMesh(float halfX, float halfZ, float heightOffset)
    {
        int res = FogMeshResolution;
        var verts = new Vector3[(res + 1) * (res + 1)];
        var uvs = new Vector2[verts.Length];
        var tris = new int[res * res * 6];

        for (int zi = 0; zi <= res; zi++)
        {
            float tz = (float)zi / res;
            float wz = Mathf.Lerp(-halfZ, halfZ, tz);
            for (int xi = 0; xi <= res; xi++)
            {
                float tx = (float)xi / res;
                float wx = Mathf.Lerp(-halfX, halfX, tx);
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
        if (fogPlaneObj == null || fog3DTexture == null || fog3DPixels == null) Setup3DFogVisuals();

        FogState[,] grid = GridFor(localPlayerTeam);
        for (int y = 0; y < sizeY; y++)
        {
            int row = y * sizeX;
            for (int x = 0; x < sizeX; x++)
            {
                fog3DPixels[row + x] = revealAllMap ? MaskVisible : grid[x, y] switch
                {
                    FogState.Unexplored => MaskUnexplored,
                    FogState.Explored   => MaskExplored,
                    _                   => MaskVisible
                };
            }
        }

        fog3DTexture.SetPixelData(fog3DPixels, 0);
        fog3DTexture.Apply(false);
        fogPlaneObj.SetActive(!FogComposite.Active); // flat overlay is only the unsupported-shader fallback

        float hx = HalfWorldX, hz = HalfWorldZ;
        Shader.SetGlobalVector(FowMapBoundsId, new Vector4(-hx, -hz, hx * 2f, hz * 2f));
    }

    private void CreateMaskRTs()
    {
        ReleaseMaskRTs();
        Shader sh = Shader.Find("Hidden/FowMaskBlur");
        if (sh == null || !sh.isSupported || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        blurMat = new Material(sh);
        int w = sizeX * MaskUpsample, h = sizeY * MaskUpsample;
        var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf) ? RenderTextureFormat.RGHalf : RenderTextureFormat.ARGBHalf;
        RenderTexture Make() => new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        maskTemp = Make(); maskA = Make(); maskB = Make();
        maskPrimed = false;
    }

    private void ReleaseMaskRTs()
    {
        foreach (var rt in new[] { maskTemp, maskA, maskB }) if (rt != null) { if (RenderTexture.active == rt) RenderTexture.active = null; rt.Release(); Destroy(rt); }
        if (blurMat != null) Destroy(blurMat);
        maskTemp = maskA = maskB = null;
        blurMat = null;
    }

    // Per frame: raw tile mask -> blur -> temporal ease (open fast, close slow); result is the global _FowMask.
    private void SmoothMask()
    {
        if (fog3DTexture == null) return;
        if (blurMat == null || maskA == null) { Shader.SetGlobalTexture(FowMaskId, fog3DTexture); return; } // raw authoritative mask
        if (!maskPrimed)
        {
            // New map or first frame: start fully fogged so the reveal eases in instead of popping.
            RenderTexture.active = maskA; GL.Clear(false, true, Color.white); RenderTexture.active = null;
            maskPrimed = true;
        }
        float dt = Time.unscaledDeltaTime;
        blurMat.SetVector(TileUVId, new Vector2(1f / sizeX, 1f / sizeY));
        blurMat.SetVector(RatesId, GameSettings.ReducedMotion ? Vector2.one : new Vector2(dt / MaskOpenTime, dt / MaskCloseTime));
        blurMat.SetTexture(PrevTexId, maskA);
        Graphics.Blit(fog3DTexture, maskTemp, blurMat, 0);
        Graphics.Blit(maskTemp, maskB, blurMat, 1);
        (maskA, maskB) = (maskB, maskA);
        Shader.SetGlobalTexture(FowMaskId, maskA);
    }

    private FogState[,] GridFor(string team) =>
        string.Equals(team, "Player1", StringComparison.OrdinalIgnoreCase) ? player1Fog : player2Fog;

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
        public Renderer[] renderers;
    }
    private static readonly System.Collections.Generic.List<EnvironmentDecorationItem> registeredDecorations = new();

    public static System.Collections.Generic.HashSet<Unit> RegisteredUnits => registeredUnits;
    public static System.Collections.Generic.HashSet<Building> RegisteredBuildings => registeredBuildings;
    public static System.Collections.Generic.HashSet<ResourceNode> RegisteredResources => registeredResources;
    public static System.Collections.Generic.HashSet<ArithmeticObelisk> RegisteredObelisks => registeredObelisks;

    // Vision sources changing (spawn, death, construction finished, destroyed, garrison) recompute fog on the next
    // tick instead of waiting for the interval; events within one frame coalesce into that single update.
    public static void RegisterUnit(Unit u)     { if (u != null) registeredUnits.Add(u); VisionChanged(); }
    public static void UnregisterUnit(Unit u)   { registeredUnits.Remove(u); if (u != null) Visuals.Remove(u.gameObject); VisionChanged(); }
    public static void RegisterBuilding(Building b)     { if (b != null) registeredBuildings.Add(b); VisionChanged(); }
    public static void UnregisterBuilding(Building b)   { registeredBuildings.Remove(b); if (b != null) Visuals.Remove(b.gameObject); VisionChanged(); }
    public static void VisionChanged() { if (instance != null) instance.fogDirty = true; }
    public static void RegisterResource(ResourceNode r)   { if (r != null) registeredResources.Add(r); }
    public static void UnregisterResource(ResourceNode r) { registeredResources.Remove(r); if (r != null) Visuals.Remove(r.gameObject); }
    public static void RegisterObelisk(ArithmeticObelisk o)   { if (o != null) registeredObelisks.Add(o); }
    public static void UnregisterObelisk(ArithmeticObelisk o) { registeredObelisks.Remove(o); if (o != null) Visuals.Remove(o.gameObject); }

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
            renderers = go.GetComponentsInChildren<Renderer>(true)
        });
    }

    /// <summary>Destroys registered decor whose XZ position lies inside <paramref name="footprint"/> (height ignored:
    /// decor sits on terrain, which may be above/below the building's pivot).</summary>
    public static void RemoveEnvironmentDecorationsInBounds(Bounds footprint)
    {
        GrassRenderer.Instance?.ClearBounds(footprint);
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

        SmoothMask();

        // P1-3: Only recalculate fog at 10 Hz (or when marked dirty) to avoid CPU+GPU cost
        fogUpdateTimer += Time.deltaTime;
        if (!fogDirty && fogUpdateTimer < FogUpdateInterval) return;
        fogUpdateTimer = 0f;
        fogDirty = false;

        if (!HostOwnsVision("Player1")) UpdateFogForTeam("Player1", player1Fog);
        if (!HostOwnsVision("Player2")) UpdateFogForTeam("Player2", player2Fog);
        UpdateLastSeen("Player1", lastSeenP1);
        UpdateLastSeen("Player2", lastSeenP2);
        UpdateSeenStock("Player1", seenStockP1);
        UpdateSeenStock("Player2", seenStockP2);
        UpdateSeenUnits("Player1", seenUnitsP1);
        UpdateSeenUnits("Player2", seenUnitsP2);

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
            // OPT-03: under opaque unexplored fog decor is invisible but still drawn; it stays off until its tile (or a
            // neighbour, for the blurred fog edge) is first explored, then is never hidden again.
            if (d.isRevealed) continue;
            bool explored = false;
            for (int x = d.gridX - 1; x <= d.gridX + 1 && !explored; x++)
                for (int y = d.gridY - 1; y <= d.gridY + 1 && !explored; y++)
                    explored = GetTileState(localPlayerTeam, x, y) != FogState.Unexplored;
            foreach (var r in d.renderers) if (r != null) r.enabled = explored;
            d.isRevealed = explored;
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
            if (u == null || !string.Equals(u.teamId, team, StringComparison.OrdinalIgnoreCase) || u.IsDead || u.IsGarrisoned) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(u.transform.position);
            if (centerNode == null) continue;

            float weather = WeatherManager.Instance != null ? WeatherManager.Instance.GetVisionMultiplier(u.transform.position) : 1f;
            int uRadius = Mathf.RoundToInt(u.visionRange * weather * MatchModifiers.Vision); // units.json visionRadius (tiles)
            RevealLineOfSight(centerNode.gridX, centerNode.gridY, uRadius, fogGrid);
        }

        // Buildings grant vision over their own footprint, so they keep the plain circle — use registry
        foreach (var b in registeredBuildings)
        {
            // A construction site has no type behaviour, vision included, until it is finished (Building.Create).
            if (b == null || !string.Equals(b.teamId, team, StringComparison.OrdinalIgnoreCase) || b.IsDestroyed || b.IsUnderConstruction) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(b.transform.position);
            if (centerNode == null) continue;

            int bRadius = Mathf.Max(1, Mathf.RoundToInt(GameData.GetBuilding(b.buildingType).visionRadius * MatchModifiers.Vision)); // buildings.json (tiles)
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, bRadius, fogGrid);
        }

        // A wood node blocks sight (FOG-02b), so line of sight reaches only its edge tiles, never the centre tile every
        // resource check reads (render, stock memory, minimap, worker retarget, AI). Seeing an edge reveals the node.
        foreach (var r in registeredResources)
            if (r != null && r.resourceType == ResourceType.Wood) RevealNodeIfEdgeVisible(r, fogGrid);
    }

    private void RevealNodeIfEdgeVisible(ResourceNode r, FogState[,] fogGrid)
    {
        var gm = GridManager.Instance;
        if (gm == null) return;
        Bounds f = GridManager.ObstacleFootprint(r);
        var inset = new Vector3(0.05f, 0f, 0.05f); // a bounds edge on a tile border must not pull in the neighbour tile
        Node lo = gm.NodeFromWorldPoint(f.min + inset), hi = gm.NodeFromWorldPoint(f.max - inset);
        if (lo == null || hi == null) return;
        int x0 = Mathf.Max(0, lo.gridX), x1 = Mathf.Min(sizeX - 1, hi.gridX);
        int y0 = Mathf.Max(0, lo.gridY), y1 = Mathf.Min(sizeY - 1, hi.gridY);
        bool seen = false;
        for (int x = x0; x <= x1 && !seen; x++)
            for (int y = y0; y <= y1 && !seen; y++)
                seen = fogGrid[x, y] == FogState.Visible;
        if (!seen) return;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                fogGrid[x, y] = FogState.Visible;
    }

    private void ApplyEntityVisibility()
    {
        UpdateResourceGhosts();
        // Enemy units: only on a Visible tile.
        foreach (var u in registeredUnits)
        {
            if (u == null) continue;
            SetEntityVisible(u.gameObject, ShowsLive(u));
        }

        // Enemy buildings: as last seen by the local team — drawn once seen, until the tile is seen without them.
        // Out of sight the model stays but its UI (live health bar) does not.
        var seen = LastSeenBuildings(localPlayerTeam);
        foreach (var b in registeredBuildings)
        {
            if (b == null) continue;
            bool live = ShowsLive(b);
            SetEntityVisible(b.gameObject, live || seen.ContainsKey(b.buildingId), live);
        }

        // Resources and obelisks: once discovered.
        foreach (var r in registeredResources)
        {
            if (r == null) continue;
            SetEntityVisible(r.gameObject, GetTileStateAtWorldPos(localPlayerTeam, r.transform.position) != FogState.Unexplored);
        }
        foreach (var o in registeredObelisks)
        {
            if (o == null) continue;
            SetEntityVisible(o.gameObject, GetTileStateAtWorldPos(localPlayerTeam, o.transform.position) != FogState.Unexplored);
        }
    }

    /// <summary>True while <paramref name="u"/> is drawn for the local player: out of a garrison and own or on a Visible tile.</summary>
    public bool ShowsLive(Unit u) => !u.IsGarrisoned && (IsFriendly(u.teamId) || IsTileVisible(localPlayerTeam, u.transform.position));

    /// <summary>True while the local player sees <paramref name="b"/> as it is now; otherwise it keeps its last-seen look.</summary>
    public bool ShowsLive(Building b) => IsFriendly(b.teamId) || IsBuildingVisible(localPlayerTeam, b);

    private bool IsFriendly(string teamId) =>
        !string.IsNullOrEmpty(teamId) && string.Equals(teamId, localPlayerTeam, StringComparison.OrdinalIgnoreCase);

    // Renderers/canvases are collected once per entity and again only when its hierarchy changes (visual swap,
    // carry basket, health bar); they are switched only when the verdict changes. Fog owns renderer/canvas enabled
    // state, never GameObject active state: that belongs to the worker (carry basket) and the Animator (VisualRoot).
    private sealed class FogVisuals
    {
        public Renderer[] renderers;
        public Canvas[] canvases;
        public CanvasGroup[] groups;
        public int hierarchyCount = -1;
        public bool visible, ui;
    }
    private static readonly System.Collections.Generic.Dictionary<GameObject, FogVisuals> Visuals = new System.Collections.Generic.Dictionary<GameObject, FogVisuals>();

    /// <summary>Re-collects <paramref name="go"/>'s renderers on the next fog tick (its visual was replaced).</summary>
    public static void InvalidateVisuals(GameObject go)
    {
        if (go != null && Visuals.TryGetValue(go, out var v)) v.hierarchyCount = -1;
    }

    private static void SetEntityVisible(GameObject go, bool visible) => SetEntityVisible(go, visible, visible);

    private static void SetEntityVisible(GameObject go, bool visible, bool ui)
    {
        if (go == null) return;
        if (!Visuals.TryGetValue(go, out var v)) Visuals[go] = v = new FogVisuals();

        int count = go.transform.hierarchyCount;
        if (v.hierarchyCount != count)
        {
            v.hierarchyCount = count;
            // Collision proxies (UCX) never render; the health bar's CanvasGroup alpha belongs to WorldHealthBar.
            v.renderers = Array.FindAll(go.GetComponentsInChildren<Renderer>(true), r => !r.gameObject.name.Contains("UCX"));
            v.canvases = go.GetComponentsInChildren<Canvas>(true);
            v.groups = Array.FindAll(go.GetComponentsInChildren<CanvasGroup>(true), g => g.gameObject.name != "HealthBar_Container");
        }
        else if (v.visible == visible && v.ui == ui) return;

        v.visible = visible;
        v.ui = ui;
        foreach (var r in v.renderers) if (r != null) r.enabled = visible;
        foreach (var c in v.canvases) if (c != null) c.enabled = ui;
        foreach (var g in v.groups) if (g != null) g.alpha = ui ? 1f : 0f;
    }

    // Enemy buildings as last seen, per team: recorded while the tile is Visible, kept while it is not, dropped once
    // the team sees the tile without the building. World rendering and the minimap both read this.
    public sealed class LastSeenBuilding
    {
        public Building building;
        public BuildingType type;
        public string teamId;
        public int hp, maxHp;           // as last seen
        public bool underConstruction;
        public Vector3 position;
        public GameObject ghost;
        public float seenAt;   // Time.time of the last frame the team saw it
    }
    private readonly System.Collections.Generic.Dictionary<string, LastSeenBuilding> lastSeenP1 = new System.Collections.Generic.Dictionary<string, LastSeenBuilding>();
    private readonly System.Collections.Generic.Dictionary<string, LastSeenBuilding> lastSeenP2 = new System.Collections.Generic.Dictionary<string, LastSeenBuilding>();
    private static readonly System.Collections.Generic.List<string> ForgetScratch = new System.Collections.Generic.List<string>();

    public System.Collections.Generic.Dictionary<string, LastSeenBuilding> LastSeenBuildings(string team) =>
        string.Equals(team, "Player1", StringComparison.OrdinalIgnoreCase) ? lastSeenP1 : lastSeenP2;

    private void UpdateLastSeen(string team, System.Collections.Generic.Dictionary<string, LastSeenBuilding> seen)
    {
        foreach (var b in registeredBuildings)
        {
            if (b == null || b.IsDestroyed || string.Equals(b.teamId, team, StringComparison.OrdinalIgnoreCase)) continue;
            if (!IsBuildingVisible(team, b)) continue;
            if (!seen.TryGetValue(b.buildingId, out var s)) seen[b.buildingId] = s = new LastSeenBuilding();
            s.building = b;
            s.type = b.buildingType;
            s.teamId = b.teamId;
            s.hp = b.currentHealth;
            s.maxHp = b.maxHealth;
            s.underConstruction = b.IsUnderConstruction;
            s.position = b.transform.position;
            s.seenAt = Time.time;
        }

        foreach (var kv in seen)
        {
            var s = kv.Value;
            if ((s.building == null || s.building.IsDestroyed) && IsFootprintVisible(team, s.type, s.position)) ForgetScratch.Add(kv.Key);
        }
        foreach (var id in ForgetScratch)
        {
            if (seen[id].ghost != null) Destroy(seen[id].ghost);
            seen.Remove(id);
        }
        ForgetScratch.Clear();
    }

    // Enemy units as last seen, per team, for the AI adviser: type and position at that moment. Recorded only while the
    // unit stands on a tile Visible to the team; forgotten after enemyUnitMemorySeconds or once the team sees the spot
    // where it died.
    public sealed class LastSeenUnit
    {
        public Unit unit;
        public UnitType type;
        public Vector3 position;
        public float seenAt;
    }
    private readonly System.Collections.Generic.Dictionary<Unit, LastSeenUnit> seenUnitsP1 = new System.Collections.Generic.Dictionary<Unit, LastSeenUnit>();
    private readonly System.Collections.Generic.Dictionary<Unit, LastSeenUnit> seenUnitsP2 = new System.Collections.Generic.Dictionary<Unit, LastSeenUnit>();
    private static readonly System.Collections.Generic.List<Unit> UnitForgetScratch = new System.Collections.Generic.List<Unit>();

    public System.Collections.Generic.Dictionary<Unit, LastSeenUnit> LastSeenUnits(string team) =>
        string.Equals(team, "Player1", StringComparison.OrdinalIgnoreCase) ? seenUnitsP1 : seenUnitsP2;

    private void UpdateSeenUnits(string team, System.Collections.Generic.Dictionary<Unit, LastSeenUnit> seen)
    {
        foreach (var u in registeredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || string.Equals(u.teamId, team, StringComparison.OrdinalIgnoreCase)
                || !IsTileVisible(team, u.transform.position)) continue;
            if (!seen.TryGetValue(u, out var s)) seen[u] = s = new LastSeenUnit();
            s.unit = u;
            s.type = u.unitType;
            s.position = u.transform.position;
            s.seenAt = Time.time;
        }

        float memory = GameData.Constants.enemyUnitMemorySeconds;
        foreach (var kv in seen)
        {
            var s = kv.Value;
            if (Time.time - s.seenAt > memory || (s.unit == null || s.unit.IsDead) && IsTileVisible(team, s.position))
                UnitForgetScratch.Add(kv.Key);
        }
        foreach (var id in UnitForgetScratch) seen.Remove(id);
        UnitForgetScratch.Clear();
    }

    // Resource stock as last seen per team: refreshed while the tile is Visible, frozen otherwise. A node depleted out
    // of sight leaves the registry but stays remembered, so its disappearance is learned only by seeing the tile.
    private readonly System.Collections.Generic.Dictionary<ResourceNode, GameObject> resourceGhosts = new();
    private readonly System.Collections.Generic.Dictionary<ResourceNode, int> seenStockP1 = new System.Collections.Generic.Dictionary<ResourceNode, int>();
    private readonly System.Collections.Generic.Dictionary<ResourceNode, int> seenStockP2 = new System.Collections.Generic.Dictionary<ResourceNode, int>();
    private static readonly System.Collections.Generic.List<ResourceNode> StockScratch = new System.Collections.Generic.List<ResourceNode>();

    public System.Collections.Generic.Dictionary<ResourceNode, int> LastSeenStock(string team) =>
        string.Equals(team, "Player1", StringComparison.OrdinalIgnoreCase) ? seenStockP1 : seenStockP2;

    /// <summary>Stock <paramref name="team"/> may know: live while Visible, else last seen; never seen → full (seed value).</summary>
    public int KnownStock(string team, ResourceNode n) =>
        IsTileVisible(team, n.transform.position) ? n.amountRemaining
        : LastSeenStock(team).TryGetValue(n, out int s) ? s : n.maxAmount;

    private void UpdateSeenStock(string team, System.Collections.Generic.Dictionary<ResourceNode, int> stock)
    {
        foreach (var r in registeredResources)
            if (r != null && IsTileVisible(team, r.transform.position)) stock[r] = r.amountRemaining;
        foreach (var r in stock.Keys)
            if (r == null || IsTileVisible(team, r.transform.position)) StockScratch.Add(r);
        foreach (var r in StockScratch)
        {
            if (r == null) stock.Remove(r);
            else stock[r] = r.amountRemaining;
        }
        StockScratch.Clear();
    }

    private static void ForgetLastSeen(System.Collections.Generic.Dictionary<string, LastSeenBuilding> seen)
    {
        foreach (var s in seen.Values) if (s.ghost != null) Destroy(s.ghost);
        seen.Clear();
    }

    public void LeaveResourceGhost(ResourceNode resource)
    {
        if (resource == null || resourceGhosts.ContainsKey(resource)
            || GetTileStateAtWorldPos(localPlayerTeam, resource.transform.position) != FogState.Explored
            || KnownStock(localPlayerTeam, resource) <= 0) return;
        // Inactive staging prevents cloned gameplay scripts from waking; retain native mesh/LOD hierarchy only.
        var staging = new GameObject("ResourceGhostStaging");
        staging.SetActive(false);
        var ghost = Instantiate(resource.gameObject, resource.transform.position, resource.transform.rotation, staging.transform);
        foreach (var text in ghost.GetComponentsInChildren<TMPro.TMP_Text>(true))
        { var renderer = text.GetComponent<Renderer>(); DestroyImmediate(text); if (renderer != null) DestroyImmediate(renderer); }
        foreach (var c in ghost.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(c);
        foreach (var c in ghost.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (var c in ghost.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(c);
        foreach (var c in ghost.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(c);
        foreach (var c in ghost.GetComponentsInChildren<Canvas>(true)) DestroyImmediate(c);
        foreach (var c in ghost.GetComponentsInChildren<Animator>(true)) c.enabled = false;
        ghost.name = "LastSeenResource";
        ghost.transform.SetParent(null, true);
        ghost.transform.localScale = resource.transform.lossyScale;
        DestroyImmediate(staging);
        resourceGhosts.Add(resource, ghost);
    }

    private void UpdateResourceGhosts()
    {
        StockScratch.Clear();
        foreach (var pair in resourceGhosts)
        {
            if (pair.Key == null || IsTileVisible(localPlayerTeam, pair.Key.transform.position)) StockScratch.Add(pair.Key);
            else if (pair.Value != null) pair.Value.SetActive(GetTileStateAtWorldPos(localPlayerTeam, pair.Key.transform.position) == FogState.Explored);
        }
        foreach (var key in StockScratch) { RemoveResourceGhost(resourceGhosts[key]); resourceGhosts.Remove(key); }
        StockScratch.Clear();
    }

    private static void RemoveResourceGhost(GameObject ghost)
    {
        if (ghost == null) return;
        if (Application.isPlaying) Destroy(ghost); else DestroyImmediate(ghost);
    }

    private void ClearResourceGhosts()
    {
        foreach (var ghost in resourceGhosts.Values) RemoveResourceGhost(ghost);
        resourceGhosts.Clear();
    }

    /// <summary>
    /// Host/offline: an enemy building the local team saw is destroyed out of its sight — leave a static copy of its
    /// visual so the world still shows it as last seen until the tile is seen again. A client needs none: the host
    /// keeps sending that building as last seen, so its replica stays.
    /// </summary>
    public void LeaveGhost(Building b)
    {
        if (b == null || !CombatSystem.IsAuthority || IsFriendly(b.teamId)) return;
        if (!LastSeenBuildings(localPlayerTeam).TryGetValue(b.buildingId, out var s) || s.ghost != null) return;
        if (IsFootprintVisible(localPlayerTeam, s.type, s.position)) return;

        Transform vr = b.transform.Find("VisualRoot");
        if (vr == null) return;
        s.ghost = Instantiate(vr.gameObject, vr.position, vr.rotation);
        s.ghost.name = "LastSeenGhost_" + b.buildingType;
        s.ghost.transform.localScale = vr.lossyScale;
    }

    // Unit vision: symmetric shadowcasting (Albert Ford, 2021) within the same circle as RevealVisionRadius.
    // A blocking tile is itself seen, tiles behind it are not; A sees B exactly when B would see A. Slopes are
    // exact integer fractions (2*col-1)/(2*depth), so the result never depends on float rounding.
    private FogState[,] losGrid;
    private int losX, losY, losR;
    private bool[] sightBlock;   // flat x * sizeY + y
    private int[] sightSum;      // 2D prefix sum of sightBlock, (sizeX+1) x (sizeY+1)
    private Node[,] sightNodes;
    private int sightRevision = -1;

    private void RefreshSightBlockers()
    {
        var gm = GridManager.Instance;
        var nodes = gm != null ? gm.Grid : null;
        if (nodes == null) { sightNodes = null; return; }
        if (ReferenceEquals(nodes, sightNodes) && gm.SightRevision == sightRevision) return;
        sightNodes = nodes; sightRevision = gm.SightRevision;
        int w = sizeX + 1, n = sizeX * sizeY;
        if (sightBlock == null || sightBlock.Length != n) { sightBlock = new bool[n]; sightSum = new int[w * (sizeY + 1)]; }
        for (int x = 0; x < sizeX; x++)
            for (int y = 0; y < sizeY; y++)
            {
                bool blocked = x < nodes.GetLength(0) && y < nodes.GetLength(1) && nodes[x, y].blocksSight;
                sightBlock[x * sizeY + y] = blocked;
                sightSum[(x + 1) * (sizeY + 1) + y + 1] = (blocked ? 1 : 0) + sightSum[x * (sizeY + 1) + y + 1]
                    + sightSum[(x + 1) * (sizeY + 1) + y] - sightSum[x * (sizeY + 1) + y];
            }
    }

    private void RevealLineOfSight(int cx, int cy, int radius, FogState[,] fogGrid)
    {
        RefreshSightBlockers();
        int x0 = Mathf.Max(0, cx - radius), x1 = Mathf.Min(sizeX - 1, cx + radius);
        int y0 = Mathf.Max(0, cy - radius), y1 = Mathf.Min(sizeY - 1, cy + radius);
        // No blocker in range (the common open-field case) is exactly the plain circle.
        if (sightNodes == null || x0 > x1 || y0 > y1 || BlockersIn(x0, y0, x1, y1) == 0) { RevealVisionRadius(cx, cy, radius, fogGrid); return; }
        losGrid = fogGrid; losX = cx; losY = cy; losR = radius;
        if (cx >= 0 && cx < sizeX && cy >= 0 && cy < sizeY) fogGrid[cx, cy] = FogState.Visible;
        for (int q = 0; q < 4; q++) Scan(q, 1, -1, 1, 1, 1);
    }

    private int BlockersIn(int x0, int y0, int x1, int y1)
    {
        int h = sizeY + 1;
        return sightSum[(x1 + 1) * h + y1 + 1] - sightSum[x0 * h + y1 + 1] - sightSum[(x1 + 1) * h + y0] + sightSum[x0 * h + y0];
    }

    // Row `depth` of quadrant q between slopes startNum/startDen and endNum/endDen.
    private void Scan(int q, int depth, int startNum, int startDen, int endNum, int endDen)
    {
        if (depth > losR) return;
        int minCol = FloorDiv(2 * depth * startNum + startDen, 2 * startDen);
        int maxCol = -FloorDiv(-(2 * depth * endNum - endDen), 2 * endDen);
        int prev = -1; // -1 none, 0 floor, 1 wall
        for (int col = minCol; col <= maxCol; col++)
        {
            int x, y;
            switch (q)
            {
                case 0: x = losX + col; y = losY + depth; break;
                case 1: x = losX + col; y = losY - depth; break;
                case 2: x = losX + depth; y = losY + col; break;
                default: x = losX - depth; y = losY + col; break;
            }
            bool inMap = x >= 0 && x < sizeX && y >= 0 && y < sizeY;
            int here = !inMap || sightBlock[x * sizeY + y] ? 1 : 0; // off-map is opaque so a scan never walks past the edge
            if (inMap && col * col + depth * depth <= losR * losR
                && (here == 1 || (col * startDen >= depth * startNum && col * endDen <= depth * endNum)))
                losGrid[x, y] = FogState.Visible;
            if (prev == 1 && here == 0) { startNum = 2 * col - 1; startDen = 2 * depth; }
            if (prev == 0 && here == 1) Scan(q, depth + 1, startNum, startDen, 2 * col - 1, 2 * depth);
            prev = here;
        }
        if (prev == 0) Scan(q, depth + 1, startNum, startDen, endNum, endDen);
    }

    private static int FloorDiv(int a, int b) => a / b - ((a % b != 0 && (a < 0) != (b < 0)) ? 1 : 0);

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

    // A client's own fog is the host's grid for its team (ApplyHostVision): local replicas are interpolated and must
    // never reveal anything the host has not. Until the first grid arrives the client stays Unexplored.
    private bool HostOwnsVision(string team) =>
        !CombatSystem.IsAuthority && string.Equals(team, localPlayerTeam, StringComparison.OrdinalIgnoreCase);

    /// <summary>Host: the team's V/E grid, 2 bits per tile (x-major), base64.</summary>
    public string EncodeVision(string team)
    {
        FogState[,] grid = GridFor(team);
        var bytes = new byte[(sizeX * sizeY + 3) / 4];
        for (int i = 0; i < sizeX * sizeY; i++)
            bytes[i >> 2] |= (byte)((int)grid[i / sizeY, i % sizeY] << ((i & 3) * 2));
        return Convert.ToBase64String(bytes);
    }

    /// <summary>Client: replace the team's grid with the host's. Anything not matching this map and size is ignored.</summary>
    public bool ApplyHostVision(string team, int width, int height, string mapHash, string cells)
    {
        if (width != sizeX || height != sizeY || string.IsNullOrEmpty(cells)) return false;
        string localHash = MapLifecycleManager.Instance?.ActiveContext?.Config?.mapHash;
        if (!string.Equals(mapHash, localHash, StringComparison.Ordinal)) return false;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(cells); } catch (FormatException) { return false; }
        if (bytes.Length != (width * height + 3) / 4) return false;
        for (int i = 0; i < width * height; i++)
            if (((bytes[i >> 2] >> ((i & 3) * 2)) & 3) > (int)FogState.Visible) return false;

        FogState[,] grid = GridFor(team);
        for (int i = 0; i < width * height; i++)
            grid[i / height, i % height] = (FogState)((bytes[i >> 2] >> ((i & 3) * 2)) & 3);
        fogDirty = true;
        return true;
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

    public bool IsBuildingVisible(string team, Building b) => IsFootprintVisible(team, b.buildingType, b.transform.position);

    /// <summary>
    /// A building is seen when any tile of its footprint is Visible. Its own footprint blocks sight (FOG-02b), so from
    /// outside only the edge tiles facing the viewer are ever Visible, never the centre.
    /// </summary>
    public bool IsFootprintVisible(string team, BuildingType type, Vector3 pos)
    {
        var gm = GridManager.Instance;
        if (gm == null) return false;
        // Inset to the outer tiles' centres so a neighbour tile is never sampled.
        Vector3 e = Building.FootprintBounds(type, pos).extents;
        Vector3 inset = new Vector3(Mathf.Max(0f, e.x - gm.nodeRadius), 0f, Mathf.Max(0f, e.z - gm.nodeRadius));
        Node lo = gm.NodeFromWorldPoint(pos - inset), hi = gm.NodeFromWorldPoint(pos + inset);
        if (lo == null || hi == null) return false;
        for (int x = lo.gridX; x <= hi.gridX; x++)
            for (int y = lo.gridY; y <= hi.gridY; y++)
                if (GetTileState(team, x, y) == FogState.Visible) return true;
        return false;
    }
}
