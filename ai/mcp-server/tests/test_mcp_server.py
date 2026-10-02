"""One stdio round trip against server.py: typed tool schemas, input validation, session from `_meta`."""

import asyncio
import os
import sys
from pathlib import Path

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

SERVER_DIR = Path(__file__).resolve().parent.parent
TOOLS = {"get_player_resources", "get_army_status", "get_visible_enemies", "get_technology_status",
         "get_weather_forecast", "estimate_plan_cost", "get_recent_events", "get_build_sites",
         "search_game_knowledge", "get_situation_brief"}


async def _round_trip():
    env = dict(os.environ, UNITY_BRIDGE_URL="http://127.0.0.1:9")  # offline bridge → deterministic fallback
    params = StdioServerParameters(command=sys.executable, args=[str(SERVER_DIR / "server.py")],
                                   cwd=str(SERVER_DIR), env=env)
    async with stdio_client(params) as (read, write), ClientSession(read, write) as s:
        await s.initialize()
        specs = {t.name: t for t in (await s.list_tools()).tools}
        assert set(specs) == TOOLS, set(specs)
        assert all(t.output_schema for t in specs.values())
        assert "session_id" not in str(specs["get_player_resources"].input_schema)

        ok = await s.call_tool("get_player_resources", {}, meta={"session_id": "Player2"})
        assert ok.is_error and "temporarily unavailable" in ok.content[0].text

        bad = await s.call_tool("get_player_resources", {}, meta={"session_id": "Player3"})
        assert bad.is_error and "unauthorized session" in bad.content[0].text  # `_meta` reaches the tool
        assert (await s.call_tool("search_game_knowledge", {"query": "x", "top_k": 11})).is_error
        assert (await s.call_tool("search_game_knowledge", {"query": "x" * 201})).is_error
        assert (await s.call_tool("estimate_plan_cost", {"actions": [{"action_type": "NUKE"}]})).is_error

        # A chromadb import inside the call used to stall ~40 s behind the stdin read on Windows.
        rag = await asyncio.wait_for(s.call_tool("search_game_knowledge", {"query": "What counters Cavalry?"}), 15)
        assert not rag.is_error and rag.structured_content["result"][0]["source_id"]

        cost = await s.call_tool("estimate_plan_cost",
                                 {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2}]},
                                 meta={"session_id": "Player1"})
        assert not cost.is_error and cost.structured_content["pop_impact"] >= 2
        assert cost.structured_content["affordable"] is None and cost.structured_content["live_data"] is False


def test_mcp_server_stdio():
    asyncio.run(_round_trip())
