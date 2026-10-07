using System;
using System.Collections.Generic;
using UnityEngine;

public enum ResourcePackageType
{
    StarterFood,
    StarterWood,
    StarterGold,
    NearBaseWood,
    NearBaseFood,
    ExpansionGold,
    ContestedGold,
    ExpansionFood,
    ExpansionWood
}

[Serializable]
public class ResourceNodeData
{
    public MapEntityId entityId;
    public ResourceType resourceType;
    public Vector2Int tile;
    public Vector3 worldPosition;
    public int initialAmount;
    public int ownerPlayer; // -1 for neutral, 0 for P0, 1 for P1
    public ResourcePackageType packageType;
    public int footprintRadius;

    public ResourceNodeData(MapEntityId id, ResourceType type, Vector2Int gridTile, Vector3 worldPos, int amount, int owner, ResourcePackageType pkgType, int radius = 1)
    {
        entityId = id;
        resourceType = type;
        tile = gridTile;
        worldPosition = worldPos;
        initialAmount = amount;
        ownerPlayer = owner;
        packageType = pkgType;
        footprintRadius = radius;
    }
}

[Serializable]
public class ObeliskPlacementData
{
    public MapEntityId entityId;
    public Vector2Int tile;
    public Vector3 worldPosition;
    public int footprintRadius;

    public ObeliskPlacementData(MapEntityId id, Vector2Int gridTile, Vector3 worldPos, int radius = 1)
    {
        entityId = id;
        tile = gridTile;
        worldPosition = worldPos;
        footprintRadius = radius;
    }
}
