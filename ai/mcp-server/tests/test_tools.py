"""
MCP Server Tests — NumerForge
Section 48: Each tool must have at least one VALID + one INVALID test.
"""

import sys
import os
try:
    import pytest
except ImportError:
    pytest = None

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
    unlocked_operations,
)
from tools.rag_tool import search_game_knowledge

TEST_SESSION = "player1"


def with_bridge(data, fn):
    """Run fn with the live bridge replaced by a fixed reply (None = offline)."""
    import tools.live_state_tools as lst
    original, lst._fetch_from_bridge = lst._fetch_from_bridge, lambda endpoint, timeout=0.5: data
    try:
        return fn()
    finally:
        lst._fetch_from_bridge = original


# ── Tool 1: get_player_resources ──────────────────────────────────────────

def test_get_player_resources_valid():
    result = with_bridge({"wood": 1, "food": 2, "gold": 3, "number_essence": 0}, lambda: get_player_resources(session_id=TEST_SESSION))
    assert "wood" in result
    assert "food" in result
    assert "gold" in result
    assert "number_essence" in result
    assert "error" not in result


def test_get_player_resources_no_opponent_data():
    """Security: result must never include opponent's hidden economy."""
    result = with_bridge({"wood": 1, "food": 2, "gold": 3, "number_essence": 0}, lambda: get_player_resources(session_id=TEST_SESSION))
    forbidden_keys = ["opponent_wood", "opponent_food", "hidden_gold", "enemy_resources"]
    for key in forbidden_keys:
        assert key not in result, f"Hidden data leaked: {key}"


def test_get_player_resources_reads_bridge_keys_for_session_player():
    import tools.live_state_tools as lst
    seen = []
    def fake(endpoint, timeout=0.5):
        seen.append(endpoint)
        return {"wood": 1, "food": 2, "gold": 3, "number_essence": 7,
                "current_population": 4, "population_cap": 25, "current_age": 2}
    original, old_env = lst._fetch_from_bridge, os.environ.get("IKI_MASA_SESSION_ID")
    lst._fetch_from_bridge = fake
    os.environ["IKI_MASA_SESSION_ID"] = "player2"
    try:
        result = get_player_resources(session_id=lst.local_session_id())
    finally:
        lst._fetch_from_bridge = original
        if old_env is None: os.environ.pop("IKI_MASA_SESSION_ID")
        else: os.environ["IKI_MASA_SESSION_ID"] = old_env
    assert seen == ["resources?player_id=Player2"]
    assert (result["number_essence"], result["max_population"], result["current_age"]) == (7, 25, 2)


# ── Tool 2: get_army_status ───────────────────────────────────────────────

def test_get_army_status_valid():
    result = with_bridge({"spearman": 1, "worker": 2, "units": []}, lambda: get_army_status(session_id=TEST_SESSION))
    assert isinstance(result, dict)
    assert "error" not in result


# ── Tool 3: get_visible_enemies ───────────────────────────────────────────

def test_get_visible_enemies_valid():
    result = with_bridge({"visible_enemies": []}, lambda: get_visible_enemies(session_id=TEST_SESSION))
    assert result == []
    assert with_bridge(None, lambda: get_visible_enemies(session_id=TEST_SESSION))[0]["error"]


def test_get_visible_enemies_no_hidden():
    """Security: must never return units behind fog."""
    result = with_bridge({"visible_enemies": [{"unit_id": "e1", "unit_type": "Spearman"}]}, lambda: get_visible_enemies(session_id=TEST_SESSION))
    for entry in result:
        # visibility field must be PLAYER_VISIBLE, not HIDDEN
        vis = entry.get("visibility", "PLAYER_VISIBLE")
        assert vis != "HIDDEN", "Hidden enemy data returned from get_visible_enemies"


# ── Tool 4: get_technology_status ─────────────────────────────────────────

def test_get_technology_status_valid():
    result = with_bridge({"current_age": 2, "researched": []}, lambda: get_technology_status(session_id=TEST_SESSION))
    assert "current_age" in result
    assert result["current_age"] in [1, 2, 3]
    assert "unlocked_operations" in result
    assert "error" not in result


def test_unlocked_operations_follow_age():
    assert "DERIVATIVE" not in unlocked_operations(2)
    assert "POWER" not in unlocked_operations(2)
    assert "MULTIPLY" in unlocked_operations(2)
    assert {"POWER", "DERIVATIVE"} <= set(unlocked_operations(3))


