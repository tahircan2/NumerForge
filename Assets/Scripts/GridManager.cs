using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    public static GridManager Instance { get; private set; }

    [Header("Grid Settings")]
    public int gridSizeX = 28;
    public int gridSizeY = 28;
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

        nodeDiameter = nodeRadius * 2f;
        CreateGrid();
    }

    private void CreateGrid()
    {
        grid = new Node[gridSizeX, gridSizeY];
        Vector3 worldBottomLeft = transform.position - Vector3.right * (gridSizeX * nodeRadius) - Vector3.forward * (gridSizeY * nodeRadius);

        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 worldPoint = worldBottomLeft + Vector3.right * (x * nodeDiameter + nodeRadius) + Vector3.forward * (y * nodeDiameter + nodeRadius);

                // Detect building, resource, or obelisk colliders
                Collider[] colliders = Physics.OverlapSphere(worldPoint, nodeRadius * 0.7f);
                bool walkable = true;
                foreach (var c in colliders)
                {
                    if (c == null) continue;
                    string cName = c.name;
                    if (cName.Contains("Ground") || cName.Contains("Fog") || cName.Contains("Selection") || c.GetComponent<Unit>() != null) continue;

                    if (c.GetComponent<Building>() != null || c.GetComponent<ResourceNode>() != null || c.GetComponent<ArithmeticObelisk>() != null || cName.Contains("TownCenter") || cName.Contains("Obelisk") || cName.Contains("Node"))
                    {
                        walkable = false;
                        break;
                    }
                }

                grid[x, y] = new Node(walkable, worldPoint, x, y);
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
                    neighbors.Add(grid[checkX, checkY]);
                }
            }
        }

        return neighbors;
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
