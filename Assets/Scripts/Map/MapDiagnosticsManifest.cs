using System;
using UnityEngine;

/// <summary>
/// MapDiagnosticsManifest — Section 143 & 147
/// Complete reproduction manifest and failure diagnostic record for dynamic map generations.
///
/// Records all generator versions, seeds, metrics, and canonical hash.
/// Enables single-command deterministic reproduction of any failed or audited map.
/// </summary>
[System.Serializable]
public class MapDiagnosticsManifest
{
    public string timestamp;
    public string preset;
    public string mode;
    public int playerCount;
    public uint seed;
    public string mapSchemaVersion;
    public string generatorVersion;
    public string rulesVersion;
    public string hashAlgorithmVersion;
    public int generationAttempt;
    public float fairnessScore;
    public string failureReason;
    public string mapHash;
    public long generationTimeMs;
    public bool isSuccessful;

    public static MapDiagnosticsManifest CreateFromContext(
        MatchMapConfig config,
        MapRuntimeContext context,
        int attempt,
        long timeMs,
        string failureReason = null)
    {
        return new MapDiagnosticsManifest
        {
            timestamp = DateTime.UtcNow.ToString("o"),
            preset = config != null ? config.mapPresetId.ToString() : "Unknown",
            mode = config != null ? config.gameModeId.ToString() : "Unknown",
            playerCount = config != null ? config.playerCount : 2,
            seed = config != null ? config.seed : 0,
            mapSchemaVersion = config != null ? config.mapSchemaVersion : "1.1",
            generatorVersion = config != null ? config.generatorVersion : "1.1",
            rulesVersion = config != null ? config.rulesVersion : "1.2",
            hashAlgorithmVersion = config != null ? config.hashAlgorithmVersion : "SHA256_v1",
            generationAttempt = attempt,
            fairnessScore = context != null && context.Diagnostics != null ? context.Diagnostics.fairnessScore : 0f,
            failureReason = failureReason ?? "None",
            mapHash = context != null && context.Config != null ? context.Config.mapHash : "NO_HASH",
            generationTimeMs = timeMs,
            isSuccessful = context != null && string.IsNullOrEmpty(failureReason)
        };
    }

    public string ToJson(bool prettyPrint = true)
    {
        return JsonUtility.ToJson(this, prettyPrint);
    }

    public static MapDiagnosticsManifest FromJson(string json)
    {
        return JsonUtility.FromJson<MapDiagnosticsManifest>(json);
    }
}
