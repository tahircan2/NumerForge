using System.Collections.Generic;
using UnityEngine;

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

    // ── Allowed action types whitelist ────────────────────────────────────
    private static readonly HashSet<string> AllowedActionTypes = new HashSet<string>
    {
        "TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "CAST_OPERATION"
    };

    // ── Allowed unit types whitelist ──────────────────────────────────────
    private static readonly HashSet<string> AllowedUnitTypes = new HashSet<string>
    {
        "Worker", "Spearman", "Archer", "Cavalry", "Siege", "NumericAdept"
    };

    // ── Allowed building types whitelist ──────────────────────────────────
    private static readonly HashSet<string> AllowedBuildingTypes = new HashSet<string>
    {
        "TownCenter", "Barracks", "ArcheryRange", "Stable", "SiegeWorkshop", "Observatory", "Academy"
    };

    // ── Allowed operation types whitelist ─────────────────────────────────
    private static readonly HashSet<string> AllowedOperationTypes = new HashSet<string>
    {
        "ADD", "SUBTRACT", "MULTIPLY", "DIVIDE", "POWER", "DERIVATIVE", "MEASURE"
    };

    /// <summary>
    /// Validate a single AI action against the current authoritative player state.
    /// Section 62.2: gameplay semantic validation (resources, buildings, population, fog, etc.)
    ///
    /// NOTE: JSON Schema validation (Layer 1) is done in Python before this is called.
    /// </summary>
    /// <param name="action">Parsed AI action dictionary.</param>
    /// <param name="state">Current authoritative player state (from Photon host).</param>
    /// <param name="playerId">Player ID derived from session — NOT from user/LLM input.</param>
    public static ValidationResult Validate(
        Dictionary<string, object> action,
        AuthoritativePlayerState state,
        string playerId)
    {
        if (!action.TryGetValue("action_type", out object actionTypeObj))
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing action_type");

        string actionType = actionTypeObj.ToString();

        if (!AllowedActionTypes.Contains(actionType))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown action_type: {actionType}");

        return actionType switch
        {
            "TRAIN_UNIT"     => ValidateTrainUnit(action, state, playerId),
            "BUILD"          => ValidateBuild(action, state, playerId),
            "MOVE_GROUP"     => ValidateMoveGroup(action, state, playerId),
            "RESEARCH"       => ValidateResearch(action, state, playerId),
            "CAST_OPERATION" => ValidateCastOperation(action, state, playerId),
            _ => ValidationResult.Fail(RejectionReason.UnknownAction, $"Unhandled: {actionType}")
        };
    }

    /// <summary>
    /// Validate all actions in a plan atomically.
    /// Section 64.2: validate all → execute all OR reject all.
    /// </summary>
    public static (bool AllValid, List<ValidationResult> Results) ValidatePlan(
        List<Dictionary<string, object>> actions,
        AuthoritativePlayerState state,
        string playerId)
    {
        var results = new List<ValidationResult>();
        foreach (var action in actions)
        {
            var result = Validate(action, state, playerId);
            results.Add(result);
        }
        bool allValid = results.TrueForAll(r => r.IsValid);
        return (allValid, results);
    }

    // ── TRAIN_UNIT ────────────────────────────────────────────────────────
    private static ValidationResult ValidateTrainUnit(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // unit_type
        if (!action.TryGetValue("unit_type", out object unitTypeObj))
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing unit_type");
        string unitType = unitTypeObj.ToString();
        if (!AllowedUnitTypes.Contains(unitType))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown unit_type: {unitType}");

        // count
        if (!action.TryGetValue("count", out object countObj) || !int.TryParse(countObj.ToString(), out int count))
            return ValidationResult.Fail(RejectionReason.InvalidCount, "Missing or invalid count");
        if (count < 1 || count > 20)
            return ValidationResult.Fail(RejectionReason.InvalidCount, $"Count {count} out of range [1,20]");

        // TODO Phase 1: Implement with actual game data
        // Building exists + owned + production unlocked
        // Resources sufficient
        // Population cap check
        // Technology (age) gate check

        return ValidationResult.Ok();
    }

    // ── BUILD ─────────────────────────────────────────────────────────────
    private static ValidationResult ValidateBuild(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // building_type
        if (!action.TryGetValue("building_type", out object btypeObj))
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing building_type");
        if (!AllowedBuildingTypes.Contains(btypeObj.ToString()))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown building_type: {btypeObj}");

        // target_tile
        if (!action.TryGetValue("target_tile", out object tileObj))
            return ValidationResult.Fail(RejectionReason.InvalidBuildLocation, "Missing target_tile");

        // TODO Phase 1: Validate:
        // - inside map bounds (0..27, 0..27)
        // - tile.walkable (buildable)
        // - tile not occupied
        // - IsInsideOwnedBuildRegion(tile, playerId)  — Section 59
        // - prerequisites (age gating — Section 13.8)
        // - resources sufficient

        return ValidationResult.Ok();
    }

    // ── MOVE_GROUP ────────────────────────────────────────────────────────
    private static ValidationResult ValidateMoveGroup(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        // unit_ids
        if (!action.TryGetValue("unit_ids", out object idsObj))
            return ValidationResult.Fail(RejectionReason.TargetNotFound, "Missing unit_ids");

        // TODO Phase 1: For each unit_id:
        // - unit exists
        // - unit owned by playerId (TARGET_NOT_OWNED)
        // - path available to destination
        // Note: unit_ids only contains player's own units (Section 42, SafeSnapshot)

        return ValidationResult.Ok();
    }

    // ── RESEARCH ──────────────────────────────────────────────────────────
    private static ValidationResult ValidateResearch(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        if (!action.TryGetValue("technology_id", out object techObj))
            return ValidationResult.Fail(RejectionReason.TechnologyLocked, "Missing technology_id");

        // TODO Phase 1:
        // - technology exists in whitelist
        // - prerequisites met
        // - resources sufficient
        // - not already researched

        return ValidationResult.Ok();
    }

    // ── CAST_OPERATION ────────────────────────────────────────────────────
    private static ValidationResult ValidateCastOperation(
        Dictionary<string, object> action, AuthoritativePlayerState state, string playerId)
    {
        if (!action.TryGetValue("operation_type", out object opTypeObj))
            return ValidationResult.Fail(RejectionReason.UnknownAction, "Missing operation_type");
        string opType = opTypeObj.ToString();
        if (!AllowedOperationTypes.Contains(opType))
            return ValidationResult.Fail(RejectionReason.UnknownAction, $"Unknown operation_type: {opType}");

        // TODO Phase 1:
        // - operation_type age-gated check (Section 31, 8.3)
        // - Number Essence cost check
        // - Cooldown check (COOLDOWN_ACTIVE)
        // - target_unit_id exists (TARGET_NOT_FOUND)
        // - target visibility for enemy ops (SUBTRACT/DIVIDE/DERIVATIVE/MEASURE) — TARGET_NOT_VISIBLE
        // - operation_value range check per operation_type (INVALID_OPERATION_PARAMETER)
        //   ADD/SUBTRACT: 1-3, MULTIPLY/DIVIDE: 2-3, POWER: 2, DERIVATIVE/MEASURE: no value

        return ValidationResult.Ok();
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
    public int currentAge;
    public List<string> researchedTechnologies = new List<string>();
    // TODO Phase 1: add unit list, building list, etc.
}