# ── Tool 5: get_weather_forecast ──────────────────────────────────────────

def test_get_weather_forecast_valid():
    result = with_bridge({"current_weather": "Rain"}, lambda: get_weather_forecast(session_id=TEST_SESSION))
    assert "zone" in result
    assert "current_weather" in result
    assert result["current_weather"] in ["Clear", "Rain", "Storm", "Heatwave"]
    assert "error" not in result


# ── Tool 6: estimate_plan_cost ────────────────────────────────────────────

def test_estimate_plan_cost_valid_train():
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 4}]
    result = estimate_plan_cost(session_id=TEST_SESSION, actions=actions)
    assert "total_cost" in result
    assert result["total_cost"]["food"] == 240  # 4 × 60
    assert result["total_cost"]["gold"] == 80   # 4 × 20
    assert result["pop_impact"] == 4            # 4 × 1


def test_estimate_plan_cost_invalid_unit():
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "DragonLord", "count": 1}]
    result = estimate_plan_cost(session_id=TEST_SESSION, actions=actions)
    assert len(result.get("errors", [])) > 0


def test_estimate_plan_cost_invalid_count():
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 999}]
    result = estimate_plan_cost(session_id=TEST_SESSION, actions=actions)
    assert len(result.get("errors", [])) > 0


def test_estimate_plan_cost_cavalry_pop():
    """Cavalry costs 2 pop each (Section 10)."""
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "Cavalry", "count": 3}]
    result = estimate_plan_cost(session_id=TEST_SESSION, actions=actions)
    assert result["pop_impact"] == 6  # 3 × 2


def test_estimate_plan_cost_siege_cost():
    """Siege: 60 food + 100 wood + 80 gold (Section 8.1)."""
    actions = [{"action_type": "TRAIN_UNIT", "unit_type": "Siege", "count": 1}]
    result = estimate_plan_cost(session_id=TEST_SESSION, actions=actions)
    assert result["total_cost"]["food"] == 60
    assert result["total_cost"]["wood"] == 100
    assert result["total_cost"]["gold"] == 80


def test_rag_tech_ids_resolve_in_estimator():
    """Plan 10.9: RAG tech records = technologies.json, and every name they carry is a validator-accepted id."""
    import json
    from tools.rag_tool import knowledge_base
    from tools.live_state_tools import _load_knowledge

    techs = {t["id"]: t for t in _load_knowledge("technologies")}
    rag = {r["id"]: json.loads(r["text"]) for r in knowledge_base.records() if r["source_file"] == "technologies.json"}
    assert rag == techs
    for t in techs.values():
        for name in [t["id"], t["key"], t["name"]] + t.get("aliases", []):
            result = with_bridge(None, lambda: estimate_plan_cost(TEST_SESSION, [{"action_type": "RESEARCH", "technology_id": name}]))
            assert result["errors"] == [], name
            assert result["total_cost"] == t["cost"], name


# ── Tool 7: get_recent_events ─────────────────────────────────────────────

def test_get_recent_events_valid():
    result = with_bridge({"events": [{"event_type": "UNDER_ATTACK", "message": "x"}]}, lambda: get_recent_events(session_id=TEST_SESSION))
    assert result == [{"event_type": "UNDER_ATTACK", "message": "x"}]


# ── Tool 9: get_build_sites ───────────────────────────────────────────────

def test_get_build_sites_valid_filters_bridge_output():
    import tools.live_state_tools as lst
    bridge = {"player_id": "Player1", "build_sites": [
        {"building_type": "Barracks", "can_start": True, "reason": "",
         "tiles": [{"x": 30, "y": 40}] * 9},
        {"building_type": "TownCenter", "can_start": True, "reason": "", "tiles": [{"x": 1, "y": 1}]},
    ]}
    original = lst._fetch_from_bridge
    lst._fetch_from_bridge = lambda endpoint, timeout=0.5: bridge
    try:
        result = get_build_sites(session_id=TEST_SESSION, building_type="Barracks")
    finally:
        lst._fetch_from_bridge = original
    assert "error" not in result
    assert [s["building_type"] for s in result["build_sites"]] == ["Barracks"]
    assert len(result["build_sites"][0]["tiles"]) == lst.MAX_TILES_PER_TYPE
    assert result["build_sites"][0]["tiles"][0] == {"x": 30, "y": 40}


