import json
import re
from pathlib import Path

import jsonschema

ROOT = Path(__file__).resolve().parents[2]
SCHEMA = json.loads((Path(__file__).parent / "schemas" / "action_plan.schema.json").read_text(encoding="utf-8"))


def _plan(action):
    return {"summary": "s", "confidence": 0.5, "snapshot_version": 0, "actions": [dict(reason="r", **action)]}


def _valid(action):
    return jsonschema.Draft202012Validator(SCHEMA).is_valid(_plan(action))


def test_zone_enum_matches_generated_map_zones():
    src = (ROOT / "Assets/Scripts/Map/MapEconomyGenerator.cs").read_text(encoding="utf-8")
    generated = set(re.findall(r'new SemanticZoneDefinition\("(\w+)"', src))
    enum = SCHEMA["properties"]["actions"]["items"]["properties"]["target_zone"]["enum"]
    assert set(enum) == generated


def test_tile_bound_is_map_not_28x28_and_target_position_gone():
    assert _valid({"action_type": "BUILD", "building_type": "Barracks", "target_tile": {"x": 200, "y": 150}})
    assert not _valid({"action_type": "BUILD", "building_type": "Barracks", "target_tile": {"x": -1, "y": 0}})
    assert _valid({"action_type": "MOVE_GROUP", "unit_ids": ["u1"], "target_tile": {"x": 90, "y": 40}})
    assert _valid({"action_type": "MOVE_GROUP", "unit_ids": ["u1"], "target_zone": "NorthMine"})
    assert not _valid({"action_type": "MOVE_GROUP", "unit_ids": ["u1"], "target_zone": "ContestCenter"})
    assert not _valid({"action_type": "MOVE_GROUP", "unit_ids": ["u1"], "target_position": {"x": 1, "y": 1}})
    assert not _valid({"action_type": "MOVE_GROUP", "unit_ids": ["u1"]})


def test_goal_macro_names_only_a_goal_and_matches_operations_json():
    macros = [o["name"] for o in json.loads((ROOT / "ai/rag/knowledge/operations.json").read_text(encoding="utf-8"))
              if o.get("type") == "macro"]
    assert SCHEMA["properties"]["actions"]["items"]["properties"]["goal"]["enum"] == macros
    assert all(_valid({"action_type": "GOAL", "goal": m}) for m in macros)
    assert not _valid({"action_type": "GOAL"})
    assert not _valid({"action_type": "GOAL", "goal": "NUKE"})
    for extra in ({"target_tile": {"x": 1, "y": 1}}, {"target_zone": "NorthMine"}, {"unit_ids": ["u1"]},
                  {"target_unit_id": "e1"}):
        assert not _valid(dict(action_type="GOAL", goal="ATTACK_BASE", **extra)), extra
