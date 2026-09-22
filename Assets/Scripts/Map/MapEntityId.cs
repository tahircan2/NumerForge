using System;
using UnityEngine;

/// <summary>
/// Section 117: Stable Map Entity ID contract.
/// Ensures static map objects (resources, obelisk, bridges) possess deterministic,
/// identical IDs across server and clients for the same map configuration.
/// </summary>
[Serializable]
public struct MapEntityId : IEquatable<MapEntityId>
{
    public string value;

    public MapEntityId(string id)
    {
        value = id ?? string.Empty;
    }

    public static MapEntityId Create(string category, int playerIndex, int localIndex)
    {
        return new MapEntityId($"{category}_P{playerIndex}_{localIndex}");
    }

    public static MapEntityId CreateNeutral(string category, int localIndex)
    {
        return new MapEntityId($"{category}_N_{localIndex}");
    }

    public bool Equals(MapEntityId other)
    {
        return string.Equals(value, other.value, StringComparison.Ordinal);
    }

    public override bool Equals(object obj)
    {
        return obj is MapEntityId other && Equals(other);
    }

    public override int GetHashCode()
    {
        return value != null ? StringComparer.Ordinal.GetHashCode(value) : 0;
    }

    public override string ToString() => value;

    public static bool operator ==(MapEntityId a, MapEntityId b) => a.Equals(b);
    public static bool operator !=(MapEntityId a, MapEntityId b) => !a.Equals(b);
}
