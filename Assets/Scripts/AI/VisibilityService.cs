using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VisibilityService — Section 43 / Section 67
/// Single authority for AI visibility and information filtering.
///
/// RULE: All AI snapshot construction MUST go through FilterFor().
/// No other code may directly populate AiSafeSnapshot fields.
///
/// Guarantees (Section 67):
/// - Enemy economy is NEVER included in the snapshot.
/// - Hidden enemy positions are NOT exposed (zone string only).
/// - Only fog-visible enemies appear in visibleEnemies list.
/// - playerContext is derived from session, not from user/LLM input.
/// </summary>
public static class VisibilityService
{
    // Named zones for the 28x28 grid (Section 42: zone string instead of exact position)
    private static readonly Dictionary<string, RectInt> ZoneRects = new Dictionary<string, RectInt>
    {
        { "NorthGate",   new RectInt(8,  20, 12, 8)  },
        { "SouthFlank",  new RectInt(8,  0,  12, 8)  },
        { "WestFlank",   new RectInt(0,  8,  8,  12) },
        { "EastFlank",   new RectInt(20, 8,  8,  12) },
        { "CentralArea", new RectInt(8,  8,  12, 12) },
    };

    /// <summary>
    /// Build a fog-filtered AiSafeSnapshot for the given player session.
    /// Called by MCP tools / AI Gateway before passing state to LLM.
    /// </summary>
    /// <param name="playerSession">Session-derived player id — NOT from user input.</param>
    /// <param name="matchId">Current match id.</param>
    /// <returns>Filtered snapshot safe to send to AI model.</returns>
    public static AiSafeSnapshot FilterFor(string playerSession, string matchId = "")
    {
        var snapshot = new AiSafeSnapshot();

        // ── Match context (Section 61) ─────────────────────────────────
        snapshot.matchId        = matchId;
        snapshot.playerContext  = playerSession;   // session-derived, never user input
        snapshot.snapshotVersion = GetSnapshotVersion();
        snapshot.outcomeMatchId = AiRequestRouter.HostOutcomeMatchId;
        snapshot.actionOutcomes = FilterActionOutcomes(playerSession);
        snapshot.planDecisions = AiRequestRouter.HostPlanDecisions(playerSession);

        // ── Own economy (only this player's resources) ─────────────────
        // SECURITY: we read only the authoritative host economy.
        // Enemy economy is NOT included anywhere in this snapshot.
        if (PlayerEconomy.Instance != null)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(playerSession);
            snapshot.food              = eco.food;
            snapshot.wood              = eco.wood;
            snapshot.gold              = eco.gold;
            snapshot.currentPopulation = eco.currentPopulation;
            snapshot.populationCap     = eco.maxPopulation;
            snapshot.currentAge        = eco.currentAge;
        }
        else
        {
            snapshot.currentAge = 1;
        }

        // ── Own army (all own units — no fog restriction on own units) ──
        var allUnits = FogOfWarManager.RegisteredUnits;
        foreach (Unit u in allUnits)
        {
            if (u.teamId != playerSession || u.IsDead) continue;

            snapshot.ownArmy.Add(new OwnUnitInfo
            {
                unitId       = u.unitId,
                unitType     = u.unitType.ToString(),
                hp           = u.currentHealth,
                maxHp        = u.maxHealth,
                value        = u.unitValue,
                gridPosition = WorldToGrid(u.transform.position),
                worldPosition = u.transform.position,
                currentState = Activity(u)
            });
        }

        // ── Visible enemies (fog-filtered) ─────────────────────────────
        // SECURITY: only units whose tile is currently Visible to playerSession.
        foreach (Unit u in allUnits)
        {
            if (u.teamId == playerSession || u.IsDead || u.IsGarrisoned) continue;

            bool fogVisible = FogOfWarManager.Instance != null &&
                              FogOfWarManager.Instance.IsTileVisible(playerSession, u.transform.position);

            if (!fogVisible) continue; // hidden enemy — skip entirely

            snapshot.visibleEnemies.Add(new VisibleEnemyInfo
            {
                unitId        = u.unitId,
                unitType      = u.unitType.ToString(),
                hp            = u.currentHealth,
                maxHp         = u.maxHealth,
                valueRevealed = u.isValueRevealed,          // revealed via MEASURE or combat (Section 26)
                value         = u.isValueRevealed ? u.unitValue : 0, // not exposed unless valueRevealed
                zone          = GetZoneName(u.transform.position),
                gridPosition  = WorldToGrid(u.transform.position),
                worldPosition = u.transform.position
            });
        }

