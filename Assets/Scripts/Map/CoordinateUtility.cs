using UnityEngine;

/// <summary>
/// Section 28 & 134: Single Source of Truth for World <-> Grid transformations and coordinate bounds.
/// All systems (Mouse, A*, BuildingPlacement, Fog, Minimap, Camera, AI Validator) must use this utility.
/// </summary>
public static class CoordinateUtility
{
    public const float DefaultCellSize = 1.0f;

    /// <summary>
    /// Returns the bottom-left corner of the playable grid in world coordinates.
    /// Centered at world origin (0, 0, 0).
    /// </summary>
    public static Vector3 GetWorldOrigin(int width, int height, float cellSize = DefaultCellSize)
    {
        float halfW = (width * cellSize) * 0.5f;
        float halfH = (height * cellSize) * 0.5f;
        return new Vector3(-halfW, 0f, -halfH);
    }

    /// <summary>
    /// Converts a grid coordinate (x, y) to the center of that grid cell in world space.
    /// </summary>
    public static Vector3 GridToWorld(int x, int y, int width, int height, float cellSize = DefaultCellSize)
    {
        Vector3 origin = GetWorldOrigin(width, height, cellSize);
        float worldX = origin.x + (x + 0.5f) * cellSize;
        float worldZ = origin.z + (y + 0.5f) * cellSize;
        return new Vector3(worldX, 0f, worldZ);
    }

    public static Vector3 GridToWorld(Vector2Int tile, int width, int height, float cellSize = DefaultCellSize)
    {
        return GridToWorld(tile.x, tile.y, width, height, cellSize);
    }

    /// <summary>
    /// Converts a world position to grid coordinate (x, y) using canonical FloorToInt convention.
    /// </summary>
    public static Vector2Int WorldToGrid(Vector3 worldPos, int width, int height, float cellSize = DefaultCellSize)
    {
        Vector3 origin = GetWorldOrigin(width, height, cellSize);
        int x = Mathf.FloorToInt((worldPos.x - origin.x) / cellSize);
        int y = Mathf.FloorToInt((worldPos.z - origin.z) / cellSize);
        return new Vector2Int(x, y);
    }

    /// <summary>
    /// Canonical boundary check: 0 <= x < width and 0 <= y < height.
    /// </summary>
    public static bool IsInBounds(int x, int y, int width, int height)
    {
        return x >= 0 && x < width && y >= 0 && y < height;
    }

    public static bool IsInBounds(Vector2Int tile, int width, int height)
    {
        return IsInBounds(tile.x, tile.y, width, height);
    }

    /// <summary>
    /// Clamps grid coordinates inside the valid bounds [0, width - 1] and [0, height - 1].
    /// </summary>
    public static Vector2Int ClampToBounds(Vector2Int tile, int width, int height)
    {
        int cx = Mathf.Clamp(tile.x, 0, width - 1);
        int cy = Mathf.Clamp(tile.y, 0, height - 1);
        return new Vector2Int(cx, cy);
    }

    public static int ManhattanDistance(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    public static int ChebyshevDistance(Vector2Int a, Vector2Int b)
    {
        return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
    }

    public static float EuclideanDistance(Vector2Int a, Vector2Int b)
    {
        return Vector2.Distance(a, b);
    }
}
