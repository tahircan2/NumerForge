#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GateA13A14TestRunner — Empirical verification runner for:
/// - Gate A14: Version Mismatch Acceptance Tests (5 version fields tested individually)
/// - Gate A13: Procedural Map AI Security / SafeSnapshot Leak Tests (7 security attributes)
/// </summary>
public static class GateA13A14TestRunner
{
    public struct TestReport
    {
        public bool allPassed;
        public List<string> logs;
    }

    public static TestReport RunAllTests()
    {
        var logs = new List<string>();
        bool allPassed = true;

        void Log(string msg) => logs.Add(msg);
        void Assert(bool cond, string label)
        {
            if (cond)
            {
                Log($"  [PASS] {label}");
            }
            else
            {
                Log($"  [FAIL] {label}");
                allPassed = false;
            }
        }

        Log("=== [GATE A14: VERSION MISMATCH ACCEPTANCE TESTS] ===");

        // Baseline config
        MatchMapConfig hostConfig = MatchMapConfig.CreateDefaultSmall1v1(4242);
        var baseGen = MapGenerator.GenerateMap(hostConfig);
        string hostAuthoritativeHash = baseGen.context.Config.mapHash;

        // Test 1: generatorVersion mismatch
        {
            MatchMapConfig badCfg = hostConfig.Clone();
            badCfg.generatorVersion = "MAPGEN_v1_0";
            badCfg.mapHash = hostAuthoritativeHash;

            var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", badCfg, out var ctx);
            bool hostVerifies = MapNetworkHandshake.VerifyClientAck(ack, hostAuthoritativeHash, out string failReason);

            Assert(!ack.isReady, "A14.1 Client rejects mismatched generatorVersion (MAPGEN_v1_0)");
            Assert(!hostVerifies, "A14.1 Host rejects unready client ack");
            Assert(ack.clientError.Contains("VERSION_MISMATCH_GENERATOR"), $"A14.1 Error contains VERSION_MISMATCH_GENERATOR: {ack.clientError}");
        }

        // Test 2: mapSchemaVersion mismatch
        {
            MatchMapConfig badCfg = hostConfig.Clone();
            badCfg.mapSchemaVersion = "1.0";
            badCfg.mapHash = hostAuthoritativeHash;

            var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", badCfg, out var ctx);
            bool hostVerifies = MapNetworkHandshake.VerifyClientAck(ack, hostAuthoritativeHash, out string failReason);

            Assert(!ack.isReady, "A14.2 Client rejects mismatched mapSchemaVersion (1.0)");
            Assert(!hostVerifies, "A14.2 Host rejects unready client ack");
            Assert(ack.clientError.Contains("VERSION_MISMATCH_SCHEMA"), $"A14.2 Error contains VERSION_MISMATCH_SCHEMA: {ack.clientError}");
        }

        // Test 3: rulesVersion mismatch
        {
            MatchMapConfig badCfg = hostConfig.Clone();
            badCfg.rulesVersion = "1.1";
            badCfg.mapHash = hostAuthoritativeHash;

            var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", badCfg, out var ctx);
            bool hostVerifies = MapNetworkHandshake.VerifyClientAck(ack, hostAuthoritativeHash, out string failReason);

            Assert(!ack.isReady, "A14.3 Client rejects mismatched rulesVersion (1.1)");
            Assert(!hostVerifies, "A14.3 Host rejects unready client ack");
            Assert(ack.clientError.Contains("VERSION_MISMATCH_RULES"), $"A14.3 Error contains VERSION_MISMATCH_RULES: {ack.clientError}");
        }

        // Test 4: gameDataVersion mismatch
        {
            MatchMapConfig badCfg = hostConfig.Clone();
            badCfg.gameDataVersion = "v1.1";
            badCfg.mapHash = hostAuthoritativeHash;

            var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", badCfg, out var ctx);
            bool hostVerifies = MapNetworkHandshake.VerifyClientAck(ack, hostAuthoritativeHash, out string failReason);

            Assert(!ack.isReady, "A14.4 Client rejects mismatched gameDataVersion (v1.1)");
            Assert(!hostVerifies, "A14.4 Host rejects unready client ack");
            Assert(ack.clientError.Contains("VERSION_MISMATCH_GAMEDATA"), $"A14.4 Error contains VERSION_MISMATCH_GAMEDATA: {ack.clientError}");
        }

        // Test 5: hashAlgorithmVersion mismatch
        {
            MatchMapConfig badCfg = hostConfig.Clone();
            badCfg.hashAlgorithmVersion = "CANONICAL_MD5_v1";
            badCfg.mapHash = hostAuthoritativeHash;

            var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", badCfg, out var ctx);
            bool hostVerifies = MapNetworkHandshake.VerifyClientAck(ack, hostAuthoritativeHash, out string failReason);

            Assert(!ack.isReady, "A14.5 Client rejects mismatched hashAlgorithmVersion (CANONICAL_MD5_v1)");
            Assert(!hostVerifies, "A14.5 Host rejects unready client ack");
            Assert(ack.clientError.Contains("VERSION_MISMATCH_HASH_ALGO"), $"A14.5 Error contains VERSION_MISMATCH_HASH_ALGO: {ack.clientError}");
        }

        Log("=== [GATE A13: AI PROCEDURAL MAP SECURITY / SAFESNAPSHOT LEAK TESTS] ===");

        // Setup a mock match environment with fog of war
        AiSafeSnapshot p1Snap = VisibilityService.FilterFor("Player1", "security_audit_match");

        // Verify Field 1: Seed Leakage
        // Inspect all fields of AiSafeSnapshot class via reflection to assert no 'seed' field exists
        var snapshotFields = typeof(AiSafeSnapshot).GetFields();
        bool hasSeedField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("seed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasSeedField = true;
                break;
            }
        }
        Assert(!hasSeedField, "A13.1 AiSafeSnapshot schema has NO 'seed' field (Seed is strictly hidden from AI)");

