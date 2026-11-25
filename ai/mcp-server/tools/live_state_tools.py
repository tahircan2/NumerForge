"""
Live state tools for NumerForge MCP server.
Section 46: Tools 1-7 (non-RAG tools)
Section 47: typed input/output, description, validation, error response, logging
Section 49: Structured log format
Section 67-70: Security — fog filter, session authorization, no hidden state
Section 41: Real-time telemetry connection to UnityLiveStateBridge HTTP Server (port 8765)
"""

import os
import sys
import time
import json
import logging
import urllib.request
import urllib.error
from contextvars import ContextVar
from typing import TypedDict, List, Dict, Any, Optional

logger = logging.getLogger(__name__)

# ── Bridge Configuration (Section 41, 46) ──────────────────────────────────
BRIDGE_BASE_URL = os.getenv("UNITY_BRIDGE_URL", "http://127.0.0.1:8765")
BRIDGE_TIMEOUT = float(os.getenv("UNITY_BRIDGE_TIMEOUT", "2.0"))
TICKET_HEADER = "X-NumerForge-Ticket"
# The host router's per-request ticket (A4): the bridge serves the ticket's team; without one, the local team.
# Set by whoever handles the request (gateway thread, MCP tool call) before any bridge read; the model never sees it.
bridge_ticket: ContextVar[Optional[str]] = ContextVar("bridge_ticket", default=None)


def local_session_id() -> str:
    """Session of this MCP/agent process, set by whoever launches it (never by the model).
    IKI_MASA_SESSION_ID=player2 makes every tool read Player2's own, fog-filtered view."""
    return os.getenv("IKI_MASA_SESSION_ID", "player1")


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


# ── Player & Bridge Helper (Section 67-70) ────────────────────────────────

BRIDGE_UNAVAILABLE = "Live game data is temporarily unavailable"
BRIDGE_SESSION_MISMATCH = "Live game data refused: this AI session is not authorized for that team in Unity (or its request ticket expired)"


class BridgeSessionMismatch(Exception):
    pass


def resolve_player(session_id) -> str:
    """
    Session → "Player1" | "Player2". Anything else raises: identity is never guessed or defaulted (Rule 10).
    The LLM cannot set it; the gateway/launcher supplies the session.
    """
    sid = str(session_id or "").strip().lower()
    if sid not in ("player1", "player2"):
        raise ValueError("unauthorized session")
    return "Player" + sid[-1]


def _fetch_from_bridge(endpoint: str, timeout: float = BRIDGE_TIMEOUT) -> Optional[Any]:
    """
    Fetches JSON data from Unity Live State Bridge HTTP server.
    Returns parsed dict/list on success, or None when Unity is unreachable; callers report BRIDGE_UNAVAILABLE and
    never invent state. A 403 (session is not the bridge's team, or the ticket is unknown/expired) raises
    BridgeSessionMismatch instead.
    """
    url = f"{BRIDGE_BASE_URL.rstrip('/')}/{endpoint.lstrip('/')}"
    headers = {"User-Agent": "NumerForge-MCP/1.0"}
    if bridge_ticket.get():
        headers[TICKET_HEADER] = bridge_ticket.get()
    try:
        req = urllib.request.Request(url, headers=headers)
        with urllib.request.urlopen(req, timeout=timeout) as response:
            if response.status == 200:
                raw = response.read().decode("utf-8")
                return json.loads(raw)
    except urllib.error.HTTPError as e:
        if e.code == 403:
            raise BridgeSessionMismatch(BRIDGE_SESSION_MISMATCH)
        return None
    except Exception:
        return None
    return None


# ── Tool 1: get_player_resources ──────────────────────────────────────────