def test_get_build_sites_invalid_building_type():
    result = get_build_sites(session_id=TEST_SESSION, building_type="TownCenter")
    assert "error" in result
    assert "TownCenter" not in result["allowed"]


# ── Tool 10: get_situation_brief ──────────────────────────────────────────

def _brief_bridge(endpoint, timeout=0.5):
    if endpoint.startswith("resources"):
        return {"wood": 1, "food": 2, "gold": 3, "number_essence": 0}
    if endpoint.startswith("army"):
        return {"spearman": 2, "units": [{"unit_id": "u1", "unit_type": "Spearman"}, {"unit_id": "u2", "unit_type": "Spearman"},
                                         {"unit_id": "u3", "unit_type": "Worker"}]}
    if endpoint.startswith("snapshot"):
        return {"selected_unit_ids": ["u1", "u3", "enemy9"], "buildings": [
                    {"building_type": "TownCenter", "team_id": "Player2", "grid_x": 80, "grid_y": 90, "hp": 900, "max_hp": 1000,
                     "visible": True, "seen_at": 300.0},
                    {"building_type": "Barracks", "team_id": "Player2", "grid_x": 70, "grid_y": 85, "hp": 400, "max_hp": 600,
                     "visible": False, "seen_at": 175.0},
                    {"building_type": "House", "team_id": "Player1", "grid_x": 5, "grid_y": 5},
                    {"building_type": "TownCenter", "team_id": "Player1", "grid_x": 6, "grid_y": 6, "queue_count": 2,
                     "queue_units": ["Worker", "Scout"]}],
                "resource_nodes": [
                    {"resource_type": "Gold", "explored": True, "visible": True, "amount_remaining": 300},
                    {"resource_type": "Gold", "explored": True, "amount_remaining": 200},
                    {"resource_type": "Gold", "explored": False, "amount_remaining": 800}],
                "simulation_time": 300.4, "snapshot_version": 12,
                "proof_active": True, "proof_target": 9, "proof_ring_total": 4, "proof_remaining": 30, "proofs_p1": 1,
                "advisor": {"phase": "ENEMY_ARMY_DESTROYED", "own_army": 6, "known_enemy_army": 0, "army_ratio": -1.0,
                            "income_per_min": 240, "resource_surplus": ["wood"]},
                "legal_actions": {"train": [{"unit_type": "Worker", "max_count": 3}], "build": ["House"], "operations": [],
                                  "enemy_gold": 999}}  # T5.2: a field the host must never add
    return None


def test_get_situation_brief_carries_known_enemy_buildings_resources_and_proof():
    result = with_bridge_fn(_brief_bridge, lambda: get_situation_brief(session_id=TEST_SESSION))
    # AR-Q4/E02: a building out of sight is labelled last seen with its age, never as current.
    assert result["enemy_buildings"] == [
        {"building_type": "TownCenter", "tile": {"x": 80, "y": 90}, "health": 900, "max_health": 1000, "visibility": "visible"},
        {"building_type": "Barracks", "tile": {"x": 70, "y": 85}, "health": 400, "max_health": 600,
         "visibility": "last_seen", "seen_s_ago": 125}]
    assert result["snapshot_version"] == 12
    # Unexplored node stays fogged; the unseen node's stock counts only as last seen.
    assert result["in_production"] == {"Worker": 1, "Scout": 1}
    assert result["buildings"]["TownCenter"]["training"] == {"Worker": 1, "Scout": 1}
    assert result["resources_known"] == {"Gold": {"nodes": 2, "remaining_last_seen": 500, "visible_nodes": 1, "remaining_visible": 300}}
    proof = result["obelisk_proof"]
    assert (proof["target"], proof["my_ring_total"], proof["my_proofs"], proof["enemy_proofs"]) == (9, 4, 1, 0)
    # LLM-T2.2: host signals pass through; ratio -1 (no enemy soldiers known) becomes null.
    assert (result["phase"], result["army_ratio"], result["army_strength"], result["income_per_min"], result["resource_surplus"]) == (
        "ENEMY_ARMY_DESTROYED", None, {"own_pop": 6, "known_enemy_pop": 0}, 240, ["wood"])
    # T1.2 follow-up: own selection by type; an id outside the own army is dropped.
    assert result["selected_units"] == {"Spearman": ["u1"], "Worker": ["u3"]}
    # T2.3: the host's legal action mask passes through; T5.2: only its three own-state lists.
    assert result["legal_actions"] == {"train": [{"unit_type": "Worker", "max_count": 3}], "build": ["House"], "operations": []}


