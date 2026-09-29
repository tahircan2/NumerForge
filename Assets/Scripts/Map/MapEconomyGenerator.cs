using System;
using System.Collections.Generic;
using UnityEngine;

public class MapEconomyData
{
    public List<ResourceNodeData> resources = new List<ResourceNodeData>();
    public ObeliskPlacementData obelisk;
    public List<SemanticZoneDefinition> semanticZones = new List<SemanticZoneDefinition>();

    // Occupancy mask to prevent overlap
    public bool[,] resourceOccupancyMask;

    public MapEconomyData(int width, int height)
    {
        resourceOccupancyMask = new bool[width, height];
    }

    public bool IsOccupied(int x, int y)
    {
        if (!CoordinateUtility.IsInBounds(x, y, resourceOccupancyMask.GetLength(0), resourceOccupancyMask.GetLength(1)))
            return true;
        return resourceOccupancyMask[x, y];
    }

    public void MarkOccupied(int cx, int cy, int radius)
    {
        int w = resourceOccupancyMask.GetLength(0);
        int h = resourceOccupancyMask.GetLength(1);

        for (int x = cx - radius; x <= cx + radius; x++)
        {
            for (int y = cy - radius; y <= cy + radius; y++)
            {
                if (CoordinateUtility.IsInBounds(x, y, w, h))
                {
                    resourceOccupancyMask[x, y] = true;
                }
            }
        }
    }
}

/// <summary>
/// Gate G3: Generates resource packages, Arithmetic Obelisk, and semantic zones with
/// clearance buffers and zero overlap with water or bridges.
/// </summary>
public static class MapEconomyGenerator
{
    public static MapEconomyData Generate(MapRuntimeContext context, MapTopologyData topology)
    {
        int w = context.Width;
        int h = context.Height;
        var data = new MapEconomyData(w, h);

        var resPrng = new MapPRNG(context.ResourceSeed);
        var obeliskPrng = new MapPRNG(context.ObeliskSeed);

        // 1. Spawns TC exclusion in occupancy mask (5 tiles around TC)
        foreach (var spawn in topology.spawns)
        {
            data.MarkOccupied(spawn.tcTile.x, spawn.tcTile.y, 4);
        }

        // 2. Generate Balanced Starter Resource Packages
        GenerateStarterPackages(context, topology, data, resPrng);

        // 3. Generate Contested Center Resources
        GenerateContestedResources(context, topology, data, resPrng);

        // 4. Place Arithmetic Obelisk in Contested Center (Section 19)
        GenerateObelisk(context, topology, data, obeliskPrng);

        // 5. Build Public Semantic Zones (Section 37, 128)
        BuildSemanticZones(context, topology, data);

        return data;
    }

    private static void GenerateStarterPackages(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data, MapPRNG prng)
    {
        int w = context.Width;
        int h = context.Height;

        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        // Relative offsets for Player 0 (South):
        // Starter Food: West-North of TC
        // Starter Wood: East-North of TC
        // Starter Gold: South of TC
        // Near Base Wood: West of TC
        // Near Base Food: East of TC
        var packages = new (ResourceType type, ResourcePackageType pkgType, Vector2Int offset, int amount)[]
        {
            (ResourceType.Food, ResourcePackageType.StarterFood, new Vector2Int(-9, 7), 500),
            (ResourceType.Wood, ResourcePackageType.StarterWood, new Vector2Int(7, 5), 600),
            (ResourceType.Gold, ResourcePackageType.StarterGold, new Vector2Int(0, -7), 800),
            (ResourceType.Wood, ResourcePackageType.NearBaseWood, new Vector2Int(-12, -2), 600),
            (ResourceType.Food, ResourcePackageType.NearBaseFood, new Vector2Int(12, -2), 500)
        };

        for (int i = 0; i < packages.Length; i++)
        {
            var p = packages[i];

            // Player 0 (South)
            Vector2Int p0Tile = p0Tc + p.offset;
            // Player 1 (North) - exact mirrored offset for 100% fairness
            Vector2Int p1Tile = p1Tc - p.offset;

            // Place Player 0
            if (IsValidResourceCandidate(p0Tile, topology, data))
            {
                var id0 = MapEntityId.Create(p.type.ToString().ToUpperInvariant(), 0, i + 1);
                var world0 = CoordinateUtility.GridToWorld(p0Tile, w, h, context.CellSize);
                data.resources.Add(new ResourceNodeData(id0, p.type, p0Tile, world0, p.amount, 0, p.pkgType, 1));
                data.MarkOccupied(p0Tile.x, p0Tile.y, 2);
            }

            // Place Player 1
            if (IsValidResourceCandidate(p1Tile, topology, data))
            {
                var id1 = MapEntityId.Create(p.type.ToString().ToUpperInvariant(), 1, i + 1);
                var world1 = CoordinateUtility.GridToWorld(p1Tile, w, h, context.CellSize);
                data.resources.Add(new ResourceNodeData(id1, p.type, p1Tile, world1, p.amount, 1, p.pkgType, 1));
                data.MarkOccupied(p1Tile.x, p1Tile.y, 2);
            }
        }
    }

