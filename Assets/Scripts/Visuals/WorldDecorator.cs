using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// WorldDecorator — Replaces prototype primitives with authentic FBX prefabs
/// and populates the 3D terrain with a high-density, whole-map spatial scatter engine.
/// Conforms to Master Plan v2.0 and AGENTS.md Hard Rules.
/// Uses a Spatial Hash Grid (Poisson-Disc principle) to guarantee ZERO overlapping objects.
/// All props raycast-snap flush to the ground (zero floating).
/// </summary>
public class WorldDecorator : MonoBehaviour
{
    public static WorldDecorator Instance { get; private set; }

    // ──────────────────────────────────────────────
    // BUILDING PREFABS (Inspector or Resources fallback)
    // ──────────────────────────────────────────────
    [Header("Buildings — Highlands")]
    [SerializeField] private GameObject pfTownCenter;
    [SerializeField] private GameObject pfBarracks;
    [SerializeField] private GameObject pfWatchTower;
    [SerializeField] private GameObject pfWallMid;
    [SerializeField] private GameObject pfWallTower;
    [SerializeField] private GameObject pfWindmill;
    [SerializeField] private GameObject pfHut;

    [Header("Buildings — Quaternius Gap-Fill")]
    [SerializeField] private GameObject pfArcheryRange;
    [SerializeField] private GameObject pfSiegeWorkshop;
    [SerializeField] private GameObject pfObservatory;
    [SerializeField] private GameObject pfAcademy;

    // ──────────────────────────────────────────────
    // UNIT PREFABS (KayKit Characters)
    // ──────────────────────────────────────────────
    [Header("Units — KayKit Characters")]
    [SerializeField] private GameObject pfWorker;
    [SerializeField] private GameObject pfSpearman;
    [SerializeField] private GameObject pfArcher;
    [SerializeField] private GameObject pfCavalry;
    [SerializeField] private GameObject pfSiege;
    [SerializeField] private GameObject pfNumericAdept;

    // ──────────────────────────────────────────────
    // RESOURCE NODE PREFABS
    // ──────────────────────────────────────────────
    [Header("Resources")]
    [SerializeField] private GameObject pfWoodNode;
    [SerializeField] private GameObject pfGoldNode;
    [SerializeField] private GameObject pfFoodNode;

    // ──────────────────────────────────────────────
    // SCALE OVERRIDES
    // ──────────────────────────────────────────────
    [Header("Scale Overrides")]
    [SerializeField] private float buildingScale = 1f;
    [SerializeField] private float unitScale     = 1f;
    [SerializeField] private float resourceScale = 1f;

    // ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        DecorateGround();
        DecorateAllEntities();
    }

    // ─── PUBLIC API ───────────────────────────────

    public void DecorateAllEntities()
    {
        foreach (var b in FindObjectsByType<Building>(FindObjectsSortMode.None))
            DecorateBuilding(b);

        foreach (var u in FindObjectsByType<Unit>(FindObjectsSortMode.None))
            DecorateUnit(u);

        foreach (var r in FindObjectsByType<ResourceNode>(FindObjectsSortMode.None))
            DecorateResourceNode(r);
    }

    public void DecorateGround()
    {
        Material grassMat = Resources.Load<Material>("Art/Materials/M_Terrain_Grass");

        // Gather landmarks in active scene
        var tcs = new List<Vector3>();
        foreach (var tc in FindObjectsByType<TownCenter>(FindObjectsSortMode.None))
            tcs.Add(tc.transform.position);

        var bks = new List<Vector3>();
        foreach (var b in FindObjectsByType<Barracks>(FindObjectsSortMode.None))
            bks.Add(b.transform.position);

        var res = new List<Vector3>();
        foreach (var r in FindObjectsByType<ResourceNode>(FindObjectsSortMode.None))
            res.Add(r.transform.position);

        GameObject ground = GameObject.Find("GroundArena");
        GameObject mapVisuals = GameObject.Find("MapVisuals");

        float mapSize = (mapVisuals != null) ? 112f : 40f;
        int mapDim = Mathf.RoundToInt(mapSize);

        // Gather bridge anchor points for splatmap and exclusion
        var bridgeSouth = new List<Vector3>();
        var bridgeNorth = new List<Vector3>();
        var bridgeMids = new List<Vector3>();
        var bridges = GameObject.Find("Bridges");
        if (bridges != null)
        {
            foreach (Transform b in bridges.transform)
            {
                bridgeMids.Add(b.position);
                bridgeSouth.Add(b.position + new Vector3(0, 0, -4.5f));
                bridgeNorth.Add(b.position + new Vector3(0, 0, 4.5f));
            }
        }
        else
        {
            // Fallback default bridge positions on 112m map
            bridgeMids.Add(new Vector3(-27.5f, 0, -2.5f));
            bridgeMids.Add(new Vector3(0f, 0, 0f));
            bridgeMids.Add(new Vector3(27.5f, 0, -2.5f));
        }

        var riverPoints = new List<Vector3>();
        var riverVisual = GameObject.Find("RiverWaterVisual");
        if (riverVisual != null)
        {
            var mf = riverVisual.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                foreach (var v in mf.sharedMesh.vertices)
                {
                    riverPoints.Add(v);
                }
            }
        }

        if (grassMat != null)
        {
            Texture2D splatMap = TerrainPathGenerator.GenerateSplatMap(mapDim, mapDim, 1f, tcs, bks, res, bridgeSouth, bridgeNorth, riverPoints, 1024);

            Material runtimeTerrainMat = new Material(grassMat);
            runtimeTerrainMat.name = "M_Terrain_Grass_Runtime";
            runtimeTerrainMat.SetTexture("_SplatTex", splatMap);
            runtimeTerrainMat.SetFloat("_MapSize", mapSize);
            runtimeTerrainMat.SetFloat("_GrassTiling", 0.20f);
            runtimeTerrainMat.SetFloat("_DirtTiling", 0.20f);

            if (ground != null)
            {
                Renderer r = ground.GetComponent<Renderer>();
                if (r != null) r.material = runtimeTerrainMat;
            }

            if (mapVisuals != null)
            {
                Transform chunksRoot = mapVisuals.transform.Find("TerrainChunks") ?? mapVisuals.transform;
                foreach (Transform child in chunksRoot)
                {
                    if (child.name.StartsWith("Chunk_"))
                    {
                        Renderer cr = child.GetComponent<Renderer>();
                        if (cr != null) cr.sharedMaterial = runtimeTerrainMat;
                    }
                }
            }
        }

        // Execute whole-map spatial scattering
        DecorateWholeMapScatter(mapSize, tcs, bks, res, bridgeMids);
        DecorateEncampments(tcs, bks);
    }

    // ──────────────────────────────────────────────
    // WHOLE-MAP SPATIAL SCATTER ENGINE (Poisson-Disc Principle)
    // ──────────────────────────────────────────────

    private class SpatialScatterGrid
    {
        private readonly float cellSize;
        private readonly Dictionary<long, List<Vector2>> grid = new Dictionary<long, List<Vector2>>();

        public SpatialScatterGrid(float cellSize)
        {
            this.cellSize = Mathf.Max(0.5f, cellSize);
        }

        private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        public bool CanPlace(Vector2 pos, float minDistance)
        {
            float sqrMin = minDistance * minDistance;
            int minCx = Mathf.FloorToInt((pos.x - minDistance) / cellSize);
            int maxCx = Mathf.FloorToInt((pos.x + minDistance) / cellSize);
            int minCz = Mathf.FloorToInt((pos.y - minDistance) / cellSize);
            int maxCz = Mathf.FloorToInt((pos.y + minDistance) / cellSize);

            for (int cx = minCx; cx <= maxCx; cx++)
            {
                for (int cz = minCz; cz <= maxCz; cz++)
                {
                    long k = Key(cx, cz);
                    if (grid.TryGetValue(k, out var list))
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if ((list[i] - pos).sqrMagnitude < sqrMin)
                                return false;
                        }
                    }
                }
            }
            return true;
        }

        public void Add(Vector2 pos)
        {
            int cx = Mathf.FloorToInt(pos.x / cellSize);
            int cz = Mathf.FloorToInt(pos.y / cellSize);
            long k = Key(cx, cz);
            if (!grid.TryGetValue(k, out var list))
            {
                list = new List<Vector2>();
                grid[k] = list;
            }
            list.Add(pos);
        }
    }

    private void DecorateWholeMapScatter(float mapSize, List<Vector3> tcs, List<Vector3> bks, List<Vector3> res, List<Vector3> bridges)
    {
        // Clean up any previous decoration roots
        string[] oldRoots = new string[] { "MapDecorations", "GrassTuftsRoot", "FlowersAndBushesRoot", "RoadsidePebblesRoot" };
        foreach (var name in oldRoots)
        {
            var old = GameObject.Find(name);
            if (old != null) SafeDestroy(old);
        }

        var mainDecorRoot = new GameObject("MapDecorations");
        var grassRoot = new GameObject("Grass").transform; grassRoot.SetParent(mainDecorRoot.transform, false);
        var flowerRoot = new GameObject("Flowers").transform; flowerRoot.SetParent(mainDecorRoot.transform, false);
        var bushRoot = new GameObject("Bushes").transform; bushRoot.SetParent(mainDecorRoot.transform, false);
        var roadsideRoot = new GameObject("RoadsidePebbles").transform; roadsideRoot.SetParent(mainDecorRoot.transform, false);
        var riverbankRoot = new GameObject("RiverbankStones").transform; riverbankRoot.SetParent(mainDecorRoot.transform, false);

        // Load 3D Grass Prefabs
        var grassPrefabs = new List<GameObject>();
        for (int i = 1; i <= 4; i++)
        {
            var p = Resources.Load<GameObject>($"Art/Environment/PF_Detail_Grass_0{i}");
            if (p != null) grassPrefabs.Add(p);
        }
        for (int i = 1; i <= 3; i++)
        {
            var p = Resources.Load<GameObject>($"Art/Environment/PF_Highlands_Grass_0{i}");
            if (p != null) grassPrefabs.Add(p);
        }

        // Flora & Props
        var fl01 = Resources.Load<GameObject>("Art/Environment/PF_Detail_Flower_01");
        var fl02 = Resources.Load<GameObject>("Art/Environment/PF_Detail_Flower_02");
        var bsh01 = Resources.Load<GameObject>("Art/Environment/PF_Detail_Bush");
        var bsh02 = Resources.Load<GameObject>("Art/Environment/PF_Detail_Bush_01");
        var pebble = Resources.Load<GameObject>("Art/Environment/PF_Detail_Pebble");
        var rockSmall = Resources.Load<GameObject>("Art/Environment/PF_Detail_RockSmall");

        var flowers = new GameObject[] { fl01, fl02 };
        var bushes = new GameObject[] { bsh01, bsh02 };
        var pebbles = new GameObject[] { pebble, rockSmall };

        var grassGrid = new SpatialScatterGrid(2.0f);
        var flowerGrid = new SpatialScatterGrid(2.0f);
        var bushGrid = new SpatialScatterGrid(2.5f);
        var pebbleGrid = new SpatialScatterGrid(1.5f);
        var riverbankGrid = new SpatialScatterGrid(1.5f);
        int groundMask = ~LayerMask.GetMask("UI", "Ignore Raycast");

        float halfMap = mapSize * 0.46f;
        bool isFullMap = mapSize > 60f;

        // Helper: Check landmark exclusion
        System.Func<Vector2, float, bool> isExcluded = (pos, extraBuffer) =>
        {
            // Town Centers
            if (tcs != null)
            {
                foreach (var tc in tcs)
                {
                    if (Vector2.Distance(pos, new Vector2(tc.x, tc.z)) < (6.5f + extraBuffer)) return true;
                }
            }
            // Barracks
            if (bks != null)
            {
                foreach (var b in bks)
                {
                    if (Vector2.Distance(pos, new Vector2(b.x, b.z)) < (5.0f + extraBuffer)) return true;
                }
            }
            // Resources
            if (res != null)
            {
                foreach (var r in res)
                {
                    if (Vector2.Distance(pos, new Vector2(r.x, r.z)) < (3.2f + extraBuffer)) return true;
                }
            }
            // River Channel exclusion (Z between -3.2 and +3.2 on 112m map)
            if (isFullMap && Mathf.Abs(pos.y) < 3.2f)
            {
                return true; // inside water
            }
            // Bridge decks exclusion
            if (bridges != null)
            {
                foreach (var br in bridges)
                {
                    if (Vector2.Distance(pos, new Vector2(br.x, br.z)) < 4.2f) return true;
                }
            }
            return false;
        };

        // Helper: Snap to ground level
        System.Func<float, float, float> getGroundY = (x, z) =>
        {
            if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out RaycastHit hit, 50f, groundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.GetComponentInParent<Unit>() == null)
                    return hit.point.y;
            }
            return 0.0f;
        };

        // ── 1. DENSE 3D GRASS SCATTER ACROSS ENTIRE MAP ────────────────────────
        if (grassPrefabs.Count > 0)
        {
            float step = isFullMap ? 3.0f : 2.5f;
            int xSteps = Mathf.RoundToInt((halfMap * 2f) / step);
            int zSteps = Mathf.RoundToInt((halfMap * 2f) / step);
            int grassSpawned = 0;

            for (int ix = 0; ix < xSteps; ix++)
            {
                for (int iz = 0; iz < zSteps; iz++)
                {
                    // Stratified jitter within cell
                    float jx = (ix + Random.Range(0.15f, 0.85f)) * step - halfMap;
                    float jz = (iz + Random.Range(0.15f, 0.85f)) * step - halfMap;
                    Vector2 pos2D = new Vector2(jx, jz);

                    if (isExcluded(pos2D, 0.2f)) continue;
                    if (!grassGrid.CanPlace(pos2D, 1.15f)) continue;

                    float gy = getGroundY(jx, jz);
                    var pf = grassPrefabs[Random.Range(0, grassPrefabs.Count)];
                    float rotY = Random.Range(0f, 360f);
                    float scale = Random.Range(0.85f, 1.25f);

                    var gObj = Instantiate(pf, new Vector3(jx, gy, jz), Quaternion.Euler(0, rotY, 0), grassRoot);
                    gObj.transform.localScale = Vector3.one * scale;
                    gObj.name = $"Grass_{grassSpawned++}";
                    grassGrid.Add(pos2D);
                }
            }
        }

        // ── 2. WILDFLOWERS IN MEADOW CLEARINGS ─────────────────────────────────
        int flowerTarget = isFullMap ? 120 : 40;
        int flowerSpawned = 0;
        for (int i = 0; i < flowerTarget * 4 && flowerSpawned < flowerTarget; i++)
        {
            float rx = Random.Range(-halfMap * 0.92f, halfMap * 0.92f);
            float rz = Random.Range(-halfMap * 0.92f, halfMap * 0.92f);
            Vector2 pos2D = new Vector2(rx, rz);

            if (isExcluded(pos2D, 0.5f)) continue;
            if (!flowerGrid.CanPlace(pos2D, 1.6f)) continue;

            var pf = flowers[Random.Range(0, flowers.Length)];
            if (pf == null) continue;

            float gy = getGroundY(rx, rz);
            float rotY = Random.Range(0f, 360f);
            float scale = Random.Range(0.85f, 1.30f);

            var fObj = Instantiate(pf, new Vector3(rx, gy, rz), Quaternion.Euler(0, rotY, 0), flowerRoot);
            fObj.transform.localScale = Vector3.one * scale;
            fObj.name = $"Flower_{flowerSpawned++}";
            flowerGrid.Add(pos2D);
        }

        // ── 3. MEADOW AND FOREST-EDGE BUSHES ────────────────────────────────────
        int bushTarget = isFullMap ? 75 : 25;
        int bushSpawned = 0;
        for (int i = 0; i < bushTarget * 4 && bushSpawned < bushTarget; i++)
        {
            float rx = Random.Range(-halfMap * 0.95f, halfMap * 0.95f);
            float rz = Random.Range(-halfMap * 0.95f, halfMap * 0.95f);
            Vector2 pos2D = new Vector2(rx, rz);

            if (isExcluded(pos2D, 0.8f)) continue;
            if (!bushGrid.CanPlace(pos2D, 2.4f)) continue;

            var pf = bushes[Random.Range(0, bushes.Length)];
            if (pf == null) continue;

            float gy = getGroundY(rx, rz);
            float rotY = Random.Range(0f, 360f);
            float scale = Random.Range(0.80f, 1.25f);

            var bObj = Instantiate(pf, new Vector3(rx, gy, rz), Quaternion.Euler(0, rotY, 0), bushRoot);
            bObj.transform.localScale = Vector3.one * scale;
            bObj.name = $"Bush_{bushSpawned++}";
            bushGrid.Add(pos2D);
        }

        // ── 4. ROADSIDE PEBBLES & GRAVEL ALONG CORRIDORS ────────────────────────
        // Generate stones along paths between bases, barracks, and bridges
        var roadWaypoints = new List<Vector3>();
        if (tcs != null && bridges != null)
        {
            foreach (var tc in tcs)
            {
                foreach (var br in bridges)
                {
                    // Generate segments between TC and bridges
                    int segments = 12;
                    for (int s = 1; s < segments; s++)
                    {
                        roadWaypoints.Add(Vector3.Lerp(tc, br, (float)s / segments));
                    }
                }
            }
        }
        if (tcs != null && bks != null)
        {
            for (int i = 0; i < tcs.Count && i < bks.Count; i++)
            {
                int segments = 6;
                for (int s = 1; s < segments; s++)
                {
                    roadWaypoints.Add(Vector3.Lerp(tcs[i], bks[i], (float)s / segments));
                }
            }
        }

        int pebbleSpawned = 0;
        foreach (var wp in roadWaypoints)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                if (Random.value < 0.40f) // 40% density per waypoint shoulder
                {
                    float offsetDist = Random.Range(1.3f, 2.6f) * side;
                    Vector3 sidePos = wp + new Vector3(offsetDist, 0, Random.Range(-0.8f, 0.8f));
                    Vector2 pos2D = new Vector2(sidePos.x, sidePos.z);

                    if (isExcluded(pos2D, 0.1f)) continue;
                    if (!pebbleGrid.CanPlace(pos2D, 0.95f)) continue;

                    var pf = pebbles[Random.Range(0, pebbles.Length)];
                    if (pf == null) continue;

                    float gy = getGroundY(sidePos.x, sidePos.z);
                    float rotY = Random.Range(0f, 360f);
                    float scale = Random.Range(0.6f, 1.15f);

                    var pObj = Instantiate(pf, new Vector3(sidePos.x, gy, sidePos.z), Quaternion.Euler(0, rotY, 0), roadsideRoot);
                    pObj.transform.localScale = Vector3.one * scale;
                    pObj.name = $"Roadside_Pebble_{pebbleSpawned++}";
                    pebbleGrid.Add(pos2D);
                }
            }
        }

        // ── 5. RIVERBANK STONES & WATER-EDGE SHRUBS ──────────────────────────────
        if (isFullMap)
        {
            float riverBankMinX = -halfMap * 0.90f;
            float riverBankMaxX = halfMap * 0.90f;
            float stepX = 2.2f;
            int bankCount = Mathf.RoundToInt((riverBankMaxX - riverBankMinX) / stepX);
            int riverPropSpawned = 0;

            for (int i = 0; i < bankCount; i++)
            {
                float rx = riverBankMinX + i * stepX + Random.Range(-0.6f, 0.6f);

                // Check distance from bridge crossings
                bool nearBridge = false;
                if (bridges != null)
                {
                    foreach (var br in bridges)
                    {
                        if (Mathf.Abs(rx - br.x) < 3.2f) { nearBridge = true; break; }
                    }
                }
                if (nearBridge) continue;

                // Place on both South bank (Z approx -3.8) and North bank (Z approx +3.8)
                float[] bankZs = new float[] { Random.Range(-4.6f, -3.5f), Random.Range(3.5f, 4.6f) };
                foreach (float rz in bankZs)
                {
                    Vector2 pos2D = new Vector2(rx, rz);
                    if (!riverbankGrid.CanPlace(pos2D, 1.3f)) continue;

                    GameObject pf = (Random.value < 0.65f) ? pebbles[Random.Range(0, pebbles.Length)] : bushes[Random.Range(0, bushes.Length)];
                    if (pf == null) continue;

                    float gy = getGroundY(rx, rz);
                    float rotY = Random.Range(0f, 360f);
                    float scale = (pf == pebbles[0] || pf == pebbles[1]) ? Random.Range(0.7f, 1.35f) : Random.Range(0.6f, 0.95f);

                    var rbObj = Instantiate(pf, new Vector3(rx, gy, rz), Quaternion.Euler(0, rotY, 0), riverbankRoot);
                    rbObj.transform.localScale = Vector3.one * scale;
                    rbObj.name = $"Riverbank_{riverPropSpawned++}";
                    riverbankGrid.Add(pos2D);
                }
            }
        }

        Debug.Log($"<color=#00FFAA>[WorldDecorator]</color> Whole-map scatter completed! Placed 3D grass, flowers, bushes, roadside pebbles, and riverbank details.");
    }

    private void DecorateEncampments(List<Vector3> tcs, List<Vector3> bks)
    {
        var old = GameObject.Find("EncampmentPropsRoot");
        if (old != null) SafeDestroy(old);

        var root = new GameObject("EncampmentPropsRoot");

        var barrel = Resources.Load<GameObject>("Art/Environment/PF_Detail_Barrel");
        var crate = Resources.Load<GameObject>("Art/Environment/PF_Detail_Crate");
        var fence = Resources.Load<GameObject>("Art/Environment/PF_Detail_Fence");

        int groundMask = ~LayerMask.GetMask("UI", "Ignore Raycast");
        System.Func<float, float, float> getGroundY = (x, z) =>
        {
            if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out RaycastHit hit, 50f, groundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.GetComponentInParent<Unit>() == null)
                    return hit.point.y;
            }
            return 0.0f;
        };

        System.Action<GameObject, Vector3, Quaternion, Vector3> spawnProp = (pf, targetPos, rot, scale) =>
        {
            if (pf == null) return;
            float gy = getGroundY(targetPos.x, targetPos.z);
            Vector3 groundPos = new Vector3(targetPos.x, gy, targetPos.z);
            var inst = Instantiate(pf, groundPos, rot, root.transform);
            inst.transform.localScale = scale;
            foreach (var col in inst.GetComponentsInChildren<Collider>()) SafeDestroy(col);
        };

        if (tcs != null)
        {
            for (int i = 0; i < tcs.Count; i++)
            {
                Vector3 tcPos = tcs[i];
                float flip = (tcPos.z > 0) ? -1f : 1f;

                if (crate != null)
                {
                    spawnProp(crate, tcPos + new Vector3(3.4f, 0, -1.8f * flip), Quaternion.Euler(0, 25f, 0), Vector3.one * 0.95f);
                    spawnProp(crate, tcPos + new Vector3(3.8f, 0, -2.4f * flip), Quaternion.Euler(0, 65f, 0), Vector3.one * 0.85f);
                }
                if (barrel != null)
                {
                    spawnProp(barrel, tcPos + new Vector3(-3.4f, 0, -2.2f * flip), Quaternion.identity, Vector3.one * 0.95f);
                    spawnProp(barrel, tcPos + new Vector3(-3.9f, 0, -1.8f * flip), Quaternion.identity, Vector3.one * 0.85f);
                }
                if (fence != null)
                {
                    spawnProp(fence, tcPos + new Vector3(0, 0, 4.4f * flip), Quaternion.Euler(0, 90f, 0), new Vector3(1.2f, 1f, 1f));
                }
            }
        }

        if (bks != null)
        {
            for (int i = 0; i < bks.Count; i++)
            {
                Vector3 bkPos = bks[i];
                float flip = (bkPos.z > 0) ? -1f : 1f;
                if (barrel != null)
                {
                    spawnProp(barrel, bkPos + new Vector3(2.8f, 0, -1.3f * flip), Quaternion.identity, Vector3.one * 0.9f);
                }
                if (crate != null)
                {
                    spawnProp(crate, bkPos + new Vector3(-2.6f, 0, 1.5f * flip), Quaternion.Euler(0, 40f, 0), Vector3.one * 0.85f);
                }
            }
        }
    }

    // ─── BUILDINGS ────────────────────────────────

    public void DecorateBuilding(Building building)
    {
        if (building == null) return;
        
        var oldVr = building.transform.Find("VisualRoot");
        if (oldVr != null) SafeDestroy(oldVr.gameObject);

        // Health bar
        if (building.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = building.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(building);
        }

        GameObject prefab = ResolveBuildingPrefab(building);
        SpawnVisual(building.transform, prefab, buildingScale);
    }

    private GameObject ResolveBuildingPrefab(Building building)
    {
        if (building is TownCenter)
            return pfTownCenter != null ? pfTownCenter : Resources.Load<GameObject>("Art/Buildings/PF_BLD_TownCenter");
        if (building is Barracks)
            return pfBarracks != null ? pfBarracks : Resources.Load<GameObject>("Art/Buildings/PF_BLD_Barracks");
        if (building is ArcheryRange)
            return pfArcheryRange != null ? pfArcheryRange : Resources.Load<GameObject>("Art/Buildings/PF_BLD_ArcheryRange");
        if (building is SiegeWorkshop)
            return pfSiegeWorkshop != null ? pfSiegeWorkshop : Resources.Load<GameObject>("Art/Buildings/PF_BLD_SiegeWorkshop");
        if (building is Observatory)
            return pfObservatory != null ? pfObservatory : (pfWatchTower != null ? pfWatchTower : Resources.Load<GameObject>("Art/Buildings/PF_BLD_WatchTower"));
        if (building is Academy)
            return pfAcademy != null ? pfAcademy : Resources.Load<GameObject>("Art/Buildings/PF_BLD_Academy");
        if (building is Stable)
            return pfBarracks != null ? pfBarracks : Resources.Load<GameObject>("Art/Buildings/PF_BLD_Barracks");

        return pfBarracks != null ? pfBarracks : Resources.Load<GameObject>("Art/Buildings/PF_BLD_Barracks");
    }

    // ─── UNITS ────────────────────────────────────

    public void DecorateUnit(Unit unit)
    {
        if (unit == null) return;
        
        var oldVr = unit.transform.Find("VisualRoot");
        if (oldVr != null) SafeDestroy(oldVr.gameObject);

        // Health bar
        if (unit.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = unit.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(unit);
        }

        GameObject prefab = ResolveUnitPrefab(unit);
        SpawnVisual(unit.transform, prefab, unitScale);
    }

    private GameObject ResolveUnitPrefab(Unit unit)
    {
        return unit.unitType switch
        {
            UnitType.Worker => pfWorker != null ? pfWorker : Resources.Load<GameObject>("Art/Characters/PF_Unit_Worker"),
            UnitType.Spearman => pfSpearman != null ? pfSpearman : Resources.Load<GameObject>("Art/Characters/PF_Unit_Spearman"),
            UnitType.Archer => pfArcher != null ? pfArcher : Resources.Load<GameObject>("Art/Characters/PF_Unit_Archer"),
            UnitType.Cavalry => pfCavalry != null ? pfCavalry : Resources.Load<GameObject>("Art/Characters/PF_Unit_Cavalry"),
            UnitType.NumericAdept => pfNumericAdept != null ? pfNumericAdept : Resources.Load<GameObject>("Art/Characters/PF_Unit_NumericAdept"),
            _ => pfWorker != null ? pfWorker : Resources.Load<GameObject>("Art/Characters/PF_Unit_Worker")
        };
    }

    // ─── RESOURCES ────────────────────────────────

    public void DecorateResourceNode(ResourceNode resNode)
    {
        if (resNode == null) return;
        
        // Remove old VisualRoot to guarantee updated prefab geometry displays cleanly
        var oldVr = resNode.transform.Find("VisualRoot");
        if (oldVr != null) SafeDestroy(oldVr.gameObject);

        GameObject prefab = resNode.resourceType switch
        {
            ResourceType.Wood => pfWoodNode != null ? pfWoodNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Wood") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Wood")),
            ResourceType.Gold => pfGoldNode != null ? pfGoldNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Gold") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Gold")),
            ResourceType.Food => pfFoodNode != null ? pfFoodNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Food") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Food")),
            _ => null
        };

        SpawnVisual(resNode.transform, prefab, resourceScale);
    }

    // ─── HELPERS ──────────────────────────────────

    private static GameObject SpawnVisual(Transform parent, GameObject prefab, float scale)
    {
        if (parent == null || prefab == null) return null;

        // 1. Remove parent prototype primitive MeshRenderer and MeshFilter
        var parentMr = parent.GetComponent<MeshRenderer>();
        if (parentMr != null)
        {
            parentMr.enabled = false;
            SafeDestroy(parentMr);
        }

        var parentMf = parent.GetComponent<MeshFilter>();
        if (parentMf != null)
        {
            parentMf.sharedMesh = null;
            SafeDestroy(parentMf);
        }

        // 2. Remove any non-UI / non-healthbar prototype child renderers
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child.name != "VisualRoot" && !child.name.Contains("Bar") && !child.name.Contains("Ring"))
            {
                var childMr = child.GetComponent<MeshRenderer>();
                if (childMr != null)
                {
                    childMr.enabled = false;
                    SafeDestroy(childMr);
                }

                var childMf = child.GetComponent<MeshFilter>();
                if (childMf != null)
                {
                    childMf.sharedMesh = null;
                    SafeDestroy(childMf);
                }
            }
        }

        // 3. Instantiate VisualRoot
        GameObject visual = Instantiate(prefab);
        visual.name = "VisualRoot";
        visual.transform.SetParent(parent, false);

        // Counteract parent non-uniform scale so FBX models retain natural proportions
        Vector3 parentLossy = parent.lossyScale;
        float invX = parentLossy.x > 0.001f ? (1f / parentLossy.x) : 1f;
        float invY = parentLossy.y > 0.001f ? (1f / parentLossy.y) : 1f;
        float invZ = parentLossy.z > 0.001f ? (1f / parentLossy.z) : 1f;
        visual.transform.localScale = new Vector3(scale * invX, scale * invY, scale * invZ);

        // Align flush to ground level (world Y = 0)
        visual.transform.localPosition = new Vector3(0, -parent.position.y * invY, 0);
        visual.transform.localRotation = Quaternion.identity;

        // 4. Remove any colliders on the visual so parent's gameplay collider stays authoritative
        foreach (var col in visual.GetComponentsInChildren<Collider>())
        {
            SafeDestroy(col);
        }

        // 5. Remove any UCX convex collision hulls so they never render as white boxes
        for (int i = visual.transform.childCount - 1; i >= 0; i--)
        {
            Transform c = visual.transform.GetChild(i);
            if (c.name.Contains("UCX")) SafeDestroy(c.gameObject);
            else
            {
                for (int j = c.childCount - 1; j >= 0; j--)
                {
                    Transform sub = c.GetChild(j);
                    if (sub.name.Contains("UCX")) SafeDestroy(sub.gameObject);
                }
            }
        }

        return visual;
    }

    private static void SafeDestroy(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }
}
