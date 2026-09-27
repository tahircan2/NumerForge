#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

/// <summary>
/// FullRuntimeBenchmarkRunner — Empirical runtime scalability benchmark across all 5 canonical presets:
/// 1. Small (112x112, 12,544 nodes)
/// 2. Medium-2v2 (176x176, 30,976 nodes)
/// 3. Medium-3v3 (192x192, 36,864 nodes)
/// 4. Large-4v4 (256x256, 65,536 nodes)
/// 5. Large-FFA (288x288, 82,944 nodes)
/// Measures: Generation time, A* path latency, Memory footprint, Renderer counts, Network snapshot sizes.
/// </summary>
public static class FullRuntimeBenchmarkRunner
{
    [Serializable]
    public class PresetBenchmarkResult
    {
        public string presetName;
        public int width;
        public int height;
        public int totalNodes;
        public float genTimeMs;
        public float aStarLatencyMs;
        public long totalMemoryBytes;
        public int rendererCount;
        public int snapshotSizeBytes;
        public int activeSpawns;
        public int activeResourceNodes;
    }

    [Serializable]
    public class BenchmarkSuiteReport
    {
        public List<PresetBenchmarkResult> results = new List<PresetBenchmarkResult>();
        public bool allPassed;
    }

    public static BenchmarkSuiteReport RunSuite()
    {
        var report = new BenchmarkSuiteReport { allPassed = true };
        MapPresetId[] presets = new MapPresetId[]
        {
            MapPresetId.Small_1v1,
            MapPresetId.Medium_2v2,
            MapPresetId.Medium_3v3,
            MapPresetId.Large_4v4,
            MapPresetId.Large_FFA
        };

        foreach (var pId in presets)
        {
            var def = MapPresetDefinition.Get(pId);
            int pCount = def.maxPlayers;
            int tCount = (pId == MapPresetId.Large_FFA) ? pCount : (pId == MapPresetId.Small_1v1 ? 2 : (pId == MapPresetId.Medium_2v2 ? 2 : (pId == MapPresetId.Medium_3v3 ? 2 : 2)));
            var config = new MatchMapConfig
            {
                mapPresetId = pId,
                seed = 42,
                playerCount = pCount,
                teamCount = tCount,
                teamAssignments = new int[pCount]
            };
            for (int i = 0; i < pCount; i++) config.teamAssignments[i] = i % tCount;

            GC.Collect();
            long memBefore = GC.GetTotalMemory(true);
            var sw = Stopwatch.StartNew();
            var genResult = MapGenerator.GenerateMap(config);
            sw.Stop();
            long memAfter = GC.GetTotalMemory(false);

            if (!genResult.success || genResult.context == null)
            {
                report.allPassed = false;
                continue;
            }

            var ctx = genResult.context;

            // Measure A* latency across the primary diagonal of the generated map
            var swAStar = Stopwatch.StartNew();
            float pathCost = MapFairnessValidator.ComputeAStarPathDistance(
                ctx.Topology.spawns[0].tcTile,
                ctx.Topology.spawns[1].tcTile,
                ctx.Topology,
                ctx.Topology.width,
                ctx.Topology.height);
            swAStar.Stop();

            // Measure manifest serialization size
            var manifest = MapDiagnosticsManifest.CreateFromContext(config, ctx, 1, (long)sw.Elapsed.TotalMilliseconds);
            string snapJson = manifest.ToJson();
            int snapBytes = System.Text.Encoding.UTF8.GetByteCount(snapJson);

            Renderer[] allRenderers = UnityEngine.Object.FindObjectsByType<Renderer>();

            var item = new PresetBenchmarkResult
            {
                presetName = pId.ToString(),
                width = ctx.Topology.width,
                height = ctx.Topology.height,
                totalNodes = ctx.Topology.width * ctx.Topology.height,
                genTimeMs = (float)sw.Elapsed.TotalMilliseconds,
                aStarLatencyMs = (float)swAStar.Elapsed.TotalMilliseconds,
                totalMemoryBytes = memAfter - memBefore,
                rendererCount = allRenderers != null ? allRenderers.Length : 0,
                snapshotSizeBytes = snapBytes,
                activeSpawns = ctx.Topology.spawns.Count,
                activeResourceNodes = ctx.Economy.resources.Count
            };

            report.results.Add(item);
        }

        return report;
    }
}
#endif
