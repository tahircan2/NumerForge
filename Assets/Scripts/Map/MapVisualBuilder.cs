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
        
        // Hide legacy static 40x40 ground plane if present
        var legacyGround = GameObject.Find("GroundArena");
        if (legacyGround != null) legacyGround.SetActive(false);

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
            terrainMat.mainTextureScale = Vector2.one;
            if (terrainMat.HasProperty("_Glossiness")) terrainMat.SetFloat("_Glossiness", 0.05f);
        }
        else
        {
            terrainMat = new Material(shader) { name = "M_TerrainPlain", color = new Color(0.28f, 0.48f, 0.22f) };
        }

        Material waterAsset = Resources.Load<Material>("Art/Materials/M_RiverWater");
        Material waterMat = (waterAsset != null)
            ? new Material(waterAsset) { name = "M_RiverWater_Runtime" }
            : new Material(shader) { name = "M_RiverWater", color = new Color(0.18f, 0.48f, 0.72f, 1f) };
        if (waterMat.HasProperty("_Glossiness")) waterMat.SetFloat("_Glossiness", 0.9f);
        if (waterMat.HasProperty("_Metallic")) waterMat.SetFloat("_Metallic", 0.1f);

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

        for (int i = 0; i < chunkRects.Length; i++)
        {
            BuildChunkMesh(terrainGroup.transform, chunkRects[i], i, w, h, cs, terrainMat);
        }

        // 2. Build River Mesh (with animated flowing water)
        BuildRiverMesh(context.Topology, w, h, cs, waterMat);

        // 3. Build Bridges
        BuildBridges(context.Topology, w, h, cs, bridgeMat);

        // 4. Build Economy Entities (Resources & Obelisk)
        BuildEconomyEntities(context.Economy, w, h, cs, goldMat, woodMat, foodMat, obeliskMat);

        Debug.Log($"<color=#00FFAA>[MapVisualBuilder]</color> Dynamic map visual shell created for {w}x{h} with 4 chunks.");

        // G8-4: Combine only static terrain chunk meshes into a single draw call batch (excludes animated water)
        StaticBatchingUtility.Combine(terrainGroup);

        return visualRoot;
    }

    private void BuildChunkMesh(Transform parent, RectInt rect, int chunkIndex, int mapW, int mapH, float cs, Material mat)
    {
        var chunkObj = new GameObject($"Chunk_{chunkIndex}_({rect.xMin},{rect.yMin})");
        chunkObj.transform.SetParent(parent, false);

        var filter = chunkObj.AddComponent<MeshFilter>();
        var renderer = chunkObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;

        // Procedural Quad Mesh covering chunk bounds
        Mesh mesh = new Mesh { name = $"ChunkMesh_{chunkIndex}" };

        Vector3 p0 = CoordinateUtility.GridToWorld(rect.xMin, rect.yMin, mapW, mapH, cs) - new Vector3(cs * 0.5f, 0, cs * 0.5f);
        Vector3 p1 = CoordinateUtility.GridToWorld(rect.xMax, rect.yMin, mapW, mapH, cs) - new Vector3(cs * 0.5f, 0, cs * 0.5f);
        Vector3 p2 = CoordinateUtility.GridToWorld(rect.xMin, rect.yMax, mapW, mapH, cs) - new Vector3(cs * 0.5f, 0, cs * 0.5f);
        Vector3 p3 = CoordinateUtility.GridToWorld(rect.xMax, rect.yMax, mapW, mapH, cs) - new Vector3(cs * 0.5f, 0, cs * 0.5f);

        mesh.vertices = new Vector3[] { p0, p1, p2, p3 };
        mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
        mesh.normals = new Vector3[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        // Continuous world-space UV mapping across all chunks (1 texture tile per 4 world units)
        float uvScale = 0.25f;
        mesh.uv = new Vector2[]
        {
            new Vector2(p0.x * uvScale, p0.z * uvScale),
            new Vector2(p1.x * uvScale, p1.z * uvScale),
            new Vector2(p2.x * uvScale, p2.z * uvScale),
            new Vector2(p3.x * uvScale, p3.z * uvScale)
        };

        filter.sharedMesh = mesh;
        var meshCol = chunkObj.AddComponent<MeshCollider>();
        meshCol.sharedMesh = mesh;
    }

    private void BuildRiverMesh(MapTopologyData topology, int mapW, int mapH, float cs, Material waterMat)
    {
        if (topology == null || topology.river == null || topology.river.waterTiles.Count == 0) return;

        var riverObj = new GameObject("RiverWaterVisual");
        riverObj.transform.SetParent(visualRoot.transform, false);

        // Combined mesh for water surface (placed slightly above ground Y=0.02f so river is visible)
        var filter = riverObj.AddComponent<MeshFilter>();
        var renderer = riverObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = waterMat;
        if (waterMat != null && waterMat.HasProperty("_WaveHeight")) waterMat.SetFloat("_WaveHeight", 0.025f);
        riverObj.AddComponent<WaterSurfaceAnimator>();

        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();

        float half = cs * 0.5f;
        float y = 0.05f;
        float waterUvScale = 0.15f; // Continuous world-space water UVs (seamless caustics)

        foreach (var wt in topology.river.waterTiles)
        {
            Vector3 center = CoordinateUtility.GridToWorld(wt.x, wt.y, mapW, mapH, cs);

            // Subdivide tile into 2x2 grid (9 vertices, 4 quads, 8 triangles) for fluid low-poly wave animation
            int subDiv = 2;
            int baseIdx = verts.Count;

            for (int sy = 0; sy <= subDiv; sy++)
            {
                float tz = (float)sy / subDiv;
                float vz = Mathf.Lerp(center.z - half, center.z + half, tz);

                for (int sx = 0; sx <= subDiv; sx++)
                {
                    float tx = (float)sx / subDiv;
                    float vx = Mathf.Lerp(center.x - half, center.x + half, tx);

                    verts.Add(new Vector3(vx, y, vz));
                    norms.Add(Vector3.up);
                    uvs.Add(new Vector2(vx * waterUvScale, vz * waterUvScale));
                }
            }

            int stride = subDiv + 1;
            for (int sy = 0; sy < subDiv; sy++)
            {
                for (int sx = 0; sx < subDiv; sx++)
                {
                    int i0 = baseIdx + sy * stride + sx;
                    int i1 = baseIdx + sy * stride + (sx + 1);
                    int i2 = baseIdx + (sy + 1) * stride + sx;
                    int i3 = baseIdx + (sy + 1) * stride + (sx + 1);

                    tris.Add(i0);
                    tris.Add(i2);
                    tris.Add(i1);
                    tris.Add(i1);
                    tris.Add(i2);
                    tris.Add(i3);
                }
            }
        }

        Mesh riverMesh = new Mesh { name = "RiverMesh" };
        riverMesh.SetVertices(verts);
        riverMesh.SetTriangles(tris, 0);
        riverMesh.SetNormals(norms);
        riverMesh.SetUVs(0, uvs);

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
            Vector3 midPos = (southPos + northPos) * 0.5f;
            midPos.y = 0.05f;

            float length = Vector3.Distance(southPos, northPos) + cs;
            float width = bridge.width * cs;

            GameObject bObj;
            if (bridgePrefab != null)
            {
                bObj = Instantiate(bridgePrefab, midPos, Quaternion.LookRotation(northPos - southPos), bridgesGroup.transform);
                bObj.name = $"Bridge_{bridge.name}_{i}";
                bObj.transform.localScale = new Vector3(width * 0.55f, 1.0f, length * 0.18f);
                var colliders = bObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.isTrigger = false;
            }
            else
            {
                bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bObj.name = $"Bridge_{bridge.name}_{i}";
                bObj.transform.SetParent(bridgesGroup.transform, false);
                bObj.transform.position = midPos;
                bObj.transform.localScale = new Vector3(width, 0.1f, length);
                bObj.GetComponent<Renderer>().sharedMaterial = bridgeMat;
                var collider = bObj.GetComponent<Collider>();
                if (collider != null) collider.isTrigger = true;
            }
        }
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
            pos.y = 0.5f;
            nodeObj.transform.position = pos;
            nodeObj.transform.localScale = new Vector3(0.9f, 0.5f, 0.9f);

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
        }

        // Spawn Arithmetic Obelisk
        if (economy.obelisk != null)
        {
            Vector3 oPos = CoordinateUtility.GridToWorld(economy.obelisk.tile.x, economy.obelisk.tile.y, mapW, mapH, cs);
            var obeliskPrefab = Resources.Load<GameObject>("Art/Environment/PF_Obelisk");
            GameObject obeliskObj;

            if (obeliskPrefab != null)
            {
                obeliskObj = Instantiate(obeliskPrefab, oPos, Quaternion.identity, econGroup.transform);
                obeliskObj.name = $"ArithmeticObelisk_{economy.obelisk.entityId.value}";
                obeliskObj.transform.localScale = Vector3.one * 1.5f;
            }
            else
            {
                obeliskObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obeliskObj.name = $"ArithmeticObelisk_{economy.obelisk.entityId.value}";
                obeliskObj.transform.SetParent(econGroup.transform, false);
                oPos.y = 1.5f;
                obeliskObj.transform.position = oPos;
                obeliskObj.transform.localScale = new Vector3(1.5f, 3.0f, 1.5f);
                obeliskObj.GetComponent<Renderer>().sharedMaterial = obeliskMat;
            }

            var ao = obeliskObj.AddComponent<ArithmeticObelisk>();
            // G8-4: Register Obelisk in FogRegistry immediately on spawn
            FogOfWarManager.RegisterObelisk(ao);
        }

        // Immediately decorate all resource nodes with authentic 3D models (rocks, trees, farmlands)
        WorldDecorator.Instance?.DecorateAllEntities();
    }
}
