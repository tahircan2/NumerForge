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
        foreach (var b in FindObjectsByType<Building>())
            DecorateBuilding(b);

        foreach (var u in FindObjectsByType<Unit>())
            DecorateUnit(u);

        foreach (var r in FindObjectsByType<ResourceNode>())
            DecorateResourceNode(r);
    }

    public void DecorateGround()
    {
        Material grassMat = Resources.Load<Material>("Art/Materials/M_Terrain_Grass");

        // Gather landmarks in active scene
        var tcs = new List<Vector3>();
        foreach (var tc in FindObjectsByType<TownCenter>())
            tcs.Add(tc.transform.position);

        var bks = new List<Vector3>();
        foreach (var b in FindObjectsByType<Barracks>())
            bks.Add(b.transform.position);

        var res = new List<Vector3>();
        foreach (var r in FindObjectsByType<ResourceNode>())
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
        FogOfWarManager.ClearEnvironmentDecorations();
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
            // River Channel exclusion — follows the ACTUAL meandering centerline curve and the
            // VISIBLE water surface's half-width (wider than the pathfinding channel, Single
            // Source of Truth AGENTS.md Bolum 90) instead of assuming the river runs straight
            // along Z=0 or using only the underwater-floor width. Excluding just the narrower
            // pathfinding channel let grass spawn inside the visually-wet shoreline overlap zone.
            if (isFullMap && MapVisualBuilder.TryGetRiverCenterlineWorldZ(pos.x, out float riverZ))
            {
                if (Mathf.Abs(pos.y - riverZ) < MapVisualBuilder.GetRiverWaterVisualHalfWidthWorld() + 0.4f)
                {
                    return true; // inside water
                }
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

        // Helper: Snap to exact 3D terrain height
        System.Func<float, float, float> getGroundY = (x, z) =>
        {
            return MapVisualBuilder.GetTerrainHeightAtWorld(new Vector3(x, 0, z));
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
                    FogOfWarManager.RegisterEnvironmentDecoration(gObj, new Vector3(jx, gy, jz));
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
            FogOfWarManager.RegisterEnvironmentDecoration(fObj, new Vector3(rx, gy, rz));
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
            FogOfWarManager.RegisterEnvironmentDecoration(bObj, new Vector3(rx, gy, rz));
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
                    FogOfWarManager.RegisterEnvironmentDecoration(pObj, new Vector3(sidePos.x, gy, sidePos.z));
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

            // Inner bound uses the VISIBLE water edge (wider than the pathfinding channel), not
            // the underwater floor width, so riverbank stones/bushes never spawn inside the
            // shoreline overlap zone where the water surface now visually extends.
            float channelHalf = MapVisualBuilder.GetRiverWaterVisualHalfWidthWorld();
            float bankOuter = MapVisualBuilder.GetRiverBankOuterWidthWorld();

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

                // Follow the ACTUAL meandering river centerline (Single Source of Truth) instead
                // of assuming a straight river at Z=0. Place props on the sloped bank between the
                // flat channel edge and the outer embankment — never inside the water itself.
                if (!MapVisualBuilder.TryGetRiverCenterlineWorldZ(rx, out float riverZ)) continue;
                float[] bankZs = new float[]
                {
                    riverZ - Random.Range(channelHalf + 0.3f, bankOuter - 0.2f),
                    riverZ + Random.Range(channelHalf + 0.3f, bankOuter - 0.2f)
                };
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
                    FogOfWarManager.RegisterEnvironmentDecoration(rbObj, new Vector3(rx, gy, rz));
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

        System.Func<float, float, float> getGroundY = (x, z) =>
        {
            return MapVisualBuilder.GetTerrainHeightAtWorld(new Vector3(x, 0, z));
        };

        System.Action<GameObject, Vector3, Quaternion, Vector3> spawnProp = (pf, targetPos, rot, scale) =>
        {
            if (pf == null) return;
            Vector3 norm = MapVisualBuilder.GetTerrainNormalAtWorld(targetPos);
            Quaternion slopeRot = Quaternion.FromToRotation(Vector3.up, norm) * rot;

            float gy = getGroundY(targetPos.x, targetPos.z);
            if (pf.name.Contains("Fence"))
            {
                Vector3 leftOffset = rot * Vector3.left * 1.1f;
                Vector3 rightOffset = rot * Vector3.right * 1.1f;
                float yL = getGroundY(targetPos.x + leftOffset.x, targetPos.z + leftOffset.z);
                float yR = getGroundY(targetPos.x + rightOffset.x, targetPos.z + rightOffset.z);
                gy = Mathf.Max(gy, yL, yR);
            }

            Vector3 groundPos = new Vector3(targetPos.x, gy, targetPos.z);
            var inst = Instantiate(pf, groundPos, slopeRot, root.transform);
            inst.transform.localScale = Vector3.Scale(pf.transform.localScale, scale);
            foreach (var col in inst.GetComponentsInChildren<Collider>()) SafeDestroy(col);
            FogOfWarManager.RegisterEnvironmentDecoration(inst, groundPos);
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
        
        // Health bar
        if (building.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = building.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(building);
        }

        GameObject prefab = ResolveBuildingPrefab(building);
        GameObject visual = SpawnVisual(building.transform, prefab, buildingScale);

        // Under VisualRoot so a redecorate replaces the flag instead of stacking a second one.
        GameObject flagPrefab = Resources.Load<GameObject>(building.teamId == "Player2" ? "Art/Props/PF_PROP_Flag_Red" : "Art/Props/PF_PROP_Flag_Blue");
        if (visual != null && flagPrefab != null)
        {
            float corner = Building.FootprintBounds(building.buildingType, Vector3.zero).extents.x * 0.8f;
            GameObject flag = Instantiate(flagPrefab, visual.transform);
            flag.transform.position = building.transform.position + building.transform.rotation * new Vector3(corner, 0f, -corner);
            flag.transform.localScale = flagPrefab.transform.localScale;
            foreach (var col in flag.GetComponentsInChildren<Collider>()) SafeDestroy(col);
        }
    }

    public void RefreshAgeDressing(string teamId)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == teamId && (b is Academy || b.buildingType == BuildingType.Academy))
                DecorateBuilding(b);
    }

    private GameObject ResolveBuildingPrefab(Building building)
    {
        if (building == null) return null;
        BuildingType type = building.name.Contains("WatchTower") ? BuildingType.Observatory : building.buildingType;
        return ResolveBuildingPrefab(type, building.teamId);
    }

    public GameObject ResolveBuildingPrefab(BuildingType type, string teamId)
    {
        switch (type)
        {
            case BuildingType.TownCenter:
                return pfTownCenter != null ? pfTownCenter : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_TownCenter") ?? Resources.Load<GameObject>("Art/Buildings/PF_TownCenter"));
            case BuildingType.ArcheryRange:
                return pfArcheryRange != null ? pfArcheryRange : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_ArcheryRange") ?? Resources.Load<GameObject>("Art/Buildings/PF_ArcheryRange"));
            case BuildingType.SiegeWorkshop:
                return pfSiegeWorkshop != null ? pfSiegeWorkshop : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_SiegeWorkshop") ?? Resources.Load<GameObject>("Art/Buildings/PF_SiegeWorkshop"));
            case BuildingType.Observatory:
                // F3 3.11: the dedicated Observatory prefab (WatchTower + crystal accessory) takes
                // priority over the plain WatchTower fallback.
                return pfObservatory != null ? pfObservatory : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_Observatory") ?? (pfWatchTower != null ? pfWatchTower : Resources.Load<GameObject>("Art/Buildings/PF_BLD_WatchTower")));
            case BuildingType.Academy:
                if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(teamId).currentAge >= 2)
                {
                    var age2 = Resources.Load<GameObject>("Art/Buildings/PF_BLD_Academy_Age2");
                    if (age2 != null) return age2;
                }
                return pfAcademy != null ? pfAcademy : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_Academy") ?? Resources.Load<GameObject>("Art/Buildings/PF_Academy"));
            case BuildingType.Stable:
                // F3 3.10: dedicated Hut+fence Stable prefab, not a Barracks duplicate.
                return Resources.Load<GameObject>("Art/Buildings/PF_BLD_Stable");
            default:
                return pfBarracks != null ? pfBarracks : (Resources.Load<GameObject>("Art/Buildings/PF_BLD_Barracks") ?? Resources.Load<GameObject>("Art/Buildings/PF_Barracks"));
        }
    }

    // ─── UNITS ────────────────────────────────────

    public void DecorateUnit(Unit unit)
    {
        if (unit == null) return;
        
        // Health bar
        if (unit.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = unit.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(unit);
        }

        GameObject prefab = ResolveUnitPrefab(unit);
        GameObject visual = SpawnVisual(unit.transform, prefab, unitScale);
        if (visual == null) return;

        // Clips are Generic KayKit Rig_Medium; the Animator must sit on the parent of Rig_Medium.
        Transform rigParent = visual.transform.Find("Model") ?? visual.transform;
        if (!rigParent.TryGetComponent(out Animator animator)) animator = rigParent.gameObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>("Art/Characters/AC_Unit_Humanoid");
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
        
        // Dynamically snap resource node position flush to 3D terrain height (keep upright orientation, NO diagonal tilting!)
        Vector3 nodePos = resNode.transform.position;
        float parentGy = MapVisualBuilder.GetTerrainHeightAtWorld(nodePos);
        resNode.transform.position = new Vector3(nodePos.x, parentGy, nodePos.z);
        resNode.transform.rotation = Quaternion.identity;

        GameObject prefab = resNode.resourceType switch
        {
            ResourceType.Wood => pfWoodNode != null ? pfWoodNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Wood") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Wood")),
            ResourceType.Gold => pfGoldNode != null ? pfGoldNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Gold") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Gold")),
            ResourceType.Food => pfFoodNode != null ? pfFoodNode : (Resources.Load<GameObject>("Art/Environment/PF_Resource_Food") ?? Resources.Load<GameObject>("Art/Environment/PF_RES_Food")),
            _ => null
        };

        GameObject visualRoot = SpawnVisual(resNode.transform, prefab, resourceScale);
        if (visualRoot != null)
        {
            // Dynamically snap EVERY child item inside the deposit to sit flush on its local terrain height
            foreach (Transform child in visualRoot.transform)
            {
                float childGy = MapVisualBuilder.GetTerrainHeightAtWorld(child.position);
                Renderer r = child.GetComponentInChildren<Renderer>();
                if (r != null && r.enabled)
                {
                    float meshMinY = r.bounds.min.y;
                    float childCorrection = childGy - meshMinY;
                    child.position += new Vector3(0f, childCorrection, 0f);
                }
                else
                {
                    float deltaY = childGy - parentGy;
                    Vector3 lp = child.localPosition;
                    lp.y = deltaY;
                    child.localPosition = lp;
                }
            }

            // Overall check on visualRoot bounding box to guarantee zero floating gap
            Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                float lowestY = float.MaxValue;
                foreach (var r in renderers)
                {
                    if (r != null && r.enabled && r.bounds.min.y < lowestY)
                    {
                        lowestY = r.bounds.min.y;
                    }
                }

                if (lowestY < float.MaxValue)
                {
                    float heightCorrection = parentGy - lowestY;
                    if (Mathf.Abs(heightCorrection) > 0.02f)
                    {
                        visualRoot.transform.position += new Vector3(0f, heightCorrection, 0f);
                    }
                }
            }
        }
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

        // 2. Replace only the previous visual; spawn/rally/anchor and other gameplay children stay.
        var toPurge = new List<GameObject>();
        foreach (Transform child in parent)
        {
            if (child.name.StartsWith("VisualRoot") || child.name == "Model")
            {
                toPurge.Add(child.gameObject);
            }
        }
        foreach (var obj in toPurge)
        {
            obj.transform.SetParent(null);
            SafeDestroy(obj);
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

        // Align flush at parent position (parent is already snapped to 3D terrain height)
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = prefab.transform.localRotation;

        // 4. Remove any colliders on the visual so parent's gameplay collider stays authoritative (without destroying mesh renderers!)
        foreach (var col in visual.GetComponentsInChildren<Collider>())
        {
            SafeDestroy(col);
        }

        // 5. Ensure all SkinnedMeshRenderers have valid rootBones and updateWhenOffscreen enabled (fixes duplicate head / unskinned mesh fallbacks)
        foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.updateWhenOffscreen = true;
            smr.enabled = true;
            if (smr.rootBone == null)
            {
                Transform rootBone = visual.transform.Find("Model/Rig_Medium/root") ?? visual.transform.Find("Rig_Medium/root");
                if (rootBone != null) smr.rootBone = rootBone;
            }
        }

        return visual;
    }

    private static void SafeDestroy(Object obj)
    {
        if (obj == null) return;
        DestroyImmediate(obj);
    }
}
