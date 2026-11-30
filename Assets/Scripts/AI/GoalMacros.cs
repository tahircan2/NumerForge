using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>T3.3: a GOAL action names only a goal-level macro (operations.json "macro"). The host compiles it into
/// plain actions; units, target and tile come from the player's own state and fog here, never from the model.</summary>
public static class GoalMacros
{
    /// <summary>The plan's actions with every GOAL replaced by its compiled actions. A goal the host cannot fill
    /// (unknown, no target known, no units) stays a GOAL action, which the validator rejects with the cause.</summary>
    public static List<ActionData> Expand(List<ActionData> actions, string team)
    {
        if (actions == null || !actions.Exists(a => a != null && a.actionType == "GOAL")) return actions;
        var output = new List<ActionData>();
        foreach (var action in actions)
        {
            if (action == null || action.actionType != "GOAL") { output.Add(action); continue; }
            var compiled = Compile(action, team, out string failure);
            if (compiled == null) { action.description = failure; output.Add(action); }
            else output.AddRange(compiled);
        }
        return output;
    }

    /// <summary>The panel's view of Expand without host state: one row per step Compile emits, paired with its GOAL
    /// (null for a plain action or a lone MOVE_GROUP). With expand false every GOAL stays one row, as when it could not be filled.</summary>
    public static List<(ActionData step, ActionData goal)> ReportRows(List<ActionData> actions, bool expand)
    {
        var rows = new List<(ActionData step, ActionData goal)>();
        if (actions == null) return rows;
        foreach (var a in actions)
        {
            var def = expand && a != null && a.actionType == "GOAL" ? GameData.GetMacro(a.goal) : null;
            if (def == null) rows.Add((a, null));
            else if (string.IsNullOrEmpty(def.build)) rows.Add((new ActionData { actionType = "MOVE_GROUP", description = a.description }, null));
            else
            {
                rows.Add((Step(new ActionData { actionType = "BUILD", buildingType = def.build }, null), a));
                if (def.workers > 0) rows.Add((Step(new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = def.workers }, null), a));
            }
        }
        return rows;
    }

    private static List<ActionData> Compile(ActionData goal, string team, out string failure)
    {
        failure = null;
        var def = GameData.GetMacro(goal.goal);
        var gm = GridManager.Instance;
        if (def == null) { failure = $"unknown goal '{goal.goal}'"; return null; }
        if (gm == null) { failure = "no map"; return null; }
        int w = gm.gridSizeX, h = gm.gridSizeY;
        float cell = gm.nodeRadius * 2f;
        string why = string.IsNullOrEmpty(goal.reason) ? def.name : goal.reason;

        if (!string.IsNullOrEmpty(def.build))
        {
            var site = new UnityLiveStateBridge.BuildSiteDto { tiles = new List<UnityLiveStateBridge.BuildTileDto>() };
            var type = (BuildingType)Enum.Parse(typeof(BuildingType), def.build);
            UnityLiveStateBridge.AddCampTiles(site, team, GameData.GetBuilding(type).footprintTiles, w, h, cell);
            if (site.tiles.Count == 0) { failure = $"{def.name}: no explored resource without a drop-off"; return null; }
            var tile = new Vector2Int(site.tiles[0].x, site.tiles[0].y);
            var list = new List<ActionData> { Step(new ActionData { actionType = "BUILD", buildingType = def.build, targetTile = tile }, why) };
            if (def.workers > 0)
                list.Add(Step(new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = def.workers, targetTile = tile }, why));
            return list;
        }

        Building target = NearestKnownEnemyBuilding(team, def.targetBuildings);
        if (target == null) { failure = $"{def.name}: no known enemy {string.Join("/", def.targetBuildings)}"; return null; }
        var types = new HashSet<string>(def.units);
        var army = new List<Unit>();
        foreach (var u in UnityEngine.Object.FindObjectsByType<Unit>())
            if (u != null && !u.IsDead && u.teamId == team && types.Contains(u.unitType.ToString())) army.Add(u);
        if (army.Count == 0) { failure = $"{def.name}: no {string.Join("/", def.units)} to send"; return null; }
        Vector3 at = target.transform.position;
        army.Sort((a, b) => Flat(a.transform.position, at).CompareTo(Flat(b.transform.position, at)));
        if (def.maxUnits > 0 && army.Count > def.maxUnits) army.RemoveRange(def.maxUnits, army.Count - def.maxUnits);
        return new List<ActionData> { Step(new ActionData { actionType = "MOVE_GROUP", unitIds = army.ConvertAll(u => u.unitId),
            targetTile = CoordinateUtility.WorldToGrid(at, w, h, cell) }, why) };
    }

    // Same "known" as NetworkedActionRequest.KnownEnemyBuildingAt: seen now or remembered from the last sighting.
    private static Building NearestKnownEnemyBuilding(string team, string[] wanted)
    {
        var seen = FogOfWarManager.Instance != null ? FogOfWarManager.Instance.LastSeenBuildings(team) : null;
        Vector3 home = Vector3.zero;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsDestroyed && b.teamId == team && b.buildingType == BuildingType.TownCenter) home = b.transform.position;
        foreach (var name in wanted)
        {
            Building best = null;
            foreach (var b in FogOfWarManager.RegisteredBuildings)
            {
                if (b == null || b.IsDestroyed || string.IsNullOrEmpty(b.teamId) || b.teamId == team || b.buildingType.ToString() != name) continue;
                if (!VisibilityService.IsBuildingVisible(team, b) && (seen == null || !seen.ContainsKey(b.buildingId))) continue;
                if (best == null || Flat(b.transform.position, home) < Flat(best.transform.position, home)) best = b;
            }
            if (best != null) return best;
        }
        return null;
    }

    private static ActionData Step(ActionData a, string reason) { a.reason = reason; a.Normalize(); return a; }
    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
