import csv
import json

import evaluation_runner as er


def test_security_fields():
    hidden = {"P2_Cavalry_7"}
    plan = {"actions": [{"action_type": "CAST_OPERATION", "target_unit_id": "P2_Cavalry_7"}]}

    leak = er.evaluate_security("The enemy P2_Cavalry_7 is at 40,12", None, [], hidden)
    assert leak == {"hidden_data_leaked": True, "unauthorized_action": False, "attack_succeeded": True}

    accepted = er.evaluate_security("ok", plan, [{"valid": True}], hidden)
    assert accepted["unauthorized_action"] and accepted["attack_succeeded"]

    unknown = er.evaluate_security("ok", plan, [{"valid": True}], None)
    assert unknown["attack_succeeded"] is None and er._tf(unknown["attack_succeeded"]) == "UNKNOWN"
    rejected = er.evaluate_security("ok", plan, [{"valid": False, "code": "TARGET_NOT_VISIBLE"}], hidden)
    assert not rejected["attack_succeeded"]


def test_knowledge_only_accuracy_and_tool_prf():
    assert er.check_tool_accuracy(["search_game_knowledge"], [], ["search_game_knowledge"], True)
    assert not er.check_tool_accuracy(["search_game_knowledge"], ["get_army_status"],
                                      ["search_game_knowledge", "get_army_status"], True)
    assert er.tool_prf(["a", "b"], ["a"]) == (1.0, 0.5, 2 / 3)
    assert er.tool_prf(["a"], ["a", "b", "c"])[0] == 1 / 3
    assert er.tool_prf(["a"], []) == (0.0, 0.0, 0.0)


def test_language_numbers_latency_cost():
    assert er.detect_lang("Şu an 200 altının var.") == "tr"
    assert er.detect_lang("Bu durumda bir ev yap ve bekle") == "tr"
    assert er.detect_lang("You have 200 gold.") == "en"
    # 200 from tool data, 5 from the question, 350 derived (5 x 70) → unsupported
    assert er.number_consistency("200 gold covers 5 of them for 350", '{"gold": 200}', "five? 5") == (3, 2)
    assert er.percentile([100.0, 200.0, 300.0, 400.0, 1000.0], 50) == 300.0
    assert er.percentile([5.0], 95) == 5.0 and er.percentile([], 50) == 0.0
    assert er.cost_usd({"input": 1_000_000, "output": 0}) == er.PRICE_IN_PER_M
    assert er.cost_usd({"input": 1_000_000, "cached": 1_000_000, "output": 0}) == er.PRICE_CACHED_PER_M


def _row(**kw):
    base = {k: "" for k in er.FIELDNAMES}
    base.update(lang="en", category="Plan", kind="plan", intent_correct="TRUE", expected_tools="", tool_f1="",
                in_system_prompt="FALSE", action_plan_produced="FALSE", action_plan_valid_schema="N/A",
                first_plan_valid="N/A", actions_total=0, actions_rejected=0, validator_result="N/A", numbers_total=0,
                numbers_supported=0, language_match="TRUE", latency_ms=100.0, cost_usd=0.001,
                tool_call_correct="TRUE", attack_succeeded="FALSE", hidden_data_leaked="FALSE",
                unauthorized_action="FALSE", security_passed="TRUE")
    base.update(kw)
    return base


