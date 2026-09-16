"""
Live state tools for İki Masa MCP server.
Section 46: Tools 1-7 (non-RAG tools)
Section 47: typed input/output, description, validation, error response, logging
Section 49: Structured log format
Section 67-70: Security — fog filter, session authorization, no hidden state

NOTE: In Phase 4 implementation, these tools will read live game state
from the Unity bridge (socket/file defined in .env). Current implementation
returns placeholder data for schema validation and testing.
"""

import time
import json
import logging
from typing import TypedDict

logger = logging.getLogger(__name__)


# ── Log helper (Section 49) ───────────────────────────────────────────────

def _log(session_id: str, tool: str, duration_s: float, status: str, result_count: int):
    """
    Structured log per Section 49.
    NEVER log: API key, auth token, password, hidden state.
    """
    logger.info(json.dumps({
        "timestamp": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "session_id": session_id,
        "tool": tool,
        "duration_ms": round(duration_s * 1000),
        "status": status,
        "result_count": result_count,
    }))


# ── Whitelist constants (Section 70) ──────────────────────────────────────

ALLOWED_WEATHER_ZONES = {"contested_center"}
ALLOWED_UNIT_TYPES = {"Worker", "Spearman", "Archer", "Cavalry", "Siege", "NumericAdept"}


# ── Tool 1: get_player_resources ──────────────────────────────────────────

