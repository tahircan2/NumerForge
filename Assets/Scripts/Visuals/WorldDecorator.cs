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
    private static WorldDecorator instance;
    public static WorldDecorator Instance
    {
        get => instance != null ? instance : instance = FindAnyObjectByType<WorldDecorator>();
        private set => instance = value;
    }

    // ──────────────────────────────────────────────
    // SCALE OVERRIDES
    // ──────────────────────────────────────────────
    [Header("Scale Overrides")]
    [SerializeField] private float unitScale     = 1f;
    [SerializeField] private float resourceScale = 1f;

    // Resources paths; swapping assets later means editing these lists, not code.
    [Header("Nature & Props (Resources paths)")]
    /// <summary>Small scatter lives on this layer so RTSCameraController can cull it past a distance.</summary>
    public const int DetailLayer = 14;
    private static void SetDetailLayer(GameObject go) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DetailLayer; }

    private static readonly string[] ringTreeProps = { "Nature/PF_NAT_TreeCommon", "Nature/PF_NAT_Pine", "Nature/PF_NAT_TreeStylized" };
    private static readonly string[] ringRockProps = { "Nature/PF_NAT_RockMedium" };
    [SerializeField] private string[] centerStoneProps = { "Nature/PF_NAT_RockMedium", "Nature/PF_NAT_RockSmall" };
    [SerializeField] private string[] baseStonePileProps = { "Nature/PF_NAT_RockSmall", "Nature/PF_NAT_Pebble" };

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

        DecorateWholeMapScatter(context, context.Width * context.CellSize, context.Height * context.CellSize, tcs, bks, res, bridgeMids, obelisks);
        DecorateEncampments(tcs, bks);

        DropSmallShadows(GameObject.Find("MapDecorations"));
        DropSmallShadows(GameObject.Find("EncampmentPropsRoot"));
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

    private void DecorateWholeMapScatter(MapRuntimeContext ctx, float mapWidth, float mapHeight, List<Vector3> tcs, List<Vector3> bks, List<Vector3> res, List<Vector3> bridges, List<Vector3> obelisks)
    {
        // Clean up any previous decoration roots
        string[] oldRoots = new string[] { "MapDecorations", "GrassTuftsRoot", "FlowersAndBushesRoot", "RoadsidePebblesRoot" };
        foreach (var name in oldRoots)
        {
            DestroyDecorRoot(GameObject.Find(name));
        }

        var mainDecorRoot = new GameObject("MapDecorations");
        FogOfWarManager.ClearEnvironmentDecorations();
        var flowerRoot = new GameObject("Flowers").transform; flowerRoot.SetParent(mainDecorRoot.transform, false);
        var bushRoot = new GameObject("Bushes").transform; bushRoot.SetParent(mainDecorRoot.transform, false);
        var roadsideRoot = new GameObject("RoadsidePebbles").transform; roadsideRoot.SetParent(mainDecorRoot.transform, false);
        var riverbankRoot = new GameObject("RiverbankStones").transform; riverbankRoot.SetParent(mainDecorRoot.transform, false);

        var flowers = LoadAll(new[] { "Nature/PF_NAT_Flower_A", "Nature/PF_NAT_Flower_B" }).ToArray();
        var bushes = LoadAll(new[] { "Nature/PF_NAT_Bush", "Nature/PF_NAT_Bush_Flowers" }).ToArray();
        var pebbles = LoadAll(new[] { "Nature/PF_NAT_Pebble", "Nature/PF_NAT_RockSmall" }).ToArray();
        var flowerGrid = new SpatialScatterGrid(2.0f);
        var bushGrid = new SpatialScatterGrid(2.5f);
        var pebbleGrid = new SpatialScatterGrid(1.5f);
        var riverbankGrid = new SpatialScatterGrid(1.5f);
        var reeds = LoadAll(new[] { "Nature/PF_NAT_Grass_Tall" }).ToArray();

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

        // Hard no-grow areas: river water (incl. shoreline overlap) and bridge decks
        System.Func<Vector2, bool> inWaterOrDeck = pos =>
        {
            if (MapVisualBuilder.TryGetRiverCenterlineWorldZ(pos.x, out float rz) && Mathf.Abs(pos.y - rz) < MapVisualBuilder.GetRiverWaterVisualHalfWidthWorld() + 0.4f) return true;
            if (bridges != null) foreach (var br in bridges) if (Vector2.Distance(pos, new Vector2(br.x, br.z)) < 4.2f) return true;
            return false;
        };

        // ── 1. DENSE INSTANCED GRASS: the whole map, then a thinner apron up the mountain-ring slopes ──
        var grass = GrassRenderer.Build(mainDecorRoot.transform);
        if (grass != null)
        {
            var dark = new Color(0.05f, 0.20f, 0.04f);
            var light = new Color(0.14f, 0.36f, 0.07f);
            var dry = new Color(0.28f, 0.32f, 0.09f);
            var footprints = new List<Bounds>();
            foreach (var b in FogOfWarManager.RegisteredBuildings) if (b != null) footprints.Add(Building.FootprintBounds(b.buildingType, b.transform.position));
            float halfW = mapWidth * 0.5f, halfH = mapHeight * 0.5f;
            float apron = Mathf.Min(MapVisualBuilder.RingWidthFor(ctx.Width, ctx.Height) * 0.5f, 40f);
            const int tuftBudget = 1300000;
            float areaInner = mapWidth * mapHeight;
            float stepIn = Mathf.Max(0.11f, Mathf.Sqrt(areaInner / tuftBudget));
            float stepOut = stepIn * 2.2f;
            float outerX = halfW + apron, outerZ = halfH + apron;
            var rng = new System.Random((int)ctx.TerrainSeed);
            for (float x = -outerX; x < outerX; x += stepIn)
            {
                for (float z = -outerZ; z < outerZ; z += stepIn)
                {
                    float jx = x + (float)rng.NextDouble() * stepIn, jz = z + (float)rng.NextDouble() * stepIn;
                    bool inside = Mathf.Abs(jx) <= halfW && Mathf.Abs(jz) <= halfH;
                    if (!inside && rng.NextDouble() * stepOut * stepOut > stepIn * stepIn) continue; // coarser out on the slopes
                    if (TerrainPathGenerator.Blocks(jx, jz)) continue;
                    float clump = Mathf.PerlinNoise(jx * 0.17f + 11f, jz * 0.17f + 5f);
                    if (rng.NextDouble() > Mathf.Lerp(0.6f, 1f, clump)) continue;

                    var pos2 = new Vector2(jx, jz);
                    if (inside)
                    {
                        if (inWaterOrDeck(pos2)) continue;
                        bool covered = false;
                        foreach (var fb in footprints)
                            if (Mathf.Abs(jx - fb.center.x) < fb.extents.x + 0.5f * Mathf.PerlinNoise(jx * 0.9f, jz * 0.9f) && Mathf.Abs(jz - fb.center.z) < fb.extents.z + 0.5f * Mathf.PerlinNoise(jx * 0.9f, jz * 0.9f)) { covered = true; break; }
                        if (covered) continue;
                    }

                    float patch = Mathf.PerlinNoise(jx * 0.06f + 40f, jz * 0.06f + 90f);
                    float t = Mathf.Clamp01(patch * 0.7f + (float)rng.NextDouble() * 0.4f);
                    Color col = Color.Lerp(dark, light, t);
                    float dryness = Mathf.PerlinNoise(jx * 0.035f + 7f, jz * 0.035f + 71f);
                    if (dryness > 0.62f) col = Color.Lerp(col, dry, (dryness - 0.62f) * 2.2f);
                    float gy = inside ? getGroundY(jx, jz) : MapVisualBuilder.RingHeight(jx, jz, ctx.Width, ctx.Height, ctx.CellSize, ctx.Topology, ctx.TerrainSeed, out _);
                    grass.Add(new Vector3(jx, gy - 0.03f, jz), col);
                }
            }
            grass.Finish();
        }

        // ── 2. FLOWER FIELDS: patches of 7–14 around random centres, not an even sprinkle ──
        int flowerTarget = Mathf.RoundToInt(150 * areaScale);
        int flowerSpawned = 0;
        int clusterTries = 0;
        while (flowerSpawned < flowerTarget)
        {
            if (++clusterTries > flowerTarget * 2) break;
            Vector2 centre = new Vector2(Random.Range(-halfX * 0.92f, halfX * 0.92f), Random.Range(-halfZ * 0.92f, halfZ * 0.92f));
            if (isExcluded(centre, 1f)) continue;
            float radius = Random.Range(2f, 3.6f);
            int inPatch = Random.Range(7, 15);
            var pf = flowers[Random.Range(0, flowers.Length)]; // one colour per field
            if (pf == null) break;
            for (int k = 0; k < inPatch * 3; k++)
            {
                Vector2 pos2D = centre + Random.insideUnitCircle * radius;
                if (isExcluded(pos2D, 0.5f) || !flowerGrid.CanPlace(pos2D, 0.7f)) continue;
                float gy = getGroundY(pos2D.x, pos2D.y);
                var fObj = Instantiate(pf, new Vector3(pos2D.x, gy, pos2D.y), Quaternion.Euler(0, Random.Range(0f, 360f), 0), flowerRoot);
                fObj.transform.localScale = Vector3.one * Random.Range(0.85f, 1.30f);
                fObj.name = $"Flower_{flowerSpawned++}";
                flowerGrid.Add(pos2D);
                SetDetailLayer(fObj);
                FogOfWarManager.RegisterEnvironmentDecoration(fObj, new Vector3(pos2D.x, gy, pos2D.y));
            }
        }

        // ── 3. BUSHES: thick toward the forest edge, thin in the open meadow, clumped by noise ──
        int bushTarget = Mathf.RoundToInt(75 * areaScale);
        int bushSpawned = 0;
        float bushSeed = (ctx.TerrainSeed % 1000u) * 0.53f;
        for (int i = 0; i < bushTarget * 8 && bushSpawned < bushTarget; i++)
        {
            float rx = Random.Range(-halfX * 0.95f, halfX * 0.95f);
            float rz = Random.Range(-halfZ * 0.95f, halfZ * 0.95f);
            Vector2 pos2D = new Vector2(rx, rz);

            float edge = Mathf.Max(Mathf.Abs(rx) / halfX, Mathf.Abs(rz) / halfZ);
            float want = Mathf.Lerp(0.12f, 1f, Mathf.SmoothStep(0.55f, 0.92f, edge));
            if (Random.value > want || Mathf.PerlinNoise(rx * 0.09f + bushSeed, rz * 0.09f) < 0.4f) continue;
            if (isExcluded(pos2D, 0.8f)) continue;
            if (!bushGrid.CanPlace(pos2D, 1.6f)) continue;

            var pf = bushes[Random.Range(0, bushes.Length)];
            if (pf == null) continue;

            float gy = getGroundY(rx, rz);
            var bObj = Instantiate(pf, new Vector3(rx, gy, rz), Quaternion.Euler(0, Random.Range(0f, 360f), 0), bushRoot);
            bObj.transform.localScale = Vector3.one * Random.Range(0.80f, 1.25f);
            bObj.name = $"Bush_{bushSpawned++}";
            bushGrid.Add(pos2D);
            FogOfWarManager.RegisterEnvironmentDecoration(bObj, new Vector3(rx, gy, rz));
        }

        // ── 3b. ROCK CLUSTERS: 3–5 stones of mixed size on open ground ──
        var rockRoot = new GameObject("RockClusters").transform; rockRoot.SetParent(mainDecorRoot.transform, false);
        var clusterRocks = LoadAll(new[] { "Nature/PF_NAT_RockMedium", "Nature/PF_NAT_RockSmall", "Nature/PF_NAT_Pebble" }).ToArray();
        int rockClusters = Mathf.RoundToInt(14 * areaScale), rockTries = rockClusters * 6, rockSpawned = 0;
        for (int i = 0; i < rockTries && rockClusters > 0 && clusterRocks.Length > 0; i++)
        {
            Vector2 centre = new Vector2(Random.Range(-halfX * 0.9f, halfX * 0.9f), Random.Range(-halfZ * 0.9f, halfZ * 0.9f));
            if (isExcluded(centre, 2f) || !bushGrid.CanPlace(centre, 3f)) continue;
            bushGrid.Add(centre);
            int n = Random.Range(3, 6);
            for (int k = 0; k < n; k++)
            {
                Vector2 p = centre + Random.insideUnitCircle * 1.4f;
                if (isExcluded(p, 0.3f)) continue;
                var pf = clusterRocks[k == 0 ? 0 : Random.Range(1, clusterRocks.Length)]; // anchor stone first
                if (pf == null) continue;
                float gy = getGroundY(p.x, p.y);
                var o = Instantiate(pf, new Vector3(p.x, gy, p.y), Quaternion.Euler(0, Random.Range(0f, 360f), 0), rockRoot);
                o.transform.localScale = Vector3.one * (k == 0 ? Random.Range(0.9f, 1.4f) : Random.Range(0.5f, 1f));
                o.name = $"RockCluster_{rockSpawned++}";
                FogOfWarManager.RegisterEnvironmentDecoration(o, new Vector3(p.x, gy, p.y));
            }
            rockClusters--;
        }

        // ── 3c. MUSHROOMS + CLOVER (meadow) and DEAD TREES / STUMPS / FERNS (toward the edge) ──
        var oddRoot = new GameObject("OddNature").transform; oddRoot.SetParent(mainDecorRoot.transform, false);
        var mushrooms = LoadAll(new[] { "Nature/PF_NAT_Mushroom", "Nature/PF_NAT_Clover", "Nature/PF_NAT_Clover" }).ToArray();
        var deadProps = LoadAll(new[] { "Nature/PF_NAT_DeadTree", "Nature/PF_NAT_Stump", "Nature/PF_NAT_Stump", "Nature/PF_NAT_Fern", "Nature/PF_NAT_Fern", "Nature/PF_NAT_Fern" }).ToArray();
        int oddSpawned = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            var set = pass == 0 ? mushrooms : deadProps;
            int target = Mathf.RoundToInt((pass == 0 ? 22 : 16) * areaScale);
            for (int i = 0, placed = 0; i < target * 8 && placed < target && set.Length > 0; i++)
            {
                Vector2 p = new Vector2(Random.Range(-halfX * 0.95f, halfX * 0.95f), Random.Range(-halfZ * 0.95f, halfZ * 0.95f));
                float edge = Mathf.Max(Mathf.Abs(p.x) / halfX, Mathf.Abs(p.y) / halfZ);
                if (pass == 1 && edge < 0.6f) continue; // dead wood only near the forest belt
                if (isExcluded(p, 1f) || !bushGrid.CanPlace(p, 2.2f)) continue;
                var pf = set[Random.Range(0, set.Length)];
                if (pf == null) continue;
                float gy = getGroundY(p.x, p.y);
                var o = Instantiate(pf, new Vector3(p.x, gy, p.y), Quaternion.Euler(0, Random.Range(0f, 360f), 0), oddRoot);
                o.transform.localScale = Vector3.one * Random.Range(0.85f, 1.2f);
                o.name = $"Odd_{oddSpawned++}";
                if (pass == 0) SetDetailLayer(o);
                bushGrid.Add(p);
                placed++;
                FogOfWarManager.RegisterEnvironmentDecoration(o, new Vector3(p.x, gy, p.y));
            }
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
                    SetDetailLayer(pObj);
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

                    float roll = Random.value;
                    bool reed = roll >= 0.65f && reeds.Length > 0;
                    GameObject pf = roll < 0.4f ? pebbles[Random.Range(0, pebbles.Length)]
                        : reed ? reeds[Random.Range(0, reeds.Length)] : bushes[Random.Range(0, bushes.Length)];
                    if (pf == null) continue;

                    float gy = getGroundY(rx, rz);
                    float rotY = Random.Range(0f, 360f);
                    float scale = reed ? Random.Range(1.5f, 2.2f)
                        : (pf == pebbles[0] || pf == pebbles[1]) ? Random.Range(0.7f, 1.35f) : Random.Range(0.6f, 0.95f);

                    var rbObj = Instantiate(pf, new Vector3(rx, gy, rz), Quaternion.Euler(0, rotY, 0), riverbankRoot);
                    rbObj.transform.localScale = Vector3.one * scale;
                    rbObj.name = $"Riverbank_{riverPropSpawned++}";
                    riverbankGrid.Add(pos2D);
                    FogOfWarManager.RegisterEnvironmentDecoration(rbObj, new Vector3(rx, gy, rz));
                }
            }
        }

        // ── 6. FOREST BELT + ROCKS: the map's edge band and the visual-only mountain ring (no grid, no fog registration out there) ──
        var ringTrees = LoadAll(ringTreeProps);
        var ringRocks = LoadAll(ringRockProps);
        if (ringTrees.Count + ringRocks.Count > 0)
        {
            var natureRoot = new GameObject("Nature").transform; natureRoot.SetParent(mainDecorRoot.transform, false);
            float ringW = MapVisualBuilder.RingWidthFor(ctx.Width, ctx.Height);
            float so = (ctx.TerrainSeed % 1000u) * 0.37f;
            float outerX = mapWidth * 0.5f + ringW, outerZ = mapHeight * 0.5f + ringW;
            float perimeter = 2f * (mapWidth + mapHeight);
            var treeGrid = new SpatialScatterGrid(1.8f);
            var rockGrid = new SpatialScatterGrid(12f);
            int treeMax = Mathf.RoundToInt(perimeter * ringW * 0.45f / 4f); // closed canopy: the ground should hardly show
            int rockMax = Mathf.RoundToInt(perimeter * ringW / 400f);
            int trees = 0, rocks = 0;
            RingTreeRenderer ringTreeRenderer = null; // ring trees outside the map: instanced, no GameObject each
            for (int i = 0; i < (treeMax + rockMax) * 14 && (trees < treeMax || rocks < rockMax); i++)
            {
                float rx = Random.Range(-outerX, outerX), rz = Random.Range(-outerZ, outerZ);
                bool inside = Mathf.Abs(rx) <= mapWidth * 0.5f && Mathf.Abs(rz) <= mapHeight * 0.5f;
                // Playable edge band stays sparse (30% of the ring's density) so units walking there remain visible.
                if (inside && ((Mathf.Abs(rx) < halfX && Mathf.Abs(rz) < halfZ) || Random.value < 0.7f)) continue;
                Vector2 pos2D = new Vector2(rx, rz);
                float gy, d = 0f;
                if (inside)
                {
                    if (isExcluded(pos2D, 16f)) continue; // leave a readable camera corridor around bases and resources
                    gy = getGroundY(rx, rz);
                }
                else
                {
                    gy = MapVisualBuilder.RingHeight(rx, rz, ctx.Width, ctx.Height, ctx.CellSize, ctx.Topology, ctx.TerrainSeed, out d);
                    if (d > ringW) continue;
                    // The camera sits just outside the playable edge; tall visual-only trees here cover units in the foreground.
                    if (d < 18f) continue;
                }

                float dn = d / ringW;
                bool rock = ringRocks.Count > 0 && (ringTrees.Count == 0 || (dn > 0.15f && dn < 0.8f && Random.value < 0.08f));
                GameObject prefab;
                float scale;
                if (rock)
                {
                    if (rocks >= rockMax || !rockGrid.CanPlace(pos2D, 10f)) continue;
                    prefab = ringRocks[Random.Range(0, ringRocks.Count)];
                    scale = Random.Range(2.5f, 6f);
                }
                else
                {
                    if (ringTrees.Count == 0 || trees >= treeMax || dn > 0.97f) continue;
                    // Forest all the way up the slopes, thinning only near the peaks.
                    if (Random.value < dn * dn * 0.35f) continue;
                    if (!treeGrid.CanPlace(pos2D, 1.6f)) continue;
                    prefab = ringTrees[Random.Range(0, ringTrees.Count)];
                    scale = Random.Range(1.5f, 2.6f);
                }

                var rot = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                if (!rock && !inside)
                {
                    if (ringTreeRenderer == null) ringTreeRenderer = natureRoot.gameObject.AddComponent<RingTreeRenderer>();
                    ringTreeRenderer.Add(prefab, new Vector3(rx, gy, rz), rot, scale);
                    trees++;
                    treeGrid.Add(pos2D);
                    continue;
                }
                var nObj = Instantiate(prefab, new Vector3(rx, gy, rz), rot, natureRoot);
                nObj.transform.localScale *= scale;
                nObj.name = rock ? $"RingRock_{rocks++}" : $"Nature_{trees++}";
                foreach (var col in nObj.GetComponentsInChildren<Collider>()) SafeDestroy(col);
                foreach (var mr in nObj.GetComponentsInChildren<Renderer>()) if (mr.sharedMaterial != null) mr.sharedMaterial.enableInstancing = true; // thousands of trees share a few materials
                if (!rock || !inside || scale < 4f) // outside the map nothing receives a shadow anyone reads
                    foreach (var r in nObj.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                (rock ? rockGrid : treeGrid).Add(pos2D);
                if (inside) FogOfWarManager.RegisterEnvironmentDecoration(nObj, new Vector3(rx, gy, rz));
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

                for (int s = 0; s < stonePile.Count * 2; s++)
                    spawnProp(stonePile[s % stonePile.Count], tcPos + new Vector3(4.2f + (s % 2) * 0.5f, 0, (1.4f + s * 0.35f) * flip), Quaternion.Euler(0, s * 70f, 0), Vector3.one * (1.2f - s * 0.15f));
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

        var view = building.GetComponent<BuildingStageView>() ?? building.gameObject.AddComponent<BuildingStageView>();
        view.Refresh();
    }

    public void RefreshAgeDressing(string teamId)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == teamId && (b is Academy || b.buildingType == BuildingType.Academy))
                DecorateBuilding(b);
    }

    // W-01: the building's own fire gets a flickering orange light, so walls and ground around it flare and die with the flames.
    private static void AddBlazeLight(Building building, Transform visual, float footprint, float top, GameObject fire)
    {
        var lamp = new GameObject("BlazeLight").AddComponent<Light>();
        lamp.transform.SetParent(visual, false);
        lamp.transform.position = building.transform.position + Vector3.up * top;
        lamp.type = LightType.Point; lamp.range = footprint * 2.2f; lamp.color = new Color(1f, 0.5f, 0.2f); lamp.shadows = LightShadows.None;
        lamp.gameObject.AddComponent<TorchLight>().Bind(fire.GetComponentInChildren<ParticleSystemRenderer>(), 4.5f);
    }

    /// <summary>Stage visual (asset plan §6): construction step, normal model, or model + damage overlay.</summary>
    public void ApplyBuildingStage(Building building, BuildingStage stage)
    {
        GameObject prefab = stage <= BuildingStage.Construction3
            ? Resources.Load<GameObject>($"Buildings/PF_BLD_Construction_{(int)stage + 1}")
            : ResolveBuildingPrefab(building.buildingType, building.teamId);
        bool placeholder = prefab == null && stage > BuildingStage.Construction3;
        if (placeholder) prefab = PlaceholderPrefab();
        GameObject visual = SpawnVisual(building.transform, prefab, 1f);
        if (visual != null && placeholder) visual.GetComponentInChildren<Renderer>().material.color = TeamColors.Of(building.teamId);
        if (visual == null) { Debug.LogWarning($"[WorldDecorator] No model for {building.buildingType}; body only."); return; }
        FitToFootprint(building, visual);

        float footprint = Building.FootprintBounds(building.buildingType, Vector3.zero).size.x;
        GroundDecal.Create(visual.transform, building.transform.position, footprint * 1.4f,
            stage <= BuildingStage.Construction3 ? "M_Decal_Site" : "M_Decal_Footprint");
        if (stage >= BuildingStage.Damaged)
        {
            if (stage == BuildingStage.Heavy) Char(visual);
            GameObject debris = Instantiate(Resources.Load<GameObject>(stage == BuildingStage.Heavy ? "Buildings/PF_BLD_Debris_Heavy" : "Buildings/PF_BLD_Debris_Light"), visual.transform);
            debris.transform.SetPositionAndRotation(building.transform.position, building.transform.rotation);
            debris.transform.localScale = Vector3.one * (footprint / visual.transform.lossyScale.x);

            // Looping smoke/fire lives on the stage visual, so a restage or destruction removes it with the model.
            GameObject fx = Instantiate(Resources.Load<GameObject>(stage == BuildingStage.Heavy ? "VFX/PF_VFX_Building_Fire" : "VFX/PF_VFX_Building_Smoke"), visual.transform);
            float top = building.TryGetComponent(out BoxCollider box) ? box.size.y * 0.7f : 1.5f;
            fx.transform.SetPositionAndRotation(building.transform.position + Vector3.up * top, Quaternion.identity);
            fx.transform.localScale = Vector3.one * (footprint / 3f / visual.transform.lossyScale.x);
            if (stage == BuildingStage.Heavy) AddBlazeLight(building, visual.transform, footprint, top, fx);
        }

        if (stage > BuildingStage.Construction3 && Resources.Load<GameObject>($"Props/PF_DECOR_{building.buildingType}") is GameObject decor)
        {
            GameObject cluster = Instantiate(decor, visual.transform);
            cluster.transform.SetPositionAndRotation(building.transform.position, building.transform.rotation);
            cluster.transform.localScale = Vector3.one / visual.transform.lossyScale.x;
            DropSmallShadows(cluster);
        }

        // Finished models carry baked team colours; a site's neutral scaffolding gets a team flag. Under VisualRoot so
        // a restage removes it.
        if (stage <= BuildingStage.Construction3)
        {
            float corner = footprint * 0.4f;
            GameObject flag = Instantiate(Resources.Load<GameObject>($"Props/PF_PROP_Flag_{TeamColors.Variant(building.teamId)}"), visual.transform);
            flag.transform.position = building.transform.position + building.transform.rotation * new Vector3(corner, 0f, -corner);
            flag.transform.localScale = Vector3.one / visual.transform.lossyScale.x;
        }

        var bar = building.transform.Find("Overhead_HealthBar");
        if (bar != null && building.TryGetComponent(out BoxCollider body)) bar.localPosition = Vector3.up * (body.size.y + 0.6f);
    }

    private static readonly Color Charred = new Color(0.38f, 0.33f, 0.3f);
    private static MaterialPropertyBlock charBlock;

    // Property block, not a material swap: the shared atlas material stays the only building material.
    private static void Char(GameObject visual)
    {
        charBlock ??= new MaterialPropertyBlock();
        charBlock.SetColor("_Color", Charred);
        foreach (var r in visual.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(charBlock);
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

    // Types without a model yet (House, GatheringCamp) show a team-coloured block until art exists.
    private GameObject placeholderPrefab;

    private GameObject PlaceholderPrefab()
    {
        if (placeholderPrefab != null) return placeholderPrefab;
        placeholderPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        placeholderPrefab.name = "PF_BLD_Placeholder";
        placeholderPrefab.transform.SetParent(transform, false);
        Destroy(placeholderPrefab.GetComponent<Collider>());
        placeholderPrefab.SetActive(false);
        return placeholderPrefab;
    }

    public GameObject ResolveBuildingPrefab(BuildingType type, string teamId)
    {
        bool age2 = type == BuildingType.Academy && PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(teamId).currentAge >= 2;
        return Resources.Load<GameObject>($"Buildings/PF_BLD_{type}{(age2 ? "_Age2" : "")}_{TeamColors.Variant(teamId)}");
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
        GameObject visual = SpawnVisual(unit.transform, prefab, unit.unitType == UnitType.Scout ? unitScale * 0.85f : unitScale);
        if (visual == null) { Debug.LogWarning($"[WorldDecorator] No model for {unit.unitType}; body only."); return; }
        foreach (var animator in visual.GetComponentsInChildren<Animator>())
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms; // Keep state/attack timing; skip unseen bone transforms and IK.
        TeamColors.Apply(visual, unit.teamId);
        if (unit.unitType == UnitType.Scout) TeamColors.Tint(visual, new Color(0.8f, 0.9f, 1f));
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

    // ponytail: the Scout reuses the Cavalry model (smaller, pale tint) until it has its own asset.
    private static GameObject ResolveUnitPrefab(Unit unit) => Resources.Load<GameObject>($"Units/PF_UNIT_{(unit.unitType == UnitType.Scout ? UnitType.Cavalry : unit.unitType)}");

    // ─── RESOURCES ────────────────────────────────

    public void DecorateResourceNode(ResourceNode resNode)
    {
        if (resNode == null) return;
        
        // Dynamically snap resource node position flush to 3D terrain height (keep upright orientation, NO diagonal tilting!)
        Vector3 nodePos = resNode.transform.position;
        float parentGy = MapVisualBuilder.GetTerrainHeightAtWorld(nodePos);
        resNode.transform.position = new Vector3(nodePos.x, parentGy, nodePos.z);
        resNode.transform.rotation = Quaternion.identity;

        var view = resNode.GetComponent<ResourceNodeStageView>() ?? resNode.gameObject.AddComponent<ResourceNodeStageView>();
        GameObject prefab = Resources.Load<GameObject>($"Nodes/PF_NODE_{resNode.resourceType}_{view.CurrentStage}");

        view.MarkShown();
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
    // OPT-02: from the RTS camera a sub-metre prop's shadow is a few pixels, yet every caster is drawn once per cascade.
    private const float MinShadowSize = 1f;

    private static void DropSmallShadows(GameObject root)
    {
        if (root == null) return;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var size = Vector3.Scale(r.localBounds.size, r.transform.lossyScale); // valid for disabled renderers too
            if (Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) < MinShadowSize)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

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
