using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// MapVisualBuilder — Section 52, 79, 141
/// Decoupled Presentation Layer for Dynamic RTS Map.
///
/// Features:
/// 1. Data separation: MapGenerator generates pure data; MapVisualBuilder builds visual presentation.
/// 2. Zero per-tile GameObjects: 112x112 (12,544 tiles) is partitioned into 4 visual chunks.
/// 3. Visual river mesh: continuous surface mesh over water tiles.
/// 4. 3 strategic bridge crossings (West, Center, East).
/// 5. Resource clusters and Arithmetic Obelisk spawned as discrete entities.
/// 6. Clean lifecycle: ClearVisuals completely eliminates previous match residual artifacts (Section 142).
/// </summary>
public class MapVisualBuilder : MonoBehaviour
{
    private static MapVisualBuilder instance;
    public static MapVisualBuilder Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<MapVisualBuilder>();
            }
            return instance;
        }
        private set => instance = value;
    }

    private GameObject visualRoot;
    public GameObject VisualRoot => visualRoot;

    // Runtime materials/textures/meshes of the current map. Destroying the GameObjects does not free them, so
    // every regeneration leaked a set (incl. a 1024² splatmap) until ClearVisuals released them.
    private readonly List<Object> owned = new List<Object>();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    public void ClearVisuals()
    {
        foreach (var o in owned) if (o != null) DestroyImmediate(o);
        owned.Clear();

        if (visualRoot != null)
        {
            DestroyImmediate(visualRoot);
            visualRoot = null;
        }

        var existing = GameObject.Find("MapVisuals");
        if (existing != null)
        {
            DestroyImmediate(existing);
        }

        // Clean up legacy hardcoded static test objects (Section 142 & User Bug Fix)
        string[] legacyNames = new string[]
        {
            "FoodNode_Farmland", "WoodNode_Forest", "GoldNode_Mine",
            "Center_Obelisk", "TestFoodNode", "TestTownCenter", "TestTCBuilding",
            "P5_TestEnemy_Concealed", "P5_TestUnit_Player1"
        };
        foreach (var legName in legacyNames)
        {
            GameObject obj = GameObject.Find(legName);
            while (obj != null)
            {
                DestroyImmediate(obj);
                obj = GameObject.Find(legName);
            }
        }
    }

    public GameObject BuildVisuals(MapRuntimeContext context)
    {
        if (context == null)
        {
            Debug.LogError("[MapVisualBuilder] Cannot build visuals with null MapRuntimeContext");
            return null;
        }

        ClearVisuals();
        
        // Completely destroy legacy static 40x40 ground plane if present (eliminates background map & ghost collisions)
        var legacyGround = GameObject.Find("GroundArena");
        if (legacyGround != null) DestroyImmediate(legacyGround);
        var legacyPlane = GameObject.Find("Plane");
        if (legacyPlane != null) DestroyImmediate(legacyPlane);

        visualRoot = new GameObject("MapVisuals");
        visualRoot.transform.position = Vector3.zero;

        // Shared materials (Section 54)
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        Material grassAsset = Resources.Load<Material>("Art/Materials/M_Terrain_Grass");
        Material terrainMat;
        if (grassAsset != null)
        {
            terrainMat = new Material(grassAsset);
            terrainMat.name = "M_Terrain_Grass_Runtime";
            if (terrainMat.HasProperty("_MainTex")) terrainMat.mainTextureScale = Vector2.one;
            if (terrainMat.HasProperty("_Glossiness")) terrainMat.SetFloat("_Glossiness", 0.05f);
        }
        else
        {
            terrainMat = new Material(shader) { name = "M_TerrainPlain", color = new Color(0.28f, 0.48f, 0.22f) };
        }

        // Water material: custom low-poly river shader with 3D depth transparency, Fresnel reflections, and animated waves
        Shader riverShader = Shader.Find("Custom/LowPolyRiverWater");
        Material waterMat;
        Color vividBlue = new Color(0.12f, 0.45f, 0.78f, 0.55f);
        if (riverShader != null)
        {
            waterMat = new Material(riverShader) { name = "M_RiverWater_Runtime" };
            waterMat.SetColor("_Color", vividBlue);
            // Reduced deep/shallow contrast (was near-navy vs. near-cyan) — even with a smooth
            // analytic cross-section, that much color difference read as a hard dark "stripe"
            // running down the exact center of the river instead of a subtle depth cue.
            waterMat.SetColor("_DeepColor", new Color(0.10f, 0.38f, 0.66f, 0.62f));
            waterMat.SetColor("_ShallowColor", new Color(0.20f, 0.58f, 0.80f, 0.42f));
            waterMat.SetColor("_FoamColor", new Color(0.95f, 0.98f, 1.00f, 0.75f));
            waterMat.SetFloat("_WaveHeight", 0.04f);
            waterMat.SetFloat("_WaveFreq", 2.0f);
            waterMat.SetFloat("_FlowSpeed", 0.80f);
            waterMat.SetFloat("_FresnelPower", 3.0f);
            waterMat.renderQueue = 3050; // Render AFTER opaque terrain & riverbed rocks
        }
        else
        {
            waterMat = new Material(shader) { name = "M_RiverWater_Runtime" };
            waterMat.color = vividBlue;
            if (waterMat.HasProperty("_BaseColor"))  waterMat.SetColor("_BaseColor", vividBlue);
            if (waterMat.HasProperty("_Surface"))    waterMat.SetFloat("_Surface", 1f); // Transparent
            if (waterMat.HasProperty("_Blend"))      waterMat.SetFloat("_Blend", 0f);
            if (waterMat.HasProperty("_Smoothness")) waterMat.SetFloat("_Smoothness", 0.92f);
            if (waterMat.HasProperty("_Metallic"))   waterMat.SetFloat("_Metallic", 0.10f);
            waterMat.renderQueue = 3050;
        }

        Material cliffAsset = Resources.Load<Material>("Art/Materials/M_Highlands_Props");
        Material cliffMat = new Material(shader)
        {
            name = "M_PerimeterCliff",
            color = new Color(0.24f, 0.22f, 0.20f)
        };
        if (cliffAsset != null && cliffAsset.mainTexture != null)
        {
            cliffMat.mainTexture = cliffAsset.mainTexture;
        }
        if (cliffMat.HasProperty("_Glossiness")) cliffMat.SetFloat("_Glossiness", 0.15f);

        Material bridgeMat = new Material(shader) { name = "M_BridgeWood", color = new Color(0.45f, 0.32f, 0.20f) };
        Material goldMat = new Material(shader) { name = "M_GoldOre", color = new Color(0.95f, 0.78f, 0.15f) };
        Material woodMat = new Material(shader) { name = "M_ForestWood", color = new Color(0.15f, 0.38f, 0.15f) };
        Material foodMat = new Material(shader) { name = "M_Farmland", color = new Color(0.60f, 0.52f, 0.28f) };
        Material obeliskMat = new Material(shader) { name = "M_ObeliskStone", color = new Color(0.65f, 0.65f, 0.72f) };

        int w = context.Width;
        int h = context.Height;
        float cs = context.CellSize;

        // 1. Build 4 Visual Chunks (Section 52 & 141) under dedicated TerrainChunks root
        var terrainGroup = new GameObject("TerrainChunks");
        terrainGroup.transform.SetParent(visualRoot.transform, false);

        int midX = w / 2;
        int midY = h / 2;

        RectInt[] chunkRects = new RectInt[]
        {
            new RectInt(0, 0, midX, midY),         // SW
            new RectInt(midX, 0, w - midX, midY),    // SE
            new RectInt(0, midY, midX, h - midY),    // NW
            new RectInt(midX, midY, w - midX, h - midY) // NE
        };

        // Generate Highlands procedural dirt roads, paths, and clearings splatmap
        var tcs = new List<Vector3>();
        var bks = new List<Vector3>();
        if (context.Topology != null && context.Topology.spawns != null && context.Topology.spawns.Count >= 2)
        {
            tcs.Add(context.Topology.spawns[0].worldPosition);
            tcs.Add(context.Topology.spawns[1].worldPosition);
            bks.Add(context.Topology.spawns[0].worldPosition + new Vector3(-4f, 0, 3f));
            bks.Add(context.Topology.spawns[1].worldPosition + new Vector3(4f, 0, -3f));
        }

        var bridgeSouth = new List<Vector3>();
        var bridgeNorth = new List<Vector3>();
        if (context.Topology != null && context.Topology.bridges != null)
        {
            foreach (var b in context.Topology.bridges)
            {
                bridgeSouth.Add(CoordinateUtility.GridToWorld(b.bankSouth.x, b.bankSouth.y, w, h, cs));
                bridgeNorth.Add(CoordinateUtility.GridToWorld(b.bankNorth.x, b.bankNorth.y, w, h, cs));
            }
        }

        var resPoints = new List<Vector3>();
        if (context.Economy != null && context.Economy.resources != null)
        {
            foreach (var r in context.Economy.resources)
            {
                resPoints.Add(CoordinateUtility.GridToWorld(r.tile.x, r.tile.y, w, h, cs));
            }
        }
        var riverPoints = new List<Vector3>();
        if (context.Topology != null && context.Topology.river != null && context.Topology.river.waterTiles != null)
        {
            foreach (var wt in context.Topology.river.waterTiles)
            {
                riverPoints.Add(CoordinateUtility.GridToWorld(wt.x, wt.y, w, h, cs));
            }
        }

        Texture2D splatMap = TerrainPathGenerator.GenerateSplatMap(w, h, cs, tcs, bks, resPoints, bridgeSouth, bridgeNorth, riverPoints, 1024);
        terrainMat.SetTexture("_SplatTex", splatMap);
        terrainMat.SetFloat("_MapSize", Mathf.Max(w, h) * cs);
        owned.AddRange(new Object[] { terrainMat, waterMat, cliffMat, bridgeMat, goldMat, woodMat, foodMat, obeliskMat, splatMap });

        for (int i = 0; i < chunkRects.Length; i++)
        {
            BuildChunkMesh(terrainGroup.transform, chunkRects[i], i, w, h, cs, terrainMat, context.Topology);
        }

        // 1.1 Build 3D Perimeter Cliffs (Issue 2: Downward depth along -Y axis down to Y = -3.5f)
        BuildMapPerimeterCliffs(terrainGroup.transform, w, h, cs, cliffMat, context.Topology);

        // 2. Build River Mesh (with animated flowing water)
        BuildRiverMesh(context.Topology, w, h, cs, waterMat);

        // 3. Build Bridges
        BuildBridges(context.Topology, w, h, cs, bridgeMat);

        // 4. Build Economy Entities (Resources & Obelisk)
        BuildEconomyEntities(context.Economy, w, h, cs, goldMat, woodMat, foodMat, obeliskMat);

        Debug.Log($"<color=#00FFAA>[MapVisualBuilder]</color> Dynamic 3D map created for {w}x{h} with carved riverbed, beveled banks, and 3D cliff skirts.");

        // G8-4: Combine only static terrain chunk meshes into a single draw call batch (excludes animated water)
        StaticBatchingUtility.Combine(terrainGroup);
        foreach (var mf in terrainGroup.GetComponentsInChildren<MeshFilter>()) owned.Add(mf.sharedMesh); // the combined mesh

        return visualRoot;
    }

    /// <summary>
    /// Computes the exact vertical terrain height Y for a grid vertex (gx, gy).
    ///
    /// River geometry (Section 141 / Issue 3) — widths are read from
    /// MapTopologyData.RiverDefinition (Single Source of Truth, AGENTS.md Bolum 90)
    /// so terrain carving, the water mesh and decoration placement never drift apart:
    ///   - Riverbed floor:  Y = -1.1f  (deep carved channel, flat within channelHalfWidthTiles)
    ///   - Bank slope:      channelHalfWidthTiles → bankOuterWidthTiles, smoothstep blend to grass
    ///
    /// Ground geometry:
    ///   - Perlin noise micro-undulation: ±0.18f amplitude for organic RTS terrain depth illusion.
    ///   - Noise frequency tuned to avoid tile-aligned regularity.
    /// </summary>
    public static float GetTerrainVertexHeight(int gx, int gy, MapTopologyData topology, int mapW, int mapH)
    {
        return GetTerrainVertexHeight((float)gx, (float)gy, topology, mapW, mapH);
    }

    public static float GetTerrainVertexHeight(float fx, float fy, MapTopologyData topology, int mapW, int mapH)
    {
        float height = ComputeNaturalTerrainHeight(fx, fy, topology, mapW, mapH);
        return FlattenNearBridgeBanks(fx, fy, height, topology, mapW, mapH);
    }

    private static float ComputeNaturalTerrainHeight(float fx, float fy, MapTopologyData topology, int mapW, int mapH)
    {
        if (topology == null || topology.river == null || topology.river.centerline == null || topology.river.centerline.Count == 0)
        {
            return SampleGroundNoise(fx, fy, mapW, mapH, topology);
        }

        float riverMidY = topology.river.GetCenterlineTileYSmooth(fx);
        float distY = Mathf.Abs(fy - riverMidY);

        float channelHalfWidth = topology.river.channelHalfWidthTiles;
        float bankOuterWidth   = topology.river.bankOuterWidthTiles;
        const float riverbedY  = -1.1f; // Deeply carved riverbed floor

        if (distY <= channelHalfWidth)
        {
            return riverbedY; // Flat riverbed floor
        }
        else if (distY < bankOuterWidth)
        {
            // Blend directly INTO the real surrounding terrain height (not a fixed 0 plus a
            // damped noise term) so the bank is value-continuous with the grassland at
            // distY == bankOuterWidth. The old formula forced height to exactly 0 with no noise
            // right at that boundary, then handed off to full-strength SampleGroundNoise one
            // epsilon beyond it — a real seam/step the water's edge could sit noticeably off
            // from the visual shoreline on one side of the river but not the other.
            float t = (distY - channelHalfWidth) / (bankOuterWidth - channelHalfWidth);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            float groundNoise = SampleGroundNoise(fx, fy, mapW, mapH, topology);
            return Mathf.Lerp(riverbedY, groundNoise, smoothT);
        }

        return SampleGroundNoise(fx, fy, mapW, mapH, topology);
    }

    /// <summary>
    /// Flattens a small patch of ground around each bridge's two bank tiles to exactly match that
    /// tile's own natural height, so the terrain a unit is standing on the instant before/after a
    /// bridge never has residual bank slope right at the hand-off point — without this, the ground
    /// right at the doorway to the bridge could still be gently descending toward the river, which
    /// combined with the deck's own touchdown read as a visible dip-then-rise crossing on/off.
    /// Radius scales with each bridge's own width (topology data), not a fixed map-wide constant.
    /// </summary>
    private static float FlattenNearBridgeBanks(float fx, float fy, float naturalHeight, MapTopologyData topology, int mapW, int mapH)
    {
        if (topology == null || topology.bridges == null) return naturalHeight;

        float height = naturalHeight;
        for (int i = 0; i < topology.bridges.Count; i++)
        {
            var bridge = topology.bridges[i];
            float flattenRadius = bridge.width * 0.5f + 1.25f;
            height = FlattenTowardBankTile(fx, fy, bridge.bankSouth, flattenRadius, height, topology, mapW, mapH);
            height = FlattenTowardBankTile(fx, fy, bridge.bankNorth, flattenRadius, height, topology, mapW, mapH);
        }
        return height;
    }

    private static float FlattenTowardBankTile(float fx, float fy, Vector2Int bankTile, float radiusTiles, float currentHeight, MapTopologyData topology, int mapW, int mapH)
    {
        float dx = fx - bankTile.x;
        float dy = fy - bankTile.y;
        float dist = Mathf.Sqrt(dx * dx + dy * dy);
        if (dist >= radiusTiles) return currentHeight;

        float targetHeight = ComputeNaturalTerrainHeight(bankTile.x, bankTile.y, topology, mapW, mapH);
        float blend = 1f - Mathf.SmoothStep(0f, 1f, dist / radiusTiles);
        return Mathf.Lerp(currentHeight, targetHeight, blend);
    }

    /// <summary>
    /// Computes the exact 3D terrain height Y at any world-space position (X, Z).
    /// Continuous float evaluation guarantees zero grid-discretization jitter.
    /// </summary>
    public static float GetTerrainHeightAtWorld(Vector3 worldPos)
    {
        var mlm = MapLifecycleManager.Instance;
        if (mlm == null || mlm.ActiveContext == null) return 0f;
        var ctx = mlm.ActiveContext;
        Vector3 origin = CoordinateUtility.GetWorldOrigin(ctx.Width, ctx.Height, ctx.CellSize);
        float fx = (worldPos.x - origin.x) / ctx.CellSize;
        float fy = (worldPos.z - origin.z) / ctx.CellSize;
        return GetTerrainVertexHeight(fx, fy, ctx.Topology, ctx.Width, ctx.Height);
    }

    /// <summary>
    /// Samples the river centerline's world-space Z at a given world-space X, following the
    /// same curve (sine-wave meander) used by terrain carving. Returns false if there is no
    /// active river/map — callers should skip river-relative logic in that case.
    /// Single Source of Truth consumer: WorldDecorator and any prop-scatter/exclusion code
    /// must call this instead of assuming the river runs straight along Z=0.
    /// </summary>
    public static bool TryGetRiverCenterlineWorldZ(float worldX, out float worldZ)
    {
        var mlm = MapLifecycleManager.Instance;
        var topology = mlm?.ActiveContext?.Topology;
        if (topology?.river?.centerline == null || topology.river.centerline.Count == 0)
        {
            worldZ = 0f;
            return false;
        }
        var ctx = mlm.ActiveContext;
        Vector3 origin = CoordinateUtility.GetWorldOrigin(ctx.Width, ctx.Height, ctx.CellSize);
        float fx = (worldX - origin.x) / ctx.CellSize;
        float riverMidYTiles = topology.river.GetCenterlineTileYSmooth(fx);
        worldZ = origin.z + riverMidYTiles * ctx.CellSize;
        return true;
    }

    /// <summary>Flat carved riverbed half-width, in world meters. Single Source of Truth (Bolum 90).</summary>
    public static float GetRiverChannelHalfWidthWorld()
    {
        var mlm = MapLifecycleManager.Instance;
        var ctx = mlm?.ActiveContext;
        if (ctx?.Topology?.river == null) return 4.0f;
        return ctx.Topology.river.channelHalfWidthTiles * ctx.CellSize;
    }

    /// <summary>Outer edge of the sloped embankment (where the bank finishes rising to grass), in world meters.</summary>
    public static float GetRiverBankOuterWidthWorld()
    {
        var mlm = MapLifecycleManager.Instance;
        var ctx = mlm?.ActiveContext;
        if (ctx?.Topology?.river == null) return 6.8f;
        return ctx.Topology.river.bankOuterWidthTiles * ctx.CellSize;
    }

    /// <summary>How far the VISIBLE water surface extends (wider than the pathfinding channel — see RiverDefinition.WaterVisualHalfWidthTiles), in world meters.</summary>
    public static float GetRiverWaterVisualHalfWidthWorld()
    {
        var mlm = MapLifecycleManager.Instance;
        var ctx = mlm?.ActiveContext;
        if (ctx?.Topology?.river == null) return 5.7f;
        return ctx.Topology.river.WaterVisualHalfWidthTiles * ctx.CellSize;
    }

    /// <summary>
    /// Computes the exact 3D terrain surface normal vector at any world-space position (X, Z).
    /// Used to align fences, props, and structures flush to slope inclines without clipping.
    /// </summary>
    public static Vector3 GetTerrainNormalAtWorld(Vector3 worldPos)
    {
        const float d = 0.5f;
        float hL = GetTerrainHeightAtWorld(worldPos + new Vector3(-d, 0, 0));
        float hR = GetTerrainHeightAtWorld(worldPos + new Vector3(d, 0, 0));
        float hD = GetTerrainHeightAtWorld(worldPos + new Vector3(0, 0, -d));
        float hU = GetTerrainHeightAtWorld(worldPos + new Vector3(0, 0, d));
        return new Vector3(hL - hR, d * 2.0f, hD - hU).normalized;
    }

    /// <summary>
    /// Multi-octave Perlin-noise elevation for organic RTS terrain depth illusion.
    /// Gentle rolling hills with a soft, gradually-fading peak boost near the map's outer
    /// border ring — never a hard on/off switch, so there is no cliff-like discontinuity a
    /// unit (or its selection ring) can suddenly fall off or clip into.
    /// </summary>
    private static float SampleGroundNoise(float fx, float fy, int mapW, int mapH, MapTopologyData topology)
    {
        const float freq1 = 0.040f;  // Main landscape rolling hills
        const float amp1  = 0.42f;
        const float freq2 = 0.10f;   // Secondary terrain ridges
        const float amp2  = 0.15f;
        const float freq3 = 0.28f;   // Micro ground surface texture
        const float amp3  = 0.05f;
        const float seed  = 17.3f;   // Deterministic seed offset

        float n1 = Mathf.PerlinNoise(fx * freq1 + seed, fy * freq1 + seed) * 2f - 1f;
        float n2 = Mathf.PerlinNoise(fx * freq2 + seed * 2.1f, fy * freq2 + seed * 2.1f) * 2f - 1f;
        float n3 = Mathf.PerlinNoise(fx * freq3 + seed * 3.7f, fy * freq3 + seed * 3.7f) * 2f - 1f;

        float baseHeight = n1 * amp1 + n2 * amp2 + n3 * amp3;

        // Border hills: the map's actual center (dynamic — was hardcoded to 56,56, which only
        // happened to be correct for the 112x112 Small preset and put the "hill ring" in the
        // wrong place, sometimes right over a player's base, on Medium/Large maps).
        float centerX = mapW * 0.5f;
        float centerY = mapH * 0.5f;
        float distFromCenter = Mathf.Sqrt((fx - centerX) * (fx - centerX) + (fy - centerY) * (fy - centerY));

        // Smooth 0->1 ramp across a wide band instead of a hard distFromCenter > 22 switch —
        // that switch could add up to +2.2m in a single step at the boundary circle, which is
        // exactly the kind of sudden terrain "cliff" that made units (and their ground-follow
        // smoothing) appear to suddenly fall.
        float hillBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 34f, distFromCenter));

        // Keep hills away from player starting areas entirely: bases sit near the map's outer
        // edge (same general region the border-hill ring occupies), so without this a player's
        // Town Center and its nearby resource cluster could each land at a meaningfully different
        // hill height — resources a few meters apart reading as an unintended "staircase". Smoothly
        // fades back in past ~24 tiles from either spawn so it never creates its own hard edge.
        if (topology != null && topology.spawns != null)
        {
            for (int i = 0; i < topology.spawns.Count; i++)
            {
                Vector2Int spawnTile = topology.spawns[i].tcTile;
                float dx = fx - spawnTile.x;
                float dy = fy - spawnTile.y;
                float distToSpawn = Mathf.Sqrt(dx * dx + dy * dy);
                float spawnClearance = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 24f, distToSpawn));
                hillBlend *= spawnClearance;
            }
        }

        if (hillBlend > 0f)
        {
            float hillPeak = Mathf.PerlinNoise(fx * 0.06f + 55f, fy * 0.06f + 55f);
            // SmoothStep ramp instead of a Mathf.Max(0, x-threshold) clip — the clip is value-
            // continuous but has a derivative KINK exactly at the threshold (flat, then suddenly
            // sloped by whatever the underlying noise gradient happens to be there), which could
            // still read as a small "step" even after the peak-height reduction below.
            float hillContribution = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.88f, hillPeak)) * 0.7f; // Reduced peak height, wide ramp for a gentle slope
            baseHeight += hillContribution * hillBlend;
        }

        return baseHeight;
    }

    private void BuildChunkMesh(Transform parent, RectInt rect, int chunkIndex, int mapW, int mapH, float cs, Material mat, MapTopologyData topology)
    {
        var chunkObj = new GameObject($"Chunk_{chunkIndex}_({rect.xMin},{rect.yMin})");
        chunkObj.transform.SetParent(parent, false);

        var filter = chunkObj.AddComponent<MeshFilter>();
        var renderer = chunkObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        renderer.receiveShadows = true;

        int segX = rect.width;
        int segY = rect.height;
        int vertCount = (segX + 1) * (segY + 1);

        Vector3[] vertices = new Vector3[vertCount];
        Vector3[] normals = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];

        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cs);
        float uvScale = 0.25f;

        for (int y = 0; y <= segY; y++)
        {
            int gy = rect.yMin + y;
            float wz = origin.z + gy * cs;

            for (int x = 0; x <= segX; x++)
            {
                int gx = rect.xMin + x;
                float wx = origin.x + gx * cs;

                float wy = GetTerrainVertexHeight(gx, gy, topology, mapW, mapH);
                int idx = y * (segX + 1) + x;

                vertices[idx] = new Vector3(wx, wy, wz);

                // Compute smooth normal using central differences
                float hNorth = GetTerrainVertexHeight(gx, gy + 1, topology, mapW, mapH);
                float hSouth = GetTerrainVertexHeight(gx, gy - 1, topology, mapW, mapH);
                float hEast = GetTerrainVertexHeight(gx + 1, gy, topology, mapW, mapH);
                float hWest = GetTerrainVertexHeight(gx - 1, gy, topology, mapW, mapH);
                float dX = (hEast - hWest) / (2f * cs);
                float dZ = (hNorth - hSouth) / (2f * cs);
                normals[idx] = Vector3.Normalize(new Vector3(-dX, 1f, -dZ));

                uvs[idx] = new Vector2(wx * uvScale, wz * uvScale);
            }
        }

        int[] triangles = new int[segX * segY * 6];
        int tIdx = 0;
        int stride = segX + 1;

        for (int y = 0; y < segY; y++)
        {
            for (int x = 0; x < segX; x++)
            {
                int i0 = y * stride + x;
                int i1 = y * stride + (x + 1);
                int i2 = (y + 1) * stride + x;
                int i3 = (y + 1) * stride + (x + 1);

                // Quad: (i0, i2, i1) and (i1, i2, i3)
                triangles[tIdx++] = i0;
                triangles[tIdx++] = i2;
                triangles[tIdx++] = i1;
                triangles[tIdx++] = i1;
                triangles[tIdx++] = i2;
                triangles[tIdx++] = i3;
            }
        }

        Mesh mesh = new Mesh { name = $"ChunkMesh_{chunkIndex}" };
        owned.Add(mesh);
        if (vertCount > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();

        filter.sharedMesh = mesh;
        var meshCol = chunkObj.AddComponent<MeshCollider>();
        meshCol.sharedMesh = mesh;
    }

    private void BuildMapPerimeterCliffs(Transform parent, int mapW, int mapH, float cs, Material cliffMat, MapTopologyData topology)
    {
        var cliffObj = new GameObject("MapPerimeterCliffs");
        cliffObj.transform.SetParent(parent, false);

        var filter = cliffObj.AddComponent<MeshFilter>();
        var renderer = cliffObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = cliffMat;

        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cs);
        float minX = origin.x;
        float maxX = origin.x + mapW * cs;
        float minZ = origin.z;
        float maxZ = origin.z + mapH * cs;
        float cliffBottomY = -3.5f;

        List<Vector3> verts = new List<Vector3>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float uvScale = 0.25f;

        // 1. South Wall (z = minZ, facing -Z)
        for (int x = 0; x < mapW; x++)
        {
            float x0 = minX + x * cs;
            float x1 = minX + (x + 1) * cs;
            float y0 = GetTerrainVertexHeight(x, 0, topology, mapW, mapH);
            float y1 = GetTerrainVertexHeight(x + 1, 0, topology, mapW, mapH);

            int b = verts.Count;
            verts.Add(new Vector3(x0, y0, minZ));           // 0: top-left
            verts.Add(new Vector3(x1, y1, minZ));           // 1: top-right
            verts.Add(new Vector3(x0, cliffBottomY, minZ)); // 2: bottom-left
            verts.Add(new Vector3(x1, cliffBottomY, minZ)); // 3: bottom-right

            for (int k = 0; k < 4; k++) norms.Add(Vector3.back);
            uvs.Add(new Vector2(x0 * uvScale, y0 * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, y1 * uvScale));
            uvs.Add(new Vector2(x0 * uvScale, cliffBottomY * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, cliffBottomY * uvScale));

            tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 3);
            tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 2);
        }

        // 2. North Wall (z = maxZ, facing +Z)
        for (int x = 0; x < mapW; x++)
        {
            float x0 = minX + x * cs;
            float x1 = minX + (x + 1) * cs;
            float y0 = GetTerrainVertexHeight(x, mapH, topology, mapW, mapH);
            float y1 = GetTerrainVertexHeight(x + 1, mapH, topology, mapW, mapH);

            int b = verts.Count;
            verts.Add(new Vector3(x0, y0, maxZ));           // 0: top-left
            verts.Add(new Vector3(x1, y1, maxZ));           // 1: top-right
            verts.Add(new Vector3(x0, cliffBottomY, maxZ)); // 2: bottom-left
            verts.Add(new Vector3(x1, cliffBottomY, maxZ)); // 3: bottom-right

            for (int k = 0; k < 4; k++) norms.Add(Vector3.forward);
            uvs.Add(new Vector2(x0 * uvScale, y0 * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, y1 * uvScale));
            uvs.Add(new Vector2(x0 * uvScale, cliffBottomY * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, cliffBottomY * uvScale));

            tris.Add(b + 1); tris.Add(b + 0); tris.Add(b + 2);
            tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
        }

        // 3. West Wall (x = minX, facing -X)
        for (int y = 0; y < mapH; y++)
        {
            float z0 = minZ + y * cs;
            float z1 = minZ + (y + 1) * cs;
            float y0 = GetTerrainVertexHeight(0, y, topology, mapW, mapH);
            float y1 = GetTerrainVertexHeight(0, y + 1, topology, mapW, mapH);

            int b = verts.Count;
            verts.Add(new Vector3(minX, y0, z0));           // 0: top-south
            verts.Add(new Vector3(minX, y1, z1));           // 1: top-north
            verts.Add(new Vector3(minX, cliffBottomY, z0)); // 2: bottom-south
            verts.Add(new Vector3(minX, cliffBottomY, z1)); // 3: bottom-north

            for (int k = 0; k < 4; k++) norms.Add(Vector3.left);
            uvs.Add(new Vector2(z0 * uvScale, y0 * uvScale));
            uvs.Add(new Vector2(z1 * uvScale, y1 * uvScale));
            uvs.Add(new Vector2(z0 * uvScale, cliffBottomY * uvScale));
            uvs.Add(new Vector2(z1 * uvScale, cliffBottomY * uvScale));

            tris.Add(b + 1); tris.Add(b + 0); tris.Add(b + 2);
            tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
        }

        // 4. East Wall (x = maxX, facing +X)
        for (int y = 0; y < mapH; y++)
        {
            float z0 = minZ + y * cs;
            float z1 = minZ + (y + 1) * cs;
            float y0 = GetTerrainVertexHeight(mapW, y, topology, mapW, mapH);
            float y1 = GetTerrainVertexHeight(mapW, y + 1, topology, mapW, mapH);

            int b = verts.Count;
            verts.Add(new Vector3(maxX, y0, z0));           // 0: top-south
            verts.Add(new Vector3(maxX, y1, z1));           // 1: top-north
            verts.Add(new Vector3(maxX, cliffBottomY, z0)); // 2: bottom-south
            verts.Add(new Vector3(maxX, cliffBottomY, z1)); // 3: bottom-north

            for (int k = 0; k < 4; k++) norms.Add(Vector3.right);
            uvs.Add(new Vector2(z0 * uvScale, y0 * uvScale));
            uvs.Add(new Vector2(z1 * uvScale, y1 * uvScale));
            uvs.Add(new Vector2(z0 * uvScale, cliffBottomY * uvScale));
            uvs.Add(new Vector2(z1 * uvScale, cliffBottomY * uvScale));

            tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 3);
            tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 2);
        }

        // 5. Bottom Base Plate (Y = cliffBottomY, facing -Y)
        int bBot = verts.Count;
        verts.Add(new Vector3(minX, cliffBottomY, minZ)); // 0: SW
        verts.Add(new Vector3(maxX, cliffBottomY, minZ)); // 1: SE
        verts.Add(new Vector3(minX, cliffBottomY, maxZ)); // 2: NW
        verts.Add(new Vector3(maxX, cliffBottomY, maxZ)); // 3: NE
        for (int k = 0; k < 4; k++) norms.Add(Vector3.down);
        uvs.Add(new Vector2(minX * uvScale, minZ * uvScale));
        uvs.Add(new Vector2(maxX * uvScale, minZ * uvScale));
        uvs.Add(new Vector2(minX * uvScale, maxZ * uvScale));
        uvs.Add(new Vector2(maxX * uvScale, maxZ * uvScale));

        tris.Add(bBot + 0); tris.Add(bBot + 2); tris.Add(bBot + 1);
        tris.Add(bBot + 1); tris.Add(bBot + 2); tris.Add(bBot + 3);

        Mesh cliffMesh = new Mesh { name = "MapPerimeterCliffMesh" };
        owned.Add(cliffMesh);
        if (verts.Count > 65535) cliffMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        cliffMesh.SetVertices(verts);
        cliffMesh.SetTriangles(tris, 0);
        cliffMesh.SetNormals(norms);
        cliffMesh.SetUVs(0, uvs);
        cliffMesh.RecalculateBounds();

        filter.sharedMesh = cliffMesh;
        var meshCol = cliffObj.AddComponent<MeshCollider>();
        meshCol.sharedMesh = cliffMesh;
    }

    private void BuildRiverMesh(MapTopologyData topology, int mapW, int mapH, float cs, Material waterMat)
    {
        // Guard: need centerline for ribbon approach
        if (topology == null || topology.river == null ||
            topology.river.centerline == null || topology.river.centerline.Count == 0) return;

        var riverObj = new GameObject("RiverWaterVisual");
        riverObj.transform.SetParent(visualRoot.transform, false);

        var filter   = riverObj.AddComponent<MeshFilter>();
        var renderer = riverObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = waterMat;
        if (waterMat != null && waterMat.HasProperty("_WaveHeight")) waterMat.SetFloat("_WaveHeight", 0.04f);

        // 3D Multi-point curved contour river mesh (Section 141)
        // 9 cross-sectional vertices per segment with an ANALYTIC parabolic depth curve create a
        // smooth, continuously-graded channel instead of the old 5-point lookup table, whose
        // single center vertex at full depth (vs. 0.45 just 2.1m away) rendered as a visibly
        // narrow dark-blue ribbon running down the exact middle of the river.
        var centerline = topology.river.centerline;
        int segCount   = centerline.Count;
        const int stripCount = 9;

        List<Vector3> verts = new List<Vector3>(segCount * stripCount);
        List<int>     tris  = new List<int>(segCount * (stripCount - 1) * 6);
        List<Vector3> norms = new List<Vector3>(segCount * stripCount);
        List<Vector2> uvs   = new List<Vector2>(segCount * stripCount);

        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cs);

        // Single Source of Truth (Bolum 90): the visible water surface extends to
        // WaterVisualHalfWidthTiles — further than the flat pathfinding-blocking channel — so its
        // edge lands where the sloped bank has actually risen back up to meet the water's own
        // surface height, instead of stopping over the still-deep riverbed and leaving a visible
        // dry cliff-wall gap between the water's edge and the real shoreline.
        float edgeOffset = topology.river.WaterVisualHalfWidthTiles * cs;
        float[] stripOffsets = new float[stripCount];
        float[] stripHeights = new float[stripCount];
        float[] stripDepthT  = new float[stripCount];
        for (int k = 0; k < stripCount; k++)
        {
            float t = (float)k / (stripCount - 1) * 2f - 1f; // -1 (south edge) .. +1 (north edge)
            float depth = 1f - t * t; // smooth parabola: 1.0 at center, 0.0 at both edges
            stripOffsets[k] = t * edgeOffset;
            stripDepthT[k]  = depth;
            stripHeights[k] = Mathf.Lerp(-0.15f, -0.25f, depth);
        }

        for (int xi = 0; xi < segCount; xi++)
        {
            var cl = centerline[xi];
            float wx = origin.x + cl.x * cs + cs * 0.5f;
            float midZ = origin.z + cl.y * cs + cs * 0.5f;
            float uvU = (float)xi / Mathf.Max(1, segCount - 1);

            for (int k = 0; k < stripCount; k++)
            {
                float wz = midZ + stripOffsets[k] * cs;
                verts.Add(new Vector3(wx, stripHeights[k], wz));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(uvU, stripDepthT[k]));
            }

            if (xi > 0)
            {
                int bPrev = (xi - 1) * stripCount;
                int bCur  = xi * stripCount;

                for (int j = 0; j < stripCount - 1; j++)
                {
                    int i0 = bPrev + j;
                    int i1 = bPrev + j + 1;
                    int i2 = bCur  + j;
                    int i3 = bCur  + j + 1;

                    // CCW winding (facing UP towards camera)
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }
        }

        Mesh riverMesh = new Mesh { name = "RiverMesh3D" };
        owned.Add(riverMesh);
        if (verts.Count > 65535) riverMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        riverMesh.SetVertices(verts);
        riverMesh.SetTriangles(tris, 0);
        riverMesh.SetNormals(norms);
        riverMesh.SetUVs(0, uvs);
        riverMesh.RecalculateBounds();

        filter.sharedMesh = riverMesh;
    }

    private void BuildBridges(MapTopologyData topology, int mapW, int mapH, float cs, Material bridgeMat)
    {
        if (topology == null || topology.bridges == null) return;

        var bridgesGroup = new GameObject("Bridges");
        bridgesGroup.transform.SetParent(visualRoot.transform, false);
        var bridgePrefab = Resources.Load<GameObject>("Art/Environment/PF_Bridge");

        for (int i = 0; i < topology.bridges.Count; i++)
        {
            var bridge = topology.bridges[i];
            Vector3 southPos = CoordinateUtility.GridToWorld(bridge.bankSouth.x, bridge.bankSouth.y, mapW, mapH, cs);
            Vector3 northPos = CoordinateUtility.GridToWorld(bridge.bankNorth.x, bridge.bankNorth.y, mapW, mapH, cs);

            // Anchor both bank ends to the REAL terrain height at that tile (instead of a fixed
            // Y=0.05) so the bridge deck actually meets the ground on rolling hills/riverbanks
            // and never floats or clips underground. The unit arch (BridgeCrossing) already adds
            // its parabolic offset ON TOP of this ground height, so the visual model must start
            // from the same baseline the walking units use.
            //
            // IMPORTANT: sample height via GetTerrainHeightAtWorld (world-space), NOT the
            // GetTerrainVertexHeight(int,int) overload directly on the tile index. That overload
            // uses GRID-LINE/corner semantics (it is how the terrain mesh's own vertices are
            // built — see BuildChunkMesh), whereas southPos/northPos above are tile CENTERS from
            // CoordinateUtility.GridToWorld (+0.5 offset). Sampling the corner instead of the
            // center silently shifted the evaluated point by half a tile toward/away from the
            // river centerline depending on which bank it was — on the sloped bank this is enough
            // to make one side sit noticeably above the real ground and the other noticeably
            // below it, instead of the two being symmetric.
            southPos.y = GetTerrainHeightAtWorld(southPos);
            northPos.y = GetTerrainHeightAtWorld(northPos);
            Vector3 midPos = (southPos + northPos) * 0.5f;

            float length = Vector3.Distance(southPos, northPos) + cs;
            float width = bridge.width * cs;
            Quaternion bridgeRot = Quaternion.LookRotation((northPos - southPos).normalized, Vector3.up);

            GameObject bObj;
            if (bridgePrefab != null)
            {
                // Measure the prefab's natural (unscaled) footprint at identity transform so the
                // fit is derived from the actual asset bounds instead of guessed magic-number
                // scale multipliers that drift out of sync whenever the source model changes.
                bObj = Instantiate(bridgePrefab, Vector3.zero, Quaternion.identity, bridgesGroup.transform);
                bObj.transform.localScale = Vector3.one;
                bObj.name = $"Bridge_{bridge.name}_{i}";

                Renderer[] rends = bObj.GetComponentsInChildren<Renderer>();
                Bounds natural = default;
                bool boundsInit = false;
                foreach (var rend in rends)
                {
                    if (!boundsInit) { natural = rend.bounds; boundsInit = true; }
                    else natural.Encapsulate(rend.bounds);
                }
                float naturalWidth  = boundsInit ? Mathf.Max(0.01f, natural.size.x) : 1f;
                float naturalLength = boundsInit ? Mathf.Max(0.01f, natural.size.z) : 1f;
                // The source asset's pivot is not necessarily flush with the bottom of its own
                // mesh (piers/legs) — measured directly from this prefab's bounds instead of
                // assumed, so the feet always land exactly on the terrain regardless of how the
                // model was authored.
                float pivotToBottom = boundsInit ? natural.min.y : 0f;

                // Measure how tall the deck's OWN arch actually rises (touchdown near the ends to
                // apex at the middle) while the instance is still unscaled and sitting at identity,
                // instead of guessing a fixed meter value — so BridgeCrossing's unit-height curve
                // always matches whatever bridge model is actually plugged in here.
                float naturalArchRise = boundsInit ? MeasureBridgeDeckArchRise(bObj, natural) : 0f;

                bObj.transform.localScale = new Vector3(width / naturalWidth, 1.0f, length / naturalLength);
                bObj.transform.position = midPos - new Vector3(0f, pivotToBottom, 0f);
                bObj.transform.rotation = bridgeRot;

                var colliders = bObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.isTrigger = false;

                var bc = bObj.AddComponent<BridgeCrossing>();
                bc.southPos = southPos;
                bc.northPos = northPos;
                bc.halfWidth = (width * 0.5f) + 0.6f;
                // A small deliberate exaggeration on top of the measured rise so the crossing reads
                // clearly at RTS camera distance.
                const float archVisualBoost = 1.15f;
                bc.maxArchHeight = naturalArchRise > 0.01f ? naturalArchRise * archVisualBoost : 0.95f;
                bc.approachMargin = cs;
            }
            else
            {
                bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bObj.name = $"Bridge_{bridge.name}_{i}";
                bObj.transform.SetParent(bridgesGroup.transform, false);
                bObj.transform.position = midPos;
                bObj.transform.rotation = bridgeRot;
                bObj.transform.localScale = new Vector3(width, 0.1f, length);
                bObj.GetComponent<Renderer>().sharedMaterial = bridgeMat;
                var collider = bObj.GetComponent<Collider>();
                if (collider != null) collider.isTrigger = true;

                var bc = bObj.AddComponent<BridgeCrossing>();
                bc.southPos = southPos;
                bc.northPos = northPos;
                bc.halfWidth = (width * 0.5f) + 0.6f;
                bc.maxArchHeight = 0f; // Flat placeholder plank — no arch to follow.
                bc.approachMargin = cs;
            }
        }
    }

    /// <summary>
    /// Samples the bridge instance's own mesh collider along its length (via downward raycasts,
    /// while it is still unscaled and at identity) to find the parabolic arch's amplitude — how far
    /// the deck rises from its bank-level ends up to the apex at the middle.
    ///
    /// Raycasts are filtered to hits that actually belong to this instance (RaycastAll + IsChildOf).
    /// The deck tapers near its very tips, so a plain nearest-hit raycast there can miss the bridge
    /// entirely and land on whatever scene geometry sits underneath (e.g. a lobby floor) — using
    /// that as the "touchdown" reference silently inflated the measured rise by ~80% in practice.
    /// Instead, the amplitude is solved algebraically from the apex sample plus the closest reliable
    /// sample on each side (whatever t that turns out to be for this mesh — no assumed fixed margin),
    /// via y(t) = baseline + 4*A*t*(1-t) ⇒ A = (apex - y(t)) / (1 - 4*t*(1-t)).
    /// </summary>
    private static float MeasureBridgeDeckArchRise(GameObject unscaledInstanceAtIdentity, Bounds naturalBounds)
    {
        const int sampleCount = 15;
        float zMin = naturalBounds.min.z;
        float zMax = naturalBounds.max.z;
        float rayStartY = naturalBounds.max.y + 5f;
        float rayDistance = naturalBounds.size.y + 10f;

        float apexY = float.MinValue;
        float lowEdgeY = float.NaN, lowEdgeT = 0f;
        float highEdgeY = float.NaN, highEdgeT = 1f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / (sampleCount - 1);
            float z = Mathf.Lerp(zMin, zMax, t);
            Vector3 origin = new Vector3(unscaledInstanceAtIdentity.transform.position.x, rayStartY, z);

            float? ownHitY = null;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, rayDistance);
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(unscaledInstanceAtIdentity.transform))
                {
                    ownHitY = hit.point.y;
                    break;
                }
            }
            if (!ownHitY.HasValue) continue;

            if (ownHitY.Value > apexY) apexY = ownHitY.Value;
            if (float.IsNaN(lowEdgeY) && t < 0.5f) { lowEdgeY = ownHitY.Value; lowEdgeT = t; }
            if (t > 0.5f) { highEdgeY = ownHitY.Value; highEdgeT = t; }
        }

        if (apexY <= float.MinValue) return 0f;

        float amplitudeSum = 0f;
        int amplitudeCount = 0;
        if (!float.IsNaN(lowEdgeY))
        {
            float denom = 1f - 4f * lowEdgeT * (1f - lowEdgeT);
            if (denom > 0.01f) { amplitudeSum += (apexY - lowEdgeY) / denom; amplitudeCount++; }
        }
        if (!float.IsNaN(highEdgeY))
        {
            float denom = 1f - 4f * highEdgeT * (1f - highEdgeT);
            if (denom > 0.01f) { amplitudeSum += (apexY - highEdgeY) / denom; amplitudeCount++; }
        }

        return amplitudeCount > 0 ? Mathf.Max(0f, amplitudeSum / amplitudeCount) : 0f;
    }

    private void BuildEconomyEntities(MapEconomyData economy, int mapW, int mapH, float cs,
        Material goldMat, Material woodMat, Material foodMat, Material obeliskMat)
    {
        if (economy == null) return;

        var econGroup = new GameObject("EconomyNodes");
        econGroup.transform.SetParent(visualRoot.transform, false);

        // Spawn Resource Nodes
        foreach (var r in economy.resources)
        {
            var nodeObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            nodeObj.name = $"Resource_{r.resourceType}_{r.entityId.value}";
            nodeObj.transform.SetParent(econGroup.transform, false);

            Vector3 pos = CoordinateUtility.GridToWorld(r.tile.x, r.tile.y, mapW, mapH, cs);
            pos.y = GetTerrainHeightAtWorld(pos);
            nodeObj.transform.position = pos;
            nodeObj.transform.localScale = new Vector3(0.9f, 0.5f, 0.9f);

            // Replace default tiny primitive collider with tailored generous collider for effortless RTS clicking (Issue 5)
            var defaultCol = nodeObj.GetComponent<Collider>();
            if (defaultCol != null) DestroyImmediate(defaultCol);

            if (r.resourceType == ResourceType.Wood)
            {
                var cc = nodeObj.AddComponent<CapsuleCollider>();
                cc.radius = 1.2f;
                cc.height = 3.5f;
                cc.center = new Vector3(0f, 1.5f, 0f);
            }
            else if (r.resourceType == ResourceType.Food)
            {
                var bc = nodeObj.AddComponent<BoxCollider>();
                bc.size = new Vector3(2.2f, 1.8f, 2.2f);
                bc.center = new Vector3(0f, 0.9f, 0f);
            }
            else // Gold
            {
                var bc = nodeObj.AddComponent<BoxCollider>();
                bc.size = new Vector3(2.2f, 2.0f, 2.2f);
                bc.center = new Vector3(0f, 1.0f, 0f);
            }

            var rn = nodeObj.AddComponent<ResourceNode>();
            rn.resourceType = r.resourceType;
            rn.amountRemaining = r.initialAmount;
            rn.maxAmount = r.initialAmount;

            // G8-4: Register in FogRegistry immediately on spawn
            FogOfWarManager.RegisterResource(rn);

            var rend = nodeObj.GetComponent<Renderer>();
            rend.sharedMaterial = r.resourceType switch
            {
                ResourceType.Gold => goldMat,
                ResourceType.Wood => woodMat,
                ResourceType.Food => foodMat,
                _ => goldMat
            };
            WorldDecorator.Instance?.DecorateResourceNode(rn);
        }

        // Spawn Arithmetic Obelisk
        if (economy.obelisk != null)
        {
            Vector3 oPos = CoordinateUtility.GridToWorld(economy.obelisk.tile.x, economy.obelisk.tile.y, mapW, mapH, cs);
            oPos.y = GetTerrainHeightAtWorld(oPos);
            // Body is data: a slim collider so the grid stamp (+ clearance) stays off the CenterBridge lane next to it.
            // The model is a collider-free child, so a new obelisk asset never changes pathing.
            var obeliskObj = new GameObject($"ArithmeticObelisk_{economy.obelisk.entityId.value}");
            obeliskObj.transform.SetParent(econGroup.transform, false);
            obeliskObj.transform.position = oPos;
            var obCol = obeliskObj.AddComponent<BoxCollider>();
            obCol.size = new Vector3(0.7f * cs, 4f, 0.7f * cs);
            obCol.center = new Vector3(0f, 2f, 0f);

            var obeliskPrefab = Resources.Load<GameObject>("Art/Environment/PF_Obelisk");
            GameObject obeliskVisual;
            if (obeliskPrefab != null)
            {
                obeliskVisual = Instantiate(obeliskPrefab, obeliskObj.transform);
                obeliskVisual.transform.localScale = Vector3.one * 1.5f;
            }
            else
            {
                obeliskVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obeliskVisual.transform.SetParent(obeliskObj.transform, false);
                obeliskVisual.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                obeliskVisual.transform.localScale = new Vector3(1.5f, 3.0f, 1.5f);
                obeliskVisual.GetComponent<Renderer>().sharedMaterial = obeliskMat;
            }
            obeliskVisual.name = "VisualRoot";
            foreach (var c in obeliskVisual.GetComponentsInChildren<Collider>()) DestroyImmediate(c);

            var ao = obeliskObj.AddComponent<ArithmeticObelisk>();
            // G8-4: Register Obelisk in FogRegistry immediately on spawn
            FogOfWarManager.RegisterObelisk(ao);
        }

    }
}