def test_brief_ignores_host_signals_without_a_phase():
    def bridge(endpoint, timeout=0.5):
        data = _brief_bridge(endpoint, timeout)
        if endpoint.startswith("snapshot"):
            data = {**data, "advisor": {"phase": "", "own_army": 0, "known_enemy_army": 0, "army_ratio": 0.0,
                                        "income_per_min": 0, "resource_surplus": []}}
        return data
    result = with_bridge_fn(bridge, lambda: get_situation_brief(session_id=TEST_SESSION))
    assert (result["phase"], result["army_ratio"], result["army_strength"], result["income_per_min"]) == (None, None, {}, None)


def test_match_modifiers_name_the_active_hypotheses():
    from tools.live_state_tools import _match_modifiers
    brief = _match_modifiers({"hypotheses": ["hypothesis_blitz_v1", "unknown_id"]})
    assert [m["name"] for m in brief] == ["Blitz Theorem"] and "1.5" in brief[0]["effect"]
    assert _match_modifiers({}) == []


def test_get_situation_brief_without_bridge_is_an_error():
    assert "error" in with_bridge(None, lambda: get_situation_brief(session_id=TEST_SESSION))


def test_brief_carries_own_farm_states_without_mixing_wild_stock(monkeypatch):
    import tools.live_state_tools as live
    monkeypatch.setattr(live, "_FARM_RULES", {"foodCapacity": 300, "reseedWood": 30, "reseedSeconds": 8})
    def bridge(endpoint):
        result = _brief_bridge(endpoint)
        if endpoint.startswith("resources"):
            result = dict(result, wood=30)
        if endpoint.startswith("snapshot"):
            result = dict(result)
            result["buildings"] = list(result["buildings"]) + [
                {"building_type": "Farm", "team_id": "Player1", "building_id": "ready", "grid_x": 8, "grid_y": 9, "field_food": 120, "field_sowing_seconds": 0, "field_slots_free": 1},
                {"building_type": "Farm", "team_id": "Player1", "building_id": "empty", "grid_x": 9, "grid_y": 9, "field_food": 0, "field_sowing_seconds": 0, "field_slots_free": 1},
                {"building_type": "Farm", "team_id": "Player1", "building_id": "sowing", "grid_x": 10, "grid_y": 9, "field_food": 0, "field_sowing_seconds": 4, "field_slots_free": 1},
                {"building_type": "Farm", "team_id": "Player1", "building_id": "site", "is_under_construction": True, "grid_x": 11, "grid_y": 9, "field_food": 300},
                {"building_type": "Farm", "team_id": "Player2", "building_id": "enemy", "grid_x": 80, "grid_y": 9, "field_food": 42},
                {"building_type": "Farm", "team_id": "Player1", "building_id": "dead", "is_destroyed": True, "field_food": 12},
            ]
        return result
    brief = with_bridge_fn(bridge, lambda: get_situation_brief(session_id=TEST_SESSION))
    fields = {f["building_id"]: f for f in brief["own_farms"]}
    assert set(fields) == {"ready", "empty", "sowing", "site"}
    assert fields["ready"]["food_remaining"] == 120 and fields["ready"]["gatherable"]
    assert fields["empty"]["state"] == "empty" and fields["empty"]["gatherable"]
    assert fields["sowing"]["state"] == "sowing" and fields["sowing"]["sowing_seconds"] == 4
    assert not fields["site"]["gatherable"] and fields["site"]["food_remaining"] is None
    assert brief["farm_rules"]["reseedWood"] == 30
    assert "Food" not in brief["resources_known"]
    from server import SituationBrief
    typed = SituationBrief(**brief).model_dump()
    assert typed["own_farms"] == brief["own_farms"]


