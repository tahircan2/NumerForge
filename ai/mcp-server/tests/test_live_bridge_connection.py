"""
Live State Bridge Integration Test — NumerForge
Verifies that all 7 live state tools in live_state_tools.py:
1. Connect smoothly to UnityLiveStateBridge HTTP Server if running.
2. Report an explicit error (no invented state) when offline.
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
    get_situation_brief,
    resolve_player,
    BRIDGE_UNAVAILABLE,
    BRIDGE_SESSION_MISMATCH,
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
    assert "error" in get_player_resources("client") and get_visible_enemies("client") == [{"error": "unauthorized session"}]
    assert get_recent_events("client") == [{"error": "unauthorized session"}]
    assert "error" in estimate_plan_cost("client", [])


def test_offline_fallback():
    """Bridge offline: every live-state tool reports it explicitly and invents no state."""
    for result in (get_player_resources("player1"), get_army_status("player1"), get_technology_status("player1"),
                   get_weather_forecast("player1"), get_build_sites("player1"), get_situation_brief("player1")):
        assert result == {"error": BRIDGE_UNAVAILABLE}, result
    for result in (get_visible_enemies("player1"), get_recent_events("player1")):
        assert result == [{"error": BRIDGE_UNAVAILABLE}], result

    # Costs come from balance data; affordability is unknown, never "you have 0".
    cost = estimate_plan_cost("player1", [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2}])
    assert cost["total_cost"]["food"] == 120 and cost["total_cost"]["gold"] == 40
    assert cost["affordable"] is None and cost["live_data"] is False and cost["shortages"] == []
    assert cost["live_data_error"] == BRIDGE_UNAVAILABLE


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
            if endpoint == "resources" and player_id == "Player2":  # real bridge serves its local team only
                self.send_response(403)
                self.end_headers()
                return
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
        assert army == {"spearman": 2, "archer": 1, "cavalry": 0, "siege": 0, "numeric_adept": 0, "scout": 0, "worker": 3,
                        "units_lost": {}, "units": [{"unit_id": "5f0c1e2a-archer", "unit_type": "Archer", "health": 40, "max_health": 45, "value": 6,
                                   "tile": {"x": 31, "y": 42}, "activity": "GATHERING_WOOD"}],
                        "source": "live_unity_bridge"}

        enemies = get_visible_enemies("Player1")
        assert [e["unit_id"] for e in enemies] == ["P2_Archer_4", "P2_Worker_2"]
        assert enemies[0]["position"] == [4.3, -3.7] and enemies[0]["health"] == 30 and enemies[0]["value"] == 7
        assert enemies[1]["value"] is None and enemies[1]["value_revealed"] is False
        assert enemies[0]["tile"] == {"x": 60, "y": 52}

        tech = get_technology_status("Player1")
        assert tech["source"] == "live_unity_bridge" and tech["current_age"] == 2
        assert tech["researched"] == ["Forging"] and "MULTIPLY" in tech["unlocked_operations"]

        weather = get_weather_forecast("Player1")
        assert weather["source"] == "live_unity_bridge" and weather["current_weather"] == "Rain"
        assert weather["remaining_seconds"] == 25.0
        assert weather["forecast_available"] is True and weather["next_weather"] == "Storm"
        assert weather["after_next_weather"] == "Heatwave"
        weather_p2 = get_weather_forecast("Player2")
        assert weather_p2["forecast_available"] is False and weather_p2["next_weather"] == "Unknown" and weather_p2["after_next_weather"] == "Unknown"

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
        assert cost["affordable"] is True and cost["live_data"] is True and cost["shortages"] == []

        brief = get_situation_brief("Player1")
        assert brief["match_time_s"] == 123.5 and brief["economy"]["food"] == 480 and brief["army"]["spearman"] == 2
        assert "units" not in brief["army"] and brief["technology"]["current_age"] == 2
        assert brief["visible_enemies"] == {"count": 2, "by_type": {"Archer": 1, "Worker": 1},
                                            "by_zone": {"contested_center": 1, "p2_base": 1}}
        # Own buildings only: the enemy's last-seen Barracks is not counted.
        assert brief["buildings"] == {"Barracks": {"count": 1, "under_construction": 0, "queued": 2},
                                      "House": {"count": 1, "under_construction": 1, "queued": 0},
                                      "TownCenter": {"count": 1, "under_construction": 0, "queued": 0}}
        assert brief["army"]["activity"] == {"Archer": {"GATHERING_WOOD": 1}}
        # Nearest explored node first; the unexplored Gold node is never named.
        assert brief["base_tile"] == {"x": 20, "y": 20}
        assert brief["resource_sites"] == {"Wood": [{"x": 25, "y": 20}, {"x": 40, "y": 40}]}
        assert brief["match_over"] is None
        assert brief["explore_zones"]["home"] == ["SouthForest", "SouthMine"]
        assert brief["alerts"][-1]["event_type"] == "UNDER_ATTACK" and brief["weather"]["current_weather"] == "Rain"

        assert get_player_resources("Player2") == {"error": BRIDGE_SESSION_MISMATCH}
        assert get_situation_brief("Player2") == {"error": BRIDGE_SESSION_MISMATCH}
        assert estimate_plan_cost("Player2", actions)["live_data_error"] == BRIDGE_SESSION_MISMATCH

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