def get_player_resources(session_id: str) -> dict:
    """Returns own economy. Hidden enemy economy is NEVER returned."""
    start = time.time()
    try:
        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"resources?player_id={player}")
        if live_data and isinstance(live_data, dict) and "wood" in live_data:
            result = {
                "wood": live_data.get("wood", 0),
                "food": live_data.get("food", 0),
                "gold": live_data.get("gold", 0),
                "number_essence": live_data.get("number_essence", 0),
                "current_population": live_data.get("current_population", 0),
                "max_population": live_data.get("population_cap", 20),
                "current_age": live_data.get("current_age", 1),
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_player_resources", time.time() - start, "OK", 1)
            return result

        _log(session_id, "get_player_resources", time.time() - start, "UNAVAILABLE", 0)
        return {"error": BRIDGE_UNAVAILABLE}
    except Exception as e:
        _log(session_id, "get_player_resources", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 2: get_army_status ───────────────────────────────────────────────

def get_army_status(session_id: str) -> dict:
    """Returns own unit counts by type and own units (stable `unit_id` for CAST_OPERATION targets)."""
    start = time.time()
    try:
        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"army?player_id={player}")
        # Bridge /army serves LiveArmyDto: counts {worker, spearman, ...} + units [LiveUnitDto] (own, alive).
        if live_data and isinstance(live_data, dict) and "spearman" in live_data:
            keys = ("spearman", "archer", "cavalry", "siege", "numeric_adept", "scout", "worker")
            counts = {k: int(live_data.get(k, 0)) for k in keys}
            # Lost earlier this match, per unit type (not in the counts above): "lost" is not "never trained".
            counts["units_lost"] = {e["type"]: int(e.get("count", 0)) for e in live_data.get("units_lost") or [] if e.get("type")}
            counts["units"] = [{
                "unit_id": u.get("unit_id", ""),
                "unit_type": u.get("unit_type", ""),
                "health": u.get("hp", 0),
                "max_health": u.get("max_hp", 0),
                "value": u.get("value", 0),
                "tile": {"x": u.get("grid_x", 0), "y": u.get("grid_y", 0)},
                # IDLE, MOVING, ATTACK_MOVING, ATTACKING, HOLDING, GARRISONED, BUILDING, GATHERING_<RES>, CARRYING_<RES>
                "activity": u.get("state", ""),
            } for u in live_data.get("units") or []]
            counts["source"] = "live_unity_bridge"
            _log(session_id, "get_army_status", time.time() - start, "OK", sum(counts[k] for k in keys))
            return counts

        _log(session_id, "get_army_status", time.time() - start, "UNAVAILABLE", 0)
        return {"error": BRIDGE_UNAVAILABLE}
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
        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"enemies?player_id={player}")
        # Bridge /enemies serves {"visible_enemies": [LiveVisibleEnemyDto]}, already fog-filtered by VisibilityService.
        if isinstance(live_data, dict) and isinstance(live_data.get("visible_enemies"), list):
            visible = []
            for enemy in live_data["visible_enemies"]:
                revealed = bool(enemy.get("value_revealed", False))
                visible.append({
                    "unit_id": enemy.get("unit_id", "unknown"),
                    "unit_type": enemy.get("unit_type", "unknown"),
                    "zone": enemy.get("zone", ""),
                    "position": [round(float(enemy.get("pos_x", 0)), 1), round(float(enemy.get("pos_z", 0)), 1)],
                    "tile": {"x": enemy["grid_x"], "y": enemy["grid_y"]} if "grid_x" in enemy else None,
                    "health": enemy.get("hp", 0),
                    "max_health": enemy.get("max_hp", 0),
                    "value": enemy.get("value", 0) if revealed else None,
                    "value_revealed": revealed,
                })
            _log(session_id, "get_visible_enemies", time.time() - start, "OK", len(visible))
            return visible

        _log(session_id, "get_visible_enemies", time.time() - start, "UNAVAILABLE", 0)
        return [{"error": BRIDGE_UNAVAILABLE}]
    except Exception as e:
        _log(session_id, "get_visible_enemies", time.time() - start, "ERROR", 0)
        return [{"error": str(e)}]


# ── Tool 4: get_technology_status ─────────────────────────────────────────

