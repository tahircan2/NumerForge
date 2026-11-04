using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hypotheses: up to two match modifiers (hypotheses.json) that scale a few global stats for both players. The host chooses
/// them in the lobby (bit i = hypotheses.json entry i) and sends the mask with the lobby state; every machine reads the same
/// multipliers, and only the host simulates anything with them (host-authoritative).
/// </summary>
public static class MatchModifiers
{
    public const int MaxActive = 2;

    public static int Mask { get; private set; }
    public static float Production { get; private set; } = 1f;
    public static float Gather { get; private set; } = 1f;
    public static float Vision { get; private set; } = 1f;
    public static float UnitSpeed { get; private set; } = 1f;
    public static float UnitHp { get; private set; } = 1f;
    public static float NodeAmount { get; private set; } = 1f;
    public static int StartFood { get; private set; }
    public static int StartWood { get; private set; }
    public static int StartGold { get; private set; }
    public static bool Active => Mask != 0;
    public static event Action Changed;

    /// <summary>Applies a mask; bits past the list and beyond <see cref="MaxActive"/> are dropped (lowest bits win).</summary>
    public static void Set(int mask)
    {
        var defs = GameData.Hypotheses;
        int clean = 0, count = 0;
        for (int i = 0; i < defs.Count && i < 30 && count < MaxActive; i++)
            if ((mask & (1 << i)) != 0) { clean |= 1 << i; count++; }
        if (clean == Mask && (clean != 0 || Production == 1f)) return;
        Mask = clean;
        Production = Gather = Vision = UnitSpeed = UnitHp = NodeAmount = 1f;
        StartFood = StartWood = StartGold = 0;
        for (int i = 0; i < defs.Count && i < 30; i++)
        {
            if ((clean & (1 << i)) == 0) continue;
            var d = defs[i];
            Production *= d.production; Gather *= d.gather; Vision *= d.vision; UnitSpeed *= d.unitSpeed; UnitHp *= d.unitHp; NodeAmount *= d.nodeAmount;
            StartFood += d.startFood; StartWood += d.startWood; StartGold += d.startGold;
        }
        Changed?.Invoke();
    }

    public static int Count(int mask) { int n = 0; for (; mask != 0; mask &= mask - 1) n++; return n; }

    /// <summary>Starting stock after the hypotheses, never below zero.</summary>
    public static int Start(int baseAmount, int bonus) => Mathf.Max(0, baseAmount + bonus);

    public static IEnumerable<GameData.HypothesisDef> ActiveDefs()
    {
        var defs = GameData.Hypotheses;
        for (int i = 0; i < defs.Count && i < 30; i++) if ((Mask & (1 << i)) != 0) yield return defs[i];
    }

    public static string Name(GameData.HypothesisDef d) => GameSettings.Language == 0 && !string.IsNullOrEmpty(d.nameTr) ? d.nameTr : d.name;
    public static string Description(GameData.HypothesisDef d) => GameSettings.Language == 0 && !string.IsNullOrEmpty(d.descriptionTr) ? d.descriptionTr : d.description;

    /// <summary>Short HUD text: "Blitz Teoremi + Yoğun Sis", empty without hypotheses.</summary>
    public static string Badge()
    {
        var names = new List<string>();
        foreach (var d in ActiveDefs()) names.Add(Name(d));
        return string.Join(" + ", names);
    }

    /// <summary>The daily challenge: the same two hypotheses and map seed for everyone on a UTC date.</summary>
    public static int DailyMask(DateTime utcDate)
    {
        int n = Mathf.Min(30, GameData.Hypotheses.Count);
        if (n < 2) return n;
        int day = (int)(utcDate.Date - new DateTime(2026, 1, 1)).TotalDays;
        int pair = Mod(day, n * (n - 1) / 2);
        int a = 0;
        while (pair >= n - a - 1)
        {
            pair -= n - a - 1;
            a++;
        }
        int b = a + 1 + pair;
        return (1 << a) | (1 << b);
    }

    public static uint DailySeed(DateTime utcDate) => (uint)(10000 + (utcDate.Date - new DateTime(2026, 1, 1)).TotalDays);

    private static int Mod(int x, int m) => ((x % m) + m) % m;
}
