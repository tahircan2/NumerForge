using System;
using UnityEngine;

[Serializable]
public class MatchMapConfig
{
    public MapPresetId mapPresetId = MapPresetId.Small_1v1;
    public GameModeId gameModeId = GameModeId.Mode_1v1;
    public int playerCount = 2;
    public int teamCount = 2;
    public int[] teamAssignments = new int[] { 0, 1 };
    public uint seed = 12345;
    
    // Canonical Version Constants (Sections 107, 110)
    public const string CURRENT_MAP_SCHEMA_VERSION = "1.1";
    public const string CURRENT_GENERATOR_VERSION = "MAPGEN_v1_1";
    public const string CURRENT_RULES_VERSION = "1.2";
    public const string CURRENT_GAME_DATA_VERSION = "v1.2";
    public const string CURRENT_HASH_ALGORITHM_VERSION = "CANONICAL_SHA256_v1";

    public string mapSchemaVersion = CURRENT_MAP_SCHEMA_VERSION;
    public string generatorVersion = CURRENT_GENERATOR_VERSION;
    public string rulesVersion = CURRENT_RULES_VERSION;
    public string gameDataVersion = GameData.ContentFingerprint;
    public string hashAlgorithmVersion = CURRENT_HASH_ALGORITHM_VERSION;
    
    // Canonical Map Hash produced after successful generation & fairness PASS (Section 111)
    public string mapHash = string.Empty;
    
    // Late join policy (Section 107, 112)
    public string lateJoinPolicy = "Disabled";

    public MapPresetDefinition PresetDefinition => MapPresetDefinition.Get(mapPresetId);

    public static MatchMapConfig CreateDefaultSmall1v1(uint matchSeed = 12345)
    {
        return new MatchMapConfig
        {
            mapPresetId = MapPresetId.Small_1v1,
            gameModeId = GameModeId.Mode_1v1,
            playerCount = 2,
            teamCount = 2,
            teamAssignments = new int[] { 0, 1 },
            seed = matchSeed,
            mapSchemaVersion = "1.1",
            generatorVersion = "MAPGEN_v1_1",
            rulesVersion = "1.2",
            hashAlgorithmVersion = "CANONICAL_SHA256_v1",
            mapHash = string.Empty,
            lateJoinPolicy = "Disabled"
        };
    }

    public MatchMapConfig Clone()
    {
        return new MatchMapConfig
        {
            mapPresetId = this.mapPresetId,
            gameModeId = this.gameModeId,
            playerCount = this.playerCount,
            teamCount = this.teamCount,
            teamAssignments = (int[])this.teamAssignments.Clone(),
            seed = this.seed,
            mapSchemaVersion = this.mapSchemaVersion,
            generatorVersion = this.generatorVersion,
            rulesVersion = this.rulesVersion,
            gameDataVersion = this.gameDataVersion,
            hashAlgorithmVersion = this.hashAlgorithmVersion,
            mapHash = this.mapHash,
            lateJoinPolicy = this.lateJoinPolicy
        };
    }
}
