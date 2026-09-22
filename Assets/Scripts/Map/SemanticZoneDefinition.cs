using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Section 37 & 128: Semantic Zone Definitions for AI target resolution and public spatial references.
/// Maps names like NorthGate, SouthGate, CentralCenter to deterministic, walkable anchor tiles.
/// </summary>
[Serializable]
public class SemanticZoneDefinition
{
    public string zoneId;
    public Vector2Int centerTile;
    public Vector2Int anchorTile;
    public RectInt bounds;
    public int ownerPlayer; // -1 = neutral/contested, 0 = South, 1 = North

    public SemanticZoneDefinition(string id, Vector2Int center, Vector2Int anchor, RectInt zoneBounds, int owner = -1)
    {
        zoneId = id;
        centerTile = center;
        anchorTile = anchor;
        bounds = zoneBounds;
        ownerPlayer = owner;
    }
}

public static class SemanticZoneResolver
{
    public static SemanticZoneDefinition FindZone(string zoneId, IEnumerable<SemanticZoneDefinition> zones)
    {
        if (string.IsNullOrEmpty(zoneId) || zones == null) return null;

        foreach (var z in zones)
        {
            if (string.Equals(z.zoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                return z;
            }
        }
        return null;
    }

    /// <summary>
    /// Resolves a semantic zone name to a valid, walkable anchor tile.
    /// Used by AI MOVE_GROUP to translate semantic targets into grid coordinates.
    /// </summary>
    public static bool TryResolveAnchor(string zoneId, IEnumerable<SemanticZoneDefinition> zones, out Vector2Int anchor)
    {
        var zone = FindZone(zoneId, zones);
        if (zone != null)
        {
            anchor = zone.anchorTile;
            return true;
        }

        anchor = Vector2Int.zero;
        return false;
    }
}
