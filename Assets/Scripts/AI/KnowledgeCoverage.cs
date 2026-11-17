using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI-UNC-01: how much the player themself knows, shown under each adviser reply. Deterministic and local: it reads
/// only that player's own fog grid and what they currently see, never hidden enemy state, and no model is involved.
/// It is not a success estimate for a plan.
/// </summary>
public static class KnowledgeCoverage
{
    public const int MaxUnknowns = 3;
    // Display threshold, not game data: a zone explored below this share is listed as unknown.
    private const int BarelyExploredPercent = 25;

    public enum EnemyBase { Visible, Remembered, NeverSeen }

    public struct Zone
    {
        public string id;
        public RectInt bounds;
    }

    /// <summary>Share of tiles in <paramref name="area"/> (clipped to the map) the player has ever seen, 0-100.</summary>
    public static int ExploredPercent(Func<int, int, bool> explored, int sizeX, int sizeY, RectInt area)
    {
        int seen = 0, total = 0;
        for (int x = Mathf.Max(0, area.xMin); x < Mathf.Min(sizeX, area.xMax); x++)
            for (int y = Mathf.Max(0, area.yMin); y < Mathf.Min(sizeY, area.yMax); y++)
            {
                total++;
                if (explored(x, y)) seen++;
            }
        return total == 0 ? 0 : Mathf.RoundToInt(100f * seen / total);
    }

    /// <summary>Catalog keys and arguments of the unknowns, most important first, at most <see cref="MaxUnknowns"/>.</summary>
    public static List<(string key, object[] args)> Unknowns(Func<int, int, bool> explored, int sizeX, int sizeY,
        IEnumerable<Zone> zones, EnemyBase enemyBase, bool enemyUnitVisible, float baseSeenSecondsAgo = -1f)
    {
        var lines = new List<(string, object[])>();
        if (enemyBase == EnemyBase.NeverSeen) lines.Add(("ai.unknown.base_never", new object[0]));
        else if (enemyBase == EnemyBase.Remembered && baseSeenSecondsAgo >= 0f)
        {
            int s = Mathf.FloorToInt(baseSeenSecondsAgo);
            lines.Add(("ai.unknown.base_seen", new object[] { s / 60, s % 60 }));
        }
        else if (enemyBase == EnemyBase.Remembered) lines.Add(("ai.unknown.base_stale", new object[0]));
        if (!enemyUnitVisible) lines.Add(("ai.unknown.no_enemy", new object[0]));
        var barely = new List<(int percent, string id)>();
        foreach (var zone in zones ?? new Zone[0])
        {
            int percent = ExploredPercent(explored, sizeX, sizeY, zone.bounds);
            if (percent < BarelyExploredPercent) barely.Add((percent, zone.id));
        }
        barely.Sort((a, b) => a.percent != b.percent ? a.percent.CompareTo(b.percent) : string.CompareOrdinal(a.id, b.id));
        foreach (var zone in barely)
        {
            if (lines.Count >= MaxUnknowns) break;
            lines.Add(("ai.unknown.zone", new object[] { zone.id, zone.percent }));
        }
        return lines.Count > MaxUnknowns ? lines.GetRange(0, MaxUnknowns) : lines;
    }

    /// <summary>The line for <paramref name="team"/> in the running match, or "" when there is no fog grid.</summary>
    public static string Line(string team)
    {
        var fog = FogOfWarManager.Instance;
        if (fog == null || string.IsNullOrEmpty(team) || fog.SizeX <= 0) return "";
        Func<int, int, bool> explored = (x, y) => fog.GetTileState(team, x, y) != FogState.Unexplored;
        var zones = new List<Zone>();
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context != null && context.Economy != null && context.Economy.semanticZones != null)
            foreach (var z in context.Economy.semanticZones) zones.Add(new Zone { id = z.zoneId, bounds = z.bounds });

        bool enemyUnit = false;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsGarrisoned && !Same(u.teamId, team) && VisibilityService.IsEnemyVisible(team, u.transform.position))
            { enemyUnit = true; break; }
        var enemyBase = EnemyBase.NeverSeen;
        float lastSeen = float.MinValue;
        foreach (var seen in fog.LastSeenBuildings(team).Values)
        {
            enemyBase = EnemyBase.Remembered; // any enemy building counts: a scouted Tower is not "never seen"
            lastSeen = Mathf.Max(lastSeen, seen.seenAt);
        }
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsDestroyed && !string.IsNullOrEmpty(b.teamId) && !Same(b.teamId, team)
                && VisibilityService.IsBuildingVisible(team, b))
                enemyBase = EnemyBase.Visible;

        int whole = ExploredPercent(explored, fog.SizeX, fog.SizeY, new RectInt(0, 0, fog.SizeX, fog.SizeY));
        var parts = new List<string>();
        float seenAgo = enemyBase == EnemyBase.Remembered ? Time.time - lastSeen : -1f;
        foreach (var (key, args) in Unknowns(explored, fog.SizeX, fog.SizeY, zones, enemyBase, enemyUnit, seenAgo))
        {
            if (key == "ai.unknown.zone") args[0] = UiText.Translate((string)args[0]);  // zone id -> its name
            parts.Add(UiText.Format(key, args));
        }
        string line = UiText.Format("ai.coverage", whole);
        return parts.Count == 0 ? line : line + " · " + UiText.Format("ai.unknowns", string.Join("; ", parts));
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
