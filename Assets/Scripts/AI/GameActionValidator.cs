using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// GameActionValidator — Section 63
/// Single authoritative validator for AI-proposed actions.
///
/// Two-layer validation (Section 62):
///   Layer 1: JSON Schema (Python-side, action_plan.schema.json)
///   Layer 2: THIS CLASS — gameplay semantic validation
///
/// Called BEFORE Photon execution and AFTER human approval.
/// Atomic validation: validate all actions first; execute only if ALL pass (Section 64.2).
/// </summary>
public class GameActionValidator : MonoBehaviour
{
    // ── Rejection reason codes (Section 63) ──────────────────────────────
    public static class RejectionReason
    {
        public const string UnknownAction           = "UNKNOWN_ACTION";
        public const string InvalidCount            = "INVALID_COUNT";
        public const string InsufficientResources   = "INSUFFICIENT_RESOURCES";
        public const string RequiredBuildingMissing = "REQUIRED_BUILDING_MISSING";
        public const string PopulationCapExceeded   = "POPULATION_CAP_EXCEEDED";
        public const string TechnologyLocked        = "TECHNOLOGY_LOCKED";
        public const string TargetNotFound          = "TARGET_NOT_FOUND";
        public const string TargetNotVisible        = "TARGET_NOT_VISIBLE";
        public const string TargetNotOwned          = "TARGET_NOT_OWNED";
        public const string CooldownActive          = "COOLDOWN_ACTIVE";
        public const string InvalidOperationParam   = "INVALID_OPERATION_PARAMETER";
        public const string StalePlan               = "STALE_PLAN";
        public const string NotAuthorized           = "NOT_AUTHORIZED";
        public const string InvalidBuildLocation    = "INVALID_BUILD_LOCATION";
    }

    // ── Validation result ─────────────────────────────────────────────────
    public struct ValidationResult
    {
        public bool IsValid;
        public string RejectionCode;
        public string Message;

        public static ValidationResult Ok() =>
            new ValidationResult { IsValid = true };

        public static ValidationResult Fail(string code, string message) =>
            new ValidationResult { IsValid = false, RejectionCode = code, Message = message };
    }

    // ── Request Idempotency & Double Approval Protection (Section 130, 152 & Gate A12) ──
    private static readonly HashSet<string> ExecutedPlanIds = new HashSet<string>();

    public static bool TryRegisterPlanExecution(string planId, string matchId = "DEFAULT_MATCH", string playerId = "Player1")
    {
        if (string.IsNullOrEmpty(planId)) return true;
        string scopedKey = $"{matchId}:{playerId}:{planId}";
        lock (ExecutedPlanIds)
        {
            if (ExecutedPlanIds.Contains(scopedKey))
            {
                return false; // Duplicate execution prevented!
            }
            ExecutedPlanIds.Add(scopedKey);
            return true;
        }
    }

    public static void ResetPlanExecutionHistory()
    {
        lock (ExecutedPlanIds)
        {
            ExecutedPlanIds.Clear();
        }
    }

    public static void ResetMatchExecutionHistory(string matchId)
    {
        if (string.IsNullOrEmpty(matchId)) return;
        lock (ExecutedPlanIds)
        {
            ExecutedPlanIds.RemoveWhere(k => k.StartsWith($"{matchId}:"));
        }
    }

    // ── Allowed action types whitelist ────────────────────────────────────
    private static readonly HashSet<string> AllowedActionTypes = new HashSet<string>
    {
        "TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "CAST_OPERATION"
    };

    // Unit / building / technology / operation definitions all come from GameData (ai/rag/knowledge/*.json).

    /// <summary>Current authoritative state of a player, taken from PlayerEconomy.</summary>
    public static AuthoritativePlayerState GetCurrentAuthoritativeState(string playerId)
    {
        var eco = PlayerEconomy.Instance.GetEconomy(playerId);
        return new AuthoritativePlayerState
        {
            playerId = playerId,
            food = eco.food,
            wood = eco.wood,
            gold = eco.gold,
            currentPopulation = eco.currentPopulation,
            populationCap = eco.maxPopulation,
            currentAge = eco.currentAge,
            numberEssence = eco.numberEssence,
            researchedTechnologies = new List<string>(eco.researched)
        };
    }

    // Exact enum-name whitelist (Enum.TryParse would also accept numbers like "3").
    private static bool TryParseExact<T>(string s, out T value) where T : struct
    {
        value = default;
        return !string.IsNullOrEmpty(s) && Enum.IsDefined(typeof(T), s) && Enum.TryParse(s, out value);
    }

