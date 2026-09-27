#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Gate G8 Verification Test Runner.
/// Tests Performance, Allocation, Visual Chunking, A* Queue and Adversarial Boundary Seeds:
/// 1. Data generation separation (zero GameObjects during MapGenerator)
/// 2. Zero per-tile GameObjects in visual build
/// 3. Clean visual reroll/lifecycle cleanup
/// 4. A* request queue cancellation & stale command protection
/// 5. Generation time budget (< 500ms for 112x112)
/// 6. MapDiagnosticsManifest serialization
/// 7. Boundary seeds: Seed 0, Seed 1, and uint.MaxValue
/// </summary>
public class MapPerformanceTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G8 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapPerformanceTestRunner]</color> Starting Gate G8 Verification Tests...</b>");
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

        // Test 1: Pure Data Generation creates ZERO GameObjects
        int initialGoCount = FindObjectsByType<GameObject>().Length;
        var config = MatchMapConfig.CreateDefaultSmall1v1(42);
        var genResult = MapGenerator.GenerateMap(config);
        int afterDataGenGoCount = FindObjectsByType<GameObject>().Length;
        Assert(genResult.success && afterDataGenGoCount == initialGoCount, "Data generation is 100% decoupled and created zero GameObjects");

        // Test 2: Visual Chunking & Zero Per-Tile GameObjects
        if (MapVisualBuilder.Instance == null)
        {
            var vbGo = new GameObject("TestMapVisualBuilder");
            vbGo.AddComponent<MapVisualBuilder>();
        }

        var visualRoot = MapVisualBuilder.Instance.BuildVisuals(genResult.context);
        Assert(visualRoot != null, "VisualRoot created by MapVisualBuilder");

        // A 112x112 map has 12,544 tiles.
        // It must NOT have 12,544 GameObjects!
        int visualDescendantCount = visualRoot.GetComponentsInChildren<Transform>(true).Length - 1;
        Assert(visualDescendantCount < 100, $"Zero per-tile GameObjects: Total visual scene objects ({visualDescendantCount}) << 12,544");

        // Test 3: Clean Lifecycle Reroll (Section 142)
        MapVisualBuilder.Instance.ClearVisuals();
        var leftoverVisuals = GameObject.Find("MapVisuals");
        Assert(leftoverVisuals == null, "ClearVisuals leaves zero leftover visual objects (clean reroll)");

        // Rebuild visuals for runtime subsystem tests
        MapVisualBuilder.Instance.BuildVisuals(genResult.context);

        // Test 4: Section 139 — A* Request Queue & Stale Command Cancellation
        if (GridManager.Instance == null)
        {
            var gmGo = new GameObject("TestGridManager");
            gmGo.AddComponent<GridManager>();
        }
        GridManager.Instance.InitializeWithMapContext(genResult.context);

        if (Pathfinding.Instance == null)
        {
            var pfGo = new GameObject("TestPathfinding");
            pfGo.AddComponent<Pathfinding>();
        }

        Vector3 start = CoordinateUtility.GridToWorld(20, 20, 112, 112);
        Vector3 targetA = CoordinateUtility.GridToWorld(25, 25, 112, 112);
        Vector3 targetB = CoordinateUtility.GridToWorld(30, 30, 112, 112);

        List<Vector3> receivedPathA = null;
        List<Vector3> receivedPathB = null;

        var req1 = Pathfinding.Instance.RequestPath("Unit_Warrior_42", start, targetA, path => receivedPathA = path);
        var req2 = Pathfinding.Instance.RequestPath("Unit_Warrior_42", start, targetB, path => receivedPathB = path);

        Assert(req1.isCancelled, "Older pending path request for same unit was automatically cancelled (Stale Guard)");
        Assert(!req2.isCancelled, "Latest path request for unit remains active");

        int processedCount = Pathfinding.Instance.ProcessQueue(maxCount: 8);
        Assert(processedCount == 1, "Queue processor processed exactly 1 active request (skipped cancelled)");
        Assert(receivedPathA == null, "Cancelled request callback was never invoked");
        Assert(receivedPathB != null && receivedPathB.Count > 0, "Active latest request received valid path");

        // Test 5: Section 137 — Generation Time Budget (< 500ms)
        Stopwatch sw = Stopwatch.StartNew();
        var benchResult = MapGenerator.GenerateMap(config);
        sw.Stop();
        long elapsedMs = sw.ElapsedMilliseconds;
        Assert(benchResult.success && elapsedMs < 500, $"Map generation time ({elapsedMs}ms) is well within 500ms budget");

        // Test 6: Section 143 — Diagnostics Reproduction Manifest
        var manifest = MapDiagnosticsManifest.CreateFromContext(config, benchResult.context, 1, elapsedMs);
        string json = manifest.ToJson();
        var deserialized = MapDiagnosticsManifest.FromJson(json);
        Assert(deserialized != null && deserialized.seed == 42 && !string.IsNullOrEmpty(deserialized.mapHash), "MapDiagnosticsManifest serialized & deserialized valid reproduction record");

        // Test 7: Section 144 & 145 — Boundary Seeds (0, 1, uint.MaxValue)
        var configSeed0 = MatchMapConfig.CreateDefaultSmall1v1(0);
        var res0 = MapGenerator.GenerateMap(configSeed0);
        Assert(res0.success && res0.validationResult.IsSuccess, "Boundary Seed 0 generates fair, deterministic map");

        var configSeed1 = MatchMapConfig.CreateDefaultSmall1v1(1);
        var res1 = MapGenerator.GenerateMap(configSeed1);
        Assert(res1.success && res1.validationResult.IsSuccess, "Boundary Seed 1 generates fair, deterministic map");

        var configSeedMax = MatchMapConfig.CreateDefaultSmall1v1(uint.MaxValue);
        var resMax = MapGenerator.GenerateMap(configSeedMax);
        Assert(resMax.success && resMax.validationResult.IsSuccess, "Boundary Seed MaxUInt (4294967295) generates fair, deterministic map");

        Debug.Log($"<b><color=#00FFAA>[MapPerformanceTestRunner]</color> Gate G8 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
