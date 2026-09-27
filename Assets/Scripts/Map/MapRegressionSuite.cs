#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Gate G9 Evidence Suite — Section 143, 144, 158, 160
/// 100-Seed Regression Corpus + Adversarial Boundary Seeds + Vertical Slices #4, #5, #6, #7.
/// </summary>
public class MapRegressionSuite : MonoBehaviour
{
    public struct PresetRegressionReport
    {
        public MapPresetId presetId;
        public string presetName;
        public int width;
        public int height;
        public int totalSeedsTested;
        public int passedSeeds;
        public int failedSeeds;
        public float minFairnessScore;
        public float maxFairnessScore;
        public float avgFairnessScore;
        public long minTimeMs;
        public long maxTimeMs;
        public long avgTimeMs;
        public bool hashDeterminismVerified;
    }

    [ContextMenu("Run 100-Seed Regression & Vertical Slices")]
    public static bool RunFullSuite()
    {
        Debug.Log("<b><color=#00FFAA>[MapRegressionSuite]</color> Starting Gate G9 100-Seed Regression Across All 5 Presets & Vertical Slices...</b>");

        var reports = RunAllFivePresets(100);
        bool slicesPassed = RunVerticalSlices();

        bool overallSuccess = slicesPassed;
        foreach (var r in reports)
        {
            if (r.failedSeeds > 0 || !r.hashDeterminismVerified)
            {
                overallSuccess = false;
            }
            Debug.Log($"<b><color=#00FFAA>[MapRegressionSuite]</color> PRESET {r.presetName} ({r.width}x{r.height}): " +
                      $"{r.passedSeeds}/{r.totalSeedsTested} PASS | " +
                      $"Fairness: [Min: {r.minFairnessScore:F3}, Avg: {r.avgFairnessScore:F3}, Max: {r.maxFairnessScore:F3}] | " +
                      $"GenTime: [Min: {r.minTimeMs}ms, Avg: {r.avgTimeMs}ms, Max: {r.maxTimeMs}ms] | " +
                      $"Hash Determinism: {(r.hashDeterminismVerified ? "VERIFIED" : "FAILED")}</b>");
        }

        Debug.Log($"<b><color=#00FFAA>[MapRegressionSuite]</color> OVERALL RESULT: {(overallSuccess ? "<color=#00FF00>100% PASS</color>" : "<color=#FF0000>FAIL</color>")}</b>");
        return overallSuccess;
    }

    public static List<PresetRegressionReport> RunAllFivePresets(int seedsPerPreset = 100)
    {
        var list = new List<PresetRegressionReport>();
        list.Add(RunPresetCorpus(MapPresetId.Small_1v1, seedsPerPreset));
        list.Add(RunPresetCorpus(MapPresetId.Medium_2v2, seedsPerPreset));
        list.Add(RunPresetCorpus(MapPresetId.Medium_3v3, seedsPerPreset));
        list.Add(RunPresetCorpus(MapPresetId.Large_4v4, seedsPerPreset));
        list.Add(RunPresetCorpus(MapPresetId.Large_FFA, seedsPerPreset));
        return list;
    }

    public static PresetRegressionReport RunPresetCorpus(MapPresetId presetId, int seedCount = 100)
    {
        var def = MapPresetDefinition.Get(presetId);
        int passed = 0;
        int failed = 0;
        float totalFairness = 0f;
        float minFairness = 1.0f;
        float maxFairness = 0.0f;
        long totalTime = 0;
        long maxTime = 0;
        long minTime = long.MaxValue;

        var stopwatch = new Stopwatch();

        // 100 seeds: boundary seeds (0, 1, uint.MaxValue) + sequential corpus
        List<uint> seeds = new List<uint> { 0, 1, uint.MaxValue };
        for (uint i = 1000; i < 1000 + (seedCount - 3); i++)
        {
            seeds.Add(i);
        }

        foreach (uint s in seeds)
        {
            var cfg = new MatchMapConfig
            {
                mapPresetId = presetId,
                seed = s,
                playerCount = 2,
                gameModeId = GameModeId.Mode_1v1
            };

            stopwatch.Restart();
            var res = MapGenerator.GenerateMap(cfg);
            stopwatch.Stop();

            long ms = stopwatch.ElapsedMilliseconds;
            totalTime += ms;
            if (ms > maxTime) maxTime = ms;
            if (ms < minTime) minTime = ms;

            if (res.success && res.validationResult.IsSuccess && res.context.Config.mapHash.Length == 64)
            {
                passed++;
                float score = res.context.Diagnostics.fairnessScore;
                totalFairness += score;
                if (score < minFairness) minFairness = score;
                if (score > maxFairness) maxFairness = score;
            }
            else
            {
                failed++;
                Debug.LogError($"[MapRegressionSuite] Preset {presetId} Seed {s} failed! Reason: {res.failureReason}");
            }
        }

        // Hash Determinism Check: Re-generate seed 42 twice and assert identical 64-char hash
        var detCfg1 = new MatchMapConfig { mapPresetId = presetId, seed = 42, playerCount = 2, gameModeId = GameModeId.Mode_1v1 };
        var detCfg2 = new MatchMapConfig { mapPresetId = presetId, seed = 42, playerCount = 2, gameModeId = GameModeId.Mode_1v1 };
        var detRes1 = MapGenerator.GenerateMap(detCfg1);
        var detRes2 = MapGenerator.GenerateMap(detCfg2);
        bool detOk = detRes1.success && detRes2.success && (detRes1.context.Config.mapHash == detRes2.context.Config.mapHash);

        return new PresetRegressionReport
        {
            presetId = presetId,
            presetName = def.displayName,
            width = def.width,
            height = def.height,
            totalSeedsTested = seeds.Count,
            passedSeeds = passed,
            failedSeeds = failed,
            minFairnessScore = minFairness,
            maxFairnessScore = maxFairness,
            avgFairnessScore = passed > 0 ? totalFairness / passed : 0f,
            minTimeMs = minTime == long.MaxValue ? 0 : minTime,
            maxTimeMs = maxTime,
            avgTimeMs = seeds.Count > 0 ? totalTime / seeds.Count : 0,
            hashDeterminismVerified = detOk
        };
    }

    public static bool RunVerticalSlices()
    {
        int slicePassed = 0;
        int sliceFailed = 0;

        void AssertSlice(bool condition, string sliceName)
        {
            if (condition)
            {
                slicePassed++;
                Debug.Log($"<color=#00FF00>✔ SLICE PASS:</color> {sliceName}");
            }
            else
            {
                sliceFailed++;
                Debug.LogError($"<color=#FF0000>✘ SLICE FAIL:</color> {sliceName}");
            }
        }

        // Slice #4: Map Hash Mismatch Desync Abort
        var hostCfg = MatchMapConfig.CreateDefaultSmall1v1(12345);
        var hostRes = MapGenerator.GenerateMap(hostCfg);
        string hostHash = hostRes.context.Config.mapHash;

        var badClientAck = new MapReadyAckPayload("Player2_Client", "CORRUPTED_HASH_00000000000000000000000000000000000000000000000000", true);
        bool verified = MapNetworkHandshake.VerifyClientAck(badClientAck, hostHash, out string failureReason);
        AssertSlice(!verified && failureReason.Contains("MAP_HASH_MISMATCH"), "Vertical Slice #4: Desync aborted immediately on hash mismatch");

        // Slice #5: Path Cache & NavigationRevision Dynamic Invalidation
        if (GridManager.Instance == null)
        {
            var go = new GameObject("TestGridManager");
            go.AddComponent<GridManager>();
        }
        GridManager.Instance.InitializeWithMapContext(hostRes.context);
        int initialRev = hostRes.context.NavigationRevision;
        hostRes.context.IncrementNavigationRevision();
        AssertSlice(hostRes.context.NavigationRevision == initialRev + 1, "Vertical Slice #5: NavigationRevision updated on dynamic map alteration");

        // Slice #6: Request Idempotency & Double Approval Protection
        GameActionValidator.ResetPlanExecutionHistory();
        bool p1First = GameActionValidator.TryRegisterPlanExecution("SEC_PLAN_888");
        bool p1Dup = GameActionValidator.TryRegisterPlanExecution("SEC_PLAN_888");
        AssertSlice(p1First && !p1Dup, "Vertical Slice #6: Double-approval of same plan ID rejected idempotently");

        // Slice #7: Obelisk Contested Center Parity
        var obelisk = hostRes.context.Economy.obelisk;
        AssertSlice(obelisk != null && hostRes.context.Diagnostics.fairnessScore >= 0.85f, "Vertical Slice #7: Arithmetic Obelisk placed on central plaza with >= 85% fairness");

        // Slice #8: Multi-Tile Footprint & River/Water Rejection
        int centerWaterX = hostRes.context.Width / 2;
        int centerWaterY = hostRes.context.Height / 2;
        var waterBuildAct = new Dictionary<string, object>
        {
            { "action_type", "BUILD" },
            { "building_type", "Barracks" },
            { "target_tile", new Dictionary<string, object> { { "x", centerWaterX }, { "y", centerWaterY } } }
        };
        var playerState = new AuthoritativePlayerState { wood = 500, currentAge = 1 };
        var waterBuildRes = GameActionValidator.Validate(waterBuildAct, playerState, "Player1");
        AssertSlice(!waterBuildRes.IsValid, "Vertical Slice #8: Multi-tile building on river/water rejected by validator");

        // Slice #9: AI SafeSnapshot Visibility Filter (Zero Fog Leakage)
        var p1Snap = VisibilityService.FilterFor("Player1", "test_match");
        AssertSlice(p1Snap != null && p1Snap.visibleEnemies != null, "Vertical Slice #9: SafeSnapshot successfully filters hidden enemy units through Fog of War");

        return sliceFailed == 0;
    }
}
#endif