    private static bool CanAfford(AuthoritativePlayerState s, ResourceCost c, int times = 1) =>
        s.food >= c.food * times && s.wood >= c.wood * times && s.gold >= c.gold * times;

    private static void Spend(AuthoritativePlayerState s, ResourceCost c, int times = 1)
    {
        s.food -= c.food * times;
        s.wood -= c.wood * times;
        s.gold -= c.gold * times;
    }

    /// <summary>
    /// Validate a single AI action against the current authoritative player state.
    /// Section 62.2: gameplay semantic validation (resources, buildings, population, fog, etc.)
    /// </summary>
    public static ValidationResult Validate(
        Dictionary<string, object> action,
        AuthoritativePlayerState state,
        string playerId)
    {
        if (action == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Action dictionary is null");

        if (!action.TryGetValue("action_type", out object actionTypeObj) || actionTypeObj == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing action_type");

        string actionType = actionTypeObj.ToString();

        if (!AllowedActionTypes.Contains(actionType))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown action_type: '{actionType}'");

        state ??= GetCurrentAuthoritativeState(playerId);

        return actionType switch
        {
            "TRAIN_UNIT"     => ValidateTrainUnit(action, state, playerId),
            "BUILD"          => ValidateBuild(action, state, playerId),
            "MOVE_GROUP"     => ValidateMoveGroup(action, state, playerId),
            "RESEARCH"       => ValidateResearch(action, state, playerId),
            "CAST_OPERATION" => ValidateCastOperation(action, state, playerId),
            _ => ValidationResult.Fail(RejectionReason.UnknownAction, $"Unhandled action_type: '{actionType}'")
        };
    }

    /// <summary>
    /// Validate all actions in a plan atomically.
    /// Section 64.2: validate all -> execute all OR reject all (All-or-Nothing).
    /// Simulates resource consumption across actions so consecutive actions within the same plan cannot overspend.
    /// </summary>
    public static (bool AllValid, List<ValidationResult> Results) ValidatePlan(
        List<Dictionary<string, object>> actions,
        AuthoritativePlayerState state,
        string playerId)
    {
        var results = new List<ValidationResult>();

        if (actions == null || actions.Count == 0)
        {
            results.Add(ValidationResult.Fail(RejectionReason.UnknownAction, "Plan contains no actions"));
            return (false, results);
        }

        // Clone state so validation simulates resource deductions atomically across the plan
        AuthoritativePlayerState workingState = (state ?? GetCurrentAuthoritativeState(playerId)).Clone();

        foreach (var action in actions)
        {
            var result = Validate(action, workingState, playerId);
            results.Add(result);
        }

        bool allValid = results.TrueForAll(r => r.IsValid);
        return (allValid, results);
    }

    /// <summary>
    /// Typed overload for ActionData list (used by AiCommanderPanel).
    /// </summary>
    public static (bool AllValid, List<ValidationResult> Results) ValidatePlan(
        List<ActionData> actions,
        AuthoritativePlayerState state,
        string playerId)
    {
        var dictList = new List<Dictionary<string, object>>();
        if (actions != null)
        {
            foreach (var a in actions)
            {
                dictList.Add(ActionDataToDictionary(a));
            }
        }
        return ValidatePlan(dictList, state, playerId);
    }

    public static Dictionary<string, object> ActionDataToDictionary(ActionData a)
    {
        var d = new Dictionary<string, object>
        {
            ["action_type"] = a.actionType
        };
        if (!string.IsNullOrEmpty(a.unitType)) d["unit_type"] = a.unitType;
        if (a.count > 0) d["count"] = a.count;
        if (!string.IsNullOrEmpty(a.buildingType)) d["building_type"] = a.buildingType;
        d["target_tile"] = a.targetTile;
        if (a.unitIds != null && a.unitIds.Count > 0) d["unit_ids"] = a.unitIds;
        if (!string.IsNullOrEmpty(a.technologyId)) d["technology_id"] = a.technologyId;
        if (!string.IsNullOrEmpty(a.operationType)) d["operation_type"] = a.operationType;
        if (a.operationValue != 0) d["operation_value"] = a.operationValue;
        if (!string.IsNullOrEmpty(a.targetUnitId)) d["target_unit_id"] = a.targetUnitId;
        return d;
    }

    // ── TRAIN_UNIT ────────────────────────────────────────────────────────
    private static ValidationResult ValidateTrainUnit(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // 1. unit_type whitelist
        if (!action.TryGetValue("unit_type", out object unitTypeObj) || unitTypeObj == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing unit_type");
        string unitType = unitTypeObj.ToString();
        if (!TryParseExact(unitType, out UnitType ut))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown unit_type: '{unitType}'");

        // 2. count validation [1, 20] (action_plan.schema.json)
        if (!action.TryGetValue("count", out object countObj) || !int.TryParse(countObj.ToString(), out int count))
            return ValidationResult.Fail(RejectionReason.InvalidCount, "Missing or invalid count");
        if (count < 1 || count > 20)
            return ValidationResult.Fail(RejectionReason.InvalidCount, $"Count {count} out of range [1, 20]");

        var def = GameData.GetUnit(ut);

        // 3. Age / Technology gate check
        if (state.currentAge < def.minAge)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Unit '{unitType}' requires Age {def.minAge} (player is Age {state.currentAge})");

        // 4. Required Building check + free production queue slots (a partially executed plan would break atomicity)
        if (!TryParseExact(def.trainedAt, out BuildingType producer) || !PlayerEconomy.TeamHasBuilding(playerId, producer))
            return ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"Missing required building '{def.trainedAt}' for unit '{unitType}'");

        int freeSlots = 0;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b != null && !b.IsDestroyed && b.teamId == playerId && b.buildingType == producer)
                freeSlots += Mathf.Max(0, GameData.Constants.productionQueueLimit - b.QueueCount);
        }
        if (count > freeSlots)
            return ValidationResult.Fail(RejectionReason.InvalidCount, $"Only {freeSlots} free {producer} queue slot(s) for {count}x {unitType}");

        // 5. Population cap check
        int totalPop = def.populationCost * count;
        if (state.currentPopulation + totalPop > state.populationCap)
            return ValidationResult.Fail(RejectionReason.PopulationCapExceeded, $"Pop cap exceeded: {state.currentPopulation} + {totalPop} > {state.populationCap}");

        // 6. Resources check
        if (!CanAfford(state, def.cost, count))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources for {count}x {unitType}. Needed: {GameData.FormatCost(def.cost)} each, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        // Deduct from working state for atomic multi-action plans
        Spend(state, def.cost, count);
        state.currentPopulation += totalPop;

        return ValidationResult.Ok();
    }

