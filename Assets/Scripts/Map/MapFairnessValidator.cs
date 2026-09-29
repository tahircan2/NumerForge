using System;
using System.Collections.Generic;
using UnityEngine;

public enum MapValidationStatus
{
    Pass,
    HardFail,
    FairnessFail
}

public class MapValidationResult
{
    public MapValidationStatus status;
    public string failureReason = string.Empty;
    public float fairnessScore = 1.0f;
    public float resourceParityDiff;
    public float centerParityDiff;
    public float bridgeParityDiff;

    public bool IsSuccess => status == MapValidationStatus.Pass;

    public static MapValidationResult Pass(float score, float resParity, float centerParity, float bridgeParity)
    {
        return new MapValidationResult
        {
            status = MapValidationStatus.Pass,
            fairnessScore = score,
            resourceParityDiff = resParity,
            centerParityDiff = centerParity,
            bridgeParityDiff = bridgeParity
        };
    }

    public static MapValidationResult HardFail(string reason)
    {
        return new MapValidationResult
        {
            status = MapValidationStatus.HardFail,
            failureReason = reason,
            fairnessScore = 0.0f
        };
    }

    public static MapValidationResult FairnessFail(string reason, float score)
    {
        return new MapValidationResult
        {
            status = MapValidationStatus.FairnessFail,
            failureReason = reason,
            fairnessScore = score
        };
    }
}

/// <summary>
/// Section 46 & 114: Two-Stage Map Fairness Validator.
/// Stage A: Cheap-first hard constraint checks (connectivity, boundaries, no-overlap).
/// Stage B: Quantitative parity metrics (travel-time parity, resource parity, center parity).
/// </summary>
public static class MapFairnessValidator
{
    public const float MaxAllowedParityDiffPercent = 5.0f; // Section 16 & 475: 5% parity threshold

