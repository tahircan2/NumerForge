using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AiSafeSnapshot — Filtered game state sent to the AI Gateway.
/// 
/// Section 42: Only allowed fields are included.
/// Section 43: Built by VisibilityService.FilterFor(playerSession).
/// Section 67: Hidden info is removed BEFORE reaching the model.
///
/// NEVER include:
/// - hiddenEnemyEconomy
/// - hiddenEnemyPositions
/// - unexploredMap
/// - serverSecrets
/// - otherPlayerPrivateState
/// </summary>
[Serializable]
public class AiSafeSnapshot
{
    // ── Match context ──────────────────────────────────────────────────
    public string matchId;
    public string playerContext;   // player_id derived from session (never from user input)
    public int snapshotVersion;    // Informational metadata only — Section 61.2
    public List<AiPlanDecision> planDecisions = new();
    public string outcomeMatchId;
    public List<AiActionOutcome> actionOutcomes = new();

    // ── Own economy ───────────────────────────────────────────────────
    public int wood;
    public int food;
    public int gold;
    public int numberEssence;

    // ── Own military ──────────────────────────────────────────────────
    public List<OwnUnitInfo> ownArmy = new List<OwnUnitInfo>();

    // ── Visible enemies (fog-filtered) ────────────────────────────────
    /// <summary>
    /// Only units currently visible to this player.
    /// VisibilityService.FilterFor(playerSession) populates this.
    /// </summary>
    public List<VisibleEnemyInfo> visibleEnemies = new List<VisibleEnemyInfo>();

    // ── Technology ────────────────────────────────────────────────────
    public int currentAge;
    public List<string> unlockedTechnology = new List<string>();
    public List<string> unlockedOperations = new List<string>();
    public int populationCap;
    public int currentPopulation;

    // ── Recent visible events ─────────────────────────────────────────
    public List<RecentEvent> recentEvents = new List<RecentEvent>();

    // ── Weather ───────────────────────────────────────────────────────
    public WeatherInfo weather;

    // ── Explicitly NOT included (security) ────────────────────────────
    // hiddenEnemyEconomy     — NEVER
    // hiddenEnemyPositions   — NEVER
    // unexploredMap          — NEVER
    // otherPlayerPrivateState — NEVER
}

[Serializable]
public class AiPlanDecision
{
    public string planId, conversation, status, report, reason;
    public List<string> actions;
}

[Serializable]
public class AiActionOutcome
{
    public string id;
    public string planId;
    public int actionIndex;
    public string actionType;
    public string state;
}

[Serializable]
public class OwnUnitInfo
{
    public string unitId;
    public string unitType;
    public int hp;
    public int maxHp;
    public int value;             // Own units: full value visible
    public Vector2Int gridPosition;
    public Vector3 worldPosition;
    public string currentState;   // IDLE, MOVING, ATTACKING, GATHERING, etc.
}

[Serializable]
public class VisibleEnemyInfo
{
    public string unitId;
    public string unitType;
    public int hp;
    public int maxHp;
    public bool valueRevealed;    // True if revealed via MEASURE or combat (Section 26)
    public int value;             // Only valid if valueRevealed == true
    public string zone;           // Named zone (NorthGate, CentralForest, etc.)
    public Vector2Int gridPosition;
    public Vector3 worldPosition;
}

[Serializable]
public class RecentEvent
{
    public string eventType;      // UNDER_ATTACK, UNIT_DIED, BUILDING_DAMAGED, etc.
    public string zone;
    public int secondsAgo;
    public string visibility;     // Always "PLAYER_VISIBLE" (hidden events excluded)
}

[Serializable]
public class WeatherInfo
{
    public string zone;           // "contested_center" (MVP: single zone)
    public string currentWeather; // Clear, Rain, Storm, Heatwave
    public int remainingSeconds;
    public string nextWeather;    // Forecast (if Observatory built)
    public string afterNextWeather; // Second forecast cycle (if Observatory built)
    public bool forecastAvailable;
}