    // ── BUILD ─────────────────────────────────────────────────────────────
    private static ValidationResult ValidateBuild(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // 1. building_type whitelist
        if (!action.TryGetValue("building_type", out object btypeObj) || btypeObj == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing building_type");
        string btype = btypeObj.ToString();
        if (!TryParseExact(btype, out BuildingType bt))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown building_type: '{btype}'");

        var bDef = GameData.GetBuilding(bt);
        if (bDef.isStartingBuilding)
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"'{btype}' is a starting building and cannot be constructed");

        // 2. target_tile coordinates parse
        if (!action.TryGetValue("target_tile", out object tileObj) || tileObj == null)
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, "Missing target_tile");

        if (!TryParseTile(tileObj, out Vector2Int tile))
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Invalid target_tile format: '{tileObj}'");

        // 3. Map bounds check (Section 39, Section 118)
        int mapW = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX : 112;
        int mapH = (GridManager.Instance != null) ? GridManager.Instance.gridSizeY : 112;

        if (!CoordinateUtility.IsInBounds(tile, mapW, mapH))
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Target tile ({tile.x}, {tile.y}) out of map bounds [0..{mapW}, 0..{mapH}]");

        // Section 8 & 66: Owned Territory / Region Check
        if (GridManager.Instance != null && GridManager.Instance.Context != null && GridManager.Instance.Context.Topology != null)
        {
            int pIndex = (playerId == "Player2") ? 1 : 0;
            if (!GridManager.Instance.Context.Topology.IsInsideOwnedBuildRegion(tile, pIndex))
            {
                return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Target tile ({tile.x}, {tile.y}) is outside {playerId}'s owned build region");
            }
        }

        // 4. Building Footprint & Obstruction check (Section 118, footprint from buildings.json)
        int footprintSize = bDef.footprintTiles;
        int halfFp = footprintSize / 2;