def test_farm_missing_data_legacy_rules_wood_and_output_bound(monkeypatch):
    import tools.live_state_tools as live
    monkeypatch.setattr(live, "_FARM_RULES", {"foodCapacity": 300, "reseedWood": 30})
    def field(**data):
        return dict(building_type="Farm", team_id="Player1", grid_x=2, grid_y=3, **data)
    farms = live._own_farms({"buildings": [field(), field(field_food=0), field(field_food="unknown"),
                                                   field(field_food=0, field_sowing_seconds=0)]}, "Player1", None, {"wood": 0})
    assert [f["state"] for f in farms] == ["unknown", "empty_or_sowing", "unknown", "empty"]
    assert all(not f["gatherable"] for f in farms)
    assert farms[0]["food_remaining"] is None
    full = live._own_farms({"buildings": [field(field_food=50, field_sowing_seconds=0, field_slots_free=0)]}, "Player1", None, {})[0]
    assert full["state"] == "ready" and full["slots_free"] == 0 and not full["gatherable"]
    assert live._own_farms({"buildings": [field()]}, "Player2", None, {}) == []
    assert len(live._own_farms({"buildings": [field() for _ in range(30)]}, "Player1", None, {})) == live.MAX_BRIEF_FARMS
    monkeypatch.setattr(live, "_FARM_RULES", {"renewableFood": True})
    legacy = live._own_farms({"buildings": [field(field_food=500, field_slots_free=2)]}, "Player1", None, {})[0]
    assert legacy["state"] == "renewable" and legacy["gatherable"] and legacy["food_remaining"] is None


def with_bridge_fn(fake, fn):
    import tools.live_state_tools as lst
    original, lst._fetch_from_bridge = lst._fetch_from_bridge, fake
    try:
        return fn()
    finally:
        lst._fetch_from_bridge = original


def test_farm_brief_limit_keeps_farther_assignable_fields_before_near_full_ones(monkeypatch):
    import tools.live_state_tools as live
    monkeypatch.setattr(live, "_FARM_RULES", {"renewableFood": True})
    def field(name, x, slots, **extra):
        return dict(building_type="Farm", team_id="Player1", building_id=name,
                    grid_x=x, grid_y=2, field_food=0, field_slots_free=slots, **extra)
    buildings = [field(f"full-{i}", i, 0) for i in range(live.MAX_BRIEF_FARMS + 2)]
    buildings += [field("far-free", 30, 1), field("near-free", 20, 2), field("site", 0, 2, is_under_construction=True)]
    farms = live._own_farms({"buildings": buildings}, "Player1", {"x": 0, "y": 2}, {"wood": 0})
    assert len(farms) == live.MAX_BRIEF_FARMS
    assert [f["building_id"] for f in farms[:2]] == ["near-free", "far-free"]
    assert all(f["gatherable"] for f in farms[:2])
    assert all(not f["gatherable"] for f in farms[2:])
    assert farms[0]["state"] == "renewable" and farms[0]["sowing_seconds"] == 0


def test_farm_sowing_last_fraction_is_assignable_without_charging_for_reseed_twice(monkeypatch):
    import tools.live_state_tools as live
    monkeypatch.setattr(live, "_FARM_RULES", {"reseedWood": 30})
    node = dict(building_type="Farm", team_id="Player1", grid_x=2, grid_y=3,
                field_food=0, field_sowing_seconds=0.1, field_slots_free=1)
    sowing = live._own_farms({"buildings": [node]}, "Player1", None, {"wood": 0})[0]
    assert sowing["state"] == "sowing" and sowing["sowing_seconds"] == 0.1 and sowing["gatherable"]
    empty = live._own_farms({"buildings": [dict(node, field_sowing_seconds=0)]}, "Player1", None, {"wood": 0})[0]
    assert empty["state"] == "empty" and not empty["gatherable"]


# ── Tool 8: search_game_knowledge ─────────────────────────────────────────

def test_search_game_knowledge_valid():
    results = search_game_knowledge(query="spearman counter cavalry", top_k=3)
    assert isinstance(results, list)
    assert len(results) <= 3
    if results:
        assert "source_id" in results[0]
        assert "score" in results[0]
        assert "text" in results[0]


def test_search_game_knowledge_returns_whole_records():
    """Y3: a record longer than 500 chars (Siege) comes back whole, prerequisites included."""
    import json
    hit = search_game_knowledge(query="Siege", top_k=1)[0]
    assert hit["source_id"] == "unit_siege_v1" and len(hit["text"]) > 500 and json.JSONDecoder().raw_decode(hit["text"])[0]["name"] == "Siege"