    public static MapValidationResult Validate(MapRuntimeContext context, MapTopologyData topology, MapEconomyData economy)
    {
        // ---------------- STAGE A: 12 MASTER HARD REJECTION GATES (GATE A4) ----------------
        var resSpawns = ValidateSpawns(topology, context);
        if (!resSpawns.IsSuccess) return resSpawns;

        var resRiver = ValidateRiverTopology(topology, context);
        if (!resRiver.IsSuccess) return resRiver;

        var resBridges = ValidateBridgeAccess(topology, context);
        if (!resBridges.IsSuccess) return resBridges;

        var resReach = ValidateReachability(topology, context);
        if (!resReach.IsSuccess) return resReach;

        var resTcDist = ValidateTCDistances(topology, context);
        if (!resTcDist.IsSuccess) return resTcDist;

        var resRes = ValidateStartingResources(economy);
        if (!resRes.IsSuccess) return resRes;

        var resOverlap = ValidateResourceOverlap(economy, topology, context);
        if (!resOverlap.IsSuccess) return resOverlap;

        var resBuild = ValidateBuildRegions(topology, context);
        if (!resBuild.IsSuccess) return resBuild;

        var resFog = ValidateFogBounds(context);
        if (!resFog.IsSuccess) return resFog;

        var resZones = ValidateSemanticZones(economy, context);
        if (!resZones.IsSuccess) return resZones;

        var resObelisk = ValidateObeliskPosition(topology, economy, context);
        if (!resObelisk.IsSuccess) return resObelisk;

        var resCenter = ValidateCenterAccess(topology, economy, context);
        if (!resCenter.IsSuccess) return resCenter;

        // Store A* metrics in diagnostics
        int w = context.Width;
        int h = context.Height;
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;
        var p0Gold = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Gold);
        var p1Gold = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Gold);
        float p0AStarGold = ComputeAStarPathDistance(p0Tc, p0Gold.tile, topology, w, h);
        float p1AStarGold = ComputeAStarPathDistance(p1Tc, p1Gold.tile, topology, w, h);
        float p0AStarObelisk = ComputeAStarPathDistance(p0Tc, economy.obelisk.tile, topology, w, h);
        float p1AStarObelisk = ComputeAStarPathDistance(p1Tc, economy.obelisk.tile, topology, w, h);

        var p0Wood = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Wood);
        var p1Wood = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Wood);
        float p0AStarWood = ComputeAStarPathDistance(p0Tc, p0Wood.tile, topology, w, h);
        float p1AStarWood = ComputeAStarPathDistance(p1Tc, p1Wood.tile, topology, w, h);

        float p0AStarBridge = 0f;
        float p1AStarBridge = 0f;
        if (topology.bridges.Count > 1)
        {
            var centerBridge = topology.bridges[1];
            p0AStarBridge = ComputeAStarPathDistance(p0Tc, centerBridge.bankSouth, topology, w, h);
            p1AStarBridge = ComputeAStarPathDistance(p1Tc, centerBridge.bankNorth, topology, w, h);
        }

        context.Diagnostics.p1TcToStarterGoldDist = p0AStarGold;
        context.Diagnostics.p2TcToStarterGoldDist = p1AStarGold;
        context.Diagnostics.p1TcToCenterDist = p0AStarObelisk;
        context.Diagnostics.p2TcToCenterDist = p1AStarObelisk;

        // ---------------- STAGE B: FAIRNESS SCORING (A* TRUE PATH PARITY) ----------------
        float goldDiff = Mathf.Abs(p0AStarGold - p1AStarGold);
        float goldParityPct = (goldDiff / Mathf.Max(p0AStarGold, 1.0f)) * 100f;

        float woodDiff = Mathf.Abs(p0AStarWood - p1AStarWood);
        float woodParityPct = (woodDiff / Mathf.Max(p0AStarWood, 1.0f)) * 100f;

        float centerDiff = Mathf.Abs(p0AStarObelisk - p1AStarObelisk);
        float centerParityPct = (centerDiff / Mathf.Max(p0AStarObelisk, 1.0f)) * 100f;

        float bridgeParityPct = 0f;
        if (topology.bridges.Count > 1 && p0AStarBridge > 0f)
        {
            float bridgeDiff = Mathf.Abs(p0AStarBridge - p1AStarBridge);
            bridgeParityPct = (bridgeDiff / Mathf.Max(p0AStarBridge, 1.0f)) * 100f;
        }

        float maxObservedParity = Mathf.Max(Mathf.Max(goldParityPct, woodParityPct), Mathf.Max(bridgeParityPct, centerParityPct));

        if (maxObservedParity > MaxAllowedParityDiffPercent)
        {
            return MapValidationResult.FairnessFail($"FAIRNESS_THRESHOLD_EXCEEDED (MaxDiff: {maxObservedParity:F2}%)", 1.0f - (maxObservedParity / 100f));
        }

        float overallFairnessScore = Mathf.Clamp01(1.0f - (maxObservedParity / 100f));
        return MapValidationResult.Pass(overallFairnessScore, Mathf.Max(goldParityPct, woodParityPct), centerParityPct, bridgeParityPct);
    }

    // =========================================================================
    // GATE A4: 12 MASTER PLAN INDIVIDUAL VALIDATION GATES
    // =========================================================================

    public static MapValidationResult ValidateSpawns(MapTopologyData topology, MapRuntimeContext context)
    {
        if (topology.spawns == null || topology.spawns.Count < 2)
            return MapValidationResult.HardFail("INVALID_SPAWN_COUNT");

        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        if (!CoordinateUtility.IsInBounds(p0Tc, context.Width, context.Height) ||
            !CoordinateUtility.IsInBounds(p1Tc, context.Width, context.Height))
            return MapValidationResult.HardFail("SPAWN_OUT_OF_BOUNDS");

        if (topology.waterMask[p0Tc.x, p0Tc.y] || topology.waterMask[p1Tc.x, p1Tc.y])
            return MapValidationResult.HardFail("SPAWN_ON_WATER");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateRiverTopology(MapTopologyData topology, MapRuntimeContext context)
    {
        if (topology.river == null || topology.river.waterTiles.Count == 0)
            return MapValidationResult.HardFail("RIVER_GENERATION_FAILED");

        if (topology.river.centerline.Count != context.Width)
            return MapValidationResult.HardFail("RIVER_CENTERLINE_INCOMPLETE");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateBridgeAccess(MapTopologyData topology, MapRuntimeContext context)
    {
        if (topology.bridges == null || topology.bridges.Count < 2)
            return MapValidationResult.HardFail("INSUFFICIENT_CROSSINGS");

        int w = context.Width;
        int h = context.Height;
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        if (topology.bridges.Count > 1)
        {
            var centerBridge = topology.bridges[1];
            float p0AStarBridge = ComputeAStarPathDistance(p0Tc, centerBridge.bankSouth, topology, w, h);
            float p1AStarBridge = ComputeAStarPathDistance(p1Tc, centerBridge.bankNorth, topology, w, h);
            if (p0AStarBridge < 0f || p1AStarBridge < 0f)
                return MapValidationResult.HardFail("ASTAR_CENTER_BRIDGE_UNREACHABLE");
        }

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateReachability(MapTopologyData topology, MapRuntimeContext context)
    {
        if (!MapTopologyGenerator.ValidateConnectivity(topology))
            return MapValidationResult.HardFail("TOPOLOGY_CONNECTIVITY_FAILED");

        int w = context.Width;
        int h = context.Height;
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        float p0ToP1AStar = ComputeAStarPathDistance(p0Tc, p1Tc, topology, w, h);
        if (p0ToP1AStar < 0f)
            return MapValidationResult.HardFail("ASTAR_OPPONENT_BASE_UNREACHABLE");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateTCDistances(MapTopologyData topology, MapRuntimeContext context)
    {
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        float euclidean = CoordinateUtility.EuclideanDistance(p0Tc, p1Tc);
        float minSeparation = context.Width * 0.5f;

        if (euclidean < minSeparation)
            return MapValidationResult.HardFail("TC_SEPARATION_TOO_SMALL");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateStartingResources(MapEconomyData economy)
    {
        var p0Gold = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Gold);
        var p1Gold = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Gold);
        var p0Wood = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Wood);
        var p1Wood = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Wood);
        var p0Food = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Food);
        var p1Food = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Food);

        if (p0Gold == null || p1Gold == null || p0Wood == null || p1Wood == null || p0Food == null || p1Food == null)
            return MapValidationResult.HardFail("MISSING_STARTER_RESOURCE_PACKAGE");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateResourceOverlap(MapEconomyData economy, MapTopologyData topology, MapRuntimeContext context)
    {
        var set = new HashSet<Vector2Int>();
        foreach (var r in economy.resources)
        {
            if (set.Contains(r.tile))
                return MapValidationResult.HardFail($"DUPLICATE_RESOURCE_TILE_AT_{r.tile}");
            set.Add(r.tile);

            if (topology.waterMask[r.tile.x, r.tile.y] && !topology.bridgeMask[r.tile.x, r.tile.y])
                return MapValidationResult.HardFail($"RESOURCE_ON_WATER_AT_{r.tile}");
        }
        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateBuildRegions(MapTopologyData topology, MapRuntimeContext context)
    {
        if (topology.playerRegions == null || topology.playerRegions.Count < 2)
            return MapValidationResult.HardFail("MISSING_PLAYER_BUILD_REGIONS");

        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        if (!topology.IsInsideOwnedBuildRegion(p0Tc, 0) || !topology.IsInsideOwnedBuildRegion(p1Tc, 1))
            return MapValidationResult.HardFail("TC_OUTSIDE_OWNED_BUILD_REGION");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateFogBounds(MapRuntimeContext context)
    {
        if (context.Width <= 0 || context.Height <= 0)
            return MapValidationResult.HardFail("INVALID_FOG_GRID_DIMENSIONS");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateSemanticZones(MapEconomyData economy, MapRuntimeContext context)
    {
        if (economy.semanticZones == null || economy.semanticZones.Count < 4)
            return MapValidationResult.HardFail("INSUFFICIENT_SEMANTIC_ZONES");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateObeliskPosition(MapTopologyData topology, MapEconomyData economy, MapRuntimeContext context)
    {
        if (economy.obelisk == null || !CoordinateUtility.IsInBounds(economy.obelisk.tile, context.Width, context.Height))
            return MapValidationResult.HardFail("OBELISK_MISSING_OR_OUT_OF_BOUNDS");

        // In the river is fine only right beside a bridge deck (Section 19: next to the CenterBridge).
        Vector2Int t = economy.obelisk.tile;
        if (topology.bridgeMask[t.x, t.y])
            return MapValidationResult.HardFail("OBELISK_BLOCKS_BRIDGE");
        if (topology.waterMask[t.x, t.y] &&
            !(topology.IsWalkable(t.x + 1, t.y) || topology.IsWalkable(t.x - 1, t.y) ||
              topology.IsWalkable(t.x, t.y + 1) || topology.IsWalkable(t.x, t.y - 1)))
            return MapValidationResult.HardFail("OBELISK_ON_WATER_WITHOUT_BRIDGE");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    public static MapValidationResult ValidateCenterAccess(MapTopologyData topology, MapEconomyData economy, MapRuntimeContext context)
    {
        int w = context.Width;
        int h = context.Height;
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        float p0AStarObelisk = ComputeAStarPathDistance(p0Tc, economy.obelisk.tile, topology, w, h);
        float p1AStarObelisk = ComputeAStarPathDistance(p1Tc, economy.obelisk.tile, topology, w, h);
        if (p0AStarObelisk < 0f || p1AStarObelisk < 0f)
            return MapValidationResult.HardFail("ASTAR_OBELISK_UNREACHABLE");

        return MapValidationResult.Pass(1f, 0f, 0f, 0f);
    }

    // P9: share the exact same binary-heap A* core as the runtime Pathfinding (AStarCore) instead of
    // a second, weaker implementation (the old version used a linear-scan open list and an arbitrary
    // 4000-iteration cap, which silently failed Large_4v4/Large_FFA validation and fell back to Small).
    private static readonly AStarCore.Buffers _buffers = new AStarCore.Buffers(1, 1);
    private static MapTopologyData _walkableTopologyCache;
    private static readonly Func<int, int, bool> _isWalkableFn = (x, y) => _walkableTopologyCache.IsWalkable(x, y);
    private static readonly Func<int, int, float> _flatCostFn = (x, y) => 1f; // offline validation ignores resource-terrain cost

    /// <summary>
    /// Deterministic A* path distance, sharing AStarCore with the runtime Pathfinding (P9).
    /// 8-directional travel, octile heuristic, strict diagonal corner-cutting prevention, water
    /// blocking. If the target tile itself is occupied (resource/obelisk), routes to the closest
    /// reachable adjacent tile first.
    /// </summary>
    public static float ComputeAStarPathDistance(Vector2Int start, Vector2Int target, MapTopologyData topology, int w, int h)
    {
        if (start == target) return 0f;
        if (!CoordinateUtility.IsInBounds(start, w, h) || !topology.IsWalkable(start.x, start.y)) return -1f;

        _walkableTopologyCache = topology;
        try
        {
            if (topology.IsWalkable(target.x, target.y))
                return PathCostOrFail(start, target, w, h);

            // Target tile is occupied (resource node / obelisk): the shortest route to ANY of its 8 walkable
            // neighbours. Picking only the neighbour nearest to start (4-neighbourhood) failed whenever that
            // one sat in a pocket, and hard-failed maps whose only open side was diagonal.
            float best = -1f;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var adj = new Vector2Int(target.x + dx, target.y + dy);
                    if (!CoordinateUtility.IsInBounds(adj, w, h) || !topology.IsWalkable(adj.x, adj.y)) continue;
                    float cost = adj == start ? 0f : PathCostOrFail(start, adj, w, h);
                    if (cost >= 0f && (best < 0f || cost < best)) best = cost;
                }
            }
            return best;
        }
        finally
        {
            _walkableTopologyCache = null;
        }
    }

    private static float PathCostOrFail(Vector2Int start, Vector2Int target, int w, int h)
    {
        var result = AStarCore.FindPath(_buffers, w, h, start.x, start.y, target.x, target.y,
            _isWalkableFn, _flatCostFn, w * h, null);
        return (result.found && result.exactTarget) ? result.cost : -1f;
    }
}
