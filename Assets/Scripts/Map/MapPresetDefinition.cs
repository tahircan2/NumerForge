using System;
using System.Collections.Generic;
using UnityEngine;

public enum MapPresetId
{
    Small_1v1,
    Medium_2v2,
    Medium_3v3,
    Large_4v4,
    Large_FFA
}

public enum GameModeId
{
    Mode_1v1,
    Mode_2v2,
    Mode_3v3,
    Mode_4v4,
    Mode_FFA
}

[Serializable]
public class MapPresetDefinition
{
    public MapPresetId presetId;
    public string displayName;
    public int width;
    public int height;
    public float cellSize = 1.0f;
    public GameModeId recommendedMode;
    public int minPlayers;
    public int maxPlayers;
    public int contestedCenterWidth;
    public bool isMvpSupported;

    public int TotalNodes => width * height;
    public float WorldWidth => width * cellSize;
    public float WorldHeight => height * cellSize;

    private static readonly Dictionary<MapPresetId, MapPresetDefinition> Presets = new()
    {
        {
            MapPresetId.Small_1v1,
            new MapPresetDefinition
            {
                presetId = MapPresetId.Small_1v1,
                displayName = "Small (112x112 - 1v1)",
                width = 112,
                height = 112,
                cellSize = 1.0f,
                recommendedMode = GameModeId.Mode_1v1,
                minPlayers = 2,
                maxPlayers = 2,
                contestedCenterWidth = 6,
                isMvpSupported = true
            }
        },
        {
            MapPresetId.Medium_2v2,
            new MapPresetDefinition
            {
                presetId = MapPresetId.Medium_2v2,
                displayName = "Medium (176x176 - 2v2)",
                width = 176,
                height = 176,
                cellSize = 1.0f,
                recommendedMode = GameModeId.Mode_2v2,
                minPlayers = 4,
                maxPlayers = 4,
                contestedCenterWidth = 8,
                isMvpSupported = false
            }
        },
        {
            MapPresetId.Medium_3v3,
            new MapPresetDefinition
            {
                presetId = MapPresetId.Medium_3v3,
                displayName = "Medium (192x192 - 3v3)",
                width = 192,
                height = 192,
                cellSize = 1.0f,
                recommendedMode = GameModeId.Mode_3v3,
                minPlayers = 6,
                maxPlayers = 6,
                contestedCenterWidth = 8,
                isMvpSupported = false
            }
        },
        {
            MapPresetId.Large_4v4,
            new MapPresetDefinition
            {
                presetId = MapPresetId.Large_4v4,
                displayName = "Large (256x256 - 4v4)",
                width = 256,
                height = 256,
                cellSize = 1.0f,
                recommendedMode = GameModeId.Mode_4v4,
                minPlayers = 8,
                maxPlayers = 8,
                contestedCenterWidth = 12,
                isMvpSupported = false
            }
        },
        {
            MapPresetId.Large_FFA,
            new MapPresetDefinition
            {
                presetId = MapPresetId.Large_FFA,
                displayName = "Large (288x288 - 8p FFA)",
                width = 288,
                height = 288,
                cellSize = 1.0f,
                recommendedMode = GameModeId.Mode_FFA,
                minPlayers = 2,
                maxPlayers = 8,
                contestedCenterWidth = 12,
                isMvpSupported = false
            }
        }
    };

    public static MapPresetDefinition Get(MapPresetId id)
    {
        if (Presets.TryGetValue(id, out var def))
        {
            return def;
        }
        return Presets[MapPresetId.Small_1v1];
    }

    public static IReadOnlyCollection<MapPresetDefinition> GetAll() => Presets.Values;
}
