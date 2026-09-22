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
        Material terrainMat = new Material(shader) { name = "M_TerrainPlain", color = new Color(0.28f, 0.48f, 0.22f) };
        Material waterMat = new Material(shader) { name = "M_RiverWater", color = new Color(0.18f, 0.42f, 0.65f, 0.85f) };
        Material bridgeMat = new Material(shader) { name = "M_BridgeWood", color = new Color(0.45f, 0.32f, 0.20f) };
        Material goldMat = new Material(shader) { name = "M_GoldOre", color = new Color(0.95f, 0.78f, 0.15f) };
        Material woodMat = new Material(shader) { name = "M_ForestWood", color = new Color(0.15f, 0.38f, 0.15f) };
        Material foodMat = new Material(shader) { name = "M_Farmland", color = new Color(0.60f, 0.52f, 0.28f) };
        Material obeliskMat = new Material(shader) { name = "M_ObeliskStone", color = new Color(0.65f, 0.65f, 0.72f) };

        int w = context.Width;
        int h = context.Height;
        float cs = context.CellSize;

        // 1. Build 4 Visual Chunks (Section 52 & 141)
        int midX = w / 2;
        int midY = h / 2;

        RectInt[] chunkRects = new RectInt[]
        {
            new RectInt(0, 0, midX, midY),         // SW
            new RectInt(midX, 0, w - midX, midY),    // SE
            new RectInt(0, midY, midX, h - midY),    // NW
            new RectInt(midX, midY, w - midX, h - midY) // NE
        };

        for (int i = 0; i < chunkRects.Length; i++)
        {
            BuildChunkMesh(chunkRects[i], i, w, h, cs, terrainMat);
        }

        // 2. Build River Mesh
        BuildRiverMesh(context.Topology, w, h, cs, waterMat);

        // 3. Build Bridges
        BuildBridges(context.Topology, w, h, cs, bridgeMat);

        // 4. Build Economy Entities (Resources & Obelisk)
        BuildEconomyEntities(context.Economy, w, h, cs, goldMat, woodMat, foodMat, obeliskMat);

        Debug.Log($"<color=#00FFAA>[MapVisualBuilder]</color> Dynamic map visual shell created for {w}x{h} with 4 chunks.");
        return visualRoot;
    }

    private void BuildChunkMesh(RectInt rect, int chunkIndex, int mapW, int mapH, float cs, Material mat)
    {
        var chunkObj = new GameObject($"Chunk_{chunkIndex}_({rect.xMin},{rect.yMin})");
        chunkObj.transform.SetParent(visualRoot.transform, false);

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
        mesh.uv = new Vector2[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };

        filter.sharedMesh = mesh;
        var meshCol = chunkObj.AddComponent<MeshCollider>();
        meshCol.sharedMesh = mesh;
    }

    private void BuildRiverMesh(MapTopologyData topology, int mapW, int mapH, float cs, Material waterMat)
    {
        if (topology == null || topology.river == null || topology.river.waterTiles.Count == 0) return;

        var riverObj = new GameObject("RiverWaterVisual");
        riverObj.transform.SetParent(visualRoot.transform, false);

        // Combined mesh for water surface (placed slightly below ground Y=-0.05f to avoid z-fighting)
        var filter = riverObj.AddComponent<MeshFilter>();
        var renderer = riverObj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = waterMat;

        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();

        float half = cs * 0.5f;
        float y = -0.05f;

        foreach (var wt in topology.river.waterTiles)
        {
            Vector3 center = CoordinateUtility.GridToWorld(wt.x, wt.y, mapW, mapH, cs);
            int vStart = verts.Count;

            verts.Add(new Vector3(center.x - half, y, center.z - half));
            verts.Add(new Vector3(center.x + half, y, center.z - half));
            verts.Add(new Vector3(center.x - half, y, center.z + half));
            verts.Add(new Vector3(center.x + half, y, center.z + half));

            tris.Add(vStart);
            tris.Add(vStart + 2);
            tris.Add(vStart + 1);
            tris.Add(vStart + 2);
            tris.Add(vStart + 3);
            tris.Add(vStart + 1);

            norms.Add(Vector3.up);
            norms.Add(Vector3.up);
            norms.Add(Vector3.up);
            norms.Add(Vector3.up);

            uvs.Add(new Vector2(0, 0));
            uvs.Add(new Vector2(1, 0));
            uvs.Add(new Vector2(0, 1));
            uvs.Add(new Vector2(1, 1));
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

        for (int i = 0; i < topology.bridges.Count; i++)
        {
            var bridge = topology.bridges[i];
            var bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bObj.name = $"Bridge_{bridge.name}_{i}";
            bObj.transform.SetParent(bridgesGroup.transform, false);

            Vector3 southPos = CoordinateUtility.GridToWorld(bridge.bankSouth.x, bridge.bankSouth.y, mapW, mapH, cs);
            Vector3 northPos = CoordinateUtility.GridToWorld(bridge.bankNorth.x, bridge.bankNorth.y, mapW, mapH, cs);
            Vector3 midPos = (southPos + northPos) * 0.5f;
            midPos.y = 0.05f;

            float length = Vector3.Distance(southPos, northPos) + cs;
            float width = bridge.width * cs;

            bObj.transform.position = midPos;
            bObj.transform.localScale = new Vector3(width, 0.1f, length);
            bObj.GetComponent<Renderer>().sharedMaterial = bridgeMat;

            // Bridges should not block unit movement via obstacle collider
            var collider = bObj.GetComponent<Collider>();
            if (collider != null) collider.isTrigger = true;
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
            var obeliskObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obeliskObj.name = $"ArithmeticObelisk_{economy.obelisk.entityId.value}";
            obeliskObj.transform.SetParent(econGroup.transform, false);

            Vector3 oPos = CoordinateUtility.GridToWorld(economy.obelisk.tile.x, economy.obelisk.tile.y, mapW, mapH, cs);
            oPos.y = 1.5f;
            obeliskObj.transform.position = oPos;
            obeliskObj.transform.localScale = new Vector3(1.5f, 3.0f, 1.5f);

            obeliskObj.AddComponent<ArithmeticObelisk>();
            obeliskObj.GetComponent<Renderer>().sharedMaterial = obeliskMat;
        }
    }
}
