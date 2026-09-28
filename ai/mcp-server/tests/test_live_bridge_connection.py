"""
Live State Bridge Integration Test — İki Masa
Verifies that all 7 live state tools in live_state_tools.py:
1. Connect smoothly to UnityLiveStateBridge HTTP Server if running.
2. Fall back gracefully without crashing when offline.
3. Protect against hidden state leakage (Rule 9, Section 67-70).
4. Correctly derive player perspective from session_id (Rule 10).
"""

import sys
import os
import http.server
import threading
import json

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))

from tools.live_state_tools import (
    get_player_resources,
    get_army_status,
    get_visible_enemies,
    get_technology_status,
    get_weather_forecast,
    estimate_plan_cost,
    get_recent_events,
    get_build_sites,
    resolve_player,
)


def test_session_resolution():
    """Only Player1/Player2 resolve; any other session is rejected, never defaulted to Player1."""
    assert resolve_player("Player1") == "Player1" and resolve_player("player1") == "Player1"
    assert resolve_player("Player2") == "Player2" and resolve_player("PLAYER2") == "Player2"
    for bad in ("session_p2_client", "random_session", "", None, "Player3", "player1; x"):
        try:
            resolve_player(bad)
            assert False, f"accepted {bad!r}"
        except ValueError:
            pass
    # A rejected session gets no data at all, not Player1's view.
    assert "error" in get_player_resources("client") and get_visible_enemies("client") == []
    assert "error" in estimate_plan_cost("client", [])


def test_offline_fallback():
    """When Unity bridge is offline, all 7 tools must return safe fallback data and never crash."""
    session_id = "player1"

    # Tool 1: Resources
    res = get_player_resources(session_id)
    assert "wood" in res and "food" in res and "gold" in res
    assert res.get("source") in ("live_unity_bridge", "fallback_offline")

    # Tool 2: Army
    army = get_army_status(session_id)
    assert "spearman" in army and "worker" in army
    assert army.get("source") in ("live_unity_bridge", "fallback_offline")

    # Tool 3: Enemies
    enemies = get_visible_enemies(session_id)
    assert isinstance(enemies, list)

    # Tool 4: Tech
    tech = get_technology_status(session_id)
    assert "current_age" in tech and "unlocked_operations" in tech

    # Tool 5: Weather
    weather = get_weather_forecast(session_id)
    assert "current_weather" in weather and "zone" in weather

    # Tool 6: Cost Estimation
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2}]
    cost = estimate_plan_cost(session_id, actions)
    assert "total_cost" in cost
    assert cost["total_cost"]["food"] == 120
    assert cost["total_cost"]["gold"] == 40
    assert "affordable" in cost

    # Tool 7: Events
    events = get_recent_events(session_id)
    assert isinstance(events, list)


FIXTURE = os.path.join(os.path.dirname(__file__), "fixtures", "bridge_dto.json")


def test_mock_unity_server_integration():
    """Mock bridge on port 8799 serving JsonUtility output of the real UnityLiveStateBridge DTOs (fixtures/bridge_dto.json)."""
    with open(FIXTURE, encoding="utf-8") as f:
        dto = json.load(f)
    requested = []

    class MockBridgeHandler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            from urllib.parse import urlparse, parse_qs
            url = urlparse(self.path)
            endpoint = url.path.strip("/")
            player_id = parse_qs(url.query).get("player_id", ["Player1"])[0]
            requested.append((endpoint, player_id))
            payload = dto.get(f"{endpoint}_{player_id}", dto.get(endpoint, {"status": "ok"}))
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()
            self.wfile.write(json.dumps(payload).encode("utf-8"))

        def log_message(self, format, *args):
            pass  # Suppress stdout logs during test

    server = http.server.HTTPServer(("127.0.0.1", 8799), MockBridgeHandler)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()

    # Point tools to mock server
    orig_url = os.environ.get("UNITY_BRIDGE_URL")
    os.environ["UNITY_BRIDGE_URL"] = "http://127.0.0.1:8799"
    import tools.live_state_tools as lst
    lst.BRIDGE_BASE_URL = "http://127.0.0.1:8799"

    try:
        res = get_player_resources("Player1")
        assert res == {"wood": 550, "food": 480, "gold": 320, "number_essence": 75, "current_population": 5,
                       "max_population": 30, "current_age": 2, "source": "live_unity_bridge"}

        army = get_army_status("Player1")
        assert army == {"spearman": 2, "archer": 1, "cavalry": 0, "siege": 0, "numeric_adept": 0, "worker": 3,
                        "units": [{"unit_id": "5f0c1e2a-archer", "unit_type": "Archer", "health": 40, "max_health": 45,
                                   "tile": {"x": 31, "y": 42}}],
                        "source": "live_unity_bridge"}

        enemies = get_visible_enemies("Player1")
        assert [e["unit_id"] for e in enemies] == ["P2_Archer_4", "P2_Worker_2"]
        assert enemies[0]["position"] == [4.3, -3.7] and enemies[0]["health"] == 30 and enemies[0]["value"] == 7
        assert enemies[1]["value"] is None and enemies[1]["value_revealed"] is False

        tech = get_technology_status("Player1")
        assert tech["source"] == "live_unity_bridge" and tech["current_age"] == 2
        assert tech["researched"] == ["Forging"] and "MULTIPLY" in tech["unlocked_operations"]

        weather = get_weather_forecast("Player1")
        assert weather["source"] == "live_unity_bridge" and weather["current_weather"] == "Rain"
        assert weather["remaining_seconds"] == 25.0
        assert weather["forecast_available"] is True and weather["next_weather"] == "Storm"
        weather_p2 = get_weather_forecast("Player2")
        assert weather_p2["forecast_available"] is False and weather_p2["next_weather"] == "Unknown"

        sites = get_build_sites("Player1")
        assert sites["source"] == "live_unity_bridge"
        assert [(s["building_type"], s["can_start"]) for s in sites["build_sites"]] == [("Barracks", True), ("Observatory", False)]
        assert sites["build_sites"][0]["tiles"] == [{"x": 30, "y": 40}]

        # 2 Spearman (120F, 40G, 2 pop) + Barracks (150W) against 550W/480F/320G, pop 5/30.
        actions = [
            {"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2},
            {"action_type": "BUILD", "building_type": "Barracks"},
        ]
        cost = estimate_plan_cost("Player1", actions)
        assert cost["affordable"] is True and cost["shortages"] == []

        assert ("weather", "Player2") in requested
        assert all(pid in ("Player1", "Player2") for _, pid in requested)

    finally:
        server.shutdown()
        server.server_close()
        if orig_url is not None:
            os.environ["UNITY_BRIDGE_URL"] = orig_url
            lst.BRIDGE_BASE_URL = orig_url
        else:
            del os.environ["UNITY_BRIDGE_URL"]
            lst.BRIDGE_BASE_URL = "http://127.0.0.1:8765"


if __name__ == "__main__":
    print("Running test_session_resolution...")
    test_session_resolution()
    print("Running test_offline_fallback...")
    test_offline_fallback()
    print("Running test_mock_unity_server_integration...")
    test_mock_unity_server_integration()
    print("ALL TESTS PASSED SUCCESSFULLY! ✅")
