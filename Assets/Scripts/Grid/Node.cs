using UnityEngine;

public class Node
{
    public int gridX;
    public int gridY;
    public Vector3 worldPosition;
    public bool isWalkable;
    // Live building footprint or forest (Wood node) tile: units cannot see past it (rules.md fog LOS).
    public bool blocksSight;

    // Terrain classification (Section 19). Movement cost is derived from this via
    // PathCostPolicy.GetTerrainCostMultiplier — never cached here, so there is exactly
    // one place that defines "how much does this terrain slow you down" (AGENTS.md Bolum 90).
    public TerrainType terrainType = TerrainType.Plain;

    // Connected-component id, recomputed by GridManager whenever the grid changes.
    // Two nodes with the same non-negative region can always reach each other; this lets
    // Pathfinding short-circuit an unreachable-target search instead of exhausting it (P3/P4).
    public int region = -1;

    public Node(bool walkable, Vector3 worldPos, int x, int y, TerrainType terrain = TerrainType.Plain)
    {
        isWalkable = walkable;
        worldPosition = worldPos;
        gridX = x;
        gridY = y;
        terrainType = terrain;
    }
}
