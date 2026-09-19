using UnityEngine;

public class Node
{
    public int gridX;
    public int gridY;
    public Vector3 worldPosition;
    public bool isWalkable;
    public GameObject occupant;

    // Terrain classification (Section 19)
    public TerrainType terrainType = TerrainType.Plain;
    public float movementCostMultiplier = 1.0f;

    // A* Pathfinding variables
    public int gCost;
    public int hCost;
    public Node parent;

    public int FCost => gCost + hCost;

    public Node(bool walkable, Vector3 worldPos, int x, int y, TerrainType terrain = TerrainType.Plain, float costMult = 1.0f)
    {
        isWalkable = walkable;
        worldPosition = worldPos;
        gridX = x;
        gridY = y;
        terrainType = terrain;
        movementCostMultiplier = costMult;
    }
}
