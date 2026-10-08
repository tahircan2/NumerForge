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

        // 3b. Expansion packages scattered over each side's half (own PRNG stream, so later placements keep their seeds)
        GenerateExpansionPackages(context, topology, data);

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
            p.offset = Spread(p.offset);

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

    // Per side; Player 1 gets the point mirror through the Town Centres. Sized so one side can reach Age III, build every
    // production building and field a ~20-unit army: starters alone (1000 F / 1200 W / 800 G) ran dry before Age II.
    private static readonly (ResourceType type, ResourcePackageType pkg, int amount)[] Expansions =
    {
        (ResourceType.Wood, ResourcePackageType.ExpansionWood, 700),
        (ResourceType.Wood, ResourcePackageType.ExpansionWood, 700),
        (ResourceType.Wood, ResourcePackageType.ExpansionWood, 700),
        (ResourceType.Food, ResourcePackageType.ExpansionFood, 800),
        (ResourceType.Food, ResourcePackageType.ExpansionFood, 800),
        (ResourceType.Food, ResourcePackageType.ExpansionFood, 800),
        (ResourceType.Food, ResourcePackageType.ExpansionFood, 800),
        (ResourceType.Gold, ResourcePackageType.ExpansionGold, 800),
        (ResourceType.Gold, ResourcePackageType.ExpansionGold, 800),
    };

    private const int ExpansionGap = 4;       // free tiles around a package: no node, Town Centre or obelisk touches it
    private const int ExpansionMinTcDist = 22; // beyond the starter ring, so no starter footpath crosses a package

    // Seeded scatter over Player 0's half (owner 2026-10-08: no rows along the edges). Own PRNG stream, so starter,
    // contested and obelisk placements keep their seeds. A tile is used only when it and its mirror are both valid.
    private static void GenerateExpansionPackages(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data)
    {
        int w = context.Width, h = context.Height;
        Vector2Int p0Tc = topology.spawns[0].tcTile, p1Tc = topology.spawns[1].tcTile;
        var prng = new MapPRNG(context.ResourceSeed ^ 0x9E3779B9u);
        int edge = Mathf.Max(5, Mathf.RoundToInt(Mathf.Min(w, h) * 0.06f)); // clear of the forest belt
        int yMax = Mathf.Min(topology.contestedCenterBounds.yMin, p0Tc.y + (p1Tc.y - p0Tc.y) / 2) - 1;
        for (int i = 0; i < Expansions.Length; i++)
        {
            var e = Expansions[i];
            for (int attempt = 0; attempt < 400; attempt++)
            {
                // Late attempts relax the gap so a cramped preset still gets every package.
                int gap = attempt < 300 ? ExpansionGap : 2;
                var t0 = new Vector2Int(prng.NextInt(edge, w - edge), prng.NextInt(edge, Mathf.Max(edge + 1, yMax)));
                if ((t0 - p0Tc).sqrMagnitude < ExpansionMinTcDist * ExpansionMinTcDist) continue;
                var t1 = p1Tc - (t0 - p0Tc);
                if (!IsExpansionTile(t0, topology, data, gap) || !IsExpansionTile(t1, topology, data, gap)) continue;
                string cat = e.type.ToString().ToUpperInvariant();
                data.resources.Add(new ResourceNodeData(MapEntityId.Create(cat, 0, 11 + i), e.type, t0, CoordinateUtility.GridToWorld(t0, w, h, context.CellSize), e.amount, 0, e.pkg, 1));
                data.resources.Add(new ResourceNodeData(MapEntityId.Create(cat, 1, 11 + i), e.type, t1, CoordinateUtility.GridToWorld(t1, w, h, context.CellSize), e.amount, 1, e.pkg, 1));
                data.MarkOccupied(t0.x, t0.y, 2);
                data.MarkOccupied(t1.x, t1.y, 2);
                break;
            }
        }
    }

    private static bool IsExpansionTile(Vector2Int t, MapTopologyData topology, MapEconomyData data, int gap)
    {
        if (t.x < 3 || t.y < 3 || t.x > topology.width - 4 || t.y > topology.height - 4) return false;
        if (topology.contestedCenterBounds.Contains(t)) return false;
        for (int x = t.x - gap; x <= t.x + gap; x++)
            for (int y = t.y - gap; y <= t.y + gap; y++)
                if (data.IsOccupied(x, y)) return false;
        return IsValidResourceCandidate(t, topology, data) && !NearMask(topology.waterMask, t.x, t.y, 3) && !NearMask(topology.bridgeMask, t.x, t.y, 3);
    }

    // Starter resources sit 1.4x further from the Town Centre than the data table's offsets.
    private static Vector2Int Spread(Vector2Int o) => new Vector2Int(Mathf.RoundToInt(o.x * 1.4f), Mathf.RoundToInt(o.y * 1.4f));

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

    /// <summary>Public placement rule, independent of the generated position or seed. Also guides fair scouting.</summary>
    public static RectInt ObeliskSearchBounds(MapRuntimeContext context)
    {
        int half = Mathf.RoundToInt(context.Height * 0.2f);
        int left = Mathf.RoundToInt(context.Width * 0.15f), right = Mathf.RoundToInt(context.Width * 0.85f);
        return new RectInt(left, context.Height / 2 - half, right - left, half * 2);
    }

    /// <summary>
    /// Dry contested land, at least 3 tiles clear of the river and 4 of a bridge.
    /// Random candidates prefer an A* distance difference under 3% (the fairness gate allows 5%).
    /// </summary>
    private static void GenerateObelisk(MapRuntimeContext context, MapTopologyData topology, MapEconomyData data, MapPRNG prng)
    {
        int w = context.Width;
        int h = context.Height;
        Vector2Int chosenTile = new Vector2Int(w / 2, h / 2);

        if (topology.spawns.Count >= 2)
        {
            var search = ObeliskSearchBounds(context); // dry banks around the river; no placement/RNG change
            var candidates = new List<Vector2Int>();
            for (int x = search.xMin; x < search.xMax; x++)
            {
                for (int y = search.yMin; y < search.yMax; y++)
                {
                    var t = new Vector2Int(x, y);
                    if (!CoordinateUtility.IsInBounds(t, w, h) || data.IsOccupied(x, y) || NearMask(topology.waterMask, x, y, 3) || NearMask(topology.bridgeMask, x, y, 4)) continue;
                    if (CoordinateUtility.EuclideanDistance(topology.spawns[0].tcTile, t) < h * 0.18f || CoordinateUtility.EuclideanDistance(topology.spawns[1].tcTile, t) < h * 0.18f) continue;
                    candidates.Add(t);
                }
            }
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = prng.NextInt(0, i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            float bestPct = float.MaxValue;
            for (int i = 0; i < candidates.Count && i < 120; i++)
            {
                float d0 = MapFairnessValidator.ComputeAStarPathDistance(topology.spawns[0].tcTile, candidates[i], topology, w, h);
                float d1 = MapFairnessValidator.ComputeAStarPathDistance(topology.spawns[1].tcTile, candidates[i], topology, w, h);
                if (d0 < 0f || d1 < 0f) continue;
                float pct = Mathf.Abs(d0 - d1) / Mathf.Max(d0, 1f) * 100f;
                if (pct < bestPct) { bestPct = pct; chosenTile = candidates[i]; }
                if (pct <= 3f) break;
            }
            if (bestPct == float.MaxValue) // nothing eligible: nearest dry tile to the map centre
            {
                for (int off = 0; off < h / 2; off++)
                {
                    int y = h / 2 + (off % 2 == 0 ? off / 2 : -(off / 2 + 1));
                    if (CoordinateUtility.IsInBounds(w / 2, y, w, h) && !NearMask(topology.waterMask, w / 2, y, 2) && !NearMask(topology.bridgeMask, w / 2, y, 3)) { chosenTile = new Vector2Int(w / 2, y); break; }
                }
            }
        }

        var obeliskId = new MapEntityId("ARITHMETIC_OBELISK_1");
        var worldPos = CoordinateUtility.GridToWorld(chosenTile, w, h, context.CellSize);
        data.obelisk = new ObeliskPlacementData(obeliskId, chosenTile, worldPos, 1);
        data.MarkOccupied(chosenTile.x, chosenTile.y, 2);
    }

    private static bool NearMask(bool[,] mask, int cx, int cy, int r)
    {
        int w = mask.GetLength(0), h = mask.GetLength(1);
        for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(w - 1, cx + r); x++)
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(h - 1, cy + r); y++)
                if (mask[x, y]) return true;
        return false;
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

        data.semanticZones.Add(new SemanticZoneDefinition("SouthForest", p0Tc + Spread(new Vector2Int(7, 5)), p0Tc + Spread(new Vector2Int(6, 4)), new RectInt(p0Tc.x + 6, p0Tc.y + 4, 6, 6), 0));
        data.semanticZones.Add(new SemanticZoneDefinition("NorthForest", p1Tc - Spread(new Vector2Int(7, 5)), p1Tc - Spread(new Vector2Int(6, 4)), new RectInt(p1Tc.x - 12, p1Tc.y - 10, 6, 6), 1));
        data.semanticZones.Add(new SemanticZoneDefinition("SouthMine", p0Tc + Spread(new Vector2Int(0, -7)), p0Tc + Spread(new Vector2Int(0, -6)), new RectInt(p0Tc.x - 3, p0Tc.y - 13, 6, 6), 0));
        data.semanticZones.Add(new SemanticZoneDefinition("NorthMine", p1Tc - Spread(new Vector2Int(0, -7)), p1Tc - Spread(new Vector2Int(0, -6)), new RectInt(p1Tc.x - 3, p1Tc.y + 7, 6, 6), 1));
    }
}
