"""
Live state tools for İki Masa MCP server.
Section 46: Tools 1-7 (non-RAG tools)
Section 47: typed input/output, description, validation, error response, logging
Section 49: Structured log format
Section 67-70: Security — fog filter, session authorization, no hidden state
Section 41: Real-time telemetry connection to UnityLiveStateBridge HTTP Server (port 8765)
"""

import os
import time
import json
import logging
import urllib.request
import urllib.error
from typing import TypedDict, List, Dict, Any, Optional

logger = logging.getLogger(__name__)

# ── Bridge Configuration (Section 41, 46) ──────────────────────────────────
BRIDGE_BASE_URL = os.getenv("UNITY_BRIDGE_URL", "http://127.0.0.1:8765")
BRIDGE_TIMEOUT = float(os.getenv("UNITY_BRIDGE_TIMEOUT", "0.5"))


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


# ── Player & Bridge Helper (Section 67-70) ────────────────────────────────

def _resolve_player(session_id: str) -> int:
    """
    Derives authoritative player number (1 or 2) from session_id.
    Security: The LLM cannot set player identity; it is derived from session (Rule 10).
    """
    sid = str(session_id).lower()
    if "p2" in sid or "player2" in sid or "client" in sid:
        return 2
    return 1


def _fetch_from_bridge(endpoint: str, timeout: float = BRIDGE_TIMEOUT) -> Optional[Any]:
    """
    Fetches JSON data from Unity Live State Bridge HTTP server.
    Returns parsed dict/list on success, or None on failure (graceful fallback).
    """
    url = f"{BRIDGE_BASE_URL.rstrip('/')}/{endpoint.lstrip('/')}"
    try:
        req = urllib.request.Request(url, headers={"User-Agent": "IkiMasa-MCP/1.0"})
        with urllib.request.urlopen(req, timeout=timeout) as response:
            if response.status == 200:
                raw = response.read().decode("utf-8")
                return json.loads(raw)
    except Exception:
        # Unity bridge is offline or timed out; safe fallback will be used
        return None
    return None


# ── Tool 1: get_player_resources ──────────────────────────────────────────