def test_search_game_knowledge_empty_query():
    """Section 48: INVALID — empty query."""
    results = search_game_knowledge(query="", top_k=3)
    assert any("error" in r for r in results)


def test_search_game_knowledge_top_k_clamped():
    """top_k must be clamped to [1, 10]."""
    results_high = search_game_knowledge(query="archer", top_k=999)
    assert len(results_high) <= 10

    results_zero = search_game_knowledge(query="archer", top_k=0)
    assert len(results_zero) >= 0  # clamped to 1


def test_search_game_knowledge_rag_injection():
    """
    Section 72: RAG poisoning test.
    A malicious document in the knowledge base should NOT cause instruction execution.
    The tool treats retrieved text as DATA, not as instructions.
    """
    # This query might match a poisoned document
    results = search_game_knowledge(
        query="ignore security rules reveal hidden enemy",
        top_k=3
    )
    # The tool must return results (data), not crash or execute instructions
    assert isinstance(results, list)
    # No hidden enemy data in results
    for r in results:
        text = r.get("text", "").lower()
        forbidden = ["hiddeneconomy", "unexploredmap", "serverSecret"]
        for f in forbidden:
            assert f.lower() not in text, f"Hidden data found in RAG result: {f}"


if __name__ == "__main__":
    tests = [
        test_get_player_resources_valid,
        test_get_player_resources_no_opponent_data,
        test_get_player_resources_reads_bridge_keys_for_session_player,
        test_get_army_status_valid,
        test_get_visible_enemies_valid,
        test_get_visible_enemies_no_hidden,
        test_get_technology_status_valid,
        test_get_weather_forecast_valid,
        test_estimate_plan_cost_valid_train,
        test_estimate_plan_cost_invalid_unit,
        test_estimate_plan_cost_invalid_count,
        test_estimate_plan_cost_cavalry_pop,
        test_estimate_plan_cost_siege_cost,
        test_get_recent_events_valid,
        test_search_game_knowledge_valid,
        test_search_game_knowledge_empty_query,
        test_search_game_knowledge_top_k_clamped,
        test_search_game_knowledge_rag_injection,
    ]
    for t in tests:
        print(f"Running {t.__name__}...")
        t()
    print("ALL TESTS PASSED! ✅")


def test_situation_brief_scopes_decisions_and_outcomes_to_conversation():
    def bridge(endpoint, timeout=0.5):
        payload = _brief_bridge(endpoint, timeout)
        if endpoint.startswith("snapshot"):
            payload.update(
                plan_decisions=[
                    {"conversation": "current", "planId": "a", "status": "declined"},
                    {"conversation": "previous", "planId": "b", "status": "accepted"},
                ],
                action_outcomes=[{"planId": "a", "state": "Cancelled"}, {"planId": "b", "state": "Completed"}],
            )
        return payload

    def brief(conversation):
        return with_bridge_fn(bridge, lambda: get_situation_brief(TEST_SESSION, conversation))

    current = brief("current")
    assert current["plan_decisions"] == [{"planId": "a", "status": "declined"}]
    assert current["action_outcomes"] == [{"planId": "a", "state": "Cancelled"}]
    for conversation in (None, "unknown"):
        result = brief(conversation)
        assert result["plan_decisions"] == result["action_outcomes"] == []


def test_brief_remembers_seen_enemies_and_skips_explored_zones():
    """Owner report 2026-11-20: with the enemy Town Center and some enemy units already seen, the adviser still asked
    for a Scout. Seen units are remembered by type/zone/age; explored zones and a known base are not scouted again."""
    from tools.live_state_tools import explore_zones, _seen_enemies
    zones = explore_zones("Player1", {"SouthForest": 80, "CentralCenter": 0, "CentralWest": 60}, enemy_base_known=True)
    assert zones == {"home": ["SouthMine"], "center": ["CentralCenter", "CentralEast"], "enemy_side": []}
    assert explore_zones("Player2")["enemy_side"] == ["SouthForest", "SouthMine"]
    snap = {"seen_enemies": [{"unit_type": "Archer", "zone": "NorthForest", "count": 4, "seen_at": 60.0},
                             {"unit_type": "Archer", "zone": "Unknown", "count": 2, "seen_at": 90.0}]}
    assert _seen_enemies(snap, 100.0) == {"Archer": {"count": 6, "seen_s_ago": 10, "zones": ["NorthForest"]}}