def get_technology_status(session_id: str) -> dict:
    """Returns age, researched technologies, and unlocked operations."""
    start = time.time()
    try:
        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"tech?player_id={player}")
        if live_data and isinstance(live_data, dict):
            result = {
                "current_age": live_data.get("current_age", 1),
                "researched": live_data.get("researched", []),
                "unlocked_operations": live_data.get("unlocked_operations", unlocked_operations(live_data.get("current_age", 1))),
                "population_cap": live_data.get("population_cap", 20),
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_technology_status", time.time() - start, "OK", 1)
            return result

        _log(session_id, "get_technology_status", time.time() - start, "UNAVAILABLE", 0)
        return {"error": BRIDGE_UNAVAILABLE}
    except Exception as e:
        _log(session_id, "get_technology_status", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 5: get_weather_forecast ──────────────────────────────────────────

def get_weather_forecast(session_id: str) -> dict:
    """
    Returns Contested Center weather state; next weather only for an Observatory owner.
    MVP: single zone only (Section 34).
    """
    start = time.time()
    try:
        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"weather?player_id={player}")
        if live_data and isinstance(live_data, dict):
            forecast = bool(live_data.get("forecast_available", False))
            result = {
                "zone": live_data.get("zone", "contested_center"),
                "current_weather": live_data.get("current_weather", "Clear"),
                "remaining_seconds": round(float(live_data.get("remaining_seconds", 0)), 1),
                "next_weather": live_data.get("next_weather", "Unknown") if forecast else "Unknown",
                "after_next_weather": live_data.get("after_next_weather", "Unknown") if forecast else "Unknown",
                "forecast_available": forecast,
                "source": "live_unity_bridge"
            }
            _log(session_id, "get_weather_forecast", time.time() - start, "OK", 1)
            return result

        _log(session_id, "get_weather_forecast", time.time() - start, "UNAVAILABLE", 0)
        return {"error": BRIDGE_UNAVAILABLE}
    except Exception as e:
        _log(session_id, "get_weather_forecast", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 6: estimate_plan_cost ────────────────────────────────────────────

# Balance data loaded from ai/rag/knowledge/*.json — the same files Unity's GameData reads (AGENTS.md §1).
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "rag"))
from knowledge_base import KNOWLEDGE_DIR as _KNOWLEDGE_DIR  # noqa: E402  (also right inside the frozen package)


def _load_knowledge(name: str):
    with open(os.path.join(_KNOWLEDGE_DIR, name + ".json"), encoding="utf-8") as f:
        return json.load(f)


def _normalize(s: str) -> str:
    return "".join(ch.lower() for ch in (s or "") if ch.isalnum())


_UNIT_COSTS = {u["name"]: dict(u["cost"], pop=u["populationCost"]) for u in _load_knowledge("units")}
_BUILDING_COSTS = {b["name"]: b["cost"] for b in _load_knowledge("buildings") if not b.get("isStartingBuilding")}
_FARM_RULES = {k: v for b in _load_knowledge("buildings") if b["name"] == "Farm" for k, v in b.items()
               if k in {"renewableFood", "foodCapacity", "reseedWood", "reseedSeconds", "maxGatherers", "gatherYield"}}
# Technologies are matched by key, id, display name or alias (case/separator-insensitive), like GameData.FindTechnology.
_TECH_COSTS = {}
for _t in _load_knowledge("technologies"):
    for _name in [_t["key"], _t["id"], _t["name"]] + _t.get("aliases", []):
        _TECH_COSTS[_normalize(_name)] = _t["cost"]
_HYPOTHESES = {h["id"]: h for h in _load_knowledge("hypotheses")}
_OPERATION_ESSENCE_COSTS = {o["name"]: o["essenceCost"] for o in _load_knowledge("operations") if o.get("type") == "operation"}
_OPERATION_AGES = {o["name"]: o["age"] for o in _load_knowledge("operations") if o.get("type") == "operation"}
_PROOF = _load_knowledge("game_constants")["obeliskProof"]


def unlocked_operations(age: int) -> list:
    return [name for name, op_age in _OPERATION_AGES.items() if op_age <= age]


