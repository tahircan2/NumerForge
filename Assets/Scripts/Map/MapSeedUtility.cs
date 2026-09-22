using System;
using System.Text;

/// <summary>
/// Section 11 & 109: Sub-seed derivation and stable hashing.
/// Isolates random streams so changes to one subsystem (e.g. decoration)
/// do not affect another (e.g. resources or spawns).
/// </summary>
public static class MapSeedUtility
{
    private const uint FNVOffsetBasis = 2166136261u;
    private const uint FNVPrime = 16777619u;

    /// <summary>
    /// Computes deterministic 32-bit FNV-1a hash of a master seed and a stream name.
    /// </summary>
    public static uint DeriveSubSeed(uint masterSeed, string streamName)
    {
        uint hash = FNVOffsetBasis;

        // Hash the 4 bytes of the master seed
        hash = (hash ^ (masterSeed & 0xFF)) * FNVPrime;
        hash = (hash ^ ((masterSeed >> 8) & 0xFF)) * FNVPrime;
        hash = (hash ^ ((masterSeed >> 16) & 0xFF)) * FNVPrime;
        hash = (hash ^ ((masterSeed >> 24) & 0xFF)) * FNVPrime;

        // Hash the stream name bytes
        if (!string.IsNullOrEmpty(streamName))
        {
            byte[] bytes = Encoding.UTF8.GetBytes(streamName);
            for (int i = 0; i < bytes.Length; i++)
            {
                hash = (hash ^ bytes[i]) * FNVPrime;
            }
        }

        // Prevent 0 seed
        return hash == 0 ? 0x9E3779B9u : hash;
    }

    public static uint GetTerrainSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Terrain");
    public static uint GetRiverSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "River");
    public static uint GetSpawnSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Spawn");
    public static uint GetResourceSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Resource");
    public static uint GetObeliskSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Obelisk");
    public static uint GetDecorationSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Decoration");
    public static uint GetWeatherSeed(uint masterSeed) => DeriveSubSeed(masterSeed, "Weather");
}
