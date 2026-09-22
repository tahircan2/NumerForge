using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class MapReadyAckPayload
{
    public string playerId;
    public string mapHash;
    public bool isReady;
    public string clientError;

    public MapReadyAckPayload(string pId, string hash, bool ready, string error = "")
    {
        playerId = pId;
        mapHash = hash;
        isReady = ready;
        clientError = error;
    }
}

/// <summary>
/// Section 42, 43, 71, 107, 112: Multiplayer Map Synchronization & Handshake Protocol.
/// Guarantees that Host and Client independently generate the map from seed,
/// exchange MapReadyAck with canonical mapHash, and prevent match start if a mismatch occurs.
/// </summary>
public static class MapNetworkHandshake
{
    /// <summary>
    /// Client-side handler: Receives host configuration, executes local deterministic generation,
    /// verifies mapHash, and generates the MapReadyAck response.
    /// </summary>
    public static MapReadyAckPayload ProcessHostConfigOnClient(string playerId, MatchMapConfig hostConfig, out MapRuntimeContext clientContext)
    {
        clientContext = null;

        if (hostConfig == null)
        {
            return new MapReadyAckPayload(playerId, string.Empty, false, "NULL_HOST_CONFIG");
        }

        // Section 107/110 & Gate A14: Validate version compatibility against local build constants
        if (!string.Equals(hostConfig.generatorVersion, MatchMapConfig.CURRENT_GENERATOR_VERSION, StringComparison.OrdinalIgnoreCase))
        {
            string err = $"VERSION_MISMATCH_GENERATOR: Host provided '{hostConfig.generatorVersion}', local client is '{MatchMapConfig.CURRENT_GENERATOR_VERSION}'";
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> {err}");
            return new MapReadyAckPayload(playerId, string.Empty, false, err);
        }

        if (!string.Equals(hostConfig.mapSchemaVersion, MatchMapConfig.CURRENT_MAP_SCHEMA_VERSION, StringComparison.OrdinalIgnoreCase))
        {
            string err = $"VERSION_MISMATCH_SCHEMA: Host provided '{hostConfig.mapSchemaVersion}', local client is '{MatchMapConfig.CURRENT_MAP_SCHEMA_VERSION}'";
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> {err}");
            return new MapReadyAckPayload(playerId, string.Empty, false, err);
        }

        if (!string.Equals(hostConfig.rulesVersion, MatchMapConfig.CURRENT_RULES_VERSION, StringComparison.OrdinalIgnoreCase))
        {
            string err = $"VERSION_MISMATCH_RULES: Host provided '{hostConfig.rulesVersion}', local client is '{MatchMapConfig.CURRENT_RULES_VERSION}'";
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> {err}");
            return new MapReadyAckPayload(playerId, string.Empty, false, err);
        }

        if (!string.Equals(hostConfig.gameDataVersion, MatchMapConfig.CURRENT_GAME_DATA_VERSION, StringComparison.OrdinalIgnoreCase))
        {
            string err = $"VERSION_MISMATCH_GAMEDATA: Host provided '{hostConfig.gameDataVersion}', local client is '{MatchMapConfig.CURRENT_GAME_DATA_VERSION}'";
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> {err}");
            return new MapReadyAckPayload(playerId, string.Empty, false, err);
        }

        if (!string.Equals(hostConfig.hashAlgorithmVersion, MatchMapConfig.CURRENT_HASH_ALGORITHM_VERSION, StringComparison.OrdinalIgnoreCase))
        {
            string err = $"VERSION_MISMATCH_HASH_ALGO: Host provided '{hostConfig.hashAlgorithmVersion}', local client is '{MatchMapConfig.CURRENT_HASH_ALGORITHM_VERSION}'";
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> {err}");
            return new MapReadyAckPayload(playerId, string.Empty, false, err);
        }

        // Generate map locally with host's exact parameters
        var genResult = MapGenerator.GenerateMap(hostConfig);

        if (!genResult.success || genResult.context == null)
        {
            return new MapReadyAckPayload(playerId, string.Empty, false, $"CLIENT_GENERATION_FAILED: {genResult.failureReason}");
        }

        clientContext = genResult.context;
        string clientHash = genResult.context.Config.mapHash;

        // Verify hash matches host's advertised hash
        if (!string.Equals(clientHash, hostConfig.mapHash, StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError($"<color=#FF0000>[MapNetworkHandshake]</color> MAP_HASH_MISMATCH! Host: {hostConfig.mapHash}, Client: {clientHash}");
            return new MapReadyAckPayload(playerId, clientHash, false, "MAP_HASH_MISMATCH");
        }

        Debug.Log($"<color=#00FF00>[MapNetworkHandshake]</color> Client {playerId} verified mapHash matching host ({clientHash.Substring(0, 8)}...)");
        return new MapReadyAckPayload(playerId, clientHash, true);
    }

    /// <summary>
    /// Host-side verification: Compares client's MapReadyAck hash against host authoritative hash.
    /// </summary>
    public static bool VerifyClientAck(MapReadyAckPayload ack, string authoritativeHostHash, out string failureReason)
    {
        failureReason = string.Empty;

        if (ack == null)
        {
            failureReason = "NULL_ACK";
            return false;
        }

        if (!ack.isReady)
        {
            failureReason = string.IsNullOrEmpty(ack.clientError) ? "CLIENT_REPORTED_NOT_READY" : ack.clientError;
            return false;
        }

        if (!string.Equals(ack.mapHash, authoritativeHostHash, StringComparison.OrdinalIgnoreCase))
        {
            failureReason = $"MAP_HASH_MISMATCH (Client: {ack.mapHash}, Host: {authoritativeHostHash})";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Section 112: Late Join Policy Check.
    /// In MVP, joining an in-progress match is strictly rejected.
    /// </summary>
    public static bool CanPlayerJoin(MatchMapConfig config, bool isMatchRunning, out string rejectionReason)
    {
        rejectionReason = string.Empty;

        if (isMatchRunning && string.Equals(config.lateJoinPolicy, "Disabled", StringComparison.OrdinalIgnoreCase))
        {
            rejectionReason = "LATE_JOIN_DISABLED";
            return false;
        }

        return true;
    }
}
