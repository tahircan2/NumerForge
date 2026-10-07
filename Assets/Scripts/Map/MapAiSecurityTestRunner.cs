#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gate G7 Verification Test Runner.
/// Tests AI / Security & ActionPlan dynamic map integration:
/// 1. Out-of-bounds rejection
/// 2. River & bridge obstruction rejection
/// 3. Owned build region enforcement
/// 4. MOVE_GROUP semantic zone target resolution
/// 5. Plan idempotency & double approval protection
/// </summary>
public class MapAiSecurityTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G7 Tests")]
    public static bool RunAllTests()
    {
        // Fixtures must not leak into the open scene or the fog registry (AtomicPlanChecks requires it empty).
        var fixtures = new List<GameObject>();
        try { return RunTests(fixtures); }
        finally
        {
            foreach (var go in fixtures)
            {
                if (go == null) continue;
                if (go.TryGetComponent<Building>(out var b)) FogOfWarManager.UnregisterBuilding(b);
                DestroyImmediate(go);
            }
        }
    }

    private static bool RunTests(List<GameObject> fixtures)
    {
        Debug.Log("<b><color=#00FFAA>[MapAiSecurityTestRunner]</color> Starting Gate G7 Verification Tests...</b>");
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

        // Initialize Map & Grid
        var config = MatchMapConfig.CreateDefaultSmall1v1(42);
        if (MapLifecycleManager.Instance == null)
        {
            var go = new GameObject("TestMapLifecycle");
            fixtures.Add(go);
            go.AddComponent<MapLifecycleManager>();
        }
        if (GridManager.Instance == null)
        {
            var go2 = new GameObject("TestGridManager");
            fixtures.Add(go2);
            go2.AddComponent<GridManager>();
        }
        MapLifecycleManager.Instance.InitializeMap(config);

        var playerState = new AuthoritativePlayerState
        {
            food = 1000,
            wood = 1000,
            gold = 1000,
            currentPopulation = 5,
            populationCap = 20,
            currentAge = 2
        };

        // Test 1: AI Build Out of Bounds (-1, 10)
        var oobAction = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", -1 }, { "y", 10 } } }
        };
        var oobResult = GameActionValidator.Validate(oobAction, playerState.Clone(), "Player1");
        Assert(!oobResult.IsValid && oobResult.RejectionCode == GameActionValidator.RejectionReason.InvalidBuildLocation, "AI build at (-1, 10) rejected (Out of bounds)");

        // Test 2: AI Build Out of Bounds (112, 10)
        var oobAction2 = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", 112 }, { "y", 10 } } }
        };
        var oobResult2 = GameActionValidator.Validate(oobAction2, playerState.Clone(), "Player1");
        Assert(!oobResult2.IsValid && oobResult2.RejectionCode == GameActionValidator.RejectionReason.InvalidBuildLocation, "AI build at (112, 10) rejected (Out of bounds)");

        // Test 3: AI Build on River Water
        var top = GridManager.Instance.Context.Topology;
        Vector2Int riverTile = Vector2Int.zero;
        foreach (var wt in top.river.waterTiles)
        {
            if (!top.bridgeMask[wt.x, wt.y])
            {
                riverTile = wt;
                break;
            }
        }
        var riverAction = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", riverTile.x }, { "y", riverTile.y } } }
        };
        var riverResult = GameActionValidator.Validate(riverAction, playerState.Clone(), "Player1");
        Assert(!riverResult.IsValid && riverResult.RejectionCode == GameActionValidator.RejectionReason.InvalidBuildLocation, "AI build on river rejected (ON_WATER)");

        // Test 4: AI Build on Bridge
        Vector2Int bridgeTile = top.bridges[1].bankSouth;
        var bridgeAction = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", bridgeTile.x }, { "y", bridgeTile.y } } }
        };
        var bridgeResult = GameActionValidator.Validate(bridgeAction, playerState.Clone(), "Player1");
        Assert(!bridgeResult.IsValid && bridgeResult.RejectionCode == GameActionValidator.RejectionReason.InvalidBuildLocation, "AI build on bridge rejected (ON_BRIDGE)");

        // Test 5: AI Build in Enemy Territory (Section 8 & 66)
        // Player 1 (South) attempts to build in North quadrant (Y = 90)
        var enemyTerritoryAction = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", 56 }, { "y", 90 } } }
        };
        var enemyResult = GameActionValidator.Validate(enemyTerritoryAction, playerState.Clone(), "Player1");
        Assert(!enemyResult.IsValid && enemyResult.RejectionCode == GameActionValidator.RejectionReason.InvalidBuildLocation, "AI build in enemy territory rejected (OUTSIDE_OWNED_REGION)");

        // Test 6: Valid AI Build inside Owned Territory (first owned tile whose full buildings.json footprint is clear).
        // Barracks requires a TownCenter prerequisite (every real match always has one, isStartingBuilding),
        // which this bare Grid+MapLifecycle test fixture never spawns — register one so the check is realistic.
        if (!PlayerEconomy.TeamHasBuilding("Player1", BuildingType.TownCenter))
        {
            var tcGo = new GameObject("TestTownCenter_Player1");
            fixtures.Add(tcGo);
            var tc = tcGo.AddComponent<TownCenter>();
            tc.teamId = "Player1";
            // Building.Awake() (which sets currentHealth from GameData) is a MonoBehaviour lifecycle
            // callback — Edit Mode does not guarantee it has run synchronously by the time
            // AddComponent returns here, so set health directly rather than depending on its timing.
            tc.currentHealth = 1;
            FogOfWarManager.RegisterBuilding(tc);
        }

        // Q02 legality: every BUILD needs a free living Worker of the same team.
        var workerGo = new GameObject("TestWorker_Player1");
        fixtures.Add(workerGo);
        var worker = workerGo.AddComponent<WorkerUnit>();
        worker.teamId = "Player1";
        worker.currentHealth = 1; // Edit Mode: Awake has not set health, as with the TownCenter above.

        Vector2Int validTile = FindClearBuildTile(GameData.GetBuilding(BuildingType.Barracks).footprintTiles, 0);
        var validAction = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", validTile.x }, { "y", validTile.y } } }
        };
        var validResult = GameActionValidator.Validate(validAction, playerState.Clone(), "Player1");
        Assert(validResult.IsValid, "AI valid build inside owned territory accepted");

        // Test 7: Section 130 & 152 - Plan Idempotency & Double Approval Protection
        GameActionValidator.ResetPlanExecutionHistory();
        bool firstExec = GameActionValidator.TryRegisterPlanExecution("PLAN_ALPHA_101");
        Assert(firstExec, "First approval of PLAN_ALPHA_101 accepted");

        bool secondExec = GameActionValidator.TryRegisterPlanExecution("PLAN_ALPHA_101");
        Assert(!secondExec, "Duplicate second approval of PLAN_ALPHA_101 rejected (Idempotency Guard)");

        bool differentPlan = GameActionValidator.TryRegisterPlanExecution("PLAN_BETA_202");
        Assert(differentPlan, "Independent plan PLAN_BETA_202 accepted");

        // Test 8: MOVE_GROUP Semantic Zone Resolution
        var moveZoneAction = new Dictionary<string, object>
        {
            { "action_type", "MOVE_GROUP" },
            { "unit_ids", new List<object>() }, // Will fail on empty unit_ids or pass destination
            { "target_zone", "NorthGate" }
        };
        // Verify SemanticZoneResolver directly
        bool resolved = SemanticZoneResolver.TryResolveAnchor("NorthGate", GridManager.Instance.Context.Economy.semanticZones, out Vector2Int resolvedAnchor);
        Assert(resolved && CoordinateUtility.IsInBounds(resolvedAnchor, 112, 112), "MOVE_GROUP target_zone 'NorthGate' resolved to valid grid anchor");

        Debug.Log($"<b><color=#00FFAA>[MapAiSecurityTestRunner]</color> Gate G7 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }

    private static Vector2Int FindClearBuildTile(int footprint, int playerIndex)
    {
        var grid = GridManager.Instance;
        var top = grid.Context.Topology;
        int half = footprint / 2;
        for (int y = half; y < grid.gridSizeY - footprint; y++)
        {
            for (int x = half; x < grid.gridSizeX - footprint; x++)
            {
                var tile = new Vector2Int(x, y);
                if (!top.IsInsideOwnedBuildRegion(tile, playerIndex)) continue;

                bool clear = true;
                for (int fx = x - half; clear && fx <= x + footprint - 1 - half; fx++)
                {
                    for (int fy = y - half; clear && fy <= y + footprint - 1 - half; fy++)
                    {
                        Node n = grid.GetNode(fx, fy);
                        clear = n != null && n.isWalkable && n.terrainType != TerrainType.Water && n.terrainType != TerrainType.Bridge;
                    }
                }
                if (clear) return tile;
            }
        }
        return new Vector2Int(-1, -1);
    }
}
#endif