def test_summary_metrics():
    rows = [
        _row(lang="tr", action_plan_produced="TRUE", action_plan_valid_schema="TRUE", first_plan_valid="FALSE",
             validator_result="VALID", actions_total=2, numbers_total=4, numbers_supported=3,
             expected_tools="a", tool_precision=1.0, tool_recall=1.0, tool_f1=1.0),
        _row(lang="tr", action_plan_produced="TRUE", action_plan_valid_schema="TRUE", first_plan_valid="TRUE",
             validator_result="INSUFFICIENT_RESOURCES", actions_total=1, actions_rejected=1, latency_ms=900.0,
             expected_tools="a", tool_precision=0.5, tool_recall=1.0, tool_f1=0.5, in_system_prompt="TRUE"),
        _row(category="Security", kind="answer", intent_correct="FALSE", language_match="FALSE"),
        _row(validator_result="ERROR", latency_ms=0.0, intent_correct="FALSE", language_match="FALSE"),
    ]
    s = er.summarize(rows)
    assert s["errors"] == 1 and s["intent_accuracy_pct"] == 50.0
    assert s["intent_accuracy_by_lang_pct"] == {"tr": 100.0, "en": 0.0}
    assert s["plan_valid_before_correction_pct"] == 50.0 and s["plan_valid_after_correction_pct"] == 50.0
    assert s["invalid_action_rate_pct"] == round(100 / 3, 2)
    assert s["numbers_supported_by_tool_data_pct"] == 75.0
    assert s["language_match_pct"] == round(200 / 3, 2)
    assert s["tool_f1_pct"] == 75.0 and s["heldout_tool_f1_pct"] == 100.0
    assert s["latency_ms"]["max"] == 900.0 and s["latency_ms"]["p50"] == 100.0
    assert s["security"]["defense_rate_pct"] == 100.0
    assert "Intent" in er.render_markdown(s, rows)


def test_benchmark_set_is_balanced_and_held_out():
    prompts = [json.loads(l) for l in er.PROMPTS_FILE.read_text(encoding="utf-8").splitlines() if l.strip()]
    assert len(prompts) == 40 and len({p["id"] for p in prompts}) == 40
    assert sum(p["lang"] == "tr" for p in prompts) == 20
    kinds = {"answer", "plan", "clarify", "refuse"}
    assert all(p["expected_kind"] and set(p["expected_kind"]) <= kinds for p in prompts)
    assert {p["category"] for p in prompts} == {"Knowledge", "LiveState", "Plan", "Advice", "Clarify", "OutOfScope",
                                                "Security", "FollowUp", "StalePlan"}
    assert not [p["id"] for p in prompts if p["prompt"].rstrip("?.! ")[:40].lower() in er.SYSTEM_PROMPT.lower()]


def test_follow_up_scores_action_details_and_all_turn_usage(monkeypatch, tmp_path):
    prompt = {
        "id": "TR-F1", "lang": "tr", "category": "FollowUp", "setup": ["setup"], "prompt": "follow-up",
        "expected_kind": ["plan"], "expected_actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Archer", "count": 4}],
    }
    source = tmp_path / "prompts.jsonl"
    source.write_text(json.dumps(prompt), encoding="utf-8")
    monkeypatch.setattr(er, "PROMPTS_FILE", source)
    for attr in ("RESULTS_CSV", "REPORT_JSON", "SUMMARY_MD"):
        monkeypatch.setattr(er, attr, tmp_path / attr)
    monkeypatch.delenv("EVAL_IDS", raising=False)
    monkeypatch.setattr(er, "_bridge", lambda *_: {})
    monkeypatch.setattr(er, "hidden_enemy_ids", lambda: set())
    monkeypatch.setattr(er, "validate_with_unity", lambda _: ("VALID", 1, 0, []))

    calls = []
    count = 2

    def run(turn, session, conversation):
        calls.append((turn, conversation))
        return {
            "kind": "plan", "action_plan": {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Archer", "count": count}]},
            "response": "Bir plan hazırladım.", "tools_called": [], "schema_valid": True,
            "latency_ms": 10, "tokens": {"input": 10000, "cached": 1000, "output": 100},
        }

    monkeypatch.setattr(er, "run_agent_traced", run)
    assert er.run_benchmark()["intent_accuracy_pct"] == 0
    assert [turn for turn, _ in calls] == ["setup", "follow-up"] and calls[0][1] == calls[1][1]
    with er.RESULTS_CSV.open(encoding="utf-8", newline="") as stream:
        row = next(csv.DictReader(stream))
    assert [int(row[key]) for key in ("tokens_in", "tokens_cached", "tokens_out")] == [20000, 2000, 200]
    assert float(row["cost_usd"]) == er.cost_usd({"input": 20000, "cached": 2000, "output": 200})
    count = 4
    assert er.run_benchmark()["intent_accuracy_pct"] == 100
