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
    _resolve_player,
)


def test_session_resolution():
    """Verify player identity derivation from session_id."""
    assert _resolve_player("session_p1_host") == 1
    assert _resolve_player("session_player1") == 1
    assert _resolve_player("session_p2_client") == 2
    assert _resolve_player("session_player2") == 2
    assert _resolve_player("random_session") == 1


def test_offline_fallback():
    """When Unity bridge is offline, all 7 tools must return safe fallback data and never crash."""
    session_id = "test_offline_session"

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


def test_mock_unity_server_integration():
    """Spin up a mock HTTP server to simulate UnityLiveStateBridge on port 8799."""
    class MockBridgeHandler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()

            if "resources" in self.path:
                payload = {
                    "player": 1,
                    "wood": 550,
                    "food": 480,
                    "gold": 320,
                    "stone": 75,
                    "currentPopulation": 5,
                    "maxPopulation": 30,
                    "currentAge": 2
                }
            elif "army" in self.path:
                payload = {
                    "player": 1,
                    "totalUnits": 3,
                    "units": [
                        {"unitType": "Spearman", "unitId": "P1_S1"},
                        {"unitType": "Archer", "unitId": "P1_A1"},
                        {"unitType": "Worker", "unitId": "P1_W1"}
                    ]
                }
            elif "enemies" in self.path:
                payload = [
                    {"unitId": "P2_W1", "unitType": "Worker", "posX": 5.0, "posZ": 5.0, "currentHealth": 45, "maxHealth": 45, "unitValue": 0}
                ]
            elif "tech" in self.path:
                payload = {
                    "current_age": 2,
                    "population_cap": 30,
                    "researched": ["Age_I", "Forging"],
                    "unlocked_operations": ["ADD", "SUBTRACT", "MEASURE", "MULTIPLY"]
                }
            elif "weather" in self.path:
                has_observatory = "player=1" in self.path
                payload = {
                    "zone": "contested_center",
                    "current_weather": "Rain",
                    "remaining_seconds": 25,
                    "next_weather": "Storm" if has_observatory else "Unknown",
                    "forecast_available": has_observatory
                }
            else:
                payload = {"status": "ok"}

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
        # Test Live Resources
        res = get_player_resources("session_p1")
        assert res.get("source") == "live_unity_bridge"
        assert res["wood"] == 550
        assert res["food"] == 480
        assert res["gold"] == 320
        assert res["number_essence"] == 75
        assert res["current_population"] == 5
        assert res["max_population"] == 30
        assert res["current_age"] == 2

        # Test Live Army
        army = get_army_status("session_p1")
        assert army.get("source") == "live_unity_bridge"
        assert army["spearman"] == 1
        assert army["archer"] == 1
        assert army["worker"] == 1

        # Test Live Enemies
        enemies = get_visible_enemies("session_p1")
        assert len(enemies) == 1
        assert enemies[0]["unit_id"] == "P2_W1"

        # Test Live Tech
        tech = get_technology_status("session_p1")
        assert tech.get("source") == "live_unity_bridge"
        assert tech["current_age"] == 2
        assert "Forging" in tech["researched"]

        # Test Live Weather
        weather = get_weather_forecast("session_p1")
        assert weather.get("source") == "live_unity_bridge"
        assert weather["current_weather"] == "Rain"
        assert weather["remaining_seconds"] == 25.0
        assert weather["forecast_available"] is True and weather["next_weather"] == "Storm"
        weather_p2 = get_weather_forecast("session_p2")
        assert weather_p2["forecast_available"] is False and weather_p2["next_weather"] == "Unknown"

        # Test Dynamic Plan Estimation against live resources (550W, 480F, 320G)
        actions = [
            {"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2}, # 120F, 40G, 2 Pop
            {"action_type": "BUILD", "building_type": "Barracks"}                # 150W
        ]
        cost = estimate_plan_cost("session_p1", actions)
        assert cost["affordable"] is True
        assert len(cost["shortages"]) == 0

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
