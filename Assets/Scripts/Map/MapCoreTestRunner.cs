#if UNITY_EDITOR
using System;
using UnityEngine;

/// <summary>
/// Gate G1 Verification Test Runner.
/// Tests MapPresetDefinition, MatchMapConfig, CoordinateUtility, MapPRNG, MapSeedUtility, and MapRuntimeContext.
/// </summary>
public class MapCoreTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G1 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapCoreTestRunner]</color> Starting Gate G1 Verification Tests...</b>");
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

        // Test 1: MapPresetDefinition Small 112x112
        var smallPreset = MapPresetDefinition.Get(MapPresetId.Small_1v1);
        Assert(smallPreset != null, "Preset Get Small_1v1 not null");
        Assert(smallPreset.width == 112 && smallPreset.height == 112, "Small_1v1 dimensions 112x112");
        Assert(smallPreset.TotalNodes == 12544, "Small_1v1 TotalNodes == 12544");
        Assert(smallPreset.recommendedMode == GameModeId.Mode_1v1, "Small_1v1 recommended mode Mode_1v1");
        Assert(smallPreset.isMvpSupported, "Small_1v1 isMvpSupported == true");

        // Test 2: All Presets available
        Assert(MapPresetDefinition.GetAll().Count == 5, "Preset registry contains all 5 presets");

        // Test 3: MatchMapConfig Defaults & Clone
        var config = MatchMapConfig.CreateDefaultSmall1v1(42);
        Assert(config.seed == 42, "MatchMapConfig seed is 42");
        Assert(config.generatorVersion == "MAPGEN_v1_1", "generatorVersion is MAPGEN_v1_1");
        Assert(config.mapSchemaVersion == "1.1", "mapSchemaVersion is 1.1");
        Assert(config.lateJoinPolicy == "Disabled", "lateJoinPolicy is Disabled");
        var clone = config.Clone();
        clone.teamAssignments[0] = 99;
        Assert(config.teamAssignments[0] != 99, "MatchMapConfig Clone creates independent teamAssignments");

        // Test 4: CoordinateUtility Section 87 Bounds Tests
        int w = 112;
        int h = 112;
        Assert(CoordinateUtility.IsInBounds(0, 0, w, h), "Bounds (0,0) is valid");
        Assert(CoordinateUtility.IsInBounds(w - 1, h - 1, w, h), "Bounds (w-1, h-1) is valid");
        Assert(!CoordinateUtility.IsInBounds(w, 0, w, h), "Bounds (w, 0) is invalid");
        Assert(!CoordinateUtility.IsInBounds(0, h, w, h), "Bounds (0, h) is invalid");
        Assert(!CoordinateUtility.IsInBounds(-1, 0, w, h), "Bounds (-1, 0) is invalid");
        Assert(!CoordinateUtility.IsInBounds(0, -1, w, h), "Bounds (0, -1) is invalid");

        // Test 5: CoordinateUtility World <-> Grid Round-trip
        Vector2Int[] testTiles = new Vector2Int[]
        {
            new Vector2Int(0, 0),
            new Vector2Int(w - 1, 0),
            new Vector2Int(0, h - 1),
            new Vector2Int(w - 1, h - 1),
            new Vector2Int(w / 2, h / 2),
            new Vector2Int(34, 78)
        };

        bool roundTripAllPass = true;
        foreach (var tile in testTiles)
        {
            Vector3 world = CoordinateUtility.GridToWorld(tile.x, tile.y, w, h, 1.0f);
            Vector2Int back = CoordinateUtility.WorldToGrid(world, w, h, 1.0f);
            if (back != tile)
            {
                roundTripAllPass = false;
                Debug.LogError($"Round-trip failed for {tile} -> world {world} -> grid {back}");
            }
        }
        Assert(roundTripAllPass, "World <-> Grid round-trip preserves all coordinates");

        // Test 6: World origin centering
        Vector3 origin = CoordinateUtility.GetWorldOrigin(w, h, 1.0f);
        Assert(Mathf.Approximately(origin.x, -56.0f) && Mathf.Approximately(origin.z, -56.0f), "World origin is symmetrical (-56, 0, -56)");

        // Test 7: MapPRNG Determinism
        MapPRNG prng1 = new MapPRNG(98765);
        MapPRNG prng2 = new MapPRNG(98765);
        bool prngMatch = true;
        for (int i = 0; i < 100; i++)
        {
            if (prng1.NextUInt() != prng2.NextUInt() || !Mathf.Approximately(prng1.NextFloat(), prng2.NextFloat()))
            {
                prngMatch = false;
                break;
            }
        }
        Assert(prngMatch, "MapPRNG identical seed generates 100% identical sequence");

        // Test 8: MapPRNG Seed 0 Safety
        MapPRNG prngZero = new MapPRNG(0);
        uint zeroVal = prngZero.NextUInt();
        Assert(zeroVal != 0, "MapPRNG handles seed 0 safely without zero lock");

        // Test 9: MapSeedUtility Sub-seed Derivation
        uint terrainSeed = MapSeedUtility.GetTerrainSeed(12345);
        uint riverSeed = MapSeedUtility.GetRiverSeed(12345);
        uint spawnSeed = MapSeedUtility.GetSpawnSeed(12345);
        Assert(terrainSeed != riverSeed && riverSeed != spawnSeed, "Sub-seeds are distinct streams");
        Assert(terrainSeed == MapSeedUtility.GetTerrainSeed(12345), "Sub-seed derivation is 100% deterministic");

        // Test 10: MapRuntimeContext NavigationRevision
        var ctx = new MapRuntimeContext(config);
        Assert(ctx.NavigationRevision == 1, "MapRuntimeContext NavigationRevision initializes to 1");
        ctx.IncrementNavigationRevision();
        Assert(ctx.NavigationRevision == 2, "MapRuntimeContext IncrementNavigationRevision increments to 2");
        Assert(ctx.ContestedCenterBounds.width == smallPreset.contestedCenterWidth, "ContestedCenterBounds matches preset width");

        Debug.Log($"<b><color=#00FFAA>[MapCoreTestRunner]</color> Gate G1 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
