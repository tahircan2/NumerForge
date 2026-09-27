using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SpawnPointDefinition
{
    public int playerIndex;
    public int teamId;
    public Vector2Int tcTile;
    public Vector3 worldPosition;
    public RectInt starterArea;

    public SpawnPointDefinition(int pIndex, int team, Vector2Int tile, Vector3 worldPos, RectInt area)
    {
        playerIndex = pIndex;
        teamId = team;
        tcTile = tile;
        worldPosition = worldPos;
        starterArea = area;
    }
}

[Serializable]
public class PlayerRegionDefinition
{
    public int playerIndex;
    public int teamId;
    public RectInt regionBounds;

    public PlayerRegionDefinition(int pIndex, int team, RectInt bounds)
    {
        playerIndex = pIndex;
        teamId = team;
        regionBounds = bounds;
    }

    public bool Contains(Vector2Int tile)
    {
        return regionBounds.Contains(tile);
    }
}

[Serializable]
public class RiverDefinition
{
    public int riverId;
    [NonSerialized] public HashSet<Vector2Int> waterTiles = new HashSet<Vector2Int>();
    public List<Vector2Int> centerline = new List<Vector2Int>();

    // Single Source of Truth (AGENTS.md Bolum 90) for river cross-section geometry.
    // Every consumer (pathfinding tile marking, terrain height carving, water mesh,
    // decoration placement) must read these two values instead of redefining its own
    // river-width constant, so visuals, collision and prop scatter stay perfectly aligned.
    public float channelHalfWidthTiles = 4.8f; // Flat carved riverbed (fully unwalkable/underwater)
    public float bankOuterWidthTiles = 7.6f;   // Outer edge of the sloped embankment (walkable land)

    /// <summary>
    /// How far the VISIBLE water surface should extend from the centerline — further out than
    /// channelHalfWidthTiles (which only marks the flat, fully-submerged floor used for
    /// pathfinding). The terrain bank rises from the riverbed floor up to grass level across
    /// [channelHalfWidthTiles, bankOuterWidthTiles]; if the water polygon stopped at
    /// channelHalfWidthTiles, its edge would sit exactly where the terrain is STILL at the deep
    /// riverbed height, leaving a visible dry, near-vertical channel wall between the water's
    /// edge and the point where the bank has actually risen enough to reach the water's own
    /// surface height — "water cut off in mid-air" over an exposed cliff. ~75% of the way
    /// through the bank blend is roughly where that crossing happens for the current riverbed/
    /// edge-height constants (see GetTerrainVertexHeight / BuildRiverMesh).
    /// </summary>
    public float WaterVisualHalfWidthTiles => Mathf.Lerp(channelHalfWidthTiles, bankOuterWidthTiles, 0.75f);

    public bool IsWater(Vector2Int tile)
    {
        return waterTiles.Contains(tile);
    }

    /// <summary>
    /// Samples the river centerline's Y (tile-space) at a given world-space-derived X, lerping
    /// between the two neighbouring integer columns (M9) instead of rounding to the nearest one —
    /// a plain RoundToInt produced a visible ~0.75m height step at each column's rounding boundary.
    /// This is the ONLY place the centerline curve should be read from so every system (terrain
    /// carving, water mesh, decoration exclusion, bridge alignment) agrees on the same curve.
    /// </summary>
    public float GetCenterlineTileYSmooth(float x)
    {
        if (centerline == null || centerline.Count == 0) return 0f;
        float clamped = Mathf.Clamp(x, 0f, centerline.Count - 1);
        int x0 = Mathf.FloorToInt(clamped);
        int x1 = Mathf.Min(x0 + 1, centerline.Count - 1);
        float t = clamped - x0;
        return Mathf.Lerp(centerline[x0].y + 0.5f, centerline[x1].y + 0.5f, t);
    }
}

[Serializable]
public class BridgeDefinition
{
    public int bridgeId;
    public string name;
    [NonSerialized] public HashSet<Vector2Int> bridgeTiles = new HashSet<Vector2Int>();
    public Vector2Int bankSouth;
    public Vector2Int bankNorth;
    public int width;

    public bool IsBridge(Vector2Int tile)
    {
        return bridgeTiles.Contains(tile);
    }
}

/// <summary>
/// Container holding all topology layout generated during Gate G2.
/// </summary>
public class MapTopologyData
{
    public int width;
    public int height;
    public List<SpawnPointDefinition> spawns = new List<SpawnPointDefinition>();
    public List<PlayerRegionDefinition> playerRegions = new List<PlayerRegionDefinition>();
    public RectInt contestedCenterBounds;
    public RiverDefinition river = new RiverDefinition();
    public List<BridgeDefinition> bridges = new List<BridgeDefinition>();

    // Fast lookup masks
    public bool[,] waterMask;
    public bool[,] bridgeMask;

    public MapTopologyData(int w, int h)
    {
        width = w;
        height = h;
        waterMask = new bool[w, h];
        bridgeMask = new bool[w, h];
    }

    public bool IsInsideOwnedBuildRegion(Vector2Int tile, int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerRegions.Count) return false;
        return playerRegions[playerIndex].Contains(tile);
    }

    public bool IsWalkable(int x, int y)
    {
        if (!CoordinateUtility.IsInBounds(x, y, width, height)) return false;
        // Water is unwalkable unless overlaid with a Bridge
        if (waterMask[x, y] && !bridgeMask[x, y]) return false;
        return true;
    }
}
