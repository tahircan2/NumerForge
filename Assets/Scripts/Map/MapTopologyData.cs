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

    public bool IsWater(Vector2Int tile)
    {
        return waterTiles.Contains(tile);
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