        for (int fx = tile.x - halfFp; fx <= tile.x + (footprintSize - 1 - halfFp); fx++)
        {
            for (int fy = tile.y - halfFp; fy <= tile.y + (footprintSize - 1 - halfFp); fy++)
            {
                if (!CoordinateUtility.IsInBounds(fx, fy, mapW, mapH))
                    return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Building footprint cell ({fx}, {fy}) extends out of map bounds");

                if (GridManager.Instance != null)
                {
                    Node fpNode = GridManager.Instance.GetNode(fx, fy);
                    if (fpNode == null || !fpNode.isWalkable)
                        return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Building footprint cell ({fx}, {fy}) is obstructed or unwalkable");

                    if (fpNode.terrainType == TerrainType.Water)
                        return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Building footprint cell ({fx}, {fy}) cannot be placed on water");

                    if (fpNode.terrainType == TerrainType.Bridge)
                        return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Building footprint cell ({fx}, {fy}) cannot block bridge crossing");
                }
            }
        }

        // 5. Age gating & prerequisite buildings
        if (state.currentAge < bDef.minAge)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Building '{btype}' requires Age {bDef.minAge} (player is Age {state.currentAge})");

        if (bDef.prerequisites != null)
        {
            foreach (string p in bDef.prerequisites)
            {
                if (TryParseExact(p, out BuildingType req) && !PlayerEconomy.TeamHasBuilding(playerId, req))
                    return ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"Building '{btype}' requires a {p}");
            }
        }

        // 6. Resource check
        if (!CanAfford(state, bDef.cost))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources for '{btype}'. Needed: {GameData.FormatCost(bDef.cost)}, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        // Deduct from working state
        Spend(state, bDef.cost);

        return ValidationResult.Ok();
    }

    // ── MOVE_GROUP ────────────────────────────────────────────────────────
    private static ValidationResult ValidateMoveGroup(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        if (!action.TryGetValue("unit_ids", out object idsObj) || idsObj == null)
            return ValidationResult.Fail(RejectionReason.TargetNotFound, "Missing unit_ids");

        List<string> unitIds = ExtractStringList(idsObj);
        if (unitIds.Count == 0)
            return ValidationResult.Fail(RejectionReason.TargetNotFound, "unit_ids list is empty");

        Unit[] allUnits = Object.FindObjectsByType<Unit>();
        foreach (string id in unitIds)
        {
            Unit foundUnit = null;
            if (allUnits != null)
            {
                foreach (var u in allUnits)
                {
                    if (u.unitId == id || u.name == id)
                    {
                        foundUnit = u;
                        break;
                    }
                }
            }

            if (foundUnit == null)
                return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Unit '{id}' not found on battlefield");

            if (foundUnit.IsDead)
                return ValidationResult.Fail(RejectionReason.StalePlan, $"Unit '{id}' is dead on battlefield (stale target)");

            if (foundUnit.teamId != playerId)
                return ValidationResult.Fail(RejectionReason.NotAuthorized, $"Unit '{id}' is owned by '{foundUnit.teamId}', not '{playerId}'");
        }

        // Target Destination Validation (Section 38 & 128)
        Vector2Int targetTile = Vector2Int.zero;
        bool hasTarget = false;

        if (action.TryGetValue("target_tile", out object tileObj) && tileObj != null)
        {
            if (TryParseTile(tileObj, out targetTile))
            {
                hasTarget = true;
            }
        }
        else if (action.TryGetValue("target_zone", out object zoneObj) && zoneObj != null)
        {
            string zoneId = zoneObj.ToString();
            if (GridManager.Instance != null && GridManager.Instance.Context != null && GridManager.Instance.Context.Economy != null)
            {
                if (SemanticZoneResolver.TryResolveAnchor(zoneId, GridManager.Instance.Context.Economy.semanticZones, out Vector2Int anchor))
                {
                    targetTile = anchor;
                    hasTarget = true;
                }
                else
                {
                    return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Semantic zone '{zoneId}' not found on dynamic map");
                }
            }
            else
            {
                // Fallback default semantic zones: dynamic map center (Section 37, 128 & G14)
                hasTarget = true;
                int defaultW = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX : 112;
                int defaultH = (GridManager.Instance != null) ? GridManager.Instance.gridSizeY : 112;
                targetTile = new Vector2Int(defaultW / 2, defaultH / 2);
            }
        }

        if (hasTarget)
        {
            int mapW = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX : 112;
            int mapH = (GridManager.Instance != null) ? GridManager.Instance.gridSizeY : 112;

            if (!CoordinateUtility.IsInBounds(targetTile, mapW, mapH))
                return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Destination ({targetTile.x}, {targetTile.y}) is out of map bounds");

            if (GridManager.Instance != null)
            {
                Node destNode = GridManager.Instance.GetNode(targetTile.x, targetTile.y);
                if (destNode != null && !destNode.isWalkable && destNode.terrainType == TerrainType.Water)
                    return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Destination ({targetTile.x}, {targetTile.y}) is impassable water");
            }
        }

        return ValidationResult.Ok();
    }

    // ── RESEARCH ──────────────────────────────────────────────────────────
    private static ValidationResult ValidateResearch(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        if (!action.TryGetValue("technology_id", out object techObj) || techObj == null)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, "Missing technology_id");

        string techId = techObj.ToString();
        if (string.IsNullOrWhiteSpace(techId))
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, "technology_id cannot be blank");

        // 1. Definition check (key, id, name or alias from technologies.json)
        var tDef = GameData.FindTechnology(techId);
        if (tDef == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown technology: '{techId}'");

        state.researchedTechnologies ??= new List<string>();

        // 2. Already researched check
        if (state.researchedTechnologies.Contains(tDef.key) || (tDef.IsAge && state.currentAge >= tDef.age))
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Technology '{tDef.key}' is already researched");

        // 3. Age check: an age needs the previous age, a technology needs its age
        int neededAge = tDef.IsAge ? tDef.age - 1 : tDef.age;
        if (tDef.IsAge ? state.currentAge != neededAge : state.currentAge < neededAge)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"'{tDef.key}' requires Age {neededAge} (player is Age {state.currentAge})");

        // 4. Prerequisites: owned buildings or researched technologies
        if (tDef.prerequisites != null)
        {
            foreach (string p in tDef.prerequisites)
            {
                bool met = TryParseExact(p, out BuildingType req) ? PlayerEconomy.TeamHasBuilding(playerId, req) : state.researchedTechnologies.Contains(p);
                if (!met)
                    return ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"'{tDef.key}' requires {p}");
            }
        }

        // 5. Resource check
        if (!CanAfford(state, tDef.cost))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources to research '{tDef.key}'. Needed: {GameData.FormatCost(tDef.cost)}, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        Spend(state, tDef.cost);
        state.researchedTechnologies.Add(tDef.key);
        if (tDef.IsAge)
        {
            state.currentAge = tDef.age;
            state.populationCap = Mathf.Max(state.populationCap, tDef.populationCap);
        }

        return ValidationResult.Ok();
    }

    // ── CAST_OPERATION ────────────────────────────────────────────────────
    private static ValidationResult ValidateCastOperation(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // 1. operation_type whitelist
        if (!action.TryGetValue("operation_type", out object opTypeObj) || opTypeObj == null)
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing operation_type");

        string opType = opTypeObj.ToString();
        var opDef = GameData.GetOperation(opType);
        if (opDef == null || opDef.name != opType)
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown operation_type: '{opType}'");

        // 2. Age & cooldown check
        if (state.currentAge < opDef.age)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Operation '{opType}' requires Age {opDef.age} (player is Age {state.currentAge})");

        if (action.TryGetValue("on_cooldown", out object cdObj) && cdObj is bool isCd && isCd)
            return ValidationResult.Fail(RejectionReason.CooldownActive, $"Operation '{opType}' is currently on cooldown");

        // 3. Target unit: exists, alive, correct side (operations.json "target"), visible if enemy
        if (!action.TryGetValue("target_unit_id", out object targetObj) || targetObj == null || string.IsNullOrEmpty(targetObj.ToString()))
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Operation '{opType}' needs a target_unit_id");

        string targetId = targetObj.ToString();
        Unit targetUnit = null;
        foreach (var u in Object.FindObjectsByType<Unit>())
        {
            if (u != null && (u.unitId == targetId || u.name == targetId))
            {
                targetUnit = u;
                break;
            }
        }

        if (targetUnit == null)
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Target unit '{targetId}' not found");

        if (targetUnit.IsDead)
            return ValidationResult.Fail(RejectionReason.StalePlan, $"Target unit '{targetId}' is already dead (stale target)");

        bool isEnemy = targetUnit.teamId != playerId;
        if (isEnemy != (opDef.target == "enemy"))
            return ValidationResult.Fail(RejectionReason.TargetNotOwned, $"Operation '{opType}' must target a {opDef.target} unit");

        if (isEnemy && !VisibilityService.IsEnemyVisible(playerId, targetUnit.transform.position))
            return ValidationResult.Fail(RejectionReason.TargetNotVisible, $"Enemy target unit '{targetId}' is hidden in fog of war");

        // 4. Parameter range check (operations.json paramMin..paramMax; 0..0 = no parameter)
        int opVal = 0;
        if (action.TryGetValue("operation_value", out object valObj) && valObj != null && !int.TryParse(valObj.ToString(), out opVal))
            return ValidationResult.Fail(RejectionReason.InvalidOperationParam, $"Operation {opType} parameter '{valObj}' is not an integer");

        bool paramOk = opDef.paramMax == 0 ? opVal == 0 : (opVal >= opDef.paramMin && opVal <= opDef.paramMax);
        if (!paramOk)
            return ValidationResult.Fail(RejectionReason.InvalidOperationParam,
                opDef.paramMax == 0 ? $"Operation {opType} takes no parameter" : $"Operation {opType} parameter {opVal} out of range [{opDef.paramMin}, {opDef.paramMax}]");

        // 5. Essence cost check
        int essenceCost = opDef.essenceCost;
        if (state.numberEssence < essenceCost)
            return ValidationResult.Fail(RejectionReason.InsufficientResources, $"Insufficient essence ({state.numberEssence} < {essenceCost}) for {opType}");

        state.numberEssence -= essenceCost;
        return ValidationResult.Ok();
    }

    // ── Coordinate & List Parsing Helpers ─────────────────────────────────
    private static bool TryParseTile(object tileObj, out Vector2Int tile)
    {
        tile = Vector2Int.zero;
        if (tileObj == null) return false;

        if (tileObj is Vector2Int v2i)
        {
            tile = v2i;
            return true;
        }
        if (tileObj is Vector2 v2)
        {
            tile = new Vector2Int(Mathf.RoundToInt(v2.x), Mathf.RoundToInt(v2.y));
            return true;
        }
        if (tileObj is System.Collections.IDictionary dict)
        {
            object xVal = dict.Contains("x") ? dict["x"] : (dict.Contains("X") ? dict["X"] : null);
            object yVal = dict.Contains("y") ? dict["y"] : (dict.Contains("Y") ? dict["Y"] : null);
            if (xVal != null && yVal != null)
            {
                if (int.TryParse(xVal.ToString(), out int x) && int.TryParse(yVal.ToString(), out int y))
                {
                    tile = new Vector2Int(x, y);
                    return true;
                }
            }
        }
        if (tileObj is System.Collections.IList list && list.Count >= 2)
        {
            if (int.TryParse(list[0]?.ToString(), out int x) && int.TryParse(list[1]?.ToString(), out int y))
            {
                tile = new Vector2Int(x, y);
                return true;
            }
        }
        if (tileObj is string s)
        {
            s = s.Trim('(', ')', '[', ']', ' ');
            string[] parts = s.Split(new[] { ',', ' ', ':', 'x', 'y', 'X', 'Y' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y))
            {
                tile = new Vector2Int(x, y);
                return true;
            }
        }
        return false;
    }

    private static List<string> ExtractStringList(object idsObj)
    {
        var result = new List<string>();
        if (idsObj is List<string> strList) return strList;
        if (idsObj is string[] strArr) return new List<string>(strArr);
        if (idsObj is System.Collections.IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item != null) result.Add(item.ToString());
            }
            return result;
        }
        if (idsObj is string singleStr && !string.IsNullOrEmpty(singleStr))
        {
            result.Add(singleStr);
        }
        return result;
    }
}

/// <summary>
/// Authoritative player state — populated by Photon host, used by validator.
/// This is the ground truth. AI receives only a filtered SafeSnapshot.
/// </summary>
[System.Serializable]
public class AuthoritativePlayerState
{
    public string playerId;
    public int wood;
    public int food;
    public int gold;
    public int numberEssence;
    public int currentPopulation;
    public int populationCap;
    public int currentAge = 1;
    public List<string> researchedTechnologies = new List<string>();

    public AuthoritativePlayerState Clone()
    {
        return new AuthoritativePlayerState
        {
            playerId = this.playerId,
            wood = this.wood,
            food = this.food,
            gold = this.gold,
            numberEssence = this.numberEssence,
            currentPopulation = this.currentPopulation,
            populationCap = this.populationCap,
            currentAge = this.currentAge,
            researchedTechnologies = new List<string>(this.researchedTechnologies ?? new List<string>())
        };
    }
}