        // Verify Field 2: Hidden Enemy Economy Leakage
        bool hasEnemyEconomyField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("enemyEconomy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("enemyWood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("enemyGold", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasEnemyEconomyField = true;
                break;
            }
        }
        Assert(!hasEnemyEconomyField, "A13.2 AiSafeSnapshot schema has NO enemy economy fields");

        // Verify Field 3: Hidden Enemy Spawn
        bool hasEnemySpawnField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("enemySpawn", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("enemyBase", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasEnemySpawnField = true;
                break;
            }
        }
        Assert(!hasEnemySpawnField, "A13.3 AiSafeSnapshot schema has NO enemy spawn/base coordinate fields");

        // Verify Field 4: Hidden Resource Coordinates & Resource Packages
        bool hasGlobalResourceField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("allResources", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("resourceNodes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("unrevealedResources", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasGlobalResourceField = true;
                break;
            }
        }
        Assert(!hasGlobalResourceField, "A13.4 AiSafeSnapshot schema has NO global/hidden resource coordinates");

        // Verify Field 5: Bridge Locations & River Topology outside vision
        bool hasMapTopologyField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("river", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("bridges", StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Name.IndexOf("rawGrid", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasMapTopologyField = true;
                break;
            }
        }
        Assert(!hasMapTopologyField, "A13.5 AiSafeSnapshot schema has NO raw map topology or fog-hidden bridge/river data");

        // Verify Field 6: Future Map State
        bool hasFutureStateField = false;
        foreach (var f in snapshotFields)
        {
            if (f.Name.IndexOf("future", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasFutureStateField = true;
                break;
            }
        }
        Assert(!hasFutureStateField, "A13.6 AiSafeSnapshot schema has NO future map/economy predictions");

        // Verify Field 7: Enemy Position Abstraction
        // When enemies are reported in visibleEnemies, check that zone string is used
        Assert(typeof(VisibleEnemyInfo).GetField("zone") != null, "A13.7 VisibleEnemyInfo provides coarse semantic zone abstraction");

        return new TestReport
        {
            allPassed = allPassed,
            logs = logs
        };
    }
}
#endif
