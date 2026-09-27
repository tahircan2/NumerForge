#if UNITY_EDITOR
using System;
using UnityEngine;

/// <summary>
/// Gate G4 Verification Test Runner.
/// Tests Hard rejection gates, Fairness scoring, MapHash determinism (Section 70), and MapGenerator pipeline.
/// </summary>
public class MapFairnessTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G4 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapFairnessTestRunner]</color> Starting Gate G4 Verification Tests...</b>");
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

        // Test 1: Stage A & B Validator Pass on Clean Map
        var valResult = MapFairnessValidator.Validate(context, topology, economy);
        Assert(valResult.IsSuccess, "MapFairnessValidator passes on clean generated map");
        Assert(valResult.fairnessScore >= 0.95f, $"Fairness score is >= 0.95 (score: {valResult.fairnessScore:F3})");

        // Test 2: Hard Gate Rejection - Spawn on Water
        var corruptTopology = MapTopologyGenerator.Generate(context);
        corruptTopology.waterMask[corruptTopology.spawns[0].tcTile.x, corruptTopology.spawns[0].tcTile.y] = true;
        var failResult1 = MapFairnessValidator.Validate(context, corruptTopology, economy);
        Assert(!failResult1.IsSuccess && failResult1.failureReason == "SPAWN_ON_WATER", "Hard Gate rejects spawn on water (SPAWN_ON_WATER)");

        // Test 3: Hard Gate Rejection - Missing Bridges
        var corruptTopology2 = MapTopologyGenerator.Generate(context);
        corruptTopology2.bridges.Clear();
        var failResult2 = MapFairnessValidator.Validate(context, corruptTopology2, economy);
        Assert(!failResult2.IsSuccess && failResult2.failureReason == "INSUFFICIENT_CROSSINGS", "Hard Gate rejects missing bridges (INSUFFICIENT_CROSSINGS)");

        // Test 4: Canonical Map Hash Format
        string hash1 = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        Assert(!string.IsNullOrEmpty(hash1) && hash1.Length == 64, "Canonical map hash is valid 64-character SHA-256 hex string");

        // Test 5: Section 70 - Hash Determinism (5 consecutive runs with same seed)
        string hA = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        string hB = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        string hC = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        string hD = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        string hE = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
        bool allHashesMatch = (hA == hB) && (hB == hC) && (hC == hD) && (hD == hE);
        Assert(allHashesMatch, "Section 70: Same seed generates identical map hash across 5 independent evaluations");

        // Test 6: Hash Differentiation (Different seeds produce different hashes)
        var diffConfig = MatchMapConfig.CreateDefaultSmall1v1(999);
        var diffContext = new MapRuntimeContext(diffConfig);
        var diffTopology = MapTopologyGenerator.Generate(diffContext);
        var diffEconomy = MapEconomyGenerator.Generate(diffContext, diffTopology);
        string diffHash = MapHashUtility.ComputeCanonicalHash(diffConfig, diffTopology, diffEconomy);
        Assert(hash1 != diffHash, "Different seeds produce distinctly different map hashes");

        // Test 7: Master MapGenerator Pipeline
        var genResult = MapGenerator.GenerateMap(config);
        Assert(genResult.success, "MapGenerator.GenerateMap pipeline succeeds");
        Assert(genResult.context.Topology != null && genResult.context.Economy != null, "MapRuntimeContext populated with Topology and Economy");
        Assert(!string.IsNullOrEmpty(genResult.context.Config.mapHash), "MapRuntimeContext Config contains verified mapHash");
        Assert(genResult.context.Diagnostics.fairnessPassed, "MapRuntimeContext Diagnostics records fairnessPassed == true");
        Assert(genResult.context.Diagnostics.generationTimeMs < 1000, $"Map generation is fast (< 1s, actual: {genResult.context.Diagnostics.generationTimeMs}ms)");

        Debug.Log($"<b><color=#00FFAA>[MapFairnessTestRunner]</color> Gate G4 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
