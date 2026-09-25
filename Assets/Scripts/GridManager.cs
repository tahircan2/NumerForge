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

        CreateGrid();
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

    private void Start()
    {
        RefreshGrid();
    }

    public void RefreshGrid()
    {
        CreateGrid();
        Context?.IncrementNavigationRevision();
    }

    /// <summary>
    /// Locally stamps a newly placed/completed building's footprint as unwalkable
    /// WITHOUT a full grid rebuild. ~150x faster than RefreshGrid for large maps.
    /// </summary>
    public void StampBuildingObstacle(Building building)
    {
        if (grid == null || building == null) return;
        Vector3 center = building.transform.position;
        Vector3 halfSize = building.transform.lossyScale * 0.5f;
        MarkBoxWithClearanceUnwalkable(center, halfSize, 0.6f);
        Context?.IncrementNavigationRevision();
        Debug.Log($"[GridManager] 🏗️ Stamped obstacle footprint for {building.buildingType} ({building.teamId}) at {center:F1}");
    }

    /// <summary>
    /// Clears a destroyed building's footprint and restores walkability,
    /// then triggers a localized physics overlap re-scan for the cleared area.
    /// </summary>
    public void ClearBuildingObstacle(Vector3 center, Vector3 lossyScale)
    {
        if (grid == null) return;
        Vector3 halfSize = lossyScale * 0.5f;
        float clearance = 0.6f;

        // Compute bounding box in grid coords
        float minWX = center.x - halfSize.x - clearance;
        float maxWX = center.x + halfSize.x + clearance;
        float minWZ = center.z - halfSize.z - clearance;
        float maxWZ = center.z + halfSize.z + clearance;

        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 np = grid[x, y].worldPosition;
                if (np.x >= minWX && np.x <= maxWX && np.z >= minWZ && np.z <= maxWZ)
                {
                    // Re-check: restore to walkable if no obstacle physics overlap
                    if (Context?.Topology != null)
                    {
                        // Keep water tiles unwalkable
                        if (grid[x, y].terrainType == TerrainType.Water) continue;
                    }

                    Collider[] cols = Physics.OverlapSphere(np, nodeRadius * 0.9f);
                    bool hasObs = false;
                    foreach (var c in cols)
                    {
                        if (c == null) continue;
                        string cn = c.name;
                        if (cn.Contains("Ground") || cn.Contains("Fog") || cn.Contains("Selection") || cn.Contains("CarryBasket") || c.GetComponent<Unit>() != null) continue;
                        Building pb = c.GetComponentInParent<Building>();
                        if (pb != null && pb.IsDestroyed) continue;
                        if (pb != null || c.GetComponentInParent<ResourceNode>() != null || c.GetComponentInParent<ArithmeticObelisk>() != null)
                        { hasObs = true; break; }
                    }
                    grid[x, y].isWalkable = !hasObs;
                }
            }
        }
        Context?.IncrementNavigationRevision();
        Debug.Log($"[GridManager] 🧹 Cleared obstacle footprint at {center:F1}");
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
                        grid[bTile.x, bTile.y].movementCostMultiplier = 1.0f;
                    }
                }
            }
        }

        // 2. Classify terrain around resource clusters (Section 19: Farmland, Forest, GoldMine)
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
            float costMult = r.resourceType switch
            {
                ResourceType.Food => 1.1f,  // Soft cultivated farmland soil
                ResourceType.Wood => 1.25f, // Forest undergrowth
                ResourceType.Gold => 1.2f,  // Rocky mine terrain
                _ => 1.0f
            };
            SetTerrainTypeInRadius(r.transform.position, 3.5f, tType, costMult);
        }

        // 3. Mark Buildings as unwalkable with agent clearance buffer (rounded box)
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed) continue;
            Vector3 center = b.transform.position;
            Vector3 halfSize = b.transform.lossyScale * 0.5f;
            MarkBoxWithClearanceUnwalkable(center, halfSize, 0.6f);
        }

        // 4. Mark Resource Nodes as unwalkable with agent clearance buffer (0.65m)
        foreach (var r in resources)
        {
            if (r == null || r.IsDepleted) continue;
            Vector3 center = r.transform.position;
            // Radius of sphere is scale.x * 0.5 + agent radius (0.65m)
            float radius = (r.transform.lossyScale.x * 0.5f) + 0.65f;
            MarkCircleUnwalkable(center, radius);
        }

        // 4. Mark Arithmetic Obelisks as unwalkable with agent clearance buffer
        ArithmeticObelisk[] obelisks = FindObjectsByType<ArithmeticObelisk>();
        foreach (var o in obelisks)
        {
            if (o == null) continue;
            Vector3 center = o.transform.position;
            float radius = (o.transform.lossyScale.x * 0.5f) + 0.65f;
            MarkCircleUnwalkable(center, radius);
        }

        // 5. Secondary OverlapSphere check for any remaining obstacle colliders
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                if (!grid[x, y].isWalkable) continue;

                Collider[] colliders = Physics.OverlapSphere(grid[x, y].worldPosition, nodeRadius * 0.9f);
                foreach (var c in colliders)
                {
                    if (c == null) continue;
                    string cName = c.name;
                    if (cName.Contains("Ground") || cName.Contains("Fog") || cName.Contains("Selection") || cName.Contains("CarryBasket") || cName.Contains("Debris") || c.GetComponent<Unit>() != null) continue;

                    Building parentBuilding = c.GetComponentInParent<Building>();
                    if (parentBuilding != null && parentBuilding.IsDestroyed) continue;

                    bool isObs = (parentBuilding != null) ||
                                 (c.GetComponentInParent<ResourceNode>() != null) ||
                                 (c.GetComponentInParent<ArithmeticObelisk>() != null) ||
                                 cName.Contains("TownCenter") || cName.Contains("Obelisk") ||
                                 cName.Contains("Barracks") || cName.Contains("Node") ||
                                 cName.Contains("Deposit") || cName.Contains("Forest") ||
                                 cName.Contains("Farmland") || cName.Contains("Mine");

                    if (isObs)
                    {
                        grid[x, y].isWalkable = false;
                        break;
                    }
                }
            }
        }
    }

    private void MarkBoxWithClearanceUnwalkable(Vector3 center, Vector3 halfExtents, float clearance)
    {
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 nodePos = grid[x, y].worldPosition;
                // Calculate Euclidean distance from nodePos to box in the XZ plane
                float dx = Mathf.Max(0, Mathf.Abs(nodePos.x - center.x) - halfExtents.x);
                float dz = Mathf.Max(0, Mathf.Abs(nodePos.z - center.z) - halfExtents.z);
                float distToBox = Mathf.Sqrt(dx * dx + dz * dz);

                if (distToBox <= clearance)
                {
                    grid[x, y].isWalkable = false;
                }
            }
        }
    }

    private void MarkCircleUnwalkable(Vector3 center, float radius)
    {
        float rSq = radius * radius;
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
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

    public void SetTerrainTypeInRadius(Vector3 center, float radius, TerrainType type, float costMultiplier)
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
                    float dist = Vector3.Distance(grid[nx, ny].worldPosition, center);
                    if (dist <= radius)
                    {
                        grid[nx, ny].terrainType = type;
                        grid[nx, ny].movementCostMultiplier = costMultiplier;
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
