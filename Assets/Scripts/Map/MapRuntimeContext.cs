using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Section 107 & 136: Single read-only source of truth for all runtime map state.
/// Consumed by GridManager, Pathfinding, Fog, BuildValidator, Camera, Minimap, AI, and Photon.
/// </summary>
public class MapRuntimeContext
{
    public MatchMapConfig Config { get; private set; }
    public MapPresetDefinition Preset => Config.PresetDefinition;

    // Sub-seeds
    public uint TerrainSeed { get; private set; }
    public uint RiverSeed { get; private set; }
    public uint SpawnSeed { get; private set; }
    public uint ResourceSeed { get; private set; }
    public uint ObeliskSeed { get; private set; }
    public uint DecorationSeed { get; private set; }
    public uint WeatherSeed { get; private set; }

    // Dimensions
    public int Width => Preset.width;
    public int Height => Preset.height;
    public float CellSize => Preset.cellSize;

    // Center & Bounds
    public RectInt PlayableBounds => new RectInt(0, 0, Width, Height);
    public RectInt ContestedCenterBounds { get; set; }

    // Navigation Revision Counter (Section 119)
    public int NavigationRevision { get; set; } = 1;

    // Diagnostics & Reproduction Manifest (Section 143)
    public MapDiagnostics Diagnostics { get; set; } = new MapDiagnostics();

    // Generated Map Data (Read-only for runtime systems)
    public MapTopologyData Topology { get; set; }
    public MapEconomyData Economy { get; set; }

    public MapRuntimeContext(MatchMapConfig config)
    {
        Config = config ?? MatchMapConfig.CreateDefaultSmall1v1();
        
        // Derive sub-seeds
        TerrainSeed = MapSeedUtility.GetTerrainSeed(Config.seed);
        RiverSeed = MapSeedUtility.GetRiverSeed(Config.seed);
        SpawnSeed = MapSeedUtility.GetSpawnSeed(Config.seed);
        ResourceSeed = MapSeedUtility.GetResourceSeed(Config.seed);
        ObeliskSeed = MapSeedUtility.GetObeliskSeed(Config.seed);
        DecorationSeed = MapSeedUtility.GetDecorationSeed(Config.seed);
        WeatherSeed = MapSeedUtility.GetWeatherSeed(Config.seed);

        // Derive default center corridor based on preset contestedCenterWidth
        int centerW = Preset.contestedCenterWidth;
        int startX = (Width - centerW) / 2;
        int startY = (Height - centerW) / 2;
        ContestedCenterBounds = new RectInt(startX, startY, centerW, centerW);
    }

    public void IncrementNavigationRevision()
    {
        NavigationRevision++;
    }
}

[Serializable]
public class MapDiagnostics
{
    public long generationTimeMs;
    public int generationAttempts = 1;
    public bool fairnessPassed;
    public float fairnessScore;
    public string failureReason = string.Empty;
    public float p1TcToStarterGoldDist;
    public float p2TcToStarterGoldDist;
    public float p1TcToCenterDist;
    public float p2TcToCenterDist;
    public int totalWaterTiles;
    public int totalBridgeTiles;
    public int totalResourceNodes;
}
