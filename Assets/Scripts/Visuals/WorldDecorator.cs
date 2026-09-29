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

    // Resources paths; swapping assets later means editing these lists, not code.
    [Header("Nature & Props (Resources paths)")]
    [SerializeField] private string[] edgeNatureProps = { "Art/Environment/PF_ENV_TreeCommon", "Art/Environment/PF_ENV_PineTree", "Art/Environment/PF_ENV_PineTree", "Art/Environment/PF_ENV_RockMedium" };
    [SerializeField] private string[] centerStoneProps = { "Art/Environment/PF_ENV_RockMedium", "Art/Environment/PF_Detail_RockSmall" };
    [SerializeField] private string[] baseStonePileProps = { "Art/Environment/PF_Detail_RockSmall", "Art/Environment/PF_Detail_Pebble" };

    private static readonly Color Player1Color = new Color(0.25f, 0.45f, 0.95f);
    private static readonly Color Player2Color = new Color(0.90f, 0.25f, 0.20f);
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static MaterialPropertyBlock tintBlock;
    private static GameObject ramTemplate;

    // ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    // ─── PUBLIC API ───────────────────────────────

    /// <summary>
    /// Ground scatter and base props for one generated map. Called once per map by MapLifecycleManager after the
    /// grid bakes. Entities are decorated by their own factories (Building.Create, Unit.Create, MapVisualBuilder).
    /// Everything is sized from the context; the terrain splatmap belongs to MapVisualBuilder.
    /// </summary>
    public void DecorateGround(MapRuntimeContext context)
    {
        if (context == null) return;

        var tcs = new List<Vector3>();
        foreach (var tc in FindObjectsByType<TownCenter>())
            tcs.Add(tc.transform.position);

        var bks = new List<Vector3>();
        foreach (var b in FindObjectsByType<Barracks>())
            bks.Add(b.transform.position);

        var res = new List<Vector3>();
        foreach (var r in FogOfWarManager.RegisteredResources)
            if (r != null) res.Add(r.transform.position);

        var bridgeMids = new List<Vector3>();
        if (context.Topology?.bridges != null)
            foreach (var br in context.Topology.bridges)
                bridgeMids.Add(CoordinateUtility.GridToWorld((br.bankSouth + br.bankNorth) / 2, context.Width, context.Height, context.CellSize));

        var obelisks = new List<Vector3>();
        foreach (var o in FogOfWarManager.RegisteredObelisks)
            if (o != null) obelisks.Add(o.transform.position);

        DecorateWholeMapScatter(context.Width * context.CellSize, context.Height * context.CellSize, tcs, bks, res, bridgeMids, obelisks);
        DecorateEncampments(tcs, bks);

        // Decor never moves after this point (fog only toggles renderers, footprints only destroy), so it can be batched.
        StaticBatchingUtility.Combine(GameObject.Find("MapDecorations"));
        StaticBatchingUtility.Combine(GameObject.Find("EncampmentPropsRoot"));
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

    private void DecorateWholeMapScatter(float mapWidth, float mapHeight, List<Vector3> tcs, List<Vector3> bks, List<Vector3> res, List<Vector3> bridges, List<Vector3> obelisks)
    {
        // Clean up any previous decoration roots
        string[] oldRoots = new string[] { "MapDecorations", "GrassTuftsRoot", "FlowersAndBushesRoot", "RoadsidePebblesRoot" };
        foreach (var name in oldRoots)
        {
            DestroyDecorRoot(GameObject.Find(name));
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

        float halfX = mapWidth * 0.46f;
        float halfZ = mapHeight * 0.46f;
        float areaScale = mapWidth * mapHeight / (112f * 112f); // counts were tuned on the 112×112 Small preset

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
            if (MapVisualBuilder.TryGetRiverCenterlineWorldZ(pos.x, out float riverZ))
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
            const float step = 3.0f;
            int xSteps = Mathf.RoundToInt((halfX * 2f) / step);
            int zSteps = Mathf.RoundToInt((halfZ * 2f) / step);
            int grassSpawned = 0;

            for (int ix = 0; ix < xSteps; ix++)
            {
                for (int iz = 0; iz < zSteps; iz++)
                {
                    // Stratified jitter within cell
                    float jx = (ix + Random.Range(0.15f, 0.85f)) * step - halfX;
                    float jz = (iz + Random.Range(0.15f, 0.85f)) * step - halfZ;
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
        int flowerTarget = Mathf.RoundToInt(120 * areaScale);
        int flowerSpawned = 0;
        for (int i = 0; i < flowerTarget * 4 && flowerSpawned < flowerTarget; i++)
        {
            float rx = Random.Range(-halfX * 0.92f, halfX * 0.92f);
            float rz = Random.Range(-halfZ * 0.92f, halfZ * 0.92f);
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
        int bushTarget = Mathf.RoundToInt(75 * areaScale);
        int bushSpawned = 0;
        for (int i = 0; i < bushTarget * 4 && bushSpawned < bushTarget; i++)
        {
            float rx = Random.Range(-halfX * 0.95f, halfX * 0.95f);
            float rz = Random.Range(-halfZ * 0.95f, halfZ * 0.95f);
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
        {
            float riverBankMinX = -halfX * 0.90f;
            float riverBankMaxX = halfX * 0.90f;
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

        // ── 6. TREES & ROCKS IN THE EDGE BAND (outside the grass area, off the routes units walk) ──
        var edgeProps = LoadAll(edgeNatureProps);
        if (edgeProps.Count > 0)
        {
            var natureRoot = new GameObject("Nature").transform; natureRoot.SetParent(mainDecorRoot.transform, false);
            var natureGrid = new SpatialScatterGrid(3f);
            float outerX = mapWidth * 0.495f, outerZ = mapHeight * 0.495f;
            int count = Mathf.RoundToInt(2f * (mapWidth + mapHeight) / 2.6f);
            int natureSpawned = 0;
            for (int i = 0; i < count * 20 && natureSpawned < count; i++) // ~15% of samples land in the band
            {
                float rx = Random.Range(-outerX, outerX);
                float rz = Random.Range(-outerZ, outerZ);
                if (Mathf.Abs(rx) < halfX && Mathf.Abs(rz) < halfZ) continue;
                Vector2 pos2D = new Vector2(rx, rz);
                if (isExcluded(pos2D, 1f) || !natureGrid.CanPlace(pos2D, 2.4f)) continue;

                float gy = getGroundY(rx, rz);
                var nObj = Instantiate(edgeProps[Random.Range(0, edgeProps.Count)], new Vector3(rx, gy, rz), Quaternion.Euler(0, Random.Range(0f, 360f), 0), natureRoot);
                nObj.transform.localScale *= Random.Range(0.8f, 1.2f);
                nObj.name = $"Nature_{natureSpawned++}";
                foreach (var col in nObj.GetComponentsInChildren<Collider>()) SafeDestroy(col);
                natureGrid.Add(pos2D);
                FogOfWarManager.RegisterEnvironmentDecoration(nObj, new Vector3(rx, gy, rz));
            }
        }

        // ── 7. CENTER STONE CIRCLE AROUND EACH OBELISK (§24 minimum) ─────────────
        var centerProps = LoadAll(centerStoneProps);
        if (centerProps.Count > 0 && obelisks != null)
        {
            var centerRoot = new GameObject("CenterStones").transform; centerRoot.SetParent(mainDecorRoot.transform, false);
            const int stones = 8;
            foreach (var ob in obelisks)
            {
                for (int s = 0; s < stones; s++)
                {
                    // The obelisk stands by the center bridge, so a stone that would land in the river moves out to the bank.
                    float a = s * Mathf.PI * 2f / stones, rx = 0f, rz = 0f;
                    bool dry = false;
                    for (float r = 4.2f; r < 12f && !dry; r += 0.5f)
                    {
                        rx = ob.x + Mathf.Cos(a) * r; rz = ob.z + Mathf.Sin(a) * r;
                        dry = !isExcluded(new Vector2(rx, rz), 3f); // wide buffer keeps bridge approaches clear
                    }
                    if (!dry) continue;

                    float gy = getGroundY(rx, rz);
                    var sObj = Instantiate(centerProps[s % centerProps.Count], new Vector3(rx, gy, rz), Quaternion.Euler(0, a * Mathf.Rad2Deg, 0), centerRoot);
                    sObj.transform.localScale *= (s % 2 == 0) ? 0.55f : 1.3f;
                    foreach (var col in sObj.GetComponentsInChildren<Collider>()) SafeDestroy(col);
                    FogOfWarManager.RegisterEnvironmentDecoration(sObj, new Vector3(rx, gy, rz));
                }
            }
        }

        Debug.Log($"<color=#00FFAA>[WorldDecorator]</color> Whole-map scatter completed! Placed 3D grass, flowers, bushes, roadside pebbles, riverbank details, edge nature and center stones.");
    }

    private void DecorateEncampments(List<Vector3> tcs, List<Vector3> bks)
    {
        DestroyDecorRoot(GameObject.Find("EncampmentPropsRoot"));

        var root = new GameObject("EncampmentPropsRoot");

        var barrel = Resources.Load<GameObject>("Art/Environment/PF_Detail_Barrel");
        var crate = Resources.Load<GameObject>("Art/Environment/PF_Detail_Crate");
        var fence = Resources.Load<GameObject>("Art/Environment/PF_Detail_Fence");
        var stonePile = LoadAll(baseStonePileProps);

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
                for (int s = 0; s < stonePile.Count * 2; s++)
                    spawnProp(stonePile[s % stonePile.Count], tcPos + new Vector3(4.2f + (s % 2) * 0.5f, 0, (1.4f + s * 0.35f) * flip), Quaternion.Euler(0, s * 70f, 0), Vector3.one * (1.2f - s * 0.15f));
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

        GameObject prefab = ResolveBuildingPrefab(building.buildingType, building.teamId);
        GameObject visual = SpawnVisual(building.transform, prefab, buildingScale);
        if (visual == null) Debug.LogWarning($"[WorldDecorator] No model for {building.buildingType}; body only.");
        else FitToFootprint(building, visual);

        // Under VisualRoot so a redecorate replaces the flag instead of stacking a second one.
        GameObject flagPrefab = Resources.Load<GameObject>(building.teamId == "Player2" ? "Art/Props/PF_PROP_Flag_Red" : "Art/Props/PF_PROP_Flag_Blue");
        if (visual != null && flagPrefab != null)
        {
            float corner = Building.FootprintBounds(building.buildingType, Vector3.zero).extents.x * 0.8f;
            GameObject flag = Instantiate(flagPrefab, visual.transform);
            flag.transform.position = building.transform.position + building.transform.rotation * new Vector3(corner, 0f, -corner);
            flag.transform.localScale = flagPrefab.transform.localScale / visual.transform.lossyScale.x;
            foreach (var col in flag.GetComponentsInChildren<Collider>()) SafeDestroy(col);
        }
    }

    public void RefreshAgeDressing(string teamId)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == teamId && (b is Academy || b.buildingType == BuildingType.Academy))
                DecorateBuilding(b);
    }

    /// <summary>
    /// Any model fits the data footprint: uniform scale so its larger XZ side equals the footprint, lowest renderer
    /// on the root. The root's BoxCollider (Building.Create) keeps the footprint XZ and takes the model's height, so
    /// clicks hit what is drawn while the grid never sees the model.
    /// </summary>
    private static void FitToFootprint(Building building, GameObject visual)
    {
        float footprint = Building.FootprintBounds(building.buildingType, Vector3.zero).size.x;
        if (!TryGetRendererBounds(visual, out Bounds b)) return;
        float side = Mathf.Max(b.size.x, b.size.z);
        if (side > 0.01f) visual.transform.localScale *= footprint / side;
        if (!TryGetRendererBounds(visual, out b)) return;
        visual.transform.position += Vector3.up * (building.transform.position.y - b.min.y);

        if (building.TryGetComponent(out BoxCollider body))
        {
            float height = Mathf.Max(1f, b.size.y);
            body.size = new Vector3(body.size.x, height, body.size.z);
            body.center = new Vector3(0f, height * 0.5f, 0f);
        }
    }

    private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
        }
        return any;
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
        if (visual == null) { Debug.LogWarning($"[WorldDecorator] No model for {unit.unitType}; body only."); return; }
        ApplyTeamTint(visual, unit.teamId);

        // Clips are Generic KayKit Rig_Medium; the Animator must sit on the parent of Rig_Medium. Rigless models (ram) get none.
        if (visual.GetComponentInChildren<SkinnedMeshRenderer>() == null) return;
        Transform rigParent = visual.transform.Find("Model") ?? visual.transform;
        if (!rigParent.TryGetComponent(out Animator animator)) animator = rigParent.gameObject.AddComponent<Animator>();
        // Stats land in Start, so ranged is read from data here (same > 2 m rule as Unit.IsRanged).
        bool ranged = GameData.GetUnit(unit.unitType).attackRange > 2f;
        animator.runtimeAnimatorController = (ranged ? Resources.Load<RuntimeAnimatorController>("Art/Characters/AOC_Unit_Ranged") : null)
            ?? Resources.Load<RuntimeAnimatorController>("Art/Characters/AC_Unit_Humanoid");
    }

    /// <summary>Cape/body/roof renderers take the team colour through one shared property block; materials stay shared.</summary>
    private static void ApplyTeamTint(GameObject visual, string teamId)
    {
        tintBlock ??= new MaterialPropertyBlock();
        tintBlock.SetColor(ColorId, Color.Lerp(Color.white, teamId == "Player2" ? Player2Color : Player1Color, 0.65f));
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
        {
            string n = r.name;
            if (n.EndsWith("_Cape") || n.EndsWith("_Body") || n.EndsWith("_Roof")) r.SetPropertyBlock(tintBlock);
        }
    }

    /// <summary>
    /// No siege model is on disk (KayKit catapult parts are not in the imported packs), so the ram is primitives with
    /// three shared materials. Built once as an inactive template; SpawnVisual clones it like any prefab.
    /// </summary>
    private static GameObject RamTemplate()
    {
        if (ramTemplate != null) return ramTemplate;
        var shader = Shader.Find("Standard");
        var wood = new Material(shader) { color = new Color(0.55f, 0.38f, 0.22f), enableInstancing = true };
        var darkWood = new Material(shader) { color = new Color(0.35f, 0.23f, 0.13f), enableInstancing = true };
        var iron = new Material(shader) { color = new Color(0.4f, 0.4f, 0.43f), enableInstancing = true };

        ramTemplate = new GameObject("PF_Unit_SiegeRam");
        ramTemplate.SetActive(false);
        ramTemplate.hideFlags = HideFlags.HideAndDontSave;
        void Part(string name, PrimitiveType type, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var p = GameObject.CreatePrimitive(type);
            p.name = name;
            p.hideFlags = HideFlags.HideAndDontSave;
            Object.DestroyImmediate(p.GetComponent<Collider>());
            p.transform.SetParent(ramTemplate.transform, false);
            p.transform.localPosition = pos;
            p.transform.localEulerAngles = euler;
            p.transform.localScale = scale;
            p.GetComponent<Renderer>().sharedMaterial = mat;
        }
        Part("Ram_Chassis", PrimitiveType.Cube, wood, new Vector3(0f, 0.45f, 0f), Vector3.zero, new Vector3(0.9f, 0.3f, 1.6f));
        Part("Ram_Log", PrimitiveType.Cylinder, darkWood, new Vector3(0f, 0.8f, 0.3f), new Vector3(90f, 0f, 0f), new Vector3(0.25f, 0.9f, 0.25f));
        Part("Ram_Head", PrimitiveType.Sphere, iron, new Vector3(0f, 0.8f, 1.2f), Vector3.zero, Vector3.one * 0.35f);
        Part("Ram_Roof", PrimitiveType.Cube, wood, new Vector3(0f, 1.25f, 0f), Vector3.zero, new Vector3(1.05f, 0.1f, 1.5f));
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -0.42f : 0.42f, z = (i < 2) ? -0.6f : 0.6f;
            Part("Ram_Post", PrimitiveType.Cube, darkWood, new Vector3(x, 0.9f, z), Vector3.zero, new Vector3(0.08f, 0.7f, 0.08f));
            Part("Ram_Wheel", PrimitiveType.Cylinder, darkWood, new Vector3(x * 1.2f, 0.28f, z), new Vector3(0f, 0f, 90f), new Vector3(0.55f, 0.05f, 0.55f));
        }
        return ramTemplate;
    }

    private static List<GameObject> LoadAll(string[] paths)
    {
        var list = new List<GameObject>();
        if (paths == null) return list;
        foreach (var p in paths)
        {
            var go = Resources.Load<GameObject>(p);
            if (go != null) list.Add(go); else Debug.LogWarning($"[WorldDecorator] Missing decor prefab Resources/{p}");
        }
        return list;
    }

    private GameObject ResolveUnitPrefab(Unit unit)
    {
        return unit.unitType switch
        {
            UnitType.Siege => pfSiege != null ? pfSiege : RamTemplate(),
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
        foreach (var t in visual.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.None; // template clones
        visual.SetActive(true);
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

        // 5. Valid rootBones (fixes duplicate head / unskinned mesh fallbacks); off-screen skinned units are not skinned.
        foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.updateWhenOffscreen = false;
            smr.enabled = true;
            if (smr.rootBone == null)
            {
                Transform rootBone = visual.transform.Find("Model/Rig_Medium/root") ?? visual.transform.Find("Rig_Medium/root");
                if (rootBone != null) smr.rootBone = rootBone;
            }
        }

        FogOfWarManager.InvalidateVisuals(parent.gameObject);
        return visual;
    }

    /// <summary>Static batching made meshes owned by nobody; free them with the root or every regenerated map leaks them.</summary>
    private static void DestroyDecorRoot(GameObject root)
    {
        if (root == null) return;
        var combined = new HashSet<Mesh>();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Combined Mesh")) combined.Add(mf.sharedMesh);
        SafeDestroy(root);
        foreach (var m in combined) SafeDestroy(m);
    }

    private static void SafeDestroy(Object obj)
    {
        if (obj == null) return;
        DestroyImmediate(obj);
    }
}
