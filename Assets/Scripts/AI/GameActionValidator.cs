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
        public const string TargetOutOfRange        = "TARGET_OUT_OF_RANGE";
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
        if (string.IsNullOrEmpty(planId)) return false; // no id = no replay guard, so never executable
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
        "TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "CAST_OPERATION", "GOAL"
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

    private static bool CanAfford(AuthoritativePlayerState s, ResourceCost c, int times = 1) => Affordable(s, c) >= times;

    private static int Affordable(AuthoritativePlayerState s, ResourceCost c) => Mathf.Min(
        c.food > 0 ? s.food / c.food : int.MaxValue, c.wood > 0 ? s.wood / c.wood : int.MaxValue, c.gold > 0 ? s.gold / c.gold : int.MaxValue);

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
            // GoalMacros.Expand replaces every GOAL it can fill; one left here has no target or units.
            "GOAL"           => ValidationResult.Fail(RejectionReason.TargetNotFound, action.TryGetValue("description", out var why) ? $"goal {why}" : "goal not compiled by the host"),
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
        workingState.buildExcludedUnits.UnionWith(MoveReservations(actions));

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
        if (a == null) return null;
        var d = new Dictionary<string, object>
        {
            ["action_type"] = a.actionType
        };
        if (!string.IsNullOrEmpty(a.unitType)) d["unit_type"] = a.unitType;
        if (a.count > 0) d["count"] = a.count;
        if (!string.IsNullOrEmpty(a.buildingType)) d["building_type"] = a.buildingType;
        if (a.targetTile != ActionData.NoTile) d["target_tile"] = a.targetTile;
        if (!string.IsNullOrEmpty(a.targetZone)) d["target_zone"] = a.targetZone;
        if (a.unitIds != null && a.unitIds.Count > 0) d["unit_ids"] = a.unitIds;
        if (!string.IsNullOrEmpty(a.technologyId)) d["technology_id"] = a.technologyId;
        if (!string.IsNullOrEmpty(a.operationType)) d["operation_type"] = a.operationType;
        if (a.operationValue != 0) d["operation_value"] = a.operationValue;
        if (!string.IsNullOrEmpty(a.targetUnitId)) d["target_unit_id"] = a.targetUnitId;
        if (a.actionType == "GOAL" && !string.IsNullOrEmpty(a.description)) d["description"] = a.description;
        return d;
    }

    // A later move also replaces construction, so builders exclude movers from the entire plan.
    public static HashSet<string> MoveReservations(List<Dictionary<string, object>> actions)
    {
        var reserved = new HashSet<string>();
        foreach (var action in actions)
            if (action != null && action.TryGetValue("action_type", out var type) && type?.ToString() == "MOVE_GROUP"
                && action.TryGetValue("unit_ids", out var ids) && ids != null)
                reserved.UnionWith(ExtractStringList(ids));
        return reserved;
    }

    public static bool IsAvailableBuilder(WorkerUnit worker, string team, ISet<string> excluded = null) =>
        worker != null && worker.teamId == team && !worker.IsDead && !worker.IsGarrisoned && !worker.isConstructing
        && !(excluded?.Contains(worker.unitId) ?? false);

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

        // 3/4. Age, required building, free production queue slots (a partially executed plan would break atomicity)
        var gate = TrainGate(ut, state, playerId, out BuildingType producer, out int freeSlots);
        if (!gate.IsValid) return gate;
        if (count > freeSlots)
            return ValidationResult.Fail(RejectionReason.InvalidCount, $"Only {freeSlots} free {producer} queue slot(s) for {count}x {unitType}");

        var destination = CheckDestination(action, required: false);
        if (!destination.IsValid) return destination;

        // 5. Population cap check
        int totalPop = def.populationCost * count;
        if (count > PopulationRoom(def, state))
            return ValidationResult.Fail(RejectionReason.PopulationCapExceeded, $"Pop cap exceeded: {state.currentPopulation} + {totalPop} > {state.populationCap}");

        // 6. Resources check
        if (!CanAfford(state, def.cost, count))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources for {count}x {unitType}. Needed: {GameData.FormatCost(def.cost)} each, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        // Deduct from working state for atomic multi-action plans
        Spend(state, def.cost, count);
        state.currentPopulation += totalPop;
        state.plannedTrainSlots.TryGetValue(producer, out int claimed);
        state.plannedTrainSlots[producer] = claimed + count;

        return ValidationResult.Ok();
    }

    private static ValidationResult TrainGate(UnitType ut, AuthoritativePlayerState state, string playerId, out BuildingType producer, out int freeSlots)
    {
        var def = GameData.GetUnit(ut);
        freeSlots = 0;
        producer = default;
        if (state.currentAge < def.minAge)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Unit '{ut}' requires Age {def.minAge} (player is Age {state.currentAge})");
        if (!TryParseExact(def.trainedAt, out producer) || !PlayerEconomy.TeamHasBuilding(playerId, producer))
            return ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"Missing required building '{def.trainedAt}' for unit '{ut}'");

        // Same producers FindBestProductionBuilding draws from, minus slots earlier actions of this plan claimed.
        state.plannedTrainSlots.TryGetValue(producer, out int claimed);
        freeSlots = -claimed;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b != null && !b.IsDestroyed && !b.IsUnderConstruction && b.teamId == playerId && b.buildingType == producer)
                freeSlots += Mathf.Max(0, GameData.Constants.productionQueueLimit - b.QueueCount);
        }
        return ValidationResult.Ok();
    }

    // Truncation toward zero still rejects every count >= 1 once the population is over the cap.
    private static int PopulationRoom(GameData.UnitDef def, AuthoritativePlayerState s) =>
        def.populationCost > 0 ? (s.populationCap - s.currentPopulation) / def.populationCost : MaxTrainCount;

    private const int MaxTrainCount = 20; // action_plan.schema.json TRAIN_UNIT count maximum

    // ── legal_actions (T2.3): the tile- and target-free part of the same gates, so the mask and validation agree ──
    [Serializable] public class LegalTrainDto { public string unit_type; public int max_count; }
    [Serializable] public class LegalActionsDto
    {
        public List<LegalTrainDto> train = new List<LegalTrainDto>();
        public List<string> build = new List<string>();      // target tile still comes from get_build_sites
        public List<string> operations = new List<string>(); // a ready Numeric Adept can pay for it; target still needed
    }

    /// <summary>What the player could order right now, from the player's own state only (nothing fog-hidden).</summary>
    public static LegalActionsDto LegalActions(string playerId)
    {
        var s = GetCurrentAuthoritativeState(playerId);
        var legal = new LegalActionsDto();
        foreach (UnitType ut in Enum.GetValues(typeof(UnitType)))
        {
            var def = GameData.GetUnit(ut);
            int n = TrainGate(ut, s, playerId, out _, out int slots).IsValid
                ? Mathf.Min(MaxTrainCount, slots, PopulationRoom(def, s), Affordable(s, def.cost)) : 0;
            if (n > 0) legal.train.Add(new LegalTrainDto { unit_type = ut.ToString(), max_count = n });
        }
        if (FreeBuilders(playerId, s.buildExcludedUnits) > 0)
            foreach (BuildingType bt in Enum.GetValues(typeof(BuildingType)))
                if (BuildTypeGate(bt, s, playerId).IsValid && CanAfford(s, GameData.GetBuilding(bt).cost))
                    legal.build.Add(bt.ToString());
        // Same candidates as OperationService.NearestAdept, which picks the caster at validation and execution.
        foreach (var u in Object.FindObjectsByType<Unit>())
            if (u.teamId == playerId && u.unitType == UnitType.NumericAdept)
                foreach (var op in GameData.Operations)
                    if (!legal.operations.Contains(op.name) && OperationService.CasterBlock(u, op, s.numberEssence) == null)
                        legal.operations.Add(op.name);
        return legal;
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

        // 3/4. Map bounds, owned region, and footprint/obstruction/water/bridge checks
        // (Section 8, 39, 66, 118) — shared with the HUD ghost and the host's authoritative
        // BUILD execution via BuildingPlacementManager.IsPlacementLocationValid, so the AI
        // planner can never approve a tile the host would then reject.
        if (!BuildingPlacementManager.IsPlacementLocationValid(bt, tile, playerId, out string locationReason))
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, locationReason);

        // 5. Age gating & prerequisite buildings
        var gate = BuildTypeGate(bt, state, playerId);
        if (!gate.IsValid) return gate;

        // 6. One distinct living worker per BUILD, never one already building: a new order cancels its current site.
        if (state.plannedBuilders >= FreeBuilders(playerId, state.buildExcludedUnits))
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"No free living Worker to build '{btype}'");

        // The live grid does not yet hold this plan's earlier sites; the executor stamps each one before the next.
        RectInt footprint = FootprintRect(bt, tile, 0);
        foreach (var site in state.plannedSites)
            if (site.Overlaps(footprint))
                return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"'{btype}' at ({tile.x}, {tile.y}) overlaps another BUILD in this plan");

        // 7. Resource check
        if (!CanAfford(state, bDef.cost))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources for '{btype}'. Needed: {GameData.FormatCost(bDef.cost)}, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        // Deduct from working state
        Spend(state, bDef.cost);
        state.plannedBuilders++;
        state.plannedSites.Add(FootprintRect(bt, tile, GridManager.BuildingGapTiles));

        return ValidationResult.Ok();
    }

    private static ValidationResult BuildTypeGate(BuildingType bt, AuthoritativePlayerState state, string playerId)
    {
        var bDef = GameData.GetBuilding(bt);
        if (bDef.isStartingBuilding)
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"'{bt}' is a starting building and cannot be constructed");
        if (state.currentAge < bDef.minAge)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Building '{bt}' requires Age {bDef.minAge} (player is Age {state.currentAge})");
        foreach (string p in bDef.prerequisites ?? Array.Empty<string>())
            if (TryParseExact(p, out BuildingType req) && !PlayerEconomy.TeamHasBuilding(playerId, req))
                return ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"Building '{bt}' requires a {p}");
        return ValidationResult.Ok();
    }

    private static int FreeBuilders(string playerId, ISet<string> excluded)
    {
        int workers = 0;
        foreach (var w in Object.FindObjectsByType<WorkerUnit>())
            if (IsAvailableBuilder(w, playerId, excluded)) workers++;
        return workers;
    }

    private static float CellSize() => GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;

    // Tiles CommandBuildBuilding stamps for a site at this tile (same snapped centre), grown by `ring` clearance tiles.
    private static RectInt FootprintRect(BuildingType type, Vector2Int tile, int ring)
    {
        var gm = GridManager.Instance;
        int mapW = gm != null ? gm.gridSizeX : 112;
        int mapH = gm != null ? gm.gridSizeY : 112;
        float cell = CellSize();
        int size = GameData.GetBuilding(type).footprintTiles;
        Vector3 center = BuildingPlacementManager.SnapToFootprint(type, CoordinateUtility.GridToWorld(tile, mapW, mapH, cell));
        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cell);
        int minX = Mathf.RoundToInt((center.x - origin.x) / cell - size * 0.5f);
        int minY = Mathf.RoundToInt((center.z - origin.z) / cell - size * 0.5f);
        return new RectInt(minX - ring, minY - ring, size + 2 * ring, size + 2 * ring);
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
                    if (u.unitId == id)
                    {
                        foundUnit = u;
                        break;
                    }
                }
            }

            if (foundUnit == null)
                return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Unit '{id}' not found on battlefield");

            if (foundUnit.teamId != playerId)
                return ValidationResult.Fail(RejectionReason.NotAuthorized, $"Unit '{id}' is not owned by '{playerId}'");

            if (foundUnit.IsDead)
                return ValidationResult.Fail(RejectionReason.StalePlan, $"Unit '{id}' is dead on battlefield (stale target)");

            if (foundUnit.IsGarrisoned)
                return ValidationResult.Fail(RejectionReason.StalePlan, $"Unit '{id}' is garrisoned");

            // A later order replaces an earlier one, so a second MOVE_GROUP for the same unit silently drops the first.
            if (!state.plannedMovers.Add(id))
                return ValidationResult.Fail(RejectionReason.InvalidCount, $"Unit '{id}' already has an order earlier in this plan (one order per unit)");
        }

        return CheckDestination(action, required: true);
    }

    // MOVE_GROUP destination, or a TRAIN_UNIT's optional rally target (Section 38 & 128).
    private static ValidationResult CheckDestination(Dictionary<string, object> action, bool required)
    {
        Vector2Int targetTile;
        if (action.TryGetValue("target_tile", out object tileObj) && tileObj != null)
        {
            if (!TryParseTile(tileObj, out targetTile))
                return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, $"Invalid target_tile format: '{tileObj}'");
        }
        else if (action.TryGetValue("target_zone", out object zoneObj) && zoneObj != null)
        {
            string zoneId = zoneObj.ToString();
            if (!TryResolveZoneTile(zoneId, out targetTile))
                return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Semantic zone '{zoneId}' not found on dynamic map");
        }
        else
            return required ? ValidationResult.Fail(RejectionReason.TargetNotFound, "MOVE_GROUP needs target_zone or target_tile") : ValidationResult.Ok();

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

        return ValidationResult.Ok();
    }

    // Shared with MOVE_GROUP execution so the executed tile is the validated one.
    public static bool TryResolveZoneTile(string zoneId, out Vector2Int tile)
    {
        tile = Vector2Int.zero;
        if (string.IsNullOrEmpty(zoneId)) return false;
        var gm = GridManager.Instance;
        if (gm != null && gm.Context != null && gm.Context.Economy != null)
            return SemanticZoneResolver.TryResolveAnchor(zoneId, gm.Context.Economy.semanticZones, out tile);

        // Fallback default semantic zones: dynamic map center (Section 37, 128 & G14)
        tile = new Vector2Int((gm != null ? gm.gridSizeX : 112) / 2, (gm != null ? gm.gridSizeY : 112) / 2);
        return true;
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

        if (state.plannedResearch.Contains(tDef.key) || IsResearchQueued(playerId, tDef.key))
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"'{tDef.key}' is already being researched");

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

        // 5. A free Academy research slot (PlayerEconomy.FindResearchAcademy), minus this plan's earlier RESEARCH
        int freeSlots = -state.plannedResearch.Count;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Academy a && !a.IsDestroyed && !a.IsUnderConstruction && a.teamId == playerId)
                freeSlots += Mathf.Max(0, GameData.Constants.productionQueueLimit - a.ResearchQueueCount);
        if (freeSlots <= 0)
            return PlayerEconomy.TeamHasBuilding(playerId, BuildingType.Academy)
                ? ValidationResult.Fail(RejectionReason.InvalidCount, $"Research queue full ({GameData.Constants.productionQueueLimit}) for '{tDef.key}'")
                : ValidationResult.Fail(RejectionReason.RequiredBuildingMissing, $"'{tDef.key}' requires a completed Academy");

        // 6. Resource check
        if (!CanAfford(state, tDef.cost))
            return ValidationResult.Fail(RejectionReason.InsufficientResources,
                $"Insufficient resources to research '{tDef.key}'. Needed: {GameData.FormatCost(tDef.cost)}, Have: ({state.food}F, {state.wood}W, {state.gold}G)");

        // Research is timed: it unlocks nothing (age, pop cap, prerequisites) for later actions of this plan.
        Spend(state, tDef.cost);
        state.plannedResearch.Add(tDef.key);

        return ValidationResult.Ok();
    }

    private static bool IsResearchQueued(string teamId, string techKey)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Academy a && !a.IsDestroyed && a.teamId == teamId && a.IsResearchQueued(techKey)) return true;
        return false;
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

        // 2. Age check
        if (state.currentAge < opDef.age)
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, $"Operation '{opType}' requires Age {opDef.age} (player is Age {state.currentAge})");

        // 3. Target unit: exists, alive, correct side (operations.json "target"), visible if enemy
        if (!action.TryGetValue("target_unit_id", out object targetObj) || targetObj == null || string.IsNullOrEmpty(targetObj.ToString()))
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Operation '{opType}' needs a target_unit_id");

        string targetId = targetObj.ToString();
        Unit targetUnit = null;
        foreach (var u in Object.FindObjectsByType<Unit>())
        {
            if (u != null && u.unitId == targetId)
            {
                targetUnit = u;
                break;
            }
        }

        if (targetUnit == null)
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"Target unit '{targetId}' not found");

        if (targetUnit.IsDead)
            return ValidationResult.Fail(RejectionReason.StalePlan, $"Target unit '{targetId}' is already dead (stale target)");

        if (targetUnit.IsGarrisoned)
            return ValidationResult.Fail(RejectionReason.StalePlan, $"Target unit '{targetId}' is garrisoned");

        bool isEnemy = targetUnit.teamId != playerId;
        if (isEnemy != (opDef.target == "enemy"))
            return ValidationResult.Fail(RejectionReason.TargetNotOwned, $"Operation '{opType}' must target a {opDef.target} unit");

        if (isEnemy && !VisibilityService.IsEnemyVisible(playerId, targetUnit.transform.position))
            return ValidationResult.Fail(RejectionReason.TargetNotVisible, $"Enemy target unit '{targetId}' is hidden in fog of war");

        if (targetUnit.unitType == UnitType.Worker)
            return ValidationResult.Fail(RejectionReason.TargetNotOwned, $"Target unit '{targetId}' has no Value");

        // Same caster the executor will use; cooldown comes from host state plus this plan's earlier casts.
        Unit caster = PlanCaster(playerId, targetUnit.transform.position, opDef, state);
        if (caster == null)
            return ValidationResult.Fail(RejectionReason.TargetNotFound, $"No Numeric Adept to cast {opType}");

        if (Vector3.Distance(caster.transform.position, targetUnit.transform.position) > opDef.range)
            return ValidationResult.Fail(RejectionReason.TargetOutOfRange, $"Target unit '{targetId}' is out of {opType} range ({opDef.range})");

        if (OperationService.CooldownRemaining(caster, opType) > 0f || state.plannedCasts.Contains((caster, opDef.name)))
            return ValidationResult.Fail(RejectionReason.CooldownActive, $"Operation '{opType}' is currently on cooldown");

        // 4. Parameter range check (operations.json paramMin..paramMax; 0..0 = no parameter)
        int opVal = 0;
        if (action.TryGetValue("operation_value", out object valObj) && valObj != null && !int.TryParse(valObj.ToString(), out opVal))
            return ValidationResult.Fail(RejectionReason.InvalidOperationParam, $"Operation {opType} parameter '{valObj}' is not an integer");

        bool paramOk = opDef.paramMax == 0 ? opVal == 0 : (opVal >= opDef.paramMin && opVal <= opDef.paramMax);
        if (!paramOk)
            return ValidationResult.Fail(RejectionReason.InvalidOperationParam,
                opDef.paramMax == 0 ? $"Operation {opType} takes no parameter" : $"Operation {opType} parameter {opVal} out of range [{opDef.paramMin}, {opDef.paramMax}]");

        string targetBlock = OperationService.TargetBlock(caster, opDef, targetUnit, opVal);
        if (targetBlock != null)
            return ValidationResult.Fail(RejectionReason.StalePlan, targetBlock);

        // 5. Essence cost check
        int essenceCost = OperationService.EffectiveCost(caster, opDef);
        if (state.numberEssence < essenceCost)
            return ValidationResult.Fail(RejectionReason.InsufficientResources, $"Insufficient essence ({state.numberEssence} < {essenceCost}) for {opType}");

        state.numberEssence -= essenceCost;
        if (opDef.cooldown > 0f) state.plannedCasts.Add((caster, opDef.name));
        return ValidationResult.Ok();
    }

    // Same candidate selection used by execution and the player's current-cost preview.
    private static Unit PlanCaster(string teamId, Vector3 pos, GameData.OperationDef def, AuthoritativePlayerState state)
        => OperationService.NearestAdept(teamId, pos, def.name, state.plannedCasts, state.numberEssence);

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

    // What earlier actions of the plan being validated already claim; Clone starts a plan with none.
    [NonSerialized] public List<string> plannedResearch = new List<string>();
    [NonSerialized] public Dictionary<BuildingType, int> plannedTrainSlots = new Dictionary<BuildingType, int>();
    [NonSerialized] public List<RectInt> plannedSites = new List<RectInt>();
    [NonSerialized] public int plannedBuilders;
    [NonSerialized] public HashSet<string> buildExcludedUnits = new HashSet<string>();
    [NonSerialized] public HashSet<string> plannedMovers = new HashSet<string>();
    [NonSerialized] public HashSet<(Unit, string)> plannedCasts = new HashSet<(Unit, string)>();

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