        // ── Weather (MVP: single contested center zone) ────────────────
        if (WeatherManager.Instance != null)
        {
            bool forecast = PlayerEconomy.TeamHasBuilding(playerSession, BuildingType.Observatory);
            snapshot.weather = new WeatherInfo
            {
                zone              = "contested_center",
                currentWeather    = WeatherManager.Instance.currentWeather.ToString(),
                remainingSeconds  = Mathf.RoundToInt(WeatherManager.Instance.timerRemaining),
                nextWeather       = forecast ? WeatherManager.Instance.nextWeather.ToString() : "Unknown",
                afterNextWeather  = forecast ? WeatherManager.Instance.afterNextWeather.ToString() : "Unknown",
                forecastAvailable = forecast
            };
        }
        else
        {
            snapshot.weather = new WeatherInfo
            {
                zone              = "contested_center",
                currentWeather    = "Clear",
                remainingSeconds  = 0,
                nextWeather       = "Unknown",
                afterNextWeather  = "Unknown",
                forecastAvailable = false
            };
        }

        return snapshot;
    }

    // ── Helpers ────────────────────────────────────────────────────────

    /// <summary>
    /// Returns a named zone string for the given world position.
    /// Exact grid coordinates are intentionally withheld from the AI.
    /// </summary>
    /// <summary>What an own unit is doing, for the AI: IDLE, MOVING, ATTACK_MOVING, ATTACKING, HOLDING, GARRISONED,
    /// BUILDING, GATHERING_WOOD/FOOD/GOLD, CARRYING_WOOD/FOOD/GOLD.</summary>
    public static string Activity(Unit u)
    {
        if (u.IsGarrisoned) return "GARRISONED";
        if (u is WorkerUnit w)
        {
            if (w.isConstructing || u.state == UnitState.Constructing) return "BUILDING";
            if (u.state == UnitState.Gathering) return "GATHERING_" + w.carriedResourceType.ToString().ToUpper();
            if (u.state == UnitState.Carrying) return "CARRYING_" + w.carriedResourceType.ToString().ToUpper();
        }
        if (u.attackTarget != null || u.attackTargetBuilding != null || u.state == UnitState.Attacking) return "ATTACKING";
        if (u.state == UnitState.Moving) return u.IsAttackMoving ? "ATTACK_MOVING" : "MOVING";
        if (u.state == UnitState.Idle && u.holdGround) return "HOLDING";
        return u.state.ToString().ToUpper();
    }

    public static string GetZoneName(Vector3 worldPos)
    {
        Vector2Int grid = WorldToGrid(worldPos);

        // Check dynamic public zones from active map context (Section 37, 128 & G14)
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context != null && context.Economy != null && context.Economy.semanticZones != null)
        {
            foreach (var zone in context.Economy.semanticZones)
            {
                if (zone.bounds.Contains(grid)) return zone.zoneId;
            }
        }

        // Fallback for legacy static tests
        foreach (var kvp in ZoneRects)
        {
            if (kvp.Value.Contains(grid)) return kvp.Key;
        }
        return "Unknown";
    }

    /// <summary>
    /// Returns true if an enemy unit at worldPos is fog-visible to the given player.
    /// Single visibility check point — other systems call this instead of FogOfWarManager directly.
    /// </summary>
    public static bool IsEnemyVisible(string playerSession, Vector3 worldPos)
    {
        if (FogOfWarManager.Instance == null) return false;
        return FogOfWarManager.Instance.IsTileVisible(playerSession, worldPos);
    }

    /// <summary>True when any footprint tile of <paramref name="b"/> is Visible to the player: its centre never is from outside.</summary>
    public static bool IsBuildingVisible(string playerSession, Building b) =>
        FogOfWarManager.Instance != null && FogOfWarManager.Instance.IsBuildingVisible(playerSession, b);

    public static bool IsPositionExplored(string playerSession, Vector3 worldPos) => FogOfWarManager.Instance != null
        && FogOfWarManager.Instance.GetTileStateAtWorldPos(playerSession, worldPos) != FogState.Unexplored;

    private static Vector2Int WorldToGrid(Vector3 worldPos)
    {
        if (GridManager.Instance == null) return Vector2Int.zero;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        return node != null ? new Vector2Int(node.gridX, node.gridY) : Vector2Int.zero;
    }

    public static List<AiActionOutcome> FilterActionOutcomes(string playerSession)
    {
        var rows = new List<AiActionOutcome>();
        if (playerSession != "Player1" && playerSession != "Player2") return rows;
        foreach (var r in AiRequestRouter.HostTrainingReceipts(playerSession))
            rows.Add(new AiActionOutcome { id = r.id, planId = r.planId, actionIndex = r.actionIndex, actionType = "TRAIN_UNIT", state = r.State.ToString() });
        foreach (var r in AiRequestRouter.HostConstructionReceipts(playerSession))
            rows.Add(new AiActionOutcome { id = r.id, planId = r.planId, actionIndex = r.actionIndex, actionType = "BUILD", state = r.State.ToString() });
        return rows;
    }

    private static int snapshotCounter = 0;
    private static int GetSnapshotVersion() => ++snapshotCounter;
}
