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
        int footprint = GameData.GetBuilding(building.buildingType).footprintTiles;
        float halfExtent = footprint * nodeDiameter * 0.5f;
        MarkBoxWithClearanceUnwalkable(building.transform.position, new Vector3(halfExtent, 0f, halfExtent), 0.6f);
        RecomputeRegions();
        Context?.IncrementNavigationRevision();
        Debug.Log($"[GridManager] 🏗️ Stamped obstacle footprint for {building.buildingType} ({building.teamId}) at {building.transform.position:F1}");
    }

    /// <summary>
    /// Clears a destroyed/removed building's footprint and restores walkability for any tile in its
    /// bounding box that no other obstacle (building/resource/obelisk) still legitimately occupies.
    /// </summary>
    public void ClearBuildingObstacle(Building building)
    {
        if (grid == null || building == null || building.ObstacleCleared) return;
        building.ObstacleCleared = true;
        int footprint = GameData.GetBuilding(building.buildingType).footprintTiles;
        float halfExtent = footprint * nodeDiameter * 0.5f;
        float clearance = 0.6f;
        Vector3 center = building.transform.position;

        GetBoundingTileRange(center, halfExtent + clearance, halfExtent + clearance, out int minX, out int maxX, out int minY, out int maxY);
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                if (grid[x, y].terrainType == TerrainType.Water) continue; // river stays unwalkable
                grid[x, y].isWalkable = !IsPositionObstructed(grid[x, y].worldPosition);
            }
        }

        // A completing construction site is destroyed after its replacement building has already
        // stamped the same tiles, and the physics check above can miss that just-spawned collider.
        // Re-stamp overlapping live buildings from data so clearing never un-stamps a real building.
        foreach (var other in FogOfWarManager.RegisteredBuildings)
        {
            if (other == null || other == building || other.IsDestroyed) continue;
            float otherHalf = GameData.GetBuilding(other.buildingType).footprintTiles * nodeDiameter * 0.5f;
            Vector3 d = other.transform.position - center;
            float reach = halfExtent + otherHalf + 2f * clearance;
            if (Mathf.Abs(d.x) < reach && Mathf.Abs(d.z) < reach)
                MarkBoxWithClearanceUnwalkable(other.transform.position, new Vector3(otherHalf, 0f, otherHalf), clearance);
        }

        // The physics check only sees colliders, not the agent-clearance ring CreateGrid gives resources
        // and obelisks, so re-mark those rings from the same radius CreateGrid uses.
        float boxReach = halfExtent + clearance + 3f;
        foreach (var r in FogOfWarManager.RegisteredResources)
        {
            if (r == null || r.IsDepleted) continue;
            Vector3 d = r.transform.position - center;
            if (Mathf.Abs(d.x) < boxReach && Mathf.Abs(d.z) < boxReach)
                MarkCircleUnwalkable(r.transform.position, r.transform.lossyScale.x * 0.5f + 0.65f);
        }
        foreach (var o in FogOfWarManager.RegisteredObelisks)
        {
            if (o == null) continue;
            Vector3 d = o.transform.position - center;
            if (Mathf.Abs(d.x) < boxReach && Mathf.Abs(d.z) < boxReach)
                MarkCircleUnwalkable(o.transform.position, o.transform.lossyScale.x * 0.5f + 0.65f);
        }

        RecomputeRegions();
        Context?.IncrementNavigationRevision();
        Debug.Log($"[GridManager] 🧹 Cleared obstacle footprint for {building.buildingType} at {center:F1}");
    }

    private bool IsPositionObstructed(Vector3 worldPos)
    {
        Collider[] cols = Physics.OverlapSphere(worldPos, nodeRadius * 0.9f);
        foreach (var c in cols)
        {
            if (c == null) continue;
            Building pb = c.GetComponentInParent<Building>();
            if (pb != null && !pb.IsDestroyed) return true;
            ResourceNode rn = c.GetComponentInParent<ResourceNode>();
            if (rn != null && !rn.IsDepleted) return true;
            if (c.GetComponentInParent<ArithmeticObelisk>() != null) return true;
        }
        return false;
    }

    private void CreateGrid()
    {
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
            MarkBoxWithClearanceUnwalkable(b.transform.position, new Vector3(halfExtent, 0f, halfExtent), 0.6f);
        }

        // 4. Mark Resource Nodes as unwalkable with agent clearance buffer (0.65m)
        foreach (var r in resources)
        {
            if (r == null || r.IsDepleted) continue;
            float radius = (r.transform.lossyScale.x * 0.5f) + 0.65f;
            MarkCircleUnwalkable(r.transform.position, radius);
        }

        // 5. Mark Arithmetic Obelisks as unwalkable with agent clearance buffer
        ArithmeticObelisk[] obelisks = FindObjectsByType<ArithmeticObelisk>();
        foreach (var o in obelisks)
        {
            if (o == null) continue;
            float radius = (o.transform.lossyScale.x * 0.5f) + 0.65f;
            MarkCircleUnwalkable(o.transform.position, radius);
        }

        // G3: no name-string physics re-scan here anymore — decorations never carry colliders
        // (verified), so Buildings/Resources/Obelisks marked above are the complete obstacle set.

        RecomputeRegions();
    }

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

    private void MarkBoxWithClearanceUnwalkable(Vector3 center, Vector3 halfExtents, float clearance)
    {
        GetBoundingTileRange(center, halfExtents.x + clearance, halfExtents.z + clearance, out int minX, out int maxX, out int minY, out int maxY);
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                Vector3 nodePos = grid[x, y].worldPosition;
                float dx = Mathf.Max(0, Mathf.Abs(nodePos.x - center.x) - halfExtents.x);
                float dz = Mathf.Max(0, Mathf.Abs(nodePos.z - center.z) - halfExtents.z);
                // Square, not Euclidean: the diagonal corner tile (0.71 away) must be blocked too, or two
                // validated buildings can touch corner to corner and their models visibly merge.
                if (Mathf.Max(dx, dz) <= clearance)
                {
                    grid[x, y].isWalkable = false;
                }
            }
        }
    }

    private void MarkCircleUnwalkable(Vector3 center, float radius)
    {
        GetBoundingTileRange(center, radius, radius, out int minX, out int maxX, out int minY, out int maxY);
        float rSq = radius * radius;
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                Vector3 nodePos = grid[x, y].worldPosition;
                float dx = nodePos.x - center.x;
                float dz = nodePos.z - center.z;
                if ((dx * dx + dz * dz) <= rSq)
                {
                    grid[x, y].isWalkable = false;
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
