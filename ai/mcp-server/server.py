"""
NumerForge — Custom MCP Server
Section 45: Python 3.10+, Official MCP Python SDK
Section 46: 10 tools (9 live-state + 1 RAG)
Section 47: Each tool has typed input, typed output, description, validation, error, logging
Section 49: Structured logging — NO secrets, NO hidden state in logs

Usage:
    python server.py            (stdio transport; the agent service keeps one session open)

Session: the agent passes the gateway session in the request `_meta.session_id` and the host router's ticket in
`_meta.ticket`. A stdio server is reachable only by the process that spawned it, so those values are trusted; without
`_meta` the process session (`IKI_MASA_SESSION_ID`) is used, e.g. for MCP Inspector. The bridge, not this server,
decides which team a ticket may read.
"""

import json
import logging
from typing import Annotated, Any, Literal, Optional, Union

from dotenv import load_dotenv
from mcp.server.mcpserver import Context, MCPServer
from mcp.server.mcpserver.exceptions import ToolError
from pydantic import BaseModel, Field

from tools.live_state_tools import (
    get_player_resources,
    get_army_status,
    get_visible_enemies,
    get_technology_status,
    get_weather_forecast,
    estimate_plan_cost,
    get_recent_events,
    get_build_sites,
    get_situation_brief,
    local_session_id,
    bridge_ticket,
)
from tools.rag_tool import search_game_knowledge

load_dotenv()

logging.basicConfig(level=logging.INFO, format="%(message)s")  # stderr; stdout is the MCP stream
logger = logging.getLogger(__name__)

mcp = MCPServer(
    name="iki-masa-game-server",
    instructions=(
        "Read-only inspection and retrieval tools for NumerForge. "
        "NO gameplay execution — all actions go through ActionPlan → Unity Validator → host."
    ),
)


# ── Typed I/O (Section 47) ────────────────────────────────────────────────

class Tile(BaseModel):
    x: int
    y: int


class PlayerResources(BaseModel):
    wood: int
    food: int
    gold: int
    number_essence: int
    current_population: int
    max_population: int
    current_age: int
    source: str


class OwnUnit(BaseModel):
    unit_id: str
    unit_type: str
    health: float
    max_health: float
    value: int = 0
    tile: Tile
    activity: str = ""


class ArmyStatus(BaseModel):
    spearman: int
    archer: int
    cavalry: int
    siege: int
    numeric_adept: int
    scout: int = 0
    worker: int
    units_lost: dict[str, int] = {}  # per unit type, lost earlier this match (not in the counts)
    units: list[OwnUnit]
    source: str


class VisibleEnemy(BaseModel):
    unit_id: str
    unit_type: str
    zone: str
    position: list[float]
    tile: Optional[Tile]
    health: float
    max_health: float
    value: Optional[float]
    value_revealed: bool


class TechnologyStatus(BaseModel):
    current_age: int
    researched: list[str]
    unlocked_operations: list[str]
    population_cap: int
    source: str


class WeatherForecast(BaseModel):
    zone: str
    current_weather: str
    remaining_seconds: float
    next_weather: str
    after_next_weather: str
    forecast_available: bool
    source: str