def estimate_plan_cost(session_id: str, actions: list) -> dict:
    """
    Estimates cost of a proposed action list from the authoritative balance tables.
    Section 64.3: costs are NEVER derived from LLM output.
    affordable is computed from actual PlayerEconomy — never hardcoded; without live data it is None, not False.
    """
    start = time.time()
    try:
        resolve_player(session_id)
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
                if _normalize(tid) not in _TECH_COSTS:
                    errors.append(f"Unknown technology_id: {tid}")
                    continue
                costs = _TECH_COSTS[_normalize(tid)]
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
        if "error" in econ:
            result = {
                "total_cost":      total,
                "essence_cost":    total_essence,
                "pop_impact":      total_pop,
                "affordable":      None,
                "live_data":       False,
                "live_data_error": econ["error"],
                "shortages":       [],
                "errors":          errors,
            }
            _log(session_id, "estimate_plan_cost", time.time() - start, "NO_LIVE_DATA", len(actions))
            return result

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
            "live_data":      True,
            "shortages":      shortages,
            "errors":         errors,
        }
        _log(session_id, "estimate_plan_cost", time.time() - start, "OK", len(actions))
        return result
    except Exception as e:
        _log(session_id, "estimate_plan_cost", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 9: get_build_sites ───────────────────────────────────────────────

MAX_TILES_PER_TYPE = 5


def get_build_sites(session_id: str, building_type: Optional[str] = None) -> dict:
    """
    Returns valid BUILD target tiles near the requesting player's Town Center, per constructible
    building type, computed by Unity with the same placement check the ActionPlan validator runs.
    Tiles are 0-based grid column/row — use one directly as a BUILD action's target_tile.
    Unexplored tiles are never returned (fog filter applied in Unity).
    building_type: optional filter, must be a constructible type from buildings.json.
    """
    start = time.time()
    try:
        if building_type is not None and building_type not in _BUILDING_COSTS:
            _log(session_id, "get_build_sites", time.time() - start, "INVALID_INPUT", 0)
            return {"error": f"Unknown or non-constructible building_type: {str(building_type)[:40]}",
                    "allowed": sorted(_BUILDING_COSTS)}

        player = resolve_player(session_id)
        live_data = _fetch_from_bridge(f"build_sites?player_id={player}")
        if live_data and isinstance(live_data, dict) and isinstance(live_data.get("build_sites"), list):
            sites = []
            for s in live_data["build_sites"]:
                btype = s.get("building_type")
                if btype not in _BUILDING_COSTS or (building_type and btype != building_type):
                    continue
                tiles = [{"x": int(t.get("x", 0)), "y": int(t.get("y", 0)), **({"near": t["near"]} if t.get("near") else {})}
                         for t in (s.get("tiles") or [])[:MAX_TILES_PER_TYPE]]
                sites.append({
                    "building_type": btype,
                    "can_start": bool(s.get("can_start", False)),
                    "reason": str(s.get("reason", ""))[:120],
                    "tiles": tiles,
                })
            _log(session_id, "get_build_sites", time.time() - start, "OK", len(sites))
            return {"build_sites": sites, "source": "live_unity_bridge"}

        _log(session_id, "get_build_sites", time.time() - start, "UNAVAILABLE", 0)
        return {"error": BRIDGE_UNAVAILABLE}
    except Exception as e:
        _log(session_id, "get_build_sites", time.time() - start, "ERROR", 0)
        return {"error": str(e)}


# ── Tool 7: get_recent_events ─────────────────────────────────────────────

def get_recent_events(session_id: str) -> list:
    """
    Returns recent proactive alerts (under attack, enemy near base, population cap, Obelisk target, weather shift) built from the player's own visible state.
    Hidden events (enemy behind fog) are NOT returned.
    """
    start = time.time()
    try:
        player = resolve_player(session_id)
        data = _fetch_from_bridge(f"events?player_id={player}")
        if data and isinstance(data, dict) and "events" in data:
            events = data.get("events", [])
            _log(session_id, "get_recent_events", time.time() - start, "OK", len(events))
            return events

        _log(session_id, "get_recent_events", time.time() - start, "UNAVAILABLE", 0)
        return [{"error": BRIDGE_UNAVAILABLE}]
    except Exception as e:
        _log(session_id, "get_recent_events", time.time() - start, "ERROR", 0)
        return [{"error": str(e)}]


# ── Tool 10: get_situation_brief ──────────────────────────────────────────

MAX_BRIEF_ALERTS = 5


# Advice threshold, not game data: a zone the player has seen at least this share of needs no Scout.
EXPLORED_ENOUGH_PCT = 60


def explore_zones(player: str, explored: Optional[dict] = None, enemy_base_known: bool = False) -> dict:
    """Named zones a Scout can be sent to (MOVE_GROUP / TRAIN_UNIT target_zone): Player1 starts South, Player2 North
    (MapEconomyGenerator spawn 0 / 1). Names only; what lies there stays fogged until a unit sees it. Zones the player
    has already explored (`explored`: zone -> percent, from their own fog) are left out, and so is the enemy side once
    the enemy Town Center has been seen; an empty list = nothing there left to scout."""
    home, enemy = ("South", "North") if player == "Player1" else ("North", "South")
    zones = {"home": [home + "Forest", home + "Mine"], "center": ["CentralWest", "CentralCenter", "CentralEast"],
             "enemy_side": [] if enemy_base_known else [enemy + "Forest", enemy + "Mine"]}
    explored = explored or {}
    return {k: [z for z in v if explored.get(z, 0) < EXPLORED_ENOUGH_PCT] for k, v in zones.items()}


def _seen_enemies(snap: dict, now) -> dict:
    """Enemy units the player saw earlier and does not see now, by type: count, newest sighting age and public zones.
    Positions may have changed since; the bridge sends no tiles for them."""
    out = {}
    for e in snap.get("seen_enemies") or []:
        entry = out.setdefault(e.get("unit_type", "?"), {"count": 0, "seen_s_ago": None, "zones": []})
        entry["count"] += int(e.get("count", 0))
        seen_at = e.get("seen_at")
        if isinstance(now, (int, float)) and isinstance(seen_at, (int, float)) and seen_at > 0:
            ago = round(max(0.0, float(now) - float(seen_at)))
            entry["seen_s_ago"] = ago if entry["seen_s_ago"] is None else min(entry["seen_s_ago"], ago)
        zone = e.get("zone")
        if zone and zone != "Unknown" and zone not in entry["zones"]:
            entry["zones"].append(zone)
    return out
MAX_SITES_PER_RESOURCE = 3


def _enemy_building(b: dict, now) -> dict:
    """A building not marked visible is a last-seen record: its HP and existence are as of `seen_s_ago`."""
    entry = {"building_type": b.get("building_type", "?"), "tile": {"x": b.get("grid_x", -1), "y": b.get("grid_y", -1)},
             "health": b.get("hp", 0), "max_health": b.get("max_hp", 0),
             "visibility": "visible" if b.get("visible") is True else "last_seen"}
    if entry["visibility"] == "last_seen":
        seen_at = b.get("seen_at")
        entry["seen_s_ago"] = (round(max(0.0, float(now) - float(seen_at))) if isinstance(now, (int, float))
                               and isinstance(seen_at, (int, float)) and seen_at > 0 else None)
    return entry


def _match_modifiers(snap: dict) -> list[dict]:
    """Active Hypotheses (match modifiers, both players): the host sends their ids, the numbers come from hypotheses.json."""
    out = []
    for hid in snap.get("hypotheses") or []:
        h = _HYPOTHESES.get(hid)
        if h:
            out.append({"id": hid, "name": h["name"], "effect": h["description"]})
    return out


MAX_BRIEF_FARMS = 12


def _own_farms(snapshot: dict, player: str, base_tile: Optional[dict], economy: dict) -> list[dict]:
    farms = []
    for b in snapshot.get("buildings") or []:
        if b.get("building_type") != "Farm" or b.get("team_id") != player or b.get("is_destroyed"):
            continue
        x, y = b.get("grid_x"), b.get("grid_y")
        tile = {"x": x, "y": y} if type(x) is int and type(y) is int and x >= 0 and y >= 0 else None
        food, sowing = b.get("field_food"), b.get("field_sowing_seconds")
        food = food if type(food) is int and food >= 0 else None
        sowing = sowing if type(sowing) in (int, float) and sowing >= 0 else None
        slots = b.get("field_slots_free")
        slots = slots if type(slots) is int and slots >= 0 else None
        if b.get("is_under_construction"):
            state, food, sowing, slots = "under_construction", None, None, None
        elif _FARM_RULES.get("renewableFood"):
            state, food, sowing = "renewable", None, 0.0
        elif sowing is not None and sowing > 0:
            state = "sowing"
        elif food is None:
            state = "unknown"
        elif food > 0:
            state = "ready"
        else:
            state = "empty" if sowing == 0 else "empty_or_sowing"
        reseed = _FARM_RULES.get("reseedWood")
        affordable = type(reseed) is int and reseed >= 0 and economy.get("wood", 0) >= reseed
        gatherable = tile is not None and slots is not None and slots > 0 and (
            state in {"ready", "renewable", "sowing"} or state == "empty" and affordable)
        farms.append({"building_id": b.get("building_id") or "", "tile": tile, "food_remaining": food,
                      "state": state, "sowing_seconds": sowing, "slots_free": slots, "gatherable": gatherable})
    def distance(farm):
        t = farm["tile"]
        return abs(t["x"] - base_tile["x"]) + abs(t["y"] - base_tile["y"]) if t and base_tile else 0
    return sorted(farms, key=lambda f: (not f["gatherable"], distance(f)))[:MAX_BRIEF_FARMS]


def get_situation_brief(session_id: str, conversation_id: str | None = None) -> dict:
    """
    One fog-filtered overview: own economy, army counts, own buildings and queues (unit types in production),
    visible-enemy counts by type and zone, enemy units seen earlier (type, zone, age), known enemy buildings (visible, or last seen with its age), explored resource stock, Obelisk Proof state, weather,
    technology, recent alerts, match time. Built from the same bridge views as the single tools, so it
    carries nothing they would not; without the bridge it is an error, never zeros.
    """
    start = time.time()
    try:
        player = resolve_player(session_id)
        economy = get_player_resources(session_id)
        if "error" in economy:
            _log(session_id, "get_situation_brief", time.time() - start, "UNAVAILABLE", 0)
            return {"error": economy["error"]}

        def part(result):
            return {"error": result[0]["error"]} if isinstance(result, list) and result and "error" in result[0] else result

        army = get_army_status(session_id)
        # What each unit type is doing ({"Worker": {"IDLE": 2, "GATHERING_WOOD": 3}}): idle workers and idle soldiers
        # are the first thing to fix; unit ids per activity come from get_army_status.
        activity = {}
        own_types = {u["unit_id"]: u["unit_type"] for u in army.get("units") or []}
        for u in army.get("units") or []:
            per_type = activity.setdefault(u["unit_type"], {})
            per_type[u["activity"] or "UNKNOWN"] = per_type.get(u["activity"] or "UNKNOWN", 0) + 1
        army = {k: v for k, v in army.items() if k not in ("units", "source")}
        if "error" not in army:
            army["activity"] = activity
        enemies = part(get_visible_enemies(session_id))
        if isinstance(enemies, list):
            by_type, by_zone = {}, {}
            for e in enemies:
                by_type[e["unit_type"]] = by_type.get(e["unit_type"], 0) + 1
                by_zone[e["zone"] or "unknown"] = by_zone.get(e["zone"] or "unknown", 0) + 1
            enemies = {"count": len(enemies), "by_type": by_type, "by_zone": by_zone}

        snapshot = _fetch_from_bridge(f"snapshot?player_id={player}")
        buildings, in_production = {}, {}
        for b in (snapshot or {}).get("buildings") or []:
            if b.get("team_id") != player or b.get("is_destroyed"):
                continue
            entry = buildings.setdefault(b.get("building_type", "?"), {"count": 0, "under_construction": 0, "queued": 0})
            entry["count"] += 1
            entry["under_construction"] += int(bool(b.get("is_under_construction")))
            entry["queued"] += int(b.get("queue_count", 0)) + int(b.get("research_queue_count", 0))
            # Units already paid for and queued (their population is counted): the adviser must not suggest them again.
            for unit in b.get("queue_units") or []:
                entry.setdefault("training", {})[unit] = entry.get("training", {}).get(unit, 0) + 1
                in_production[unit] = in_production.get(unit, 0) + 1
            if b.get("research"):
                entry["researching"] = b["research"]
        # Destroyed earlier this match, per type: the player did build these.
        for e in (snapshot or {}).get("buildings_lost") or []:
            if e.get("type"):
                buildings.setdefault(e["type"], {"count": 0, "under_construction": 0, "queued": 0})["lost"] = int(e.get("count", 0))
        health = _fetch_from_bridge("health")
        snap = snapshot or {}
        # Bridge already limits enemy buildings to visible or last seen; tile is a valid MOVE_GROUP target (= attack it).
        enemy_buildings = [_enemy_building(b, snap.get("simulation_time")) for b in snap.get("buildings") or []
                           if b.get("team_id") not in (player, "", None) and not b.get("is_destroyed")]
        enemy_base_known = any(b["building_type"] == "TownCenter" for b in enemy_buildings)
        # Bridge sends stock as last seen; only `visible` nodes are current. Unknown stock is never reported as zero.
        known_nodes = [n for n in snap.get("resource_nodes") or [] if n.get("explored") and not n.get("is_depleted")]
        resources_known = {}
        for n in known_nodes:
            entry = resources_known.setdefault(n.get("resource_type", "?"),
                                               {"nodes": 0, "remaining_last_seen": 0, "visible_nodes": 0, "remaining_visible": 0})
            amount = int(n.get("amount_remaining", 0))
            entry["nodes"] += 1
            entry["remaining_last_seen"] += amount
            if n.get("visible"):
                entry["visible_nodes"] += 1
                entry["remaining_visible"] += amount
        own_tc = next((b for b in snap.get("buildings") or [] if b.get("team_id") == player
                       and b.get("building_type") == "TownCenter" and not b.get("is_destroyed")), None)
        base_tile = {"x": own_tc.get("grid_x", -1), "y": own_tc.get("grid_y", -1)} if own_tc else None
        own_farms = _own_farms(snap, player, base_tile, economy)
        # Nearest known nodes per type: a MOVE_GROUP of workers (or a TRAIN_UNIT target) on one of these tiles gathers it.
        resource_sites = {}
        for n in known_nodes:
            tile = {"x": n.get("grid_x", -1), "y": n.get("grid_y", -1)}
            dist = abs(tile["x"] - base_tile["x"]) + abs(tile["y"] - base_tile["y"]) if base_tile else 0
            resource_sites.setdefault(n.get("resource_type", "?"), []).append((dist, tile))
        resource_sites = {k: [t for _, t in sorted(v, key=lambda e: e[0])[:MAX_SITES_PER_RESOURCE]]
                          for k, v in resource_sites.items()}
        mine, theirs = (snap.get("proofs_p1", 0), snap.get("proofs_p2", 0)) if player == "Player1" else (snap.get("proofs_p2", 0), snap.get("proofs_p1", 0))
        proof = {"active": bool(snap.get("proof_active")), "my_proofs": mine, "enemy_proofs": theirs,
                 "proofs_to_win": _PROOF["proofsToWin"], "zone_radius_m": _PROOF["zoneRadius"], "hold_s": _PROOF["holdSeconds"]}
        if proof["active"]:
            proof.update(target=snap.get("proof_target", 0), my_ring_total=snap.get("proof_ring_total", 0),
                         remaining_s=round(float(snap.get("proof_remaining", 0)), 1))
        alerts = part(get_recent_events(session_id))

        decisions = [
            {k: v for k, v in row.items() if k != "conversation"}
            for row in (snap.get("plan_decisions") or [])[-24:]
            if conversation_id and row.get("conversation") == conversation_id
        ]
        plan_ids = {row["planId"] for row in decisions}
        outcomes = [row for row in (snap.get("action_outcomes") or [])[-256:] if row.get("planId") in plan_ids]
        winner = snap.get("match_winner") or ""
        # Host-derived from the player's own state and fog memory (ProactiveAlertService); ratio -1 = no enemy soldiers known.
        # No phase = not derived yet (JsonUtility writes a missing object as defaults), so none of it is a signal.
        adv = snap.get("advisor") or {}
        adv = adv if adv.get("phase") else {}
        ratio = adv.get("army_ratio")
        # The player's own selection by type; an id outside the own army is dropped.
        selected = {}
        for uid in snap.get("selected_unit_ids") or []:
            if uid in own_types:
                selected.setdefault(own_types[uid], []).append(uid)
        result = {
            "match_over": {"winner_is_me": winner == player, "by_surrender": bool(snap.get("match_surrender")),
                           "by_proof": bool(snap.get("match_proof"))} if winner else None,
            "snapshot_version": snap.get("snapshot_version"),
            "match_time_s": round(float(health["match_time"]), 1) if isinstance(health, dict) and "match_time" in health else None,
            "phase": adv.get("phase") or None,
            "army_ratio": ratio if isinstance(ratio, (int, float)) and ratio >= 0 else None,
            "army_strength": {"own_pop": adv["own_army"], "known_enemy_pop": adv["known_enemy_army"]} if "own_army" in adv else {},
            "income_per_min": adv.get("income_per_min"),
            "resource_surplus": adv.get("resource_surplus") or [],
            "economy": {k: v for k, v in economy.items() if k != "source"},
            "army": army,
            "selected_units": selected,
            # Host GameActionValidator gates without tile/target (T2.3): trainable now with the most it accepts,
            # constructible types (tile from get_build_sites), operations a ready Numeric Adept can pay for.
            # T5.2: only the three own-state lists of LegalActionsDto; any other host field never reaches the model.
            "legal_actions": {k: v for k, v in (snap.get("legal_actions") or {}).items()
                              if k in ("train", "build", "operations")} if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "in_production": in_production if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "buildings": buildings if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "own_farms": own_farms if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "farm_rules": _FARM_RULES,
            "plan_decisions": decisions,
            "action_outcomes": outcomes,
            "visible_enemies": enemies,
            "weather": {k: v for k, v in get_weather_forecast(session_id).items() if k != "source"},
            "technology": {k: v for k, v in get_technology_status(session_id).items() if k not in ("source", "population_cap")},
            "enemy_buildings": enemy_buildings if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "resources_known": resources_known if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "resource_sites": resource_sites if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "base_tile": base_tile,
            "enemy_base_known": enemy_base_known if snapshot else None,
            "enemies_seen_earlier": _seen_enemies(snap, snap.get("simulation_time")) if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "explore_zones": explore_zones(player, {z.get("zone"): int(z.get("explored_pct", 0))
                                                    for z in snap.get("zones_explored") or []}, enemy_base_known),
            "obelisk_proof": proof if snapshot else {"error": BRIDGE_UNAVAILABLE},
            "match_modifiers": _match_modifiers(snap) if snapshot else [],
            "alerts": alerts if isinstance(alerts, dict) else alerts[-MAX_BRIEF_ALERTS:],  # newest last
            "source": "live_unity_bridge",
        }
        _log(session_id, "get_situation_brief", time.time() - start, "OK", 1)
        return result
    except Exception as e:
        _log(session_id, "get_situation_brief", time.time() - start, "ERROR", 0)
        return {"error": str(e)}
