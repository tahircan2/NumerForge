using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    public static GridManager Instance { get; private set; }

    [Header("Grid Settings")]
    public int gridSizeX = 40;
    public int gridSizeY = 40;
    public float nodeRadius = 0.5f;
    public LayerMask unwalkableMask;

    private Node[,] grid;
    private float nodeDiameter;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Guarantee battlefield centering at world origin (0, 0, 0)
        transform.position = Vector3.zero;
        transform.rotation = Quaternion.identity;
        gridSizeX = 40;
        gridSizeY = 40;
        nodeRadius = 0.5f;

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
    }

    private void CreateGrid()
    {
        grid = new Node[gridSizeX, gridSizeY];
        Vector3 worldBottomLeft = transform.position - Vector3.right * (gridSizeX * nodeRadius) - Vector3.forward * (gridSizeY * nodeRadius);

        // 1. Initialize all nodes with their world positions
        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 worldPoint = worldBottomLeft + Vector3.right * (x * nodeDiameter + nodeRadius) + Vector3.forward * (y * nodeDiameter + nodeRadius);
                grid[x, y] = new Node(true, worldPoint, x, y);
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
            if (b == null) continue;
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
                    if (cName.Contains("Ground") || cName.Contains("Fog") || cName.Contains("Selection") || cName.Contains("CarryBasket") || c.GetComponent<Unit>() != null) continue;

                    bool isObs = (c.GetComponentInParent<Building>() != null) ||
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
        Vector3 localPos = worldPosition - transform.position;
        float percentX = (localPos.x + gridSizeX * nodeRadius) / (gridSizeX * nodeDiameter);
        float percentY = (localPos.z + gridSizeY * nodeRadius) / (gridSizeY * nodeDiameter);

        percentX = Mathf.Clamp01(percentX);
        percentY = Mathf.Clamp01(percentY);

        int x = Mathf.FloorToInt(Mathf.Min(gridSizeX * percentX, gridSizeX - 1));
        int y = Mathf.FloorToInt(Mathf.Min(gridSizeY * percentY, gridSizeY - 1));

        return grid[x, y];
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

    private void OnDrawGizmos()
    {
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