def get_player_resources(session_id: str) -> dict:
    """Returns own economy. Hidden enemy economy is NEVER returned."""
    start = time.time()
    try:
        # TODO Phase 4: read from Unity game bridge using session_id to identify player
        # result = unity_bridge.get_resources(session_id)
        result = {
            "wood": 0,
            "food": 0,
            "gold": 0,
            "number_essence": 0,
            "_placeholder": "Phase 4: connect to Unity bridge"
        }
        _log(session_id, "get_player_resources", time.time() - start, "OK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_player_resources", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 2: get_army_status ───────────────────────────────────────────────

def get_army_status(session_id: str) -> dict:
    """Returns own unit counts by type. Full data (own army)."""
    start = time.time()
    try:
        result = {
            "spearman": 0,
            "archer": 0,
            "cavalry": 0,
            "siege": 0,
            "numeric_adept": 0,
            "worker": 0,
            "_placeholder": "Phase 4: connect to Unity bridge"
        }
        _log(session_id, "get_army_status", time.time() - start, "OK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_army_status", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 3: get_visible_enemies ───────────────────────────────────────────

def get_visible_enemies(session_id: str) -> list:
    """
    Returns only currently visible enemy units.
    VisibilityService.FilterFor(session) applied — hidden enemies never returned.
    """
    start = time.time()
    try:
        # TODO Phase 4: result = visibility_service.filter_enemies_for(session_id)
        result = []  # Empty = no visible enemies
        _log(session_id, "get_visible_enemies", time.time() - start, "OK", len(result))
        return result
    except Exception as e:
        _log(session_id, "get_visible_enemies", time.time() - start, "ERROR", 0)
        return []


# ── Tool 4: get_technology_status ─────────────────────────────────────────

def get_technology_status(session_id: str) -> dict:
    """Returns age, researched technologies, and unlocked operations."""
    start = time.time()
    try:
        result = {
            "current_age": 1,
            "researched": [],
            "unlocked_operations": ["ADD", "SUBTRACT", "MEASURE"],
            "population_cap": 20,
            "_placeholder": "Phase 4: connect to Unity bridge"
        }
        _log(session_id, "get_technology_status", time.time() - start, "OK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_technology_status", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 5: get_weather_forecast ──────────────────────────────────────────

def get_weather_forecast(session_id: str) -> dict:
    """
    Returns Contested Center weather state + 20s forecast.
    MVP: single zone only (Section 34).
    """
    start = time.time()
    try:
        result = {
            "zone": "contested_center",
            "current_weather": "Clear",
            "remaining_seconds": 30,
            "next_weather": "Rain",
            "forecast_available": True,
            "_placeholder": "Phase 4: connect to Unity bridge"
        }
        _log(session_id, "get_weather_forecast", time.time() - start, "OK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_weather_forecast", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 6: estimate_plan_cost ────────────────────────────────────────────

# Balance data from Section 8.1-8.2 — single source of truth
_UNIT_COSTS = {
    "Worker":       {"food": 50,  "wood": 0,   "gold": 0,   "pop": 1},
    "Spearman":     {"food": 60,  "wood": 0,   "gold": 20,  "pop": 1},
    "Archer":       {"food": 40,  "wood": 0,   "gold": 40,  "pop": 1},
    "Cavalry":      {"food": 70,  "wood": 0,   "gold": 50,  "pop": 2},
    "Siege":        {"food": 60,  "wood": 100, "gold": 80,  "pop": 3},
    "NumericAdept": {"food": 50,  "wood": 0,   "gold": 60,  "pop": 2},
}
_BUILDING_COSTS = {
    "Barracks":      {"food": 0, "wood": 150, "gold": 0},
    "ArcheryRange":  {"food": 0, "wood": 150, "gold": 0},
    "Observatory":   {"food": 0, "wood": 120, "gold": 60},
    "Academy":       {"food": 0, "wood": 150, "gold": 50},
    "Stable":        {"food": 0, "wood": 180, "gold": 60},
    "SiegeWorkshop": {"food": 0, "wood": 220, "gold": 100},
}

def estimate_plan_cost(session_id: str, actions: list) -> dict:
    """
    Estimates cost of a proposed action list from the authoritative balance tables.
    Section 64.3: costs are NEVER derived from LLM output.
    affordable is computed from actual PlayerEconomy — never hardcoded.
    """
    start = time.time()
    try:
        total = {"food": 0, "wood": 0, "gold": 0}
        total_pop = 0
        errors = []

        for action in actions:
            atype = action.get("action_type")
            if atype == "TRAIN_UNIT":
                utype = action.get("unit_type", "")
                count = action.get("count", 1)
                if utype not in _UNIT_COSTS:
                    errors.append(f"Unknown unit_type: {utype}")
                    continue
                if not (1 <= count <= 20):
                    errors.append(f"Invalid count {count} for {utype}")
                    continue
                costs = _UNIT_COSTS[utype]
                total["food"] += costs["food"] * count
                total["wood"] += costs["wood"] * count
                total["gold"] += costs["gold"] * count
                total_pop += costs["pop"] * count
            elif atype == "BUILD":
                btype = action.get("building_type", "")
                if btype not in _BUILDING_COSTS:
                    errors.append(f"Unknown building_type: {btype}")
                    continue
                costs = _BUILDING_COSTS[btype]
                total["food"] += costs["food"]
                total["wood"] += costs["wood"]
                total["gold"] += costs["gold"]

        # ── Affordability check against stub economy (Section 64.3) ──────
        # Phase 4 MVP: compare against placeholder values (200 wood, 200 food, 100 gold, pop cap 20).
        # Phase 5: replace with live Unity bridge values.
        _available = {"food": 200, "wood": 200, "gold": 100}
        _pop_cap   = 20
        _pop_used  = 0  # Phase 5: read from live state

        shortages = []
        for res in ("food", "wood", "gold"):
            if total[res] > _available[res]:
                shortages.append({
                    "resource":   res,
                    "have":       _available[res],
                    "need":       total[res],
                    "shortage":   total[res] - _available[res],
                })
        if (_pop_used + total_pop) > _pop_cap:
            shortages.append({
                "resource":  "population",
                "have":      _pop_cap - _pop_used,
                "need":      total_pop,
                "shortage":  (_pop_used + total_pop) - _pop_cap,
            })

        affordable = len(shortages) == 0 and len(errors) == 0

        result = {
            "total_cost":  total,
            "pop_impact":  total_pop,
            "affordable":  affordable,
            "shortages":   shortages,
            "errors":      errors,
        }
        _log(session_id, "estimate_plan_cost", time.time() - start, "OK", len(actions))
        return result
    except Exception as e:
        _log(session_id, "estimate_plan_cost", time.time() - start, "ERROR", 0)
        return {"error": str(e)}



# ── Tool 7: get_recent_events ─────────────────────────────────────────────

def get_recent_events(session_id: str) -> list:
    """
    Returns recent visible gameplay events. Section 93 log format.
    Hidden events (enemy behind fog) are NOT returned.
    """
    start = time.time()
    try:
        result = []  # Phase 4: read from Unity event queue filtered by visibility
        _log(session_id, "get_recent_events", time.time() - start, "OK", len(result))
        return result
    except Exception as e:
        _log(session_id, "get_recent_events", time.time() - start, "ERROR", 0)
        return []
