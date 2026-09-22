using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// Section 43 & 111: Canonical Map Hash Utility.
/// Serializes deterministic gameplay-affecting state into a standardized canonical string
/// and computes an authoritative SHA256 hex hash.
/// </summary>
public static class MapHashUtility
{
    public static string ComputeCanonicalHash(
        MatchMapConfig config,
        MapTopologyData topology,
        MapEconomyData economy)
    {
        var sb = new StringBuilder(4096);

        // 1. Header
        sb.Append("HEADER|")
          .Append(config.mapPresetId).Append('|')
          .Append(topology.width).Append('|')
          .Append(topology.height).Append('|')
          .Append(config.generatorVersion).Append('|')
          .Append(config.mapSchemaVersion).Append('|')
          .Append(config.rulesVersion).Append('|')
          .Append(config.gameDataVersion).Append('|')
          .Append(config.hashAlgorithmVersion).Append('\n');

        // 2. Spawns (sorted by playerIndex)
        sb.Append("SPAWNS|");
        for (int i = 0; i < topology.spawns.Count; i++)
        {
            var s = topology.spawns[i];
            sb.Append(s.playerIndex).Append(':').Append(s.tcTile.x).Append(',').Append(s.tcTile.y).Append(';');
        }
        sb.Append('\n');

        // 3. River Tiles (sorted deterministically)
        sb.Append("RIVER|");
        var sortedWater = new List<Vector2Int>(topology.river.waterTiles);
        sortedWater.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        for (int i = 0; i < sortedWater.Count; i++)
        {
            sb.Append(sortedWater[i].x).Append(',').Append(sortedWater[i].y).Append(';');
        }
        sb.Append('\n');

        // 4. Bridges (sorted by bridgeId)
        sb.Append("BRIDGES|");
        var sortedBridges = new List<BridgeDefinition>(topology.bridges);
        sortedBridges.Sort((a, b) => a.bridgeId.CompareTo(b.bridgeId));
        for (int i = 0; i < sortedBridges.Count; i++)
        {
            var b = sortedBridges[i];
            sb.Append(b.bridgeId).Append(':')
              .Append(b.bankSouth.x).Append(',').Append(b.bankSouth.y).Append("->")
              .Append(b.bankNorth.x).Append(',').Append(b.bankNorth.y).Append(';');
        }
        sb.Append('\n');

        // 5. Resources (sorted by MapEntityId value)
        sb.Append("RESOURCES|");
        var sortedResources = new List<ResourceNodeData>(economy.resources);
        sortedResources.Sort((a, b) => string.Compare(a.entityId.value, b.entityId.value, StringComparison.Ordinal));
        for (int i = 0; i < sortedResources.Count; i++)
        {
            var r = sortedResources[i];
            sb.Append(r.entityId.value).Append(':')
              .Append(r.resourceType).Append(':')
              .Append(r.tile.x).Append(',').Append(r.tile.y).Append(':')
              .Append(r.initialAmount).Append(';');
        }
        sb.Append('\n');

        // 6. Obelisk
        sb.Append("OBELISK|");
        if (economy.obelisk != null)
        {
            sb.Append(economy.obelisk.tile.x).Append(',').Append(economy.obelisk.tile.y);
        }
        sb.Append('\n');

        // 7. Semantic Zones (sorted by zoneId)
        sb.Append("ZONES|");
        var sortedZones = new List<SemanticZoneDefinition>(economy.semanticZones);
        sortedZones.Sort((a, b) => string.Compare(a.zoneId, b.zoneId, StringComparison.Ordinal));
        for (int i = 0; i < sortedZones.Count; i++)
        {
            var z = sortedZones[i];
            sb.Append(z.zoneId).Append(':')
              .Append(z.anchorTile.x).Append(',').Append(z.anchorTile.y).Append(';');
        }
        sb.Append('\n');

        // Compute SHA-256
        using (var sha256 = SHA256.Create())
        {
            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] hashBytes = sha256.ComputeHash(bytes);
            var hashSb = new StringBuilder(64);
            for (int i = 0; i < hashBytes.Length; i++)
            {
                hashSb.Append(hashBytes[i].ToString("x2"));
            }
            return hashSb.ToString();
        }
    }
}