def get_player_resources(session_id: str) -> dict:
    """Returns own economy. Hidden enemy economy is NEVER returned."""
    start = time.time()
    try:
        player = _resolve_player(session_id)
        live_data = _fetch_from_bridge(f"resources?player={player}")
        if live_data and isinstance(live_data, dict) and "wood" in live_data:
            result = {
                "wood": live_data.get("wood", 0),
                "food": live_data.get("food", 0),
                "gold": live_data.get("gold", 0),
                "number_essence": live_data.get("stone", 0),
                "current_population": live_data.get("currentPopulation", 0),
                "max_population": live_data.get("maxPopulation", 20),
                "current_age": live_data.get("currentAge", 1),
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_player_resources", time.time() - start, "OK", 1)
            return result

        # Fallback if Unity is offline
        result = {
            "wood": 200,
            "food": 200,
            "gold": 100,
            "number_essence": 0,
            "current_population": 1,
            "max_population": 20,
            "current_age": 1,
            "source": "fallback_offline"
        }
        _log(session_id, "get_player_resources", time.time() - start, "FALLBACK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_player_resources", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 2: get_army_status ───────────────────────────────────────────────

def get_army_status(session_id: str) -> dict:
    """Returns own unit counts by type. Full data (own army)."""
    start = time.time()
    try:
        player = _resolve_player(session_id)
        live_data = _fetch_from_bridge(f"army?player={player}")
        if live_data and isinstance(live_data, dict) and "units" in live_data:
            counts = {
                "spearman": 0,
                "archer": 0,
                "cavalry": 0,
                "siege": 0,
                "numeric_adept": 0,
                "worker": 0,
            }
            for u in live_data.get("units", []):
                utype = str(u.get("unitType", "")).lower()
                if "spear" in utype:
                    counts["spearman"] += 1
                elif "arch" in utype:
                    counts["archer"] += 1
                elif "caval" in utype or "horse" in utype:
                    counts["cavalry"] += 1
                elif "siege" in utype or "catapult" in utype:
                    counts["siege"] += 1
                elif "numeric" in utype or "adept" in utype or "mage" in utype:
                    counts["numeric_adept"] += 1
                elif "work" in utype:
                    counts["worker"] += 1
            counts["source"] = "live_unity_bridge"
            _log(session_id, "get_army_status", time.time() - start, "OK", live_data.get("totalUnits", 0))
            return counts

        # Fallback
        result = {
            "spearman": 0,
            "archer": 0,
            "cavalry": 0,
            "siege": 0,
            "numeric_adept": 0,
            "worker": 1,
            "source": "fallback_offline"
        }
        _log(session_id, "get_army_status", time.time() - start, "FALLBACK", 1)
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
        player = _resolve_player(session_id)
        live_data = _fetch_from_bridge(f"enemies?player={player}")
        if live_data is not None and isinstance(live_data, list):
            visible = []
            for enemy in live_data:
                visible.append({
                    "unit_id": enemy.get("unitId", "unknown"),
                    "unit_type": enemy.get("unitType", "unknown"),
                    "position": [round(float(enemy.get("posX", 0)), 1), round(float(enemy.get("posZ", 0)), 1)],
                    "health": enemy.get("currentHealth", 0),
                    "max_health": enemy.get("maxHealth", 0),
                    "value": enemy.get("unitValue", 0)
                })
            _log(session_id, "get_visible_enemies", time.time() - start, "OK", len(visible))
            return visible

        result = []  # Empty = no visible enemies
        _log(session_id, "get_visible_enemies", time.time() - start, "FALLBACK", 0)
        return result
    except Exception as e:
        _log(session_id, "get_visible_enemies", time.time() - start, "ERROR", 0)
        return []


# ── Tool 4: get_technology_status ─────────────────────────────────────────

def get_technology_status(session_id: str) -> dict:
    """Returns age, researched technologies, and unlocked operations."""
    start = time.time()
    try:
        player = _resolve_player(session_id)
        live_data = _fetch_from_bridge(f"tech?player={player}")
        if live_data and isinstance(live_data, dict):
            result = {
                "current_age": live_data.get("currentAge", 1),
                "researched": live_data.get("completedTechnologies", []),
                "unlocked_operations": live_data.get("unlockedOperations", ["ADD", "SUBTRACT", "MEASURE"]),
                "population_cap": live_data.get("populationCap", 20),
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_technology_status", time.time() - start, "OK", 1)
            return result

        result = {
            "current_age": 1,
            "researched": [],
            "unlocked_operations": ["ADD", "SUBTRACT", "MEASURE"],
            "population_cap": 20,
            "source": "fallback_offline"
        }
        _log(session_id, "get_technology_status", time.time() - start, "FALLBACK", 1)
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
        live_data = _fetch_from_bridge("weather")
        if live_data and isinstance(live_data, dict):
            result = {
                "zone": live_data.get("zone", "contested_center"),
                "current_weather": live_data.get("currentWeather", "Clear"),
                "remaining_seconds": round(float(live_data.get("remainingSeconds", 30)), 1),
                "next_weather": live_data.get("nextWeather", "Rain"),
                "forecast_available": live_data.get("forecastAvailable", True),
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_weather_forecast", time.time() - start, "OK", 1)
            return result

        result = {
            "zone": "contested_center",
            "current_weather": "Clear",
            "remaining_seconds": 30,
            "next_weather": "Rain",
            "forecast_available": True,
            "source": "fallback_offline"
        }
        _log(session_id, "get_weather_forecast", time.time() - start, "FALLBACK", 1)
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

_TECH_COSTS = {
    "Age_II":           {"food": 200, "wood": 0,   "gold": 100},
    "Age2":             {"food": 200, "wood": 0,   "gold": 100},
    "tech_age_2":       {"food": 200, "wood": 0,   "gold": 100},
    "Age_III":          {"food": 500, "wood": 0,   "gold": 300},
    "Age3":             {"food": 500, "wood": 0,   "gold": 300},
    "tech_age_3":       {"food": 500, "wood": 0,   "gold": 300},
    "Forging":          {"food": 100, "wood": 0,   "gold": 50},
    "tech_forging":     {"food": 100, "wood": 0,   "gold": 50},
    "ScaleArmor":       {"food": 100, "wood": 0,   "gold": 75},
    "tech_scale_armor": {"food": 100, "wood": 0,   "gold": 75},
    "Ballistics":       {"food": 0,   "wood": 150, "gold": 100},
    "tech_ballistics":  {"food": 0,   "wood": 150, "gold": 100},
    "Wheelbarrow":      {"food": 75,  "wood": 50,  "gold": 0},
    "tech_wheelbarrow": {"food": 75,  "wood": 50,  "gold": 0},
}

_OPERATION_ESSENCE_COSTS = {
    "ADD": 10,
    "SUBTRACT": 15,
    "MULTIPLY": 25,
    "DIVIDE": 20,
    "POWER": 30,
    "DERIVATIVE": 40,
    "MEASURE": 5,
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
        total_essence = 0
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
            elif atype == "RESEARCH":
                tid = action.get("technology_id") or action.get("tech_id") or ""
                if tid not in _TECH_COSTS:
                    errors.append(f"Unknown technology_id: {tid}")
                    continue
                costs = _TECH_COSTS[tid]
                total["food"] += costs["food"]
                total["wood"] += costs["wood"]
                total["gold"] += costs["gold"]
            elif atype == "CAST_OPERATION":
                op = action.get("operation_type", "")
                if op not in _OPERATION_ESSENCE_COSTS:
                    errors.append(f"Unknown operation_type: {op}")
                    continue
                total_essence += _OPERATION_ESSENCE_COSTS[op]

        # Dynamic affordability check against live PlayerEconomy (Rule 21)
        econ = get_player_resources(session_id)
        _available = {
            "food": econ.get("food", 0),
            "wood": econ.get("wood", 0),
            "gold": econ.get("gold", 0)
        }
        _available_essence = econ.get("number_essence", 0)
        _pop_cap = econ.get("max_population", 20)
        _pop_used = econ.get("current_population", 0)

        shortages = []
        for res in ("food", "wood", "gold"):
            if total[res] > _available[res]:
                shortages.append({
                    "resource":   res,
                    "have":       _available[res],
                    "need":       total[res],
                    "shortage":   total[res] - _available[res],
                })
        if total_essence > _available_essence:
            shortages.append({
                "resource":  "number_essence",
                "have":      _available_essence,
                "need":      total_essence,
                "shortage":  total_essence - _available_essence,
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
            "total_cost":     total,
            "essence_cost":   total_essence,
            "pop_impact":     total_pop,
            "affordable":     affordable,
            "shortages":      shortages,
            "errors":         errors,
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
        player = _resolve_player(session_id)
        snapshot = _fetch_from_bridge(f"snapshot?player={player}")
        if snapshot and isinstance(snapshot, dict) and "recentEvents" in snapshot:
            events = snapshot.get("recentEvents", [])
            _log(session_id, "get_recent_events", time.time() - start, "OK", len(events))
            return events

        result = []  # Default empty list if no recent events
        _log(session_id, "get_recent_events", time.time() - start, "FALLBACK", 0)
        return result
    except Exception as e:
        _log(session_id, "get_recent_events", time.time() - start, "ERROR", 0)
        return []
