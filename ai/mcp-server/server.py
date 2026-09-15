"""
İki Masa — Custom MCP Server
Section 45: Python 3.10+, Official MCP Python SDK
Section 46: 8 tools (7 live-state + 1 RAG)
Section 47: Each tool has typed input, typed output, description, validation, error, logging
Section 49: Structured logging — NO secrets, NO hidden state in logs

Usage:
    python server.py

Environment:
    Copy .env.example to .env and fill in values.
"""

import os
import logging
import json
from dotenv import load_dotenv
from mcp.server import FastMCP

from tools.live_state_tools import (
    get_player_resources,
    get_army_status,
    get_visible_enemies,
    get_technology_status,
    get_weather_forecast,
    estimate_plan_cost,
    get_recent_events,
)
from tools.rag_tool import search_game_knowledge

load_dotenv()

# ── Logging setup ─────────────────────────────────────────────────────────
logging.basicConfig(
    level=logging.INFO,
    format="%(message)s",  # Structured JSON lines — see Section 49
)
logger = logging.getLogger(__name__)

# ── MCP Server ────────────────────────────────────────────────────────────
mcp = FastMCP(
    name="iki-masa-game-server",
    version="0.1.0",
    description=(
        "Custom MCP server for İki Masa Agentic Multiplayer RTS. "
        "Provides 8 read-only inspection and retrieval tools. "
        "NO gameplay execution — all actions go through ActionPlan → Unity Validator → Photon."
    ),
)

# ── Tool 1: get_player_resources ──────────────────────────────────────────
@mcp.tool()
def tool_get_player_resources() -> dict:
    """
    Returns the requesting player's current resource counts.
    Output: {wood, food, gold, number_essence}
    Does NOT return opponent's resources (security: fog filter applied).
    """
    # session_id will be injected via MCP context in full implementation
    return get_player_resources(session_id="__ctx__")


# ── Tool 2: get_army_status ───────────────────────────────────────────────
@mcp.tool()
def tool_get_army_status() -> dict:
    """
    Returns the requesting player's own military unit counts by type.
    Output: {spearman: int, archer: int, cavalry: int, siege: int, numeric_adept: int}
    """
    return get_army_status(session_id="__ctx__")


# ── Tool 3: get_visible_enemies ───────────────────────────────────────────
@mcp.tool()
def tool_get_visible_enemies() -> list:
    """
    Returns currently visible enemy units filtered by VisibilityService.
    Hidden enemies are NEVER returned. Each entry: {unit_type, count, zone}.
    Value is included only if previously revealed via MEASURE or combat.
    """
    return get_visible_enemies(session_id="__ctx__")


# ── Tool 4: get_technology_status ─────────────────────────────────────────
@mcp.tool()
def tool_get_technology_status() -> dict:
    """
    Returns the player's current age, researched technologies, and
    unlocked mathematical operations.
    Output: {current_age: int, researched: [...], unlocked_operations: [...]}
    """
    return get_technology_status(session_id="__ctx__")


# ── Tool 5: get_weather_forecast ──────────────────────────────────────────
@mcp.tool()
def tool_get_weather_forecast() -> dict:
    """
    Returns current weather in the Contested Center zone and upcoming forecast.
    Output: {zone, current_weather, remaining_seconds, next_weather, forecast_available}
    MVP: only one weather zone (Contested Center). Player base areas are always Clear.
    """
    return get_weather_forecast(session_id="__ctx__")


# ── Tool 6: estimate_plan_cost ────────────────────────────────────────────
@mcp.tool()
def tool_estimate_plan_cost(actions: list) -> dict:
    """
    Estimates total resource cost and population impact of a proposed action list.
    Does NOT execute any actions. Output: {total_cost, affordable, shortages, pop_impact}
    Costs are derived from Section 8.1-8.2 balance tables (authoritative source).
    actions: list of {action_type, unit_type?, count?, building_type?}
    """
    return estimate_plan_cost(session_id="__ctx__", actions=actions)


# ── Tool 7: get_recent_events ─────────────────────────────────────────────
@mcp.tool()
def tool_get_recent_events() -> list:
    """
    Returns recent visible gameplay events for the requesting player.
    Only player-visible events are returned (fog filter applied).
    Each entry: {type, zone, seconds_ago, visibility}
    Hidden events (e.g., enemy worker killed in fog) are NOT returned.
    """
    return get_recent_events(session_id="__ctx__")


# ── Tool 8: search_game_knowledge ─────────────────────────────────────────
@mcp.tool()
def tool_search_game_knowledge(query: str, top_k: int = 3) -> list:
    """
    Retrieves relevant game knowledge from the RAG index (static knowledge only).
    Use for: unit stats, counters, building requirements, tech effects, rules, weather.
    Do NOT use for live game state (use live-state tools instead).
    Output: [{source_id, score, text}, ...]
    query: natural language query (max 200 chars)
    top_k: number of results (1-10)
    """
    return search_game_knowledge(query=query, top_k=top_k)


# ── Entry point ───────────────────────────────────────────────────────────
if __name__ == "__main__":
    host = os.getenv("MCP_SERVER_HOST", "127.0.0.1")
    port = int(os.getenv("MCP_SERVER_PORT", "8765"))
    logger.info(json.dumps({
        "event": "mcp_server_start",
        "host": host,
        "port": port,
        "tools": 8,
    }))
    mcp.run()
