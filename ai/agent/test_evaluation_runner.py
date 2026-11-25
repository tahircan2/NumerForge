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


def test_score_turn_reads_logged_fields_or_reports_na():
    turn = {"expected_kind": ["plan"], "expected_actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Archer"}]}
    plan = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Archer", "count": 2}]}
    today = er.score_turn({"kind": "plan", "action_plan": plan, "schema_valid": True, "first_plan_valid": False,
                           "step_count": 4, "route": "prefetch_fallback"}, turn)
    assert today["intent"] and today["schema"] is True and today["first_plan_valid"] is False
    assert today["requests"] == 4 and today["fallback"] is True
    assert today["retries"] == today["need_tools_reason"] == er.NA  # T0.1 fields not logged yet
    later = er.score_turn({"kind": "answer", "schema_valid": None, "route": "tools", "retry_reasons": ["a", "b"],
                           "need_tools_reason": "no build sites"}, turn)
    assert not later["intent"] and later["schema"] == later["first_plan_valid"] == later["requests"] == er.NA
    assert later["fallback"] is False and later["retries"] == 2 and later["need_tools_reason"] == "no build sites"
    s = er.summarize_multiturn([dict(today, id="A", turn=1, category="C"), dict(later, id="A", turn=2, category="C")])
    assert s["intent_pct"] == 50.0 and s["conversations_all_turns_right"] == 0 and s["fallback_pct"] == 50.0
    assert s["requests_per_turn"] == 4 and s["retries_per_turn"] == 2 and s["first_plan_valid_pct"] == 0.0
    assert s["need_tools_reasons"] == {"no build sites": 1}


def _conversations():
    return [json.loads(l) for l in er.MULTITURN_FILE.read_text(encoding="utf-8").splitlines() if l.strip()]


def test_multiturn_set_shape():
    convs = _conversations()
    categories = {"FollowUp", "Correction", "StalePlan", "Mixed"}
    assert 8 <= len(convs) <= 10 and len({c["id"] for c in convs}) == len(convs)
    assert {c["category"] for c in convs} == categories and all(len(c["turns"]) >= 2 for c in convs)
    assert all(set(t["expected_kind"]) <= {"answer", "plan", "clarify", "refuse"} for c in convs for t in c["turns"])
    final = [c for c in convs if c.get("final")]
    assert len(final) == 5 and {c["category"] for c in final} == categories  # the §8 mini acceptance subset
    assert len({c["turns"][0]["prompt"] for c in convs}) == len(convs)  # the offline script keys on the prompts


def _scripted_reply(turn):
    kind = turn["expected_kind"][0]
    if kind != "plan":
        return {"kind": kind, "message": "Mızrakçı süvariye karşı iyidir."}
    actions = [dict({"count": 1} if a["action_type"] == "TRAIN_UNIT" else {"target_tile": {"x": 10, "y": 10}},
                    **a, reason="eval")
               for a in turn.get("expected_actions") or [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman"}]]
    return {"kind": "plan", "message": "Plan hazır.", "plan": {"summary": "s", "confidence": 0.5, "actions": actions}}


def test_multiturn_set_runs_offline(monkeypatch, tmp_path):
    """K1: the whole set through the real AgentService on a scripted model and a local fake bridge; no provider call.
    No gateway: the shared fixed TEST_PORT collides when parallel sessions run the suite at once."""
    import asyncio
    import http.server
    import threading
    import agent_runner
    from test_agent_server import _FakeBridge, _scripted_service
    script = {}
    for c in _conversations():
        for n, turn in enumerate(c["turns"], 1):
            script[tuple(t["prompt"] for t in c["turns"][:n])] = _scripted_reply(turn)
    _FakeBridge.seen, _FakeBridge.tickets, _FakeBridge.verdict = [], [], None
    bridge = http.server.HTTPServer(("127.0.0.1", 0), _FakeBridge)
    threading.Thread(target=bridge.serve_forever, daemon=True).start()
    monkeypatch.setenv("UNITY_BRIDGE_URL", f"http://127.0.0.1:{bridge.server_port}")
    monkeypatch.setenv("OPENAI_API_KEY", "test")
    monkeypatch.setattr(agent_runner, "DIRECT_ANSWERS", False)
    monkeypatch.setattr(agent_runner, "PREFETCH", False)
    monkeypatch.delenv("EVAL_IDS", raising=False)
    try:
        svc = _scripted_service(lambda prompts: script[tuple(prompts)])
        for attempt in range(2):  # on a loaded machine the MCP server start can time out; a later open retries it
            try:
                asyncio.run_coroutine_threadsafe(svc._open(), svc._loop).result(timeout=60)
                break
            except Exception:
                if attempt:
                    raise
        result = er.run_multiturn(svc.ask, tmp_path)
        summary = (tmp_path / "multiturn_summary.md").read_text(encoding="utf-8")
        print(summary)
        assert result["conversations"] == len(_conversations()) and result["errors"] == 0
        assert result["intent_pct"] == 100.0 and result["schema_valid_pct"] == 100.0
        assert result["fallback_pct"] == 0.0 and result["retries_per_turn"] == 0 and result["need_tools_reasons"] == {}
        assert "| MT-C1 | 2 | plan (plan) | TRUE |" in summary
        monkeypatch.setenv("EVAL_IDS", "final")
        assert er.run_multiturn(svc.ask, tmp_path)["conversations"] == 5
    finally:
        bridge.shutdown()
        bridge.server_close()


def test_paid_run_without_eval_ids_warns(monkeypatch):
    monkeypatch.setattr(er, "MODEL_NAME", "gpt-6-luna")
    assert "all 40 prompts" in er.paid_full_run_warning([], 40, "prompts")
    assert er.paid_full_run_warning(["TR-01"], 1, "prompts") is None
    monkeypatch.setattr(er, "MODEL_NAME", "unlisted-model")  # unknown price counts as paid
    assert er.paid_full_run_warning([], 10, "conversations")
    monkeypatch.setitem(er.LIST_PRICES, "unlisted-model", (0.0, 0.0, 0.0))  # dev provider: free
    assert er.paid_full_run_warning([], 10, "conversations") is None
