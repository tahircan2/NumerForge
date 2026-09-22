using System;
using System.Collections.Generic;

/// <summary>
/// Section 10 & 109: Deterministic PRNG with zero dependency on UnityEngine.Random global state.
/// Implements a high-quality, reproducible XorShift32 / SplitMix32 algorithm.
/// Guarantees identical generation sequence across all platforms and execution environments.
/// </summary>
public class MapPRNG
{
    private uint state;

    public MapPRNG(uint seed)
    {
        // Avoid state = 0 for XorShift
        state = seed == 0 ? 0x85EBCA6Bu : seed;
        // Warm up state
        NextUInt();
        NextUInt();
    }

    /// <summary>
    /// Generates next pseudo-random unsigned 32-bit integer.
    /// </summary>
    public uint NextUInt()
    {
        uint x = state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        state = x;
        return state;
    }

    /// <summary>
    /// Returns integer in [minInclusive, maxExclusive).
    /// </summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (minInclusive >= maxExclusive)
        {
            return minInclusive;
        }

        uint range = (uint)(maxExclusive - minInclusive);
        return (int)(minInclusive + (NextUInt() % range));
    }

    /// <summary>
    /// Returns floating-point value in [0.0, 1.0).
    /// </summary>
    public float NextFloat()
    {
        return (NextUInt() & 0x00FFFFFF) / 16777216.0f;
    }

    /// <summary>
    /// Returns floating-point value in [minInclusive, maxInclusive].
    /// </summary>
    public float NextFloat(float minInclusive, float maxInclusive)
    {
        return minInclusive + (maxInclusive - minInclusive) * NextFloat();
    }

    /// <summary>
    /// Returns true or false with 50% probability.
    /// </summary>
    public bool NextBool()
    {
        return (NextUInt() & 1) == 1;
    }

    /// <summary>
    /// Deterministic Fisher-Yates shuffle for any IList<T>.
    /// </summary>
    public void Shuffle<T>(IList<T> list)
    {
        if (list == null || list.Count <= 1) return;
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = NextInt(0, i + 1);
            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
    }
}
