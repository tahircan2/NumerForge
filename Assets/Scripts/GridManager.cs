using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    private static GridManager instance;
    public static GridManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<GridManager>();
            }
            return instance;
        }
        private set => instance = value;
    }

    [Header("Grid Settings")]
    public int gridSizeX = 40;
    public int gridSizeY = 40;
    public float nodeRadius = 0.5f;
    public LayerMask unwalkableMask;

    private Node[,] grid;
    private float nodeDiameter;

    public MapRuntimeContext Context { get; private set; }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        // Guarantee battlefield centering at world origin (0, 0, 0)
        transform.position = Vector3.zero;
        transform.rotation = Quaternion.identity;
        nodeRadius = 0.5f;
        nodeDiameter = nodeRadius * 2f;

        // G1: the grid used to be built here AND in Start AND in InitializeWithMapContext — three
        // full physics scans of every cell on startup. It is now built exactly once, by whichever of
        // InitializeWithMapContext or the lazy NodeFromWorldPoint fallback runs first.
    }

    public void InitializeWithMapContext(MapRuntimeContext context)
    {
        if (context == null) return;
        Context = context;
        gridSizeX = context.Width;
        gridSizeY = context.Height;
        nodeRadius = context.CellSize * 0.5f;
        nodeDiameter = nodeRadius * 2f;
        CreateGrid();
    }

    /// <summary>
    /// Locally stamps a newly placed/completed building's footprint as unwalkable, using its real
    /// buildings.json footprint (not the prefab's visual transform.lossyScale — G4) and touching only
    /// the affected bounding box of tiles (G2), not the whole grid.
    /// </summary>
    public void StampBuildingObstacle(Building building)
    {
        if (grid == null || building == null) return;
        building.ObstacleStamped = true;
        FogOfWarManager.RegisterBuilding(building); // RefreshArea re-stamps only registered buildings; Start registers a frame late
        int footprint = GameData.GetBuilding(building.buildingType).footprintTiles;
        float halfExtent = footprint * nodeDiameter * 0.5f;
        MarkFootprintUnwalkable(building.transform.position, new Vector3(halfExtent, 0f, halfExtent), true);
        RecomputeRegions();
        FogOfWarManager.VisionChanged();
        Context?.IncrementNavigationRevision();
        Debug.Log($"[GridManager] 🏗️ Stamped obstacle footprint for {building.buildingType} ({building.teamId}) at {building.transform.position:F1}");
    }

    /// <summary>
    /// Clears a destroyed/removed building's footprint: its tile box is rebuilt from terrain plus every
    /// obstacle still standing there, so a neighbour's stamp is never lost.
    /// </summary>
    public void ClearBuildingObstacle(Building building)
    {
        if (grid == null || building == null || building.ObstacleCleared) return;
        building.ObstacleCleared = true;
        float halfExtent = GameData.GetBuilding(building.buildingType).footprintTiles * nodeDiameter * 0.5f;
        RefreshArea(new Bounds(building.transform.position, new Vector3(halfExtent, 0f, halfExtent) * 2f));
        Debug.Log($"[GridManager] 🧹 Cleared obstacle footprint for {building.buildingType} at {building.transform.position:F1}");
    }

    /// <summary>
    /// Rebuilds walkability of every tile an obstacle inside <paramref name="area"/> could touch: terrain
    /// first, then each live building (buildings.json footprint) and resource/obelisk (current collider
    /// bounds). Any obstacle change (removal, resize, move) goes through here, so the grid never keeps a
    /// stale stamp.
    /// </summary>
    public void RefreshArea(Bounds area)
    {
        if (grid == null) return;
        GetBoundingTileRange(area.center, area.extents.x + ObstacleClearance, area.extents.z + ObstacleClearance,
            out int minX, out int maxX, out int minY, out int maxY);
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                grid[x, y].isWalkable = grid[x, y].terrainType != TerrainType.Water;
                grid[x, y].blocksSight = false;
            }
        SightRevision++;

        // Any obstacle whose clearance ring reaches the rebuilt box is stamped again.
        Vector3 boxMin = grid[minX, minY].worldPosition, boxMax = grid[maxX, maxY].worldPosition;
        var box = new Bounds((boxMin + boxMax) * 0.5f, boxMax - boxMin);
        box.Expand(new Vector3(2f * ObstacleClearance + nodeDiameter, 1000f, 2f * ObstacleClearance + nodeDiameter));
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.ObstacleCleared) continue;
            float half = GameData.GetBuilding(b.buildingType).footprintTiles * nodeDiameter * 0.5f;
            var fb = new Bounds(b.transform.position, new Vector3(half * 2f, 1000f, half * 2f));
            if (box.Intersects(fb)) MarkFootprintUnwalkable(fb.center, new Vector3(half, 0f, half), true);
        }
        foreach (var kv in _stampedObstacles)
        {
            Bounds ob = kv.Value;
            if (box.Intersects(new Bounds(ob.center, new Vector3(ob.size.x, 1000f, ob.size.z))))
                MarkFootprintUnwalkable(ob.center, ob.extents, BlocksSight(kv.Key));
        }

        RecomputeRegions();
        Context?.IncrementNavigationRevision();
        FogOfWarManager.VisionChanged();
    }

    /// <summary>Closest a unit centre gets to an obstacle surface: the obstacle push distance and the path
    /// strip half-width (Pathfinding.PathClearance) are the same, so a unit on its path is never shoved.
    /// Only tiles the obstacle itself overlaps are blocked; this clearance lives in the path, not the grid,
    /// so units walk tight along building walls instead of a tile and a half away.</summary>
    public const float ObstacleClearance = 0.45f;

    /// <summary>Free tiles kept between two building footprints (placement), so models never merge and a
    /// unit can always walk between them.</summary>
    public const int BuildingGapTiles = 1;

    /// <summary>
    /// The area the grid blocks for an obstacle: buildings.json footprint for a building, live collider
    /// bounds for a resource/obelisk. Approach and arrival checks use this same shape, so a unit can
    /// always reach the ring of walkable tiles around it, whatever the obstacle's size.
    /// </summary>
    public static Bounds ObstacleFootprint(Component c)
    {
        if (c is Building b) return Building.FootprintBounds(b.buildingType, b.transform.position);
        var col = c.GetComponent<Collider>();
        return col != null && col.enabled ? col.bounds : new Bounds(c.transform.position, c.transform.lossyScale);
    }

    /// <summary>True on any walkable tile 8-adjacent to the obstacle's blocked tiles: each such tile centre is
    /// within clearance + one cell of the footprint on both axes (plus slack for separation nudges).</summary>
    public bool IsWithinObstacleReach(Component c, Vector3 pos)
    {
        Bounds f = ObstacleFootprint(c);
        float dx = Mathf.Max(0f, Mathf.Abs(pos.x - f.center.x) - f.extents.x);
        float dz = Mathf.Max(0f, Mathf.Abs(pos.z - f.center.z) - f.extents.z);
        return Mathf.Max(dx, dz) <= ObstacleClearance + nodeDiameter * 1.25f;
    }

    // Resource/obelisk bounds as last stamped. Update() compares them with the live collider, so a node that
    // depletes, is destroyed, moves or changes size re-stamps its old and new area.
    private readonly Dictionary<Component, Bounds> _stampedObstacles = new Dictionary<Component, Bounds>();
    private readonly List<Component> _obstacleScratch = new List<Component>(64);
    private float _nextObstacleScan;
    private const float ObstacleScanInterval = 0.5f;

    private static bool TryGetObstacleBounds(Component c, out Bounds bounds)
    {
        bounds = default;
        if (c == null || !c.gameObject.activeInHierarchy) return false;
        if (c is ResourceNode r && r.IsDepleted) return false;
        bounds = ObstacleFootprint(c);
        return true;
    }

    private void Update()
    {
        if (grid == null || Time.time < _nextObstacleScan) return;
        _nextObstacleScan = Time.time + ObstacleScanInterval;

        _obstacleScratch.Clear();
        _obstacleScratch.AddRange(_stampedObstacles.Keys);
        foreach (var r in FogOfWarManager.RegisteredResources) if (r != null && !_stampedObstacles.ContainsKey(r)) _obstacleScratch.Add(r);
        foreach (var o in FogOfWarManager.RegisteredObelisks) if (o != null && !_stampedObstacles.ContainsKey(o)) _obstacleScratch.Add(o);

        bool dirty = false;
        Bounds dirtyArea = default;
        foreach (var c in _obstacleScratch)
        {
            bool had = _stampedObstacles.TryGetValue(c, out Bounds old);
            bool live = TryGetObstacleBounds(c, out Bounds now);
            if (had == live && (!had || SameFootprint(old, now))) continue;

            if (had) Grow(ref dirtyArea, ref dirty, old);
            if (live) { Grow(ref dirtyArea, ref dirty, now); _stampedObstacles[c] = now; }
            else _stampedObstacles.Remove(c);
        }
        if (dirty) RefreshArea(dirtyArea);
    }

    private static bool SameFootprint(Bounds a, Bounds b) =>
        Mathf.Abs(a.center.x - b.center.x) < 0.05f && Mathf.Abs(a.center.z - b.center.z) < 0.05f &&
        Mathf.Abs(a.extents.x - b.extents.x) < 0.05f && Mathf.Abs(a.extents.z - b.extents.z) < 0.05f;

    private static void Grow(ref Bounds area, ref bool any, Bounds b)
    {
        if (any) area.Encapsulate(b); else area = b;
        any = true;
    }

    private void CreateGrid()
    {
        // Edit-mode self-checks build the grid lazily without Awake; a zero diameter mapped every point to one node.
        if (nodeDiameter <= 0f) nodeDiameter = nodeRadius * 2f;
        grid = new Node[gridSizeX, gridSizeY];

        // 1. Initialize all nodes with their world positions using CoordinateUtility (Section 28)
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 worldPoint = CoordinateUtility.GridToWorld(x, y, gridSizeX, gridSizeY, nodeDiameter);
                grid[x, y] = new Node(true, worldPoint, x, y);
            }
        }

        // Apply dynamic topology (Water & Bridges) if context exists
        if (Context != null && Context.Topology != null)
        {
            var top = Context.Topology;
            foreach (var wTile in top.river.waterTiles)
            {
                if (CoordinateUtility.IsInBounds(wTile, gridSizeX, gridSizeY))
                {
                    grid[wTile.x, wTile.y].isWalkable = false;
                    grid[wTile.x, wTile.y].terrainType = TerrainType.Water;
                }
            }

            foreach (var b in top.bridges)
            {
                foreach (var bTile in b.bridgeTiles)
                {
                    if (CoordinateUtility.IsInBounds(bTile, gridSizeX, gridSizeY))
                    {
                        grid[bTile.x, bTile.y].isWalkable = true;
                        grid[bTile.x, bTile.y].terrainType = TerrainType.Bridge;
                    }
                }
            }
        }

        // 2. Classify terrain around resource clusters (Section 19: Farmland, Forest, GoldMine).
        // Movement cost comes ONLY from PathCostPolicy.GetTerrainCostMultiplier(terrainType) — G5.
        ResourceNode[] resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            if (r == null) continue;
            TerrainType tType = r.resourceType switch
            {
                ResourceType.Food => TerrainType.Farmland,
                ResourceType.Wood => TerrainType.Forest,
                ResourceType.Gold => TerrainType.GoldMine,
                _ => TerrainType.Plain
            };
            SetTerrainTypeInRadius(r.transform.position, 3.5f, tType);
        }

        // 3. Mark Buildings as unwalkable using their real buildings.json footprint (G4), bounded to
        // each building's own tile box (G2) rather than scanning the whole grid per obstacle.
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed) continue;
            float halfExtent = GameData.GetBuilding(b.buildingType).footprintTiles * nodeDiameter * 0.5f;
            MarkFootprintUnwalkable(b.transform.position, new Vector3(halfExtent, 0f, halfExtent), true);
        }

        // 4. Resource nodes and obelisks: live collider bounds, tracked for later changes.
        _stampedObstacles.Clear();
        foreach (var r in resources) StampTrackedObstacle(r);
        foreach (var o in FindObjectsByType<ArithmeticObelisk>()) StampTrackedObstacle(o);

        // G3: no name-string physics re-scan here anymore — decorations never carry colliders
        // (verified), so Buildings/Resources/Obelisks marked above are the complete obstacle set.

        RecomputeRegions();
    }

    private void StampTrackedObstacle(Component c)
    {
        if (!TryGetObstacleBounds(c, out Bounds b)) return;
        _stampedObstacles[c] = b;
        MarkFootprintUnwalkable(b.center, b.extents, BlocksSight(c));
    }

    private static bool BlocksSight(Component c) => c is ResourceNode r && r.resourceType == ResourceType.Wood;

    /// <summary>
    /// Connected-component flood fill (Node.region). Lets Pathfinding immediately detect an
    /// unreachable target instead of exhausting a search budget to discover it (P3/P4). Runs only
    /// when the grid actually changes (map build, building stamp/clear) — never per query.
    /// </summary>
    private readonly Stack<Node> _regionStack = new Stack<Node>(256);

    private void RecomputeRegions()
    {
        if (grid == null) return;

        for (int x = 0; x < gridSizeX; x++)
            for (int y = 0; y < gridSizeY; y++)
                grid[x, y].region = -1;

        var stack = _regionStack;
        stack.Clear();
        int regionId = 0;
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Node start = grid[x, y];
                if (!start.isWalkable || start.region != -1) continue;

                start.region = regionId;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    Node n = stack.Pop();
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int cx = n.gridX + dx, cy = n.gridY + dy;
                            if (cx < 0 || cx >= gridSizeX || cy < 0 || cy >= gridSizeY) continue;

                            Node neigh = grid[cx, cy];
                            if (!neigh.isWalkable || neigh.region != -1) continue;

                            // Diagonal connections respect the same no-corner-cutting rule as A*
                            // itself, so "same region" always implies "A* can actually reach it".
                            if (dx != 0 && dy != 0 &&
                                (!grid[n.gridX + dx, n.gridY].isWalkable || !grid[n.gridX, n.gridY + dy].isWalkable))
                            {
                                continue;
                            }

                            neigh.region = regionId;
                            stack.Push(neigh);
                        }
                    }
                }
                regionId++;
            }
        }
    }

    // A tile is blocked when the obstacle covers more than a sliver of it. Tile-aligned building footprints
    // block exactly their own tiles; a resource blocks the tiles its collider bounds actually overlap.
    private const float OverlapSlack = 0.05f;

    /// <summary>Bumped whenever Node.blocksSight may have changed; fog caches its blocker table against it.</summary>
    public int SightRevision { get; private set; }

    private void MarkFootprintUnwalkable(Vector3 center, Vector3 halfExtents, bool blocksSight = false)
    {
        if (blocksSight) SightRevision++;
        GetBoundingTileRange(center, halfExtents.x, halfExtents.z, out int minX, out int maxX, out int minY, out int maxY);
        float reach = nodeRadius - OverlapSlack;
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                Vector3 p = grid[x, y].worldPosition;
                if (Mathf.Abs(p.x - center.x) - halfExtents.x < reach && Mathf.Abs(p.z - center.z) - halfExtents.z < reach)
                {
                    grid[x, y].isWalkable = false;
                    grid[x, y].blocksSight |= blocksSight;
                }
            }
        }
    }

    /// <summary>G2: bounds any obstacle-marking loop to just the tiles it can possibly affect,
    /// instead of scanning the entire W×H grid per obstacle.</summary>
    private void GetBoundingTileRange(Vector3 center, float halfX, float halfZ, out int minX, out int maxX, out int minY, out int maxY)
    {
        Vector2Int c = CoordinateUtility.WorldToGrid(center, gridSizeX, gridSizeY, nodeDiameter);
        int tileHalfX = Mathf.CeilToInt(halfX / nodeDiameter) + 1;
        int tileHalfY = Mathf.CeilToInt(halfZ / nodeDiameter) + 1;
        minX = Mathf.Clamp(c.x - tileHalfX, 0, gridSizeX - 1);
        maxX = Mathf.Clamp(c.x + tileHalfX, 0, gridSizeX - 1);
        minY = Mathf.Clamp(c.y - tileHalfY, 0, gridSizeY - 1);
        maxY = Mathf.Clamp(c.y + tileHalfY, 0, gridSizeY - 1);
    }

    public Node NodeFromWorldPoint(Vector3 worldPosition)
    {
        if (grid == null) CreateGrid();
        if (grid == null) return null;

        Vector2Int gridCoord = CoordinateUtility.WorldToGrid(worldPosition, gridSizeX, gridSizeY, nodeDiameter);
        if (CoordinateUtility.IsInBounds(gridCoord, gridSizeX, gridSizeY))
        {
            return grid[gridCoord.x, gridCoord.y];
        }

        Vector2Int clamped = CoordinateUtility.ClampToBounds(gridCoord, gridSizeX, gridSizeY);
        return grid[clamped.x, clamped.y];
    }

    public Node GetNode(int x, int y)
    {
        if (grid != null && x >= 0 && x < gridSizeX && y >= 0 && y < gridSizeY)
            return grid[x, y];
        return null;
    }

    public Node[,] Grid => grid;

    public List<Node> GetAllNeighborsRaw(Node node)
    {
        List<Node> neighbors = new List<Node>();

        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0) continue;

                int checkX = node.gridX + x;
                int checkY = node.gridY + y;

                if (checkX >= 0 && checkX < gridSizeX && checkY >= 0 && checkY < gridSizeY)
                {
                    neighbors.Add(grid[checkX, checkY]);
                }
            }
        }

        return neighbors;
    }

    public List<Node> GetNeighbors(Node node)
    {
        List<Node> neighbors = new List<Node>();

        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0) continue;

                int checkX = node.gridX + x;
                int checkY = node.gridY + y;

                if (checkX >= 0 && checkX < gridSizeX && checkY >= 0 && checkY < gridSizeY)
                {
                    // If diagonal movement, ensure BOTH adjacent orthogonal tiles are walkable (no corner-cutting)
                    if (x != 0 && y != 0)
                    {
                        if (!grid[node.gridX + x, node.gridY].isWalkable || !grid[node.gridX, node.gridY + y].isWalkable)
                        {
                            continue;
                        }
                    }

                    neighbors.Add(grid[checkX, checkY]);
                }
            }
        }

        return neighbors;
    }

    public List<Node> GetNeighbours(Node node) => GetNeighbors(node);

    /// <summary>True if (x, y) is inside the grid and walkable. Cached-delegate-friendly signature
    /// (no allocation) for AStarCore/Pathfinding's hot path.</summary>
    public bool IsWalkable(int x, int y)
    {
        if (grid == null || x < 0 || x >= gridSizeX || y < 0 || y >= gridSizeY) return false;
        return grid[x, y].isWalkable;
    }

    /// <summary>Terrain movement cost multiplier at (x, y) — delegates to the single source of
    /// truth, PathCostPolicy, so nothing caches a stale per-node copy (G5).</summary>
    public float GetCostMultiplier(int x, int y)
    {
        if (grid == null || x < 0 || x >= gridSizeX || y < 0 || y >= gridSizeY) return 1f;
        return PathCostPolicy.GetTerrainCostMultiplier(grid[x, y].terrainType);
    }

    public void SetTerrainTypeInRadius(Vector3 center, float radius, TerrainType type)
    {
        int radTiles = Mathf.CeilToInt(radius / nodeDiameter);
        Node centerNode = NodeFromWorldPoint(center);
        if (centerNode == null) return;

        for (int x = -radTiles; x <= radTiles; x++)
        {
            for (int y = -radTiles; y <= radTiles; y++)
            {
                int nx = centerNode.gridX + x;
                int ny = centerNode.gridY + y;
                if (nx >= 0 && nx < gridSizeX && ny >= 0 && ny < gridSizeY)
                {
                    // XZ only: node positions sit at y=0 while resources sit on the terrain surface.
                    Vector3 np = grid[nx, ny].worldPosition;
                    float dist = new Vector2(np.x - center.x, np.z - center.z).magnitude;
                    // Water/Bridge must survive: ClearBuildingObstacle keeps water unwalkable by its terrain type.
                    TerrainType current = grid[nx, ny].terrainType;
                    if (dist <= radius && current != TerrainType.Water && current != TerrainType.Bridge)
                    {
                        grid[nx, ny].terrainType = type;
                    }
                }
            }
        }
    }

    [Header("Debug")]
    public bool showDebugGizmos = false;

    private void OnDrawGizmos()
    {
        if (!showDebugGizmos) return;

        Gizmos.DrawWireCube(transform.position, new Vector3(gridSizeX * nodeRadius * 2, 1, gridSizeY * nodeRadius * 2));

        if (grid != null)
        {
            foreach (Node n in grid)
            {
                Gizmos.color = n.isWalkable ? Color.green : Color.red;
                Gizmos.DrawCube(n.worldPosition, Vector3.one * (nodeDiameter - 0.1f));
            }
        }
    }
}
