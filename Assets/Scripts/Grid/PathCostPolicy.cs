using System;
using UnityEngine;

/// <summary>
/// PathCostPolicy — Master Contract Section 139 / Gate A2.
/// Shared single source of truth for movement costs, Octile distance heuristic constants,
/// diagonal corner-cutting prevention, and terrain modifiers between gameplay Pathfinding and offline MapFairnessValidator.
/// </summary>
public static class PathCostPolicy
{
    // Canonical floating-point costs
    public const float OrthogonalCost = 1.0f;
    public const float DiagonalCost = 1.41421356f;

    // Canonical integer-scale representations for integer A* (scaled x1000 — precise enough that
    // the 1.41421356 diagonal cost never visibly drifts from its float value even over a path
    // crossing an entire 256x256 grid; a x10 scale rounded this to 1.4 and accumulated a measurable
    // error over many diagonal steps).
    public const int OrthogonalCostInt = 1000;
    public const int DiagonalCostInt = 1414;

    /// <summary>
    /// Computes the exact Octile heuristic distance between two 2D grid coordinates.
    /// In an 8-connected grid with orthogonal cost 1.0 and diagonal cost 1.4142,
    /// this heuristic is mathematically admissible, monotonic, and consistent.
    /// </summary>
    public static float OctileDistance(Vector2Int a, Vector2Int b)
    {
        int dx = Mathf.Abs(a.x - b.x);
        int dy = Mathf.Abs(a.y - b.y);
        int min = Mathf.Min(dx, dy);
        int max = Mathf.Max(dx, dy);
        return (max - min) * OrthogonalCost + min * DiagonalCost;
    }

    public static float OctileDistance(int x1, int y1, int x2, int y2)
    {
        int dx = Mathf.Abs(x1 - x2);
        int dy = Mathf.Abs(y1 - y2);
        int min = Mathf.Min(dx, dy);
        int max = Mathf.Max(dx, dy);
        return (max - min) * OrthogonalCost + min * DiagonalCost;
    }

    /// <summary>
    /// Scaled integer Octile distance for zero-allocation integer A* queues.
    /// </summary>
    public static int OctileDistanceInt(int x1, int y1, int x2, int y2)
    {
        int dx = Mathf.Abs(x1 - x2);
        int dy = Mathf.Abs(y1 - y2);
        if (dx > dy)
            return DiagonalCostInt * dy + OrthogonalCostInt * (dx - dy);
        return DiagonalCostInt * dx + OrthogonalCostInt * (dy - dx);
    }

    /// <summary>
    /// Terrain movement cost multiplier — single source of truth (AGENTS.md Bolum 90; fixes G5,
    /// which previously had GridManager and PathCostPolicy disagreeing on Farmland/Forest/Gold).
    /// Always &gt;= 1.0 so the octile heuristic stays admissible (a &lt; 1 multiplier, like the old
    /// Bridge 0.9, can make A* return a non-optimal path).
    /// </summary>
    public static float GetTerrainCostMultiplier(TerrainType terrain)
    {
        switch (terrain)
        {
            case TerrainType.Farmland:
                return 1.1f;  // Soft cultivated farmland soil
            case TerrainType.GoldMine:
                return 1.2f;  // Rocky mine terrain
            case TerrainType.Forest:
                return 1.25f; // Forest undergrowth
            case TerrainType.RoughTerrain:
                return 1.4f;
            case TerrainType.Water:
                return float.PositiveInfinity; // Unwalkable
            case TerrainType.Bridge:
            case TerrainType.Plain:
            default:
                return 1.0f;
        }
    }

    /// <summary>
    /// Strict corner-cutting check: ensures diagonal movement between (curX, curY) and (nextX, nextY)
    /// does not cut across unwalkable orthogonal obstacles/water.
    /// </summary>
    public static bool IsCornerCutting(int curX, int curY, int nextX, int nextY, Func<int, int, bool> isWalkableFunc)
    {
        int dx = nextX - curX;
        int dy = nextY - curY;
        if (dx != 0 && dy != 0)
        {
            if (!isWalkableFunc(curX + dx, curY) || !isWalkableFunc(curX, curY + dy))
            {
                return true;
            }
        }
        return false;
    }
}
