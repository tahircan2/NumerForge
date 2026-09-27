using System;
using System.Diagnostics;
using UnityEngine;

public class MapGenerationResult
{
    public bool success;
    public MapRuntimeContext context;
    public MapValidationResult validationResult;
    public string failureReason = string.Empty;
    public int attemptsMade = 1;

    public static MapGenerationResult Success(MapRuntimeContext ctx, MapValidationResult valResult, int attempts)
    {
        return new MapGenerationResult
        {
            success = true,
            context = ctx,
            validationResult = valResult,
            attemptsMade = attempts
        };
    }

    public static MapGenerationResult Failure(string reason, int attempts)
    {
        return new MapGenerationResult
        {
            success = false,
            failureReason = reason,
            attemptsMade = attempts
        };
    }
}

/// <summary>
/// Section 2, 45, 47, 85, 113, 126: Master Map Generator.
/// Implements deterministic generation pipeline with attempt isolation,
/// fairness validation, canonical hash generation, and retry/fallback.
/// </summary>
public static class MapGenerator
{
    public const int DefaultMaxAttempts = 10;
    public const uint KnownGoodFallbackSeed = 12345u;

    public static MapGenerationResult GenerateMap(MatchMapConfig initialConfig, int maxAttempts = DefaultMaxAttempts)
    {
        var config = initialConfig.Clone();
        int attempt = 0;
        var stopwatch = new Stopwatch();

        while (attempt < maxAttempts)
        {
            attempt++;
            stopwatch.Restart();

            // Section 113: Isolated generation context
            var context = new MapRuntimeContext(config);

            // Step 1: Generate Topology
            var topology = MapTopologyGenerator.Generate(context);

            // Step 2: Generate Economy & Objectives
            var economy = MapEconomyGenerator.Generate(context, topology);

            // Step 3: Hard & Fairness Validation
            var valResult = MapFairnessValidator.Validate(context, topology, economy);

            stopwatch.Stop();

            if (valResult.IsSuccess)
            {
                // Step 4: Compute Canonical Map Hash
                string hash = MapHashUtility.ComputeCanonicalHash(config, topology, economy);
                config.mapHash = hash;

                // Attach generated data to context
                context.Topology = topology;
                context.Economy = economy;

                // Record diagnostics manifest
                context.Diagnostics.generationTimeMs = stopwatch.ElapsedMilliseconds;
                context.Diagnostics.generationAttempts = attempt;
                context.Diagnostics.fairnessPassed = true;
                context.Diagnostics.fairnessScore = valResult.fairnessScore;
                context.Diagnostics.totalWaterTiles = topology.river.waterTiles.Count;
                context.Diagnostics.totalBridgeTiles = 0;
                foreach (var b in topology.bridges) context.Diagnostics.totalBridgeTiles += b.bridgeTiles.Count;
                context.Diagnostics.totalResourceNodes = economy.resources.Count;

                return MapGenerationResult.Success(context, valResult, attempt);
            }

            // Cleanup attempt: derive next deterministic seed for retry
            config.seed = MapSeedUtility.DeriveSubSeed(config.seed, $"Retry_{attempt}");
        }

        // Fallback: If all attempts exhausted, try known-good fallback template (Section 47)
        var fallbackConfig = MatchMapConfig.CreateDefaultSmall1v1(KnownGoodFallbackSeed);
        var fallbackContext = new MapRuntimeContext(fallbackConfig);
        var fallbackTopology = MapTopologyGenerator.Generate(fallbackContext);
        var fallbackEconomy = MapEconomyGenerator.Generate(fallbackContext, fallbackTopology);
        var fallbackVal = MapFairnessValidator.Validate(fallbackContext, fallbackTopology, fallbackEconomy);

        if (fallbackVal.IsSuccess)
        {
            fallbackConfig.mapHash = MapHashUtility.ComputeCanonicalHash(fallbackConfig, fallbackTopology, fallbackEconomy);
            fallbackContext.Topology = fallbackTopology;
            fallbackContext.Economy = fallbackEconomy;
            fallbackContext.Diagnostics.generationAttempts = attempt + 1;
            fallbackContext.Diagnostics.fairnessPassed = true;
            fallbackContext.Diagnostics.fairnessScore = fallbackVal.fairnessScore;

            UnityEngine.Debug.LogWarning($"[MapGenerator] All {maxAttempts} generation attempts failed. Fallback template seed applied.");
            return MapGenerationResult.Success(fallbackContext, fallbackVal, attempt + 1);
        }

        return MapGenerationResult.Failure("GENERATION_ATTEMPTS_EXHAUSTED", attempt);
    }
}