class PlanAction(BaseModel):
    action_type: Literal["TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "CAST_OPERATION"]
    unit_type: Optional[str] = None
    count: Optional[int] = Field(default=None, ge=1, le=20)
    building_type: Optional[str] = None
    technology_id: Optional[str] = None
    operation_type: Optional[str] = None


class Shortage(BaseModel):
    resource: str
    have: int
    need: int
    shortage: int


class PlanCost(BaseModel):
    total_cost: dict[str, int]
    essence_cost: int
    pop_impact: int
    affordable: Optional[bool]
    live_data: bool
    live_data_error: Optional[str] = None
    shortages: list[Shortage]
    errors: list[str]


class BuildTile(Tile):
    near: Optional[str] = None  # Gathering Camp: the resource (Wood/Gold/Food) this tile sits beside


class BuildSite(BaseModel):
    building_type: str
    can_start: bool
    reason: str
    tiles: list[BuildTile]


class BuildSites(BaseModel):
    build_sites: list[BuildSite]
    source: str


class FarmField(BaseModel):
    building_id: str
    tile: Optional[Tile]
    food_remaining: Optional[int]
    state: Literal["under_construction", "renewable", "sowing", "unknown", "ready", "empty", "empty_or_sowing"]
    sowing_seconds: Optional[float]
    slots_free: Optional[int]
    gatherable: bool


class PlanDecisionFact(BaseModel):
    planId: str
    status: Literal["declined", "accepted", "execution_failed"]
    actions: list[str]
    report: str = ""
    reason: Optional[str] = None


class ActionOutcomeFact(BaseModel):
    id: str
    planId: str
    actionIndex: int
    actionType: Literal["TRAIN_UNIT", "BUILD"]
    state: Literal["Queued", "Started", "Completed", "Cancelled", "ProducerLost", "Destroyed"]


class SituationBrief(BaseModel):
    match_time_s: Optional[float]
    phase: Optional[str] = None
    army_ratio: Optional[float] = None
    army_strength: dict[str, Any] = {}
    income_per_min: Optional[int] = None
    resource_surplus: list[str] = []
    economy: dict[str, Any]
    army: dict[str, Any]
    selected_units: dict[str, list[str]] = {}
    legal_actions: Optional[dict[str, Any]] = None
    buildings: dict[str, Any]
    own_farms: Union[list[FarmField], dict[str, Any]] = []
    farm_rules: dict[str, Any] = {}
    plan_decisions: list[PlanDecisionFact] = []
    action_outcomes: list[ActionOutcomeFact] = []
    visible_enemies: dict[str, Any]
    weather: dict[str, Any]
    technology: dict[str, Any]
    enemy_buildings: Union[list[dict[str, Any]], dict[str, Any]] = []
    resources_known: dict[str, Any] = {}
    resource_sites: dict[str, Any] = {}
    base_tile: Optional[Tile] = None
    enemy_base_known: Optional[bool] = None
    enemies_seen_earlier: dict[str, Any] = {}
    explore_zones: dict[str, Any] = {}
    match_over: Optional[dict[str, Any]] = None
    obelisk_proof: dict[str, Any] = {}
    match_modifiers: list[dict[str, Any]] = []
    alerts: Union[list[dict[str, Any]], dict[str, Any]]
    source: str


class KnowledgeHit(BaseModel):
    source_id: str
    score: float
    text: str


def _session(ctx: Context) -> str:
    meta = ctx.request_context.meta or {}  # MCP 2.x: `_meta` is a dict
    ticket = meta.get("ticket")
    bridge_ticket.set(str(ticket) if ticket else None)  # every call sets it, so no ticket outlives its request
    sid = meta.get("session_id")
    return local_session_id() if sid is None else str(sid)


def _checked(result: Any) -> Any:
    """Tool-level failures become an MCP isError response instead of a malformed typed output."""
    if isinstance(result, dict) and "error" in result:
        raise ToolError(str(result["error"]))
    if isinstance(result, list) and result and isinstance(result[0], dict) and "error" in result[0]:
        raise ToolError(str(result[0]["error"]))
    return result


# ── Tools ─────────────────────────────────────────────────────────────────

@mcp.tool(name="get_player_resources")
def tool_get_player_resources(ctx: Context) -> PlayerResources:
    """Get own economy: wood, food, gold, number_essence, population, age. Does NOT reveal opponent resources."""
    return PlayerResources(**_checked(get_player_resources(session_id=_session(ctx))))


@mcp.tool(name="get_army_status")
def tool_get_army_status(ctx: Context) -> ArmyStatus:
    """Get own unit counts by type and own units ({unit_id, unit_type, health, max_health, value, tile, activity}).
    activity is what the unit does now: IDLE, MOVING, ATTACK_MOVING, ATTACKING, HOLDING, GARRISONED, BUILDING,
    GATHERING_<RESOURCE> or CARRYING_<RESOURCE>. Use unit_ids from here in MOVE_GROUP; use a unit_id from here as target_unit_id for friendly operations (ADD/MULTIPLY/POWER); value is the unit's own
    Value (Obelisk Proof sums the Values of non-worker units in the ring)."""
    return ArmyStatus(**_checked(get_army_status(session_id=_session(ctx))))


@mcp.tool(name="get_visible_enemies")
def tool_get_visible_enemies(ctx: Context) -> list[VisibleEnemy]:
    """Get currently visible enemy units (fog-filtered by VisibilityService). Hidden enemies are never returned.
    tile is the enemy's grid tile (usable as MOVE_GROUP target_tile); value is set only if revealed via MEASURE or combat."""
    return [VisibleEnemy(**e) for e in _checked(get_visible_enemies(session_id=_session(ctx)))]


@mcp.tool(name="get_technology_status")
def tool_get_technology_status(ctx: Context) -> TechnologyStatus:
    """Get current age, researched technologies, and unlocked operations."""
    return TechnologyStatus(**_checked(get_technology_status(session_id=_session(ctx))))


@mcp.tool(name="get_weather_forecast")
def tool_get_weather_forecast(ctx: Context) -> WeatherForecast:
    """Get current weather in the Contested Center; next_weather only for an Observatory owner (else Unknown)."""
    return WeatherForecast(**_checked(get_weather_forecast(session_id=_session(ctx))))


@mcp.tool(name="estimate_plan_cost")
def tool_estimate_plan_cost(actions: Annotated[list[PlanAction], Field(min_length=1, max_length=20)],
                            ctx: Context) -> PlanCost:
    """Estimate total resource cost and population impact of a proposed action list from the balance data.
    affordable is null when live resources are unavailable (live_data false): affordability is then unknown.
    Does NOT execute anything."""
    plain = [a.model_dump(exclude_none=True) for a in actions]
    return PlanCost(**_checked(estimate_plan_cost(session_id=_session(ctx), actions=plain)))


@mcp.tool(name="get_recent_events")
def tool_get_recent_events(ctx: Context) -> list[dict[str, Any]]:
    """Get recent proactive alerts for this player (under attack, enemy near base, population cap near, Obelisk target, weather shift); fog-filtered."""
    return _checked(get_recent_events(session_id=_session(ctx)))


@mcp.tool(name="get_build_sites")
def tool_get_build_sites(ctx: Context,
                         building_type: Annotated[Optional[str], Field(max_length=40)] = None) -> BuildSites:
    """Get valid BUILD target tiles near your own Town Center per building type (fog-filtered, checked with the
    validator's placement rules), plus whether age/prerequisites/cost allow building now. Pass building_type to
    filter. Use one returned tile as the BUILD action's target_tile."""
    return BuildSites(**_checked(get_build_sites(session_id=_session(ctx), building_type=building_type)))


@mcp.tool(name="get_situation_brief")
def tool_get_situation_brief(ctx: Context) -> SituationBrief:
    """One-call overview of your own side (fog-filtered): resources, population, age, army counts, own buildings and
    queues, own_farms (up to 12 nearest usable fields first: tiles, food, sowing state; gatherable means assignable now),
    farm_rules from buildings.json, army activity counts per unit type (idle workers etc.), visible-enemy counts by type and zone, known enemy buildings with tiles (visible or last seen; a MOVE_GROUP
    to that tile attacks the building), explored resource stock by type, nearest known resource tiles per type
    (resource_sites: workers sent there gather), own Town Center tile (base_tile), zones to send a Scout to (explore_zones), match_over once decided, Obelisk Proof state (target, your ring total,
    time left, score), weather, technology, last alerts, match time. A part that could not be read carries {"error"}.
    Use the single tools for unit ids, tiles and cost estimates."""
    meta = ctx.request_context.meta or {}
    return SituationBrief(**_checked(get_situation_brief(session_id=_session(ctx), conversation_id=meta.get("conversation_id"))))


@mcp.tool(name="search_game_knowledge")
def tool_search_game_knowledge(query: Annotated[str, Field(min_length=1, max_length=200)],
                               top_k: Annotated[int, Field(ge=1, le=10)] = 3) -> list[KnowledgeHit]:
    """Search static game knowledge: unit stats, counters, building requirements, rules, weather.
    Use for knowledge-only questions, not live state."""
    return [KnowledgeHit(**h) for h in _checked(search_game_knowledge(query=query, top_k=top_k))]


def main():
    logger.info(json.dumps({"event": "mcp_server_start", "transport": "stdio", "tools": 10}))
    mcp.run()


if __name__ == "__main__":
    main()
