#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gate G2 Verification Test Runner.
/// Tests Spawn generation, Regions, River impassability, Bridge traversal, and BFS connectivity.
/// </summary>
public class MapTopologyTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G2 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapTopologyTestRunner]</color> Starting Gate G2 Verification Tests...</b>");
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

        // Test 1: Exactly 2 Spawns
        Assert(topology.spawns.Count == 2, "Topology has exactly 2 player spawns");
        var southTc = topology.spawns[0].tcTile;
        var northTc = topology.spawns[1].tcTile;
        Assert(southTc.y < 35 && northTc.y > 75, "South TC is in south quadrant, North TC is in north quadrant");

        // Test 2: Spawns not on water
        Assert(!topology.waterMask[southTc.x, southTc.y], "South TC is not placed on water");
        Assert(!topology.waterMask[northTc.x, northTc.y], "North TC is not placed on water");

        // Test 3: Regions
        Assert(topology.playerRegions.Count == 2, "Exactly 2 player regions defined");
        Assert(topology.IsInsideOwnedBuildRegion(southTc, 0), "South TC is inside Player 0 owned build region");
        Assert(topology.IsInsideOwnedBuildRegion(northTc, 1), "North TC is inside Player 1 owned build region");
        Assert(!topology.IsInsideOwnedBuildRegion(southTc, 1), "South TC is NOT in Player 1 region");

        // Test 4: River Generated
        Assert(topology.river.waterTiles.Count > 0, "River contains water tiles");
        Assert(topology.river.centerline.Count == context.Width, "River centerline spans full map width");

        // Test 5: Water is Impassable
        // Pick an unbridged river tile
        Vector2Int unbridgedWater = Vector2Int.zero;
        bool foundWater = false;
        foreach (var wt in topology.river.waterTiles)
        {
            if (!topology.bridgeMask[wt.x, wt.y])
            {
                unbridgedWater = wt;
                foundWater = true;
                break;
            }
        }
        Assert(foundWater, "Found unbridged river tile for test");
        Assert(!topology.IsWalkable(unbridgedWater.x, unbridgedWater.y), "Unbridged water tile is impassable (IsWalkable == false)");

        // Test 6: Bridges Generated and Walkable
        Assert(topology.bridges.Count >= 2, "At least 2 bridges exist (found: " + topology.bridges.Count + ")");
        bool allBridgesWalkable = true;
        foreach (var b in topology.bridges)
        {
            if (b.bridgeTiles.Count == 0) allBridgesWalkable = false;
            foreach (var bt in b.bridgeTiles)
            {
                if (!topology.IsWalkable(bt.x, bt.y))
                {
                    allBridgesWalkable = false;
                    break;
                }
            }
        }
        Assert(allBridgesWalkable, "All bridge tiles are walkable (Bridge overrides water)");

        // Test 7a: BFS Reachability (Topology Graph Connectedness)
        bool connected = MapTopologyGenerator.ValidateConnectivity(topology);
        Assert(connected, "BFS Reachability valid: South TC can reach North TC across bridges");

        // Test 7b: A* Metric Distance (Section 139 PathCostPolicy)
        float astarDist = MapFairnessValidator.ComputeAStarPathDistance(southTc, northTc, topology, context.Width, context.Height);
        Assert(astarDist > 0f, $"A* Metric Path distance valid: {astarDist:F2} tiles across bridges");

        // Test 8: Determinism
        var context2 = new MapRuntimeContext(config);
        var topology2 = MapTopologyGenerator.Generate(context2);
        bool match = topology.spawns[0].tcTile == topology2.spawns[0].tcTile &&
                     topology.spawns[1].tcTile == topology2.spawns[1].tcTile &&
                     topology.river.waterTiles.Count == topology2.river.waterTiles.Count &&
                     topology.bridges.Count == topology2.bridges.Count;
        Assert(match, "Topology generation is 100% deterministic with identical seed");

        Debug.Log($"<b><color=#00FFAA>[MapTopologyTestRunner]</color> Gate G2 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