    private static void GenerateContestedResources(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data, MapPRNG prng)
    {
        int w = context.Width;
        int h = context.Height;

        // Place two neutral contested gold nodes in the central corridor (e.g. between bridges)
        int midY = h / 2;
        int westGoldX = Mathf.RoundToInt(w * 0.38f); // Between WestBridge (0.25) and CenterBridge (0.5)
        int eastGoldX = Mathf.RoundToInt(w * 0.62f); // Between CenterBridge (0.5) and EastBridge (0.75)

        Vector2Int[] candidates = new Vector2Int[]
        {
            new Vector2Int(westGoldX, midY + 3),
            new Vector2Int(eastGoldX, midY - 3)
        };

        for (int i = 0; i < candidates.Length; i++)
        {
            Vector2Int tile = candidates[i];
            // If candidate lands on water or bridge, adjust Y slightly
            if (topology.waterMask[tile.x, tile.y] || topology.bridgeMask[tile.x, tile.y])
            {
                tile.y += 4;
            }

            if (IsValidResourceCandidate(tile, topology, data))
            {
                var id = MapEntityId.CreateNeutral("GOLD_CONTESTED", i + 1);
                var world = CoordinateUtility.GridToWorld(tile, w, h, context.CellSize);
                data.resources.Add(new ResourceNodeData(id, ResourceType.Gold, tile, world, 1200, -1, ResourcePackageType.ContestedGold, 1));
                data.MarkOccupied(tile.x, tile.y, 2);
            }
        }
    }

    /// <summary>
    /// Section 19: the obelisk stands in the river right beside the CenterBridge, so both players reach it from
    /// the bridge deck. Of the water tiles flanking the bridge, the one with the lowest A* distance difference
    /// between the two Town Centers wins (then the one nearest the river centerline).
    /// </summary>
    private static void GenerateObelisk(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data, MapPRNG prng)
    {
        int w = context.Width;
        int h = context.Height;
        Vector2Int chosenTile = new Vector2Int(w / 2, h / 2);

        if (topology.bridges.Count >= 2 && topology.spawns.Count >= 2)
        {
            var bridge = topology.bridges[1];
            int cx = bridge.bankSouth.x;
            int half = bridge.width / 2;
            int midY = (bridge.bankSouth.y + bridge.bankNorth.y) / 2;
            float bestDiff = float.MaxValue;
            int bestOff = int.MaxValue;
            foreach (int x in new[] { cx - half - 1, cx + half + 1 })
            {
                for (int y = bridge.bankSouth.y; y <= bridge.bankNorth.y; y++)
                {
                    var tile = new Vector2Int(x, y);
                    if (!CoordinateUtility.IsInBounds(tile, w, h) || !topology.waterMask[x, y] || topology.bridgeMask[x, y] || data.IsOccupied(x, y)) continue;
                    float d0 = MapFairnessValidator.ComputeAStarPathDistance(topology.spawns[0].tcTile, tile, topology, w, h);
                    float d1 = MapFairnessValidator.ComputeAStarPathDistance(topology.spawns[1].tcTile, tile, topology, w, h);
                    if (d0 < 0f || d1 < 0f) continue;
                    float diff = Mathf.Abs(d0 - d1);
                    int off = Mathf.Abs(y - midY);
                    if (diff < bestDiff - 0.01f || (Mathf.Abs(diff - bestDiff) <= 0.01f && off < bestOff))
                    {
                        bestDiff = diff;
                        bestOff = off;
                        chosenTile = tile;
                    }
                }
            }
        }

        var obeliskId = new MapEntityId("ARITHMETIC_OBELISK_1");
        var worldPos = CoordinateUtility.GridToWorld(chosenTile, w, h, context.CellSize);
        data.obelisk = new ObeliskPlacementData(obeliskId, chosenTile, worldPos, 1);
        data.MarkOccupied(chosenTile.x, chosenTile.y, 2);
    }

