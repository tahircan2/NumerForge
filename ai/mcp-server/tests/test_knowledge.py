"""A2: knowledge retrieval answers Turkish and English questions from ai/rag/knowledge, without an index."""

import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from tools.rag_tool import knowledge_base, search_game_knowledge

# (question, any of these records in the top 3 is correct)
QUESTIONS = [
    ("Kudret nedir?", {"rules_combat_rules"}),
    ("What is Might?", {"rules_combat_rules"}),
    ("Süvariye karşı ne iyi?", {"unit_cavalry_v1", "rules_counter_relationships"}),
    ("Okçuları ne yener?", {"unit_archer_v1", "rules_counter_relationships"}),
    ("Ahırı nasıl açarım?", {"building_stable_v1"}),
    ("Bir mızrakçı kaça mal olur?", {"unit_spearman_v1"}),
    ("Fırtına okçuları nasıl etkiler?", {"rules_weather_rules"}),
    ("Türev operasyonu ne yapar?", {"operation_derivative_v1"}),
    ("İkinci çağa geçmek için ne gerekir?", {"tech_age_ii_v1"}),
    ("Kuşatma atölyesi kurmak için hangi çağ lazım?", {"building_siege_workshop_v1"}),
    ("Nüfus sınırını nasıl artırırım?", {"rules_population_rules"}),
    ("Oyunu nasıl kazanırım?", {"rules_win_condition"}),
    ("What counters Cavalry?", {"unit_cavalry_v1", "rules_counter_relationships"}),
    ("How do I unlock the Stable?", {"building_stable_v1"}),
    ("How much does an Archer cost?", {"unit_archer_v1"}),
    ("What does DERIVATIVE do?", {"operation_derivative_v1"}),
    ("What does rain do to ranged units?", {"rules_weather_rules"}),
    ("What do I need for Age II?", {"tech_age_ii_v1"}),
    ("How does the Town Center garrison work?", {"rules_town_center_defense", "building_town_center_v1"}),
    ("What does the Observatory produce?", {"building_observatory_v1"}),
    ("How much essence does MULTIPLY cost?", {"operation_multiply_v1"}),
    ("What does Iron Spears research do?", {"tech_iron_spears_v1"}),
]


def test_turkish_and_english_questions_hit_the_right_record():
    misses = [(q, [h["source_id"] for h in search_game_knowledge(q, 3)]) for q, ok in QUESTIONS
              if not ok & {h["source_id"] for h in search_game_knowledge(q, 3)}]
    assert misses == [], misses


def test_name_inside_a_longer_name_is_not_a_match():
    """"Siege Workshop" is the building, not also the unit; "Archery Range" is not the Archer; "evet" is no House."""
    assert [r["id"] for r in knowledge_base.entity_matches("Siege Workshop cost?")] == ["building_siege_workshop_v1"]
    assert [r["id"] for r in knowledge_base.entity_matches("Archery Range")] == ["building_archery_range_v1"]
    assert knowledge_base.entity_matches("evet bunu yap") == []


def test_every_record_and_section_whole():
    for rec in knowledge_base.records():
        if rec["data"] is not None:
            assert json.JSONDecoder().raw_decode(rec["text"])[0] == rec["data"]  # a unit may append its counter note
        else:
            assert "<!--" not in rec["text"] and len(rec["text"]) > 20


def test_rule_summary_farm_modes_follow_source_data(monkeypatch):
    from copy import deepcopy
    rows = deepcopy(knowledge_base.records())
    farm = next(r['data'] for r in rows if r['id'] == 'building_farm_v1')
    tower = next(r['data'] for r in rows if r['data'] and r['data'].get('name') == 'Tower')
    monkeypatch.setattr(knowledge_base, 'records', lambda: rows)
    for rules in ({'renewableFood': True, 'maxGatherers': 7, 'gatherYield': 13},
                  {'foodCapacity': 431, 'reseedWood': 47, 'reseedSeconds': 19, 'maxGatherers': 3, 'gatherYield': 17}):
        for key in ('renewableFood', 'foodCapacity', 'reseedWood', 'reseedSeconds', 'maxGatherers', 'gatherYield'):
            farm.pop(key, None)
        farm.update(rules)
        tower['minAge'] = 9
        summary = knowledge_base.rule_summary()
        line = next(l for l in summary.splitlines() if l.startswith('Farm field rules (buildings.json): '))
        assert json.loads(line.split(': ', 1)[1]) == rules
        assert f"| {tower['hp']} | 9 |" in next(l for l in summary.splitlines() if l.startswith('- Tower |'))


def test_rule_summary_is_small_and_from_the_data():
    summary = knowledge_base.rule_summary()
    assert len(summary) < 12000  # ~3k tokens
    for u in json.loads((knowledge_base.KNOWLEDGE_DIR / "units.json").read_text(encoding="utf-8")):
        line = next(l for l in summary.splitlines() if l.startswith(f"- {u['name']} |"))
        assert f"| {u['populationCost']} | {u['hp']} | {u['baseDamage']} |" in line, line
        assert all(f"{v}{k[0].upper()}" in line for k, v in u["cost"].items() if v), line
    for o in json.loads((knowledge_base.KNOWLEDGE_DIR / "operations.json").read_text(encoding="utf-8")):
        if o["type"] == "macro":
            assert re.search(rf"^- {o['name']} \| ", summary, re.M), o["name"]
            continue
        assert re.search(rf"^- {o['name']} \| {o['essenceCost']} \| {o['age']} \|", summary, re.M), o["name"]
