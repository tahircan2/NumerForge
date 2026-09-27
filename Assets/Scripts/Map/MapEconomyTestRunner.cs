#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gate G3 Verification Test Runner.
/// Tests Resource packages, Obelisk placement, parity, non-overlap, and semantic zone resolution.
/// </summary>
public class MapEconomyTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G3 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapEconomyTestRunner]</color> Starting Gate G3 Verification Tests...</b>");
        int passed = 0;
        int failed = 0;

        void Assert(bool condition, string testName)
        {
            if (condition)
            {
                passed++;
                Debug.Log($"<color=#00FF00>✔ PASS:</color> {testName}");
            }
            else
            {
                failed++;
                Debug.LogError($"<color=#FF0000>✘ FAIL:</color> {testName}");
            }
        }

        var config = MatchMapConfig.CreateDefaultSmall1v1(42);
        var context = new MapRuntimeContext(config);
        var topology = MapTopologyGenerator.Generate(context);
        var economy = MapEconomyGenerator.Generate(context, topology);

        // Test 1: Resources Generated
        Assert(economy.resources.Count >= 10, "Total resource nodes generated >= 10 (found: " + economy.resources.Count + ")");

        // Test 2: Packages for both players
        int p0ResCount = 0;
        int p1ResCount = 0;
        foreach (var r in economy.resources)
        {
            if (r.ownerPlayer == 0) p0ResCount++;
            if (r.ownerPlayer == 1) p1ResCount++;
        }
        Assert(p0ResCount == 5 && p1ResCount == 5, "Both players received exactly 5 starter/base resource nodes");

        // Test 3: Zero overlap on water or bridges
        bool noWaterOrBridgeOverlap = true;
        foreach (var r in economy.resources)
        {
            if (topology.waterMask[r.tile.x, r.tile.y] || topology.bridgeMask[r.tile.x, r.tile.y])
            {
                noWaterOrBridgeOverlap = false;
                Debug.LogError($"Resource {r.entityId} overlaps water or bridge at {r.tile}");
            }
        }
        Assert(noWaterOrBridgeOverlap, "Zero resources placed on water or bridge");

        // Test 4: Resource parity between Player 0 and Player 1
        Vector2Int p0Tc = topology.spawns[0].tcTile;
        Vector2Int p1Tc = topology.spawns[1].tcTile;

        ResourceNodeData p0Gold = economy.resources.Find(r => r.ownerPlayer == 0 && r.resourceType == ResourceType.Gold);
        ResourceNodeData p1Gold = economy.resources.Find(r => r.ownerPlayer == 1 && r.resourceType == ResourceType.Gold);

        Assert(p0Gold != null && p1Gold != null, "Both players have starter Gold nodes");
        float distP0Gold = CoordinateUtility.EuclideanDistance(p0Tc, p0Gold.tile);
        float distP1Gold = CoordinateUtility.EuclideanDistance(p1Tc, p1Gold.tile);
        Assert(Mathf.Approximately(distP0Gold, distP1Gold), $"Starter Gold distance parity is exact (P0: {distP0Gold:F1}, P1: {distP1Gold:F1})");

        // Test 5: Obelisk Placement
        Assert(economy.obelisk != null, "Arithmetic Obelisk placed successfully");
        Assert(!topology.waterMask[economy.obelisk.tile.x, economy.obelisk.tile.y] || topology.bridgeMask[economy.obelisk.tile.x, economy.obelisk.tile.y], "Obelisk on walkable ground or bridge plaza, not in open water");
        Assert(topology.IsWalkable(economy.obelisk.tile.x, economy.obelisk.tile.y), "Obelisk placed on walkable ground or bridge plaza");

        float p0DistObelisk = CoordinateUtility.EuclideanDistance(p0Tc, economy.obelisk.tile);
        float p1DistObelisk = CoordinateUtility.EuclideanDistance(p1Tc, economy.obelisk.tile);
        float obeliskParityDiff = Mathf.Abs(p0DistObelisk - p1DistObelisk);
        Assert(obeliskParityDiff <= 2.0f, $"Obelisk access parity balanced between players (diff: {obeliskParityDiff:F2} tiles)");

        // Test 6: Semantic Zones Generated
        Assert(economy.semanticZones.Count >= 7, "At least 7 semantic zones generated (found: " + economy.semanticZones.Count + ")");

        // Test 7: Semantic Zone Resolution
        bool resolvedNorthGate = SemanticZoneResolver.TryResolveAnchor("NorthGate", economy.semanticZones, out Vector2Int northGateAnchor);
        bool resolvedSouthGate = SemanticZoneResolver.TryResolveAnchor("SouthGate", economy.semanticZones, out Vector2Int southGateAnchor);
        bool resolvedCenter = SemanticZoneResolver.TryResolveAnchor("CentralCenter", economy.semanticZones, out Vector2Int centerAnchor);

        Assert(resolvedNorthGate && topology.IsWalkable(northGateAnchor.x, northGateAnchor.y), "NorthGate resolved to walkable anchor");
        Assert(resolvedSouthGate && topology.IsWalkable(southGateAnchor.x, southGateAnchor.y), "SouthGate resolved to walkable anchor");
        Assert(resolvedCenter, "CentralCenter resolved to valid anchor");

        // Test 8: Stable IDs Determinism
        var economy2 = MapEconomyGenerator.Generate(context, topology);
        bool idsMatch = economy.resources.Count == economy2.resources.Count;
        for (int i = 0; i < economy.resources.Count; i++)
        {
            if (economy.resources[i].entityId != economy2.resources[i].entityId ||
                economy.resources[i].tile != economy2.resources[i].tile)
            {
                idsMatch = false;
                break;
            }
        }
        Assert(idsMatch, "MapEntityId and resource placement are 100% deterministic");

        Debug.Log($"<b><color=#00FFAA>[MapEconomyTestRunner]</color> Gate G3 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