    private static bool IsValidResourceCandidate(Vector2Int tile, MapTopologyData topology, MapEconomyData data)
    {
        if (!CoordinateUtility.IsInBounds(tile, topology.width, topology.height)) return false;
        if (topology.waterMask[tile.x, tile.y]) return false;
        if (topology.bridgeMask[tile.x, tile.y]) return false;
        if (data.IsOccupied(tile.x, tile.y)) return false;
        return true;
    }

    private static void BuildSemanticZones(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data)
    {
        int w = context.Width;
        int h = context.Height;

        // Bridge gates
        if (topology.bridges.Count >= 2)
        {
            var centerBridge = topology.bridges[1];
            // South Gate (South bank of Center Bridge)
            Vector2Int southGateAnchor = centerBridge.bankSouth;
            data.semanticZones.Add(new SemanticZoneDefinition("SouthGate", southGateAnchor, southGateAnchor, new RectInt(southGateAnchor.x - 3, southGateAnchor.y - 3, 6, 6), 0));

            // North Gate (North bank of Center Bridge)
            Vector2Int northGateAnchor = centerBridge.bankNorth;
            data.semanticZones.Add(new SemanticZoneDefinition("NorthGate", northGateAnchor, northGateAnchor, new RectInt(northGateAnchor.x - 3, northGateAnchor.y - 3, 6, 6), 1));
        }

        // Central zones
        if (data.obelisk != null)
        {
            // Anchor = a walkable neighbour (the bridge deck when the obelisk stands in the river).
            Vector2Int obeliskAnchor = data.obelisk.tile;
            foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                if (topology.IsWalkable(data.obelisk.tile.x + d.x, data.obelisk.tile.y + d.y)) { obeliskAnchor = data.obelisk.tile + d; break; }
            data.semanticZones.Add(new SemanticZoneDefinition("CentralCenter", data.obelisk.tile, obeliskAnchor, new RectInt(data.obelisk.tile.x - 4, data.obelisk.tile.y - 4, 8, 8), -1));
        }

        // Lateral zones
        if (topology.bridges.Count >= 3)
        {
            Vector2Int westAnchor = topology.bridges[0].bankSouth;
            data.semanticZones.Add(new SemanticZoneDefinition("CentralWest", westAnchor, westAnchor, new RectInt(westAnchor.x - 3, westAnchor.y - 3, 6, 6), -1));

            Vector2Int eastAnchor = topology.bridges[2].bankSouth;
            data.semanticZones.Add(new SemanticZoneDefinition("CentralEast", eastAnchor, eastAnchor, new RectInt(eastAnchor.x - 3, eastAnchor.y - 3, 6, 6), -1));
        }

        // Base zones
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        data.semanticZones.Add(new SemanticZoneDefinition("SouthForest", p0Tc + new Vector2Int(7, 5), p0Tc + new Vector2Int(6, 4), new RectInt(p0Tc.x + 4, p0Tc.y + 2, 6, 6), 0));
        data.semanticZones.Add(new SemanticZoneDefinition("NorthForest", p1Tc - new Vector2Int(7, 5), p1Tc - new Vector2Int(6, 4), new RectInt(p1Tc.x - 10, p1Tc.y - 8, 6, 6), 1));
        data.semanticZones.Add(new SemanticZoneDefinition("SouthMine", p0Tc + new Vector2Int(0, -7), p0Tc + new Vector2Int(0, -6), new RectInt(p0Tc.x - 3, p0Tc.y - 10, 6, 6), 0));
        data.semanticZones.Add(new SemanticZoneDefinition("NorthMine", p1Tc - new Vector2Int(0, -7), p1Tc - new Vector2Int(0, -6), new RectInt(p1Tc.x - 3, p1Tc.y + 4, 6, 6), 1));
    }
}
