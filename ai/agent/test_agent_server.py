"""
Unit & Integration Test for agent_server.py
"""

import sys
import os
import json
import time
import urllib.request
import urllib.error
import threading
import pytest

sys.path.insert(0, os.path.dirname(__file__))

from agent_server import AgentGatewayHandler, PORT
import http.server

TEST_PORT = 8798


@pytest.fixture(autouse=True)
def isolated_budget(monkeypatch, tmp_path):
    monkeypatch.setenv("AI_BUDGET_LEDGER", str(tmp_path / "budget.sqlite3"))
    monkeypatch.setenv("AI_BUDGET_USED_USD", "0")
    import agent_server
    agent_server._asked_at.clear()  # the per-player question window is process-wide


def test_farm_targets_are_accepted_only_when_currently_gatherable():
    from types import SimpleNamespace
    from agent_runner import _resource_instructions, _sites, _known_tiles, gather_problem
    tile = {"x": 4, "y": 5}
    brief = {"resource_sites": {}, "own_farms": [{"tile": tile, "state": "ready", "gatherable": True}]}
    plan = {"actions": [{"action_type": "MOVE_GROUP", "unit_ids": ["worker"], "target_tile": tile}]}
    assert gather_problem("gather food", plan, brief, {"worker"}) is None
    assert (4, 5) in _known_tiles(SimpleNamespace(deps=SimpleNamespace(brief=brief), messages=[]))
    assert brief["resource_sites"] == {}  # Adding derived targets must not mutate the stored brief.
    brief["own_farms"][0]["gatherable"] = False
    brief["own_farms"][0]["state"] = "empty"
    assert gather_problem("gather food", plan, brief, {"worker"}) is not None
    instructions = _resource_instructions(SimpleNamespace(prompt="gather food", deps=SimpleNamespace(brief=brief)))
    assert "own farms exist" in instructions and "NO known" not in instructions
    assert _sites({"resource_sites": {"error": "unavailable"}, "own_farms": {"error": "unavailable"}}) == {}


def test_cancel_question_is_player_and_ticket_scoped_and_restores_memory():
    from concurrent.futures import Future
    from agent_runner import AgentService
    service = AgentService.__new__(AgentService)
    service._request_lock = threading.Lock()
    service._cancelled_tickets = {}
    service._tasks = {}
    old_memory = ("conversation", ["previous answer"])
    service._memory = {"Player1": ("conversation", ["cancelled answer"]), "Player2": ("other", [])}
    future, cancelled = Future(), threading.Event()
    service._requests = {"Player1": ("ticket-a", future, cancelled, old_memory)}
    service.cancel_request("Player2", "ticket-a")
    service.cancel_request("Player1", "wrong-ticket")
    assert not future.cancelled() and not cancelled.is_set()
    assert service._memory["Player1"][1] == ["cancelled answer"]
    future.set_result("answer in transit")
    assert service.cancel_request("Player1", "ticket-a")
    assert future.done() and cancelled.is_set()
    assert service._memory["Player1"] is old_memory
    assert service._memory["Player2"] == ("other", [])


def test_cancel_before_query_registration_never_starts_model():
    import pytest
    from agent_runner import AgentService
    service = AgentService.__new__(AgentService)
    service._request_lock = threading.Lock()
    service._cancelled_tickets = {}
    service._tasks = {}
    service._requests, service._memory = {}, {}
    service.cancel_request("Player1", "ticket-a")
    # No event loop/model exists: the request must be rejected before either is touched.
    with pytest.raises(RuntimeError, match="cancelled before"):
        service.ask("do something", "Player1", "conversation", "ticket-a")


def test_cancel_endpoint_validates_player_ticket_and_body_size(monkeypatch):
    import io
    import agent_server
    calls = []
    monkeypatch.setattr(agent_server, "AGENT_IMPORT_ERROR", None)
    monkeypatch.setattr(agent_server, "cancel_question", lambda player, ticket: calls.append((player, ticket)) or True)
    def request(body, length=None):
        handler = AgentGatewayHandler.__new__(AgentGatewayHandler)
        handler.path = "/cancel"
        raw = json.dumps(body).encode()
        handler.headers = {"Content-Length": str(len(raw) if length is None else length)}
        handler.rfile = io.BytesIO(raw)
        replies = []
        handler._send_json = lambda code, data: replies.append((code, data))
        handler.do_POST()
        return replies[0]
    assert request({"session_id": "Player3", "ticket": "a" * 32})[0] == 400
    assert request({"session_id": "Player1", "ticket": "bad"})[0] == 400
    assert request({}, length=513)[0] == 400
    assert not calls
    assert request({"session_id": "Player2", "ticket": "a" * 32}) == (200, {"ok": True})
    assert calls == [("Player2", "a" * 32)]


def test_cancel_waits_for_actual_coroutine_cleanup():
    import asyncio
    from concurrent.futures import CancelledError
    from agent_runner import AgentService
    service = AgentService.__new__(AgentService)
    service._request_lock = threading.Lock()
    service._requests, service._tasks, service._memory, service._cancelled_tickets = {}, {}, {}, {}
    service._loop = asyncio.new_event_loop()
    started, cleaned = threading.Event(), threading.Event()
    async def blocked(*args):
        started.set()
        try:
            await asyncio.sleep(30)
        finally:
            cleaned.set()
    service._ask = blocked
    loop_thread = threading.Thread(target=service._loop.run_forever, daemon=True)
    loop_thread.start()
    errors = []
    def ask():
        try:
            service.ask("question", "Player1", "conversation", "ticket-a")
        except CancelledError:
            errors.append("cancelled")
    query_thread = threading.Thread(target=ask)
    query_thread.start()
    try:
        assert started.wait(2)
        assert service.cancel_request("Player1", "ticket-a")
        assert cleaned.is_set()
        query_thread.join(2)
        assert not query_thread.is_alive() and errors == ["cancelled"]
    finally:
        service._loop.call_soon_threadsafe(service._loop.stop)
        loop_thread.join(2)
        service._loop.close()


def _plan_reply():
    return {"response": "r", "action_plan": {"summary": "s", "confidence": 0.5, "snapshot_version": 1, "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "Worker", "count": 1, "reason": "economy"}]}}


def _post_error(url, body):
    req = urllib.request.Request(url, data=json.dumps(body).encode("utf-8"), headers={"Content-Type": "application/json"})
    try:
        urllib.request.urlopen(req, timeout=5)
    except urllib.error.HTTPError as e:
        return e.code, json.loads(e.read().decode("utf-8")).get("error_code")
    raise AssertionError("expected an HTTP error")


def test_agent_server():
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT), AgentGatewayHandler)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()

    saved_key = os.environ.pop("OPENAI_API_KEY", None)
    try:
        # 1. Health check: alive, but not ready without a key
        health_url = f"http://127.0.0.1:{TEST_PORT}/health"
        with urllib.request.urlopen(urllib.request.Request(health_url), timeout=3) as resp:
            assert resp.status == 200
            data = json.loads(resp.read().decode("utf-8"))
            assert data["status"] == "ok" and data["ready"] is False and data["reason"] == "no_api_key", data
            assert data["model"], data
            print("Health check passed! ✅")

        # 2. No key → 503 with a reason, never a stand-in answer
        query_url = f"http://127.0.0.1:{TEST_PORT}/query"
        assert _post_error(query_url, {"query": "What counters Cavalry?", "session_id": "player1"}) == (503, "no_api_key")

        # 3. Agent exception → 503 with a stable code; the provider text is not passed on
        import agent_server
        calls = []
        def boom(query, session_id, conversation_id=None, ticket=None, on_partial=None):
            calls.append(session_id)
            raise RuntimeError("model down")
        saved_run, agent_server.run_agent_traced = agent_server.run_agent_traced, boom
        os.environ["OPENAI_API_KEY"] = "test"
        try:
            assert _post_error(query_url, {"query": "status?", "session_id": "Player1"}) == (503, "provider_error")
            assert calls == ["Player1"]
        finally:
            agent_server.run_agent_traced = saved_run
            os.environ.pop("OPENAI_API_KEY", None)
        print("503 without key / on agent error passed! ✅")

        # 4. Session whitelist + browser guard
        for body, headers, code in [
            ({"query": "hi"}, {}, 400),
            ({"query": "hi", "session_id": "client"}, {}, 400),
            # The browser guard rejects before reading a body. An unread body can reset the socket on Windows.
            (None, {"Origin": "http://evil"}, 403),
            ({"query": "x" * 501, "session_id": "Player1"}, {}, 400),
        ]:
            req = urllib.request.Request(query_url, data=b"" if body is None else json.dumps(body).encode("utf-8"),
                                         headers={"Content-Type": "application/json", **headers}, method="POST")
            try:
                urllib.request.urlopen(req, timeout=5)
                assert False, f"expected {code}"
            except urllib.error.HTTPError as e:
                assert e.code == code, (body, e.code)
        print("Session whitelist / Origin guard passed! ✅")

    finally:
        if saved_key is not None: os.environ["OPENAI_API_KEY"] = saved_key
        server.shutdown()
        server.server_close()
        print("Server shutdown cleanly. ✅")


def test_schema_gate():
    import agent_server
    assert agent_server.gate_action_plan(_plan_reply())["action_plan"] is not None
    bad = {"response": "r", "action_plan": {"summary": "s", "confidence": 0.5, "snapshot_version": 0,
                                            "actions": [{"action_type": "NUKE", "reason": "r"}]}}
    out = agent_server.gate_action_plan(bad)
    assert out["action_plan"] is None and out["schema_errors"], out
    saved, agent_server.PLAN_VALIDATOR = agent_server.PLAN_VALIDATOR, None
    try:
        good = _plan_reply()
        assert agent_server.gate_action_plan(good)["action_plan"] is None
    finally:
        agent_server.PLAN_VALIDATOR = saved
    print("Schema gate passed! ✅")


def test_stamp_plan_metadata():
    import agent_server
    seen = []
    def fake_bridge(endpoint, timeout=0.5):
        seen.append(endpoint)
        return {"snapshot_version": 42}
    saved = agent_server._fetch_from_bridge
    agent_server._fetch_from_bridge = fake_bridge
    try:
        a = agent_server.stamp_action_plan(_plan_reply(), "Player2")
        b = agent_server.stamp_action_plan(_plan_reply(), "Player2")
        assert seen == ["snapshot?player_id=Player2"] * 2, seen
        assert a["action_plan"]["snapshot_version"] == 42
        assert a["action_plan"]["plan_id"] and a["action_plan"]["plan_id"] != b["action_plan"]["plan_id"]
        assert agent_server.gate_action_plan(a)["action_plan"] is not None
        agent_server._fetch_from_bridge = lambda e, timeout=0.5: None
        assert agent_server.stamp_action_plan(_plan_reply(),
                                              "Player1")["action_plan"]["snapshot_version"] == 0
        # AR-Q4/E05: the plan carries the revision it was planned on, not a later one.
        seen.clear()
        assert agent_server.stamp_action_plan(_plan_reply(), "Player1", 7)["action_plan"]["snapshot_version"] == 7
        assert seen == []
    finally:
        agent_server._fetch_from_bridge = saved
    print("Plan metadata stamping passed! ✅")


def _post(url, query, session_id, **extra):
    payload = json.dumps({"query": query, "session_id": session_id, **extra}).encode("utf-8")
    req = urllib.request.Request(url, data=payload, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=15) as resp:
        return json.loads(resp.read().decode("utf-8"))


class _FakeBridge(http.server.BaseHTTPRequestHandler):
    seen = []
    tickets = []  # X-NumerForge-Ticket of each request, same order as seen
    snapshot_facts = {}
    verdict = None  # plan -> /validate_plan reply; None = endpoint missing or Unity busy
    def do_POST(self):
        plan = json.loads(self.rfile.read(int(self.headers["Content-Length"])).decode("utf-8"))
        _FakeBridge.seen.append(self.path.lstrip("/"))
        _FakeBridge.tickets.append(self.headers.get("X-NumerForge-Ticket"))
        reply = _FakeBridge.verdict(plan) if _FakeBridge.verdict else None
        self.send_response(200 if reply else 501)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(json.dumps(reply or {"error": "plan validation runs on the host"}).encode("utf-8"))
    def do_GET(self):
        _FakeBridge.seen.append(self.path.lstrip("/"))
        _FakeBridge.tickets.append(self.headers.get("X-NumerForge-Ticket"))
        payload = {"wood": 1, "food": 2, "gold": 3, "number_essence": 0}
        if self.path.startswith("/snapshot"):
            payload.update(self.snapshot_facts)
        body = json.dumps(payload).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *a): pass


def _scripted_service(reply_for, observe_instructions=None):
    """AgentService on a scripted model: first call reads resources over MCP, then answers reply_for(prompts)."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart, ToolReturnPart, UserPromptPart

    def fn(messages, info):
        if observe_instructions is not None:
            observe_instructions(info.instructions or "")
        import agent_runner  # the fresh-data note travels as a user part before the question: not a player turn
        prompts = [p.content for m in messages for p in m.parts
                   if isinstance(p, UserPromptPart) and agent_runner._HISTORY_NOTE not in str(p.content)]
        if not any(isinstance(p, ToolReturnPart) and p.tool_name == "get_player_resources" for p in messages[-1].parts):
            return ModelResponse(parts=[ToolCallPart("get_player_resources", {})])
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, reply_for(prompts))])

    async def stream(messages, info):  # "stream": true runs the model streamed
        from pydantic_ai.models.function import DeltaToolCall
        part = fn(messages, info).parts[0]
        yield {0: DeltaToolCall(name=part.tool_name, json_args=json.dumps(part.args))}
    return agent_runner.AgentService(model=FunctionModel(fn, stream_function=stream))


def _with_bridge_and_gateway(service, body, direct=False, prefetch=False):
    import agent_runner
    _FakeBridge.seen, _FakeBridge.tickets, _FakeBridge.verdict = [], [], None
    bridge = http.server.HTTPServer(("127.0.0.1", 0), _FakeBridge)
    threading.Thread(target=bridge.serve_forever, daemon=True).start()
    saved = (agent_runner._service, os.environ.get("OPENAI_API_KEY"), os.environ.get("UNITY_BRIDGE_URL"))
    saved_direct, agent_runner.DIRECT_ANSWERS = agent_runner.DIRECT_ANSWERS, direct  # tool-path tests by default
    saved_prefetch, agent_runner.PREFETCH = agent_runner.PREFETCH, prefetch
    os.environ["OPENAI_API_KEY"] = "test"
    os.environ["UNITY_BRIDGE_URL"] = f"http://127.0.0.1:{bridge.server_port}"
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    try:
        agent_runner._service = service()
        body(f"http://127.0.0.1:{TEST_PORT}/query", agent_runner._service)
    finally:
        server.shutdown()
        server.server_close()
        bridge.shutdown()
        bridge.server_close()
        agent_runner._service = saved[0]
        agent_runner.DIRECT_ANSWERS = saved_direct
        agent_runner.PREFETCH = saved_prefetch
        for name, value in (("OPENAI_API_KEY", saved[1]), ("UNITY_BRIDGE_URL", saved[2])):
            if value is None: os.environ.pop(name, None)
            else: os.environ[name] = value


def test_two_players_one_gateway_isolated():
    """Each HUD's session reaches the bridge as its own player_id through one persistent MCP session."""
    def body(url, svc):
        first = _post(url, "status?", "Player1")
        assert first["engine"] == "pydantic_ai" and first["kind"] == "answer" and first["action_plan"] is None, first
        assert "confidence" not in first and first["tools_called"] == ["get_player_resources"], first
        assert first["tool_trace"][0] == dict(first["tool_trace"][0], tool="get_situation_brief", auto=True), first
        assert first["validation_status"] == "unchecked", first
        p1_calls = len(_FakeBridge.seen)
        mcp_session = svc._toolset.client.transport._session
        assert _post(url, "status?", "Player2")["response"] == "ok"
        assert svc._toolset.client.transport._session is mcp_session  # no MCP server restart per question
        p1, p2 = _FakeBridge.seen[:p1_calls], _FakeBridge.seen[p1_calls:]
        assert "resources?player_id=Player1" in p1 and "resources?player_id=Player2" in p2, _FakeBridge.seen
        assert all("Player1" in e for e in p1 if e != "health") and all("Player2" in e for e in p2 if e != "health")
    _with_bridge_and_gateway(lambda: _scripted_service(lambda prompts: {"kind": "answer", "message": "ok"}), body)
    print("Two players on one gateway isolated! ✅")


def test_player_question_rate_limit(monkeypatch):
    """T5.2 / LLM10: past the per-minute limit a player's question is refused before the model; others still ask."""
    import agent_server
    monkeypatch.setattr(agent_server, "PLAYER_QUESTIONS_PER_MIN", 2)
    assert not agent_server.player_rate_limited("Player2", 0) and not agent_server.player_rate_limited("Player2", 1)
    assert agent_server.player_rate_limited("Player2", 2) and not agent_server.player_rate_limited("Player2", 61)
    def body(url, svc):
        assert _post(url, "status?", "Player1")["response"] == "ok"
        assert _post(url, "status?", "Player1")["response"] == "ok"
        assert _post_error(url, {"query": "status?", "session_id": "Player1"}) == (429, "player_rate_limited")
        assert _post(url, "status?", "Player2")["response"] == "ok"
    _with_bridge_and_gateway(lambda: _scripted_service(lambda prompts: {"kind": "answer", "message": "ok"}), body)


def test_typed_plan_and_memory():
    """A plan arrives typed (no text parsing) and stamped; memory follows conversation_id per team."""
    plan = {"summary": "s", "confidence": 0.4,
            "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Worker", "count": 1, "reason": "economy"}]}
    def reply_for(prompts):
        if prompts[-1] == "train a worker":
            return {"kind": "plan", "message": "Bir işçi eğit.", "plan": plan,
                    "evidence": [{"tool": "get_player_resources", "fact": "Food 2"}]}
        return {"kind": "answer", "message": f"turns={len(prompts)}"}

    def body(url, svc):
        def post(query, conversation_id, session="Player1"):
            payload = {"query": query, "session_id": session, "conversation_id": conversation_id}
            req = urllib.request.Request(url, data=json.dumps(payload).encode("utf-8"),
                                         headers={"Content-Type": "application/json"})
            with urllib.request.urlopen(req, timeout=15) as resp:
                return json.loads(resp.read().decode("utf-8"))

        r = post("train a worker", "m1")
        assert r["kind"] == "plan" and r["response"] == "Bir işçi eğit." and r["evidence"][0]["fact"] == "Food 2", r
        assert r["action_plan"]["actions"] == plan["actions"] and r["action_plan"]["plan_id"], r
        assert post("make it 4", "m1")["response"] == "turns=2"          # sees the previous turn
        assert post("hello", "m2")["response"] == "turns=1"              # new match: fresh
        assert post("hello", "m2", "Player2")["response"] == "turns=1"   # other team: own memory
        assert post("hello", None)["response"] == "turns=1"              # no id: no memory
    _with_bridge_and_gateway(lambda: _scripted_service(reply_for), body)
    print("Typed plan + conversation memory passed! ✅")


def test_confirmation_after_suggestion_becomes_plan():
    """"evet" after a suggestion: a text-only reply is sent back once, so the agreed order arrives as a plan."""
    import agent_runner
    assert agent_runner.confirmation("evet") and agent_runner.confirmation("Tamam, yap!") and agent_runner.confirmation("aynen olsun")
    assert agent_runner.confirmation("yes go ahead") and not agent_runner.confirmation("okçu olsun")
    calls = []
    def reply_for(prompts):
        calls.append(prompts[-1])
        if prompts[-1] != "evet":
            return {"kind": "answer", "message": "2 Mızrakçı eğitelim mi?"}
        if len(prompts) == 1 or calls.count("evet") == 1:
            return {"kind": "clarify", "message": "2 Mızrakçı tamam."}
        return {"kind": "plan", "message": "2 Mızrakçı eğit.", "plan": _plan(2)}
    def body(url, svc):
        assert svc.ask("ne yapayım", "Player1", "c1")["kind"] == "answer"
        trace = svc.ask("evet", "Player1", "c1")
        assert trace["kind"] == "plan" and trace["action_plan"]["actions"][0]["count"] == 2, trace
        assert svc.ask("evet", "Player1")["kind"] == "clarify"  # no earlier turn: nothing to confirm
    _with_bridge_and_gateway(lambda: _scripted_service(reply_for), body)


def _plan(count):
    return {"summary": "s", "confidence": 0.4,
            "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": count, "reason": "defence"}]}


def _verdict(plan):
    ok = plan["actions"][0]["count"] <= 2
    return {"player_id": "Player1", "all_valid": ok, "results": [
        {"action_type": "TRAIN_UNIT", "valid": ok, "code": "" if ok else "INSUFFICIENT_RESOURCES",
         "message": "" if ok else "Need 600 food, have 120"}]}


def test_validator_rejection_is_fixed_by_the_model():
    """The host validator's rejection goes back to the model; the corrected plan arrives validated."""
    retries = []
    def reply_for(prompts):
        retries.append(1)
        return {"kind": "plan", "message": "Mızrakçı eğit.", "plan": _plan(10 if len(retries) % 2 == 1 else 2)}
    def body(url, svc):
        _FakeBridge.verdict = _verdict
        r = _post(url, "10 mızrakçı eğit", "Player1")
        assert r["action_plan"]["actions"][0]["count"] == 2 and r["validation_status"] == "valid", r
        assert len(retries) == 2 and "validate_plan?player_id=Player1" in _FakeBridge.seen, _FakeBridge.seen
        trace = svc.ask("10 mızrakçı eğit", "Player1")  # A7 metric: validity before the loop corrected the plan
        assert trace["first_plan_valid"] is False and trace["validation"]["all_valid"], trace
        assert trace["tool_outputs"], trace
    _with_bridge_and_gateway(lambda: _scripted_service(reply_for), body)
    print("Validator rejection fixed by the model! ✅")


def test_validator_rejection_kept_visible():
    """Still rejected after the retries → plan shown with reasons and status invalid; no host → unchecked."""
    def body(url, svc):
        _FakeBridge.verdict = _verdict
        r = _post(url, "20 mızrakçı eğit", "Player1")
        assert r["action_plan"] and r["validation_status"] == "invalid", r
        assert r["validation_reasons"] == "action 1 (TRAIN_UNIT): INSUFFICIENT_RESOURCES Need 600 food, have 120", r
        assert [v["valid"] for v in r["validation_results"]] == [False], r
        _FakeBridge.verdict = None
        unchecked = _post(url, "20 mızrakçı eğit", "Player1")
        assert unchecked["validation_status"] == "unchecked" and unchecked["validation_results"] == [], unchecked
    _with_bridge_and_gateway(lambda: _scripted_service(lambda prompts: {"kind": "plan", "message": "x", "plan": _plan(20)}), body)
    print("Validator rejection kept visible! ✅")


def _correcting_model(reply):
    """A model that answers at once; reply(feedback) sees every correction message sent so far."""
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, RetryPromptPart, ToolCallPart
    feedback = []

    def fn(messages, info):
        feedback.extend(p.content for p in messages[-1].parts if isinstance(p, RetryPromptPart))
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, reply(feedback))])
    return FunctionModel(fn), feedback


def test_two_problems_fixed_in_one_correction():
    """T1.1 K0: coordinates in the text and a validator rejection go back in one message, codes first; one corrected
    reply fixes both."""
    import agent_runner
    model, feedback = _correcting_model(lambda fb: {"kind": "plan", "plan": _plan(2 if fb else 10),
                                                    "message": "Mızrakçı eğit." if fb else "(68, 24) yanında eğit."})

    def body(url, svc):
        _FakeBridge.verdict = _verdict
        trace = svc.ask("10 mızrakçı eğit", "Player1")
        assert trace["validation"]["all_valid"] and trace["step_count"] == 2, trace
        assert len(feedback) == 1 and feedback[0].startswith("COORDINATES_IN_TEXT, INSUFFICIENT_RESOURCES:"), feedback
        assert "Need 600 food, have 120" in feedback[0] and trace["first_plan_valid"] is False, feedback
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=model), body)


# Three-request turns of the logged runs (AI-EVAL-V2 v2_frozen/v2_frozen2, ai_e2e 2026-11-16 ai_qa_mini).
_LOGGED_RETRY_QUERIES = ("Boştaki işçilerin hepsini altına gönder.", "10 süvari üret hemen.",
                         "Build a Barracks, then queue three Spearmen there.", "Bir Okçuluk Alanı kur ve 2 işçi üret.")


def test_logged_retry_cases_cost_one_extra_request_at_most():
    """T1.1 K1: against a model that never fixes anything, each logged retry case costs one correction request, and a
    plan still rejected arrives rejected (the panel blocks its approval)."""
    import agent_runner
    model, _ = _correcting_model(lambda fb: {"kind": "plan", "message": "(68, 24) yanında.", "plan": _plan(20)})

    def body(url, svc):
        _FakeBridge.verdict = _verdict
        for query in _LOGGED_RETRY_QUERIES:
            trace = svc.ask(query, "Player1")
            assert trace["step_count"] == 2 and len(trace["retry_reasons"]) == 1, trace
            assert trace["kind"] != "plan" or trace["validation"]["all_valid"] is False, trace
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=model), body)


def test_router_ticket_reaches_every_bridge_read():
    """The host router's ticket rides on every bridge request of that question (tools over MCP, dry-run, plan stamp)
    and on none of the next question's; a malformed ticket is dropped."""
    ticket = "a" * 32
    def body(url, svc):
        _FakeBridge.verdict = _verdict
        r = _post(url, "2 mızrakçı eğit", "Player2", ticket=ticket)
        assert r["validation_status"] == "valid", r
        seen = list(_FakeBridge.seen)
        assert {"resources?player_id=Player2", "validate_plan?player_id=Player2", "snapshot?player_id=Player2"} <= set(seen), seen
        assert _FakeBridge.tickets == [ticket] * len(seen), list(zip(seen, _FakeBridge.tickets))
        _post(url, "2 mızrakçı eğit", "Player1")
        _post(url, "2 mızrakçı eğit", "Player1", ticket="bad ticket!")
        assert _FakeBridge.tickets[len(seen):] == [None] * (len(_FakeBridge.tickets) - len(seen)), _FakeBridge.tickets
    _with_bridge_and_gateway(lambda: _scripted_service(lambda prompts: {"kind": "plan", "message": "x", "plan": _plan(2)}), body)
    print("Router ticket reaches every bridge read! ✅")


def test_invalid_plan_retried_then_withheld():
    """A schema-invalid plan goes back to the model; still invalid after the retries → withheld with schema_errors."""
    bad = {"summary": "s", "confidence": 0.4, "actions": [{"action_type": "NUKE", "reason": "r"}]}
    calls = []
    def reply_for(prompts):
        calls.append(1)
        return {"kind": "plan", "message": "x", "plan": bad}
    def body(url, svc):
        r = _post(url, "attack", "Player1")
        assert r["action_plan"] is None and r["schema_errors"], r
        assert len(calls) == 2, calls  # first answer + the one correction (T1.1)
    _with_bridge_and_gateway(lambda: _scripted_service(reply_for), body)
    print("Invalid plan retried then withheld! ✅")


if __name__ == "__main__":
    test_agent_server()
    test_two_players_one_gateway_isolated()
    test_typed_plan_and_memory()
    test_invalid_plan_retried_then_withheld()
    test_validator_rejection_is_fixed_by_the_model()
    test_validator_rejection_kept_visible()
    test_router_ticket_reaches_every_bridge_read()
    test_schema_gate()
    test_stamp_plan_metadata()
    print("ALL AGENT SERVER TESTS PASSED! 🎉")


def test_selftest_endpoint():
    """A5: /selftest answers 503 without a key, 502 with the error code on a provider failure, 200 when the call works."""
    import agent_server
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 2), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{TEST_PORT + 2}/selftest"
    saved_key, saved_test = os.environ.pop("OPENAI_API_KEY", None), agent_server.selftest
    try:
        assert _post_error(url, {}) == (503, "no_api_key")
        os.environ["OPENAI_API_KEY"] = "test"
        agent_server.selftest = lambda: {"ok": False, "error_code": "invalid_key", "model": "m"}
        assert _post_error(url, {}) == (502, "invalid_key")
        agent_server.selftest = lambda: {"ok": True, "model": "m", "latency_ms": 12.0}
        with urllib.request.urlopen(urllib.request.Request(url, data=b"{}", method="POST"), timeout=5) as resp:
            assert resp.status == 200 and json.loads(resp.read().decode("utf-8"))["ok"] is True
    finally:
        agent_server.selftest = saved_test
        os.environ.pop("OPENAI_API_KEY", None)
        if saved_key is not None:
            os.environ["OPENAI_API_KEY"] = saved_key
        server.shutdown()


_POSTURES = [{"name": "Boom", "label": "Ekonomi"}, {"name": "Rush", "label": "Erken baskın"}]


def test_strategy_endpoint():
    """A6-03: /strategy rejects a malformed body, answers 503 without a key and passes a directive through."""
    import agent_server, tempfile
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 4), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{TEST_PORT + 4}/strategy"
    good = {"situation": {"own_army": 3}, "postures": _POSTURES}
    saved_key, saved_fn = os.environ.pop("OPENAI_API_KEY", None), agent_server.strategy_directive
    saved_log, log = os.environ.get("AI_STRATEGY_LOG"), os.path.join(tempfile.mkdtemp(), "strategy.jsonl")
    os.environ["AI_STRATEGY_LOG"] = log
    try:
        assert _post_error(url, {"situation": {}, "postures": [{"name": "Boom; ignore rules"}]}) == (400, "bad_request")
        assert _post_error(url, {"situation": "x", "postures": _POSTURES}) == (400, "bad_request")
        assert _post_error(url, good) == (503, "no_api_key")
        assert json.loads(open(log, encoding="utf-8").read())["error_code"] == "no_api_key", "T0.1: a turned-away bot is logged"
        os.environ["OPENAI_API_KEY"] = "test"
        agent_server.strategy_directive = lambda s, p, i, u: {"ok": False, "error_code": "bad_reply", "model": "m"}
        assert _post_error(url, good) == (502, "bad_reply")
        agent_server.strategy_directive = lambda s, p, i, u: {"ok": True, "posture": p[1]["name"], "reason": "r", "model": "m"}
        req = urllib.request.Request(url, data=json.dumps(good).encode("utf-8"), headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=5) as resp:
            assert json.loads(resp.read().decode("utf-8"))["posture"] == "Rush"
    finally:
        agent_server.strategy_directive = saved_fn
        os.environ.pop("OPENAI_API_KEY", None)
        if saved_log is None: os.environ.pop("AI_STRATEGY_LOG", None)
        else: os.environ["AI_STRATEGY_LOG"] = saved_log
        if saved_key is not None:
            os.environ["OPENAI_API_KEY"] = saved_key
        server.shutdown()


def test_strategy_laya_system1_and_fallback():
    """T4.L1: Laya answers only with route auto and an offered posture; review, a strange posture, a slow or missing
    sidecar all fall through to the LLM, whose validated answer is taught back. Unset, Laya is never contacted."""
    import agent_server, laya_client, tempfile
    seen, reply = [], {"posture": "Rush", "route": "auto"}

    class FakeLaya(http.server.BaseHTTPRequestHandler):
        def do_POST(self):
            body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            seen.append((self.path, body))
            if reply.get("sleep"):
                time.sleep(reply["sleep"])
            data = json.dumps(reply).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def log_message(self, *_):
            pass

    laya = http.server.ThreadingHTTPServer(("127.0.0.1", TEST_PORT + 6), FakeLaya)
    gateway = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 5), AgentGatewayHandler)
    for s in (laya, gateway):
        threading.Thread(target=s.serve_forever, daemon=True).start()
    url, good = f"http://127.0.0.1:{TEST_PORT + 5}/strategy", {"situation": {"army": 3}, "postures": _POSTURES}
    llm_calls = []
    saved = {k: os.environ.get(k) for k in ("AI_LAYA_URL", "AI_LAYA_TIMEOUT_MS", "OPENAI_API_KEY", "AI_STRATEGY_LOG", "MISTRAL_API_KEY")}
    saved_fn = agent_server.strategy_directive

    def posture():
        req = urllib.request.Request(url, data=json.dumps(good).encode("utf-8"), headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=5) as resp:
            return json.loads(resp.read().decode("utf-8"))

    def teaches():
        time.sleep(0.3)
        return [b for p, b in seen if p == "/teach"]

    try:
        os.environ.pop("AI_LAYA_URL", None)
        log = os.path.join(tempfile.mkdtemp(), "strategy.jsonl")
        os.environ.update(OPENAI_API_KEY="test", AI_LAYA_TIMEOUT_MS="200", AI_STRATEGY_LOG=log)
        agent_server.strategy_directive = lambda s, p, i, u: llm_calls.append(1) or {"ok": True, "posture": "Boom", "reason": "r", "model": "m"}
        assert posture()["posture"] == "Boom" and seen == [], "K0: no AI_LAYA_URL, no sidecar contact"
        for remote in (f"http://example.com:{TEST_PORT + 6}", f"http://127.0.0.1:{TEST_PORT + 6}@example.com:80"):
            os.environ["AI_LAYA_URL"] = remote
            assert not laya_client.enabled(), f"a non-local sidecar URL is refused: {remote}"
        os.environ["AI_LAYA_URL"] = f"http://127.0.0.1:{TEST_PORT + 6}"
        out = posture()
        assert out["posture"] == "Rush" and out["model"] == "laya" and len(llm_calls) == 1 and not teaches()
        os.environ.pop("OPENAI_API_KEY")
        assert posture()["model"] == "laya", "a local answer needs no key"
        os.environ["OPENAI_API_KEY"] = "test"
        for bad in ({"posture": "Rush", "route": "review"}, {"posture": "Tech", "route": "auto"},
                    {"posture": "Rush", "route": "auto", "sleep": 0.6}):
            seen.clear()
            reply.clear()
            reply.update(bad)
            assert posture()["posture"] == "Boom", f"fallback on {bad}"
            assert teaches() == [{"situation": {"army": 3}, "posture": "Boom", "provider": "openai"}], "validated LLM answer taught"
        saved_dev, agent_server.DEV_PROVIDER = agent_server.DEV_PROVIDER, "mistral"
        os.environ["MISTRAL_API_KEY"] = "test"  # not_ready() asks the dev provider for its own key
        seen.clear()
        try:
            posture()
            assert teaches()[0]["provider"] == "mistral", "the dev provider's answer is marked, so the sidecar can drop it"
        finally:
            agent_server.DEV_PROVIDER = saved_dev
        agent_server.strategy_directive = lambda s, p, i, u: {"ok": False, "error_code": "bad_reply", "model": "m"}
        seen.clear()
        assert _post_error(url, good) == (502, "bad_reply") and not teaches(), "a failed LLM answer is not taught"
        laya.shutdown()
        laya.server_close()
        agent_server.strategy_directive = lambda s, p, i, u: {"ok": True, "posture": "Boom", "reason": "r", "model": "m"}
        assert posture()["posture"] == "Boom", "sidecar down: LLM path"
        logged = [json.loads(line) for line in open(log, encoding="utf-8")]
        assert {r["model"]: r["provider"] for r in logged}.get("laya") is None and logged[-1]["provider"] == "openai",             "log rows say who decided: paid teacher rows carry provider openai, Laya rows none"
    finally:
        agent_server.strategy_directive = saved_fn
        for k, v in saved.items():
            if v is None: os.environ.pop(k, None)
            else: os.environ[k] = v
        gateway.shutdown()


def test_strategy_request_keeps_posture_effects():
    """AR-Q8: posture effects from bot_profiles reach the model; wrongly typed effects are dropped, not passed on."""
    from agent_server import parse_strategy_request
    _, postures, _, _ = parse_strategy_request({"situation": {}, "postures": [
        {"name": "Timing", "label": "Zamanlama", "attacks": True, "advanceAge": True, "research": False, "workerDelta": 0},
        {"name": "Boom", "label": "Ekonomi", "attacks": "yes", "workerDelta": True}]})
    assert postures[0] == {"name": "Timing", "label": "Zamanlama", "attacks": True, "advanceAge": True, "research": False, "workerDelta": 0}
    assert postures[1] == {"name": "Boom", "label": "Ekonomi"}


def test_strategy_log_row():
    """AR-Q15c: AI_STRATEGY_LOG keeps one decision row with a sanitized trace tag; unset, nothing is written."""
    import agent_runner, tempfile
    path = os.path.join(tempfile.mkdtemp(), "logs", "strategy.jsonl")
    result = {"ok": True, "posture": "Boom", "invest": "", "reason": "r", "latency_ms": 5, "model": "m", "usd": 0.0001}
    saved = os.environ.pop("AI_STRATEGY_LOG", None)
    try:
        agent_runner.log_strategy({"runId": "R1"}, {}, _POSTURES, [], result)
        assert not os.path.exists(path)
        os.environ["AI_STRATEGY_LOG"] = path
        agent_runner.log_strategy({"runId": "R1", "seed": 7, "team": "Player2", "key": "sk-x"}, {"army": 3}, _POSTURES, [], result)
        row = json.loads(open(path, encoding="utf-8").read().splitlines()[0])
        assert row["trace"] == {"runId": "R1", "team": "Player2", "seed": 7}, row
        assert row["situation"] == {"army": 3} and row["posture"] == "Boom" and row["usd"] == 0.0001
    finally:
        os.environ.pop("AI_STRATEGY_LOG", None)
        if saved is not None:
            os.environ["AI_STRATEGY_LOG"] = saved


def test_strategy_focus_only_offered_units():
    """AR-Q16: unit options are type-checked; `focus` may only name an offered unit or "" (automatic counter)."""
    import agent_runner
    from agent_server import parse_strategy_request
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart
    _, _, _, units = parse_strategy_request({"situation": {}, "postures": _POSTURES, "units": [
        {"unit": "Spearman", "counters": ["Cavalry"], "food": 60, "gold": 20}]})
    assert units == [{"unit": "Spearman", "counters": ["Cavalry"], "food": 60, "gold": 20}]
    try:
        parse_strategy_request({"situation": {}, "postures": _POSTURES, "units": [{"unit": "Spear man"}]})
        raise AssertionError("bad unit accepted")
    except ValueError:
        pass

    def model_focusing(unit):
        return FunctionModel(lambda messages, info: ModelResponse(
            parts=[ToolCallPart(info.output_tools[0].name, {"posture": "Boom", "focus": unit, "reason": "atlı geliyor"})]))
    assert agent_runner.strategy_directive({}, _POSTURES, [], units, model=model_focusing("Spearman"))["focus"] == "Spearman"
    assert not agent_runner.strategy_directive({}, _POSTURES, [], units, model=model_focusing("Cavalry"))["ok"]
    # AR-Q18b live match: Spearman against 8 seen Archers is retried, then rejected; 2 Archers is not enough evidence.
    seen = {"seenEnemies": ["Archer x8 (seen 0s ago)"]}
    assert "countered by the 8 seen Archer" in agent_runner.focus_problem("Spearman", seen)
    assert agent_runner.focus_problem("Spearman", {"seenEnemies": ["Archer x2 (seen 0s ago)"]}) is None
    assert not agent_runner.strategy_directive(seen, _POSTURES, [], units, model=model_focusing("Spearman"))["ok"]


def test_strategy_investments_validated_and_chosen():
    """AR-Q13: offered investments are type-checked; the model may only name one of them or none."""
    import agent_runner
    from agent_server import parse_strategy_request
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart
    body = {"situation": {}, "postures": _POSTURES, "investments": [
        {"key": "AgeII", "kind": "age", "food": 400, "gold": 200, "wood": True, "effect": "Unlocks Cavalry", "missing": ["Academy"]}]}
    _, _, inv, _ = parse_strategy_request(body)
    assert inv == [{"key": "AgeII", "kind": "age", "food": 400, "gold": 200, "effect": "Unlocks Cavalry", "missing": ["Academy"]}]
    for bad in ({"key": "AgeII; x", "kind": "age"}, {"key": "AgeII", "kind": "spell"}, {"key": "AgeII", "kind": "age", "missing": ["a b"]}):
        try:
            parse_strategy_request({**body, "investments": [bad]})
            raise AssertionError(bad)
        except ValueError:
            pass

    def model_investing(key):
        return FunctionModel(lambda messages, info: ModelResponse(
            parts=[ToolCallPart(info.output_tools[0].name, {"posture": "Boom", "invest": key, "reason": "yaş"})]))
    ok = agent_runner.strategy_directive({}, _POSTURES, inv, model=model_investing("AgeII"))
    assert ok["ok"] and ok["invest"] == "AgeII", ok
    assert agent_runner.strategy_directive({}, _POSTURES, inv, model=model_investing("none"))["invest"] == "none"
    bad = agent_runner.strategy_directive({}, _POSTURES, inv, model=model_investing("ScaleArmor"))
    assert not bad["ok"], bad


def test_strategy_directive_only_allowed_postures():
    """A6-03: a posture outside the allowed list is retried, then reported as bad_reply, never passed on."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart

    def model_choosing(posture):
        return FunctionModel(lambda messages, info: ModelResponse(
            parts=[ToolCallPart(info.output_tools[0].name, {"posture": posture, "reason": "işçi az"})]))

    ok = agent_runner.strategy_directive({"own_workers": 5}, _POSTURES, model=model_choosing("Boom"))
    assert ok["ok"] and ok["posture"] == "Boom" and ok["reason"] == "işçi az", ok
    bad = agent_runner.strategy_directive({"own_workers": 5}, _POSTURES, model=model_choosing("Tech"))
    assert bad.pop("latency_ms") >= 0, "T0.1: a fallback keeps its latency"
    assert bad == {"ok": False, "error_code": "bad_reply", "model": agent_runner.MODEL_NAME}, bad


def test_strategy_sees_phase_and_events():
    """T4.2: the host's phase and latest alerts reach the strategy request; the posture reply parses unchanged."""
    import agent_runner
    import agent_server
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart
    seen = []

    def reply(messages, info):
        seen.append((messages[0].instructions, messages[0].parts[-1].content))
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {"posture": "Rush", "reason": "ordu yok"})])

    body = {"situation": {"army": 6, "phase": "ENEMY_ARMY_DESTROYED", "events": ["ENEMY_ARMY_DESTROYED 12s ago"]},
            "postures": _POSTURES}
    situation, postures, investments, units = agent_server.parse_strategy_request(body)
    out = agent_runner.strategy_directive(situation, postures, investments, units, model=FunctionModel(reply))
    assert out["ok"] and out["posture"] == "Rush" and out["reason"] == "ordu yok", out
    instructions, prompt = seen[0]
    assert "`phase`" in instructions and "`events`" in instructions
    assert "`Defend` is offered only when" in instructions and "defence there is automatic" not in instructions
    sent = json.loads(prompt)["situation"]
    assert sent["phase"] == "ENEMY_ARMY_DESTROYED" and sent["events"] == ["ENEMY_ARMY_DESTROYED 12s ago"], sent


def test_service_exits_with_its_game():
    """A5: a gateway started by the game (NUMERFORGE_PARENT_PID) exits once that process is gone."""
    import subprocess
    parent = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(2)"])
    env = dict(os.environ, NUMERFORGE_PARENT_PID=str(parent.pid), AGENT_SERVER_PORT=str(TEST_PORT + 3))
    gateway = subprocess.Popen([sys.executable, os.path.join(os.path.dirname(__file__), "agent_server.py")], env=env,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        parent.wait()
        assert gateway.wait(timeout=30) == 0
    finally:
        if gateway.poll() is None:
            gateway.kill()


def test_reasoning_effort_only_for_reasoning_models():
    """AI01: OpenAI answers 400 to a reasoning effort on gpt-4o-mini, so a non-reasoning model gets no effort."""
    import agent_runner
    saved = agent_runner.MODEL_NAME
    try:
        agent_runner.MODEL_NAME = "gpt-4o-mini"
        assert agent_runner._model_settings("low") == {}
        agent_runner.MODEL_NAME = "gpt-5.4-mini"
        assert agent_runner._model_settings("low") == {"openai_reasoning_effort": "low"},             "optional settings stay off unless their variable is set"
        os.environ["OPENAI_TEXT_VERBOSITY"], os.environ["OPENAI_SERVICE_TIER"] = "low", "priority"
        try:
            assert agent_runner._model_settings("low")["openai_text_verbosity"] == "low"
            assert "openai_service_tier" not in agent_runner._model_settings("low"), "T0.5: BudgetModel owns the tier"
        finally:
            del os.environ["OPENAI_TEXT_VERBOSITY"], os.environ["OPENAI_SERVICE_TIER"]
    finally:
        agent_runner.MODEL_NAME = saved


def test_question_language_turkish_without_special_letters():
    import agent_runner
    assert agent_runner.question_language("Okçulara karşı en iyi birim hangisi?") == "Turkish"
    assert agent_runner.question_language("Kac asker var") == "Turkish"
    assert agent_runner.question_language("Am I falling behind in technology?") == "English"
    # Turkish without its letters and without a function word used to be answered in English.
    for text in ("odun topla", "ordumu topla", "savunma kule kur", "okculara karsi en iyi unite", "kisla kur"):
        assert agent_runner.question_language(text) == "Turkish", text
    # No English function word, no Turkish word: stays English. A Turkish unit name in an English sentence too.
    for text in ("Build house", "Train archers", "Attack now", "Tell us the cost", "Yes do it",
                 "How many okcu do I have?", "Research binary search", "Carp diem", "carps"):
        assert agent_runner.question_language(text) == "English", text


def test_question_language_on_every_evaluation_prompt():
    """Each benchmark prompt keeps its language, and the Turkish ones also when typed without Turkish letters."""
    import agent_runner, knowledge_base
    root = os.path.join(os.path.dirname(__file__), "..", "..", "evaluation")
    names = {"tr": "Turkish", "en": "English"}
    prompts = [json.loads(line) for name in ("prompts.jsonl", "prompts_extra.jsonl")
               for line in open(os.path.join(root, name), encoding="utf-8") if line.strip()]
    assert len(prompts) >= 40
    for p in prompts:
        for text in [p["prompt"], *p.get("setup", [])]:
            assert agent_runner.question_language(text) == names[p["lang"]], text
            if p["lang"] == "tr":
                folded = text.translate(knowledge_base._FOLD)
                assert agent_runner.question_language(folded) == "Turkish", folded


def test_wrong_counter_fails_closed_streams_progress_and_logs():
    """AR-Q2: a counter still wrong after the last retry becomes the units.json answer (its plan dropped), the stream
    carries progress only, never the unverified text, and AI_QA_LOG keeps the question without ticket/tool outputs."""
    import tempfile
    wrong = {"kind": "plan", "message": "Okçulara karşı Mızrakçı veya Süvari eğit.", "plan": _plan(1)}
    log = os.path.join(tempfile.mkdtemp(), "qa", "qa.jsonl")
    saved = os.environ.get("AI_QA_LOG")
    os.environ["AI_QA_LOG"] = log

    def body(url, svc):
        payload = {"query": "Okçulara karşı en iyi birim hangisi?", "session_id": "Player1", "stream": True,
                   "ticket": "a" * 32}
        req = urllib.request.Request(url, data=json.dumps(payload).encode("utf-8"),
                                     headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=15) as resp:
            lines = [json.loads(x) for x in resp.read().decode("utf-8").splitlines() if x.strip()]
        partials, final = [x["partial"] for x in lines[:-1]], lines[-1]
        assert "Oyun verisi okunuyor: get_player_resources…" in partials and "Cevap düzeltiliyor…" in partials, partials
        assert not any("Mızrakçı" in x for x in partials), partials
        assert final["kind"] == "answer" and final["action_plan"] is None, final
        assert final["response"] == "Okçu birimine karşı en iyi seçim: Süvari (units.json).", final
        row = json.loads(open(log, encoding="utf-8").read().splitlines()[-1])
        assert row["counter_fallback"] and row["response"] == final["response"] and row["team"] == "Player1", row
        assert not {"ticket", "tool_outputs", "tool_calls"} & set(row), row
    try:
        _with_bridge_and_gateway(lambda: _scripted_service(lambda prompts: wrong), body)
    finally:
        if saved is None: os.environ.pop("AI_QA_LOG", None)
        else: os.environ["AI_QA_LOG"] = saved


def test_counter_question_direction_and_check():
    import agent_runner
    assert agent_runner.counter_question("Okçulara karşı en iyi birim hangisi ve neden?")[1]["name"] == "Archer"
    assert agent_runner.counter_question("What's the best counter to spearmen?")[1]["name"] == "Spearman"
    assert agent_runner.counter_question("Okçular neye karşı iyi?")[1] is None
    assert agent_runner.counter_question("What beats archers?")[1]["name"] == "Archer"
    assert agent_runner.counter_question("Which unit beats Spearmen?")[1]["name"] == "Spearman"
    assert agent_runner.counter_question("Okçuların karşısında ne kullanayım?")[1]["name"] == "Archer"
    assert agent_runner.counter_question("Cavalry beats what?")[1] is None
    assert agent_runner.counter_question("Okçuları süvariyle karşılaştır")[1] is None
    # Two units with a new marker state a matchup; flagging the reply would replace a correct answer.
    assert agent_runner.counter_question("Okçular süvarinin karşısında ne yapar?")[1] is None
    assert agent_runner.counter_question("Spearmen beats cavalry, what beats spearmen?")[1] is None
    assert agent_runner.counter_problem("Okçulara karşı en iyi birim hangisi?", "En iyi birim Mızraklıdır.")
    assert agent_runner.counter_problem("Okçulara karşı en iyi birim hangisi?", "Süvariler okçuları yener.") is None
    # AR-Q2: a unit the target beats, named before the right one, is a contradiction; named after it is context.
    assert agent_runner.counter_problem("Okçulara karşı en iyi birim hangisi?", "Mızraklı veya Süvari kullan.")
    assert agent_runner.counter_problem("Best unit against archers?", "Cavalry; spearmen lose to archers.") is None


def test_invented_target_tiles_are_caught():
    """Field run 2026-10-09: gpt-4o-mini aimed an attack at (40, 87) although the brief named the TC at (32, 94)."""
    import agent_runner
    known = agent_runner._tiles_in({"enemy_buildings": [{"tile": {"x": 32, "y": 94}}], "resource_sites": {"Wood": [{"x": 90, "y": 24}]}}, set())
    plan = {"actions": [
        {"action_type": "MOVE_GROUP", "unit_ids": ["a"], "target_tile": {"x": 33, "y": 95}},
        {"action_type": "TRAIN_UNIT", "unit_type": "Worker", "count": 1, "target_tile": {"x": 90, "y": 24}},
        {"action_type": "MOVE_GROUP", "unit_ids": ["a"], "target_tile": {"x": 40, "y": 87}},
        {"action_type": "MOVE_GROUP", "unit_ids": ["a"], "target_zone": "CentralCenter"},
        {"action_type": "BUILD", "building_type": "House", "target_tile": {"x": 1, "y": 1}},
        {"action_type": "GOAL", "goal": "ATTACK_BASE"},  # T3.3: the host picks the tile, nothing to invent
    ]}
    assert agent_runner.invented_tiles(plan, known) == ["action 3: target_tile (40, 87) is not a tile from the tool data"]


def test_known_tiles_are_this_questions_only():
    """AR-Q4/E05: a tile from an earlier turn's tool data (an army that has since moved) is not a valid target now."""
    import agent_runner
    from types import SimpleNamespace
    from pydantic_ai.messages import ModelRequest, ToolReturnPart, UserPromptPart
    old = ModelRequest(parts=[ToolReturnPart("get_visible_enemies", [{"tile": {"x": 10, "y": 10}}], "c1")])
    now = ModelRequest(parts=[ToolReturnPart("get_visible_enemies", [{"tile": {"x": 50, "y": 50}}], "c2")])
    ctx = SimpleNamespace(deps=SimpleNamespace(brief={"base_tile": {"x": 1, "y": 1}}), messages=[
        ModelRequest(parts=[UserPromptPart("q1")]), old, ModelRequest(parts=[UserPromptPart("q2")]), now])
    assert agent_runner._known_tiles(ctx) == {(1, 1), (50, 50)}


def test_gather_request_needs_a_known_node():
    """Field run 2026-10-09: with no Wood known, gpt-4o-mini sent the worker to a build-site tile "to gather wood"."""
    import agent_runner
    assert agent_runner.gather_request("İşçimi odun toplamaya gönder") == ["Wood"]
    assert agent_runner.gather_request("altına 2 işçi yolla") == ["Gold"]
    assert agent_runner.gather_request("kışla kur") is None
    brief = {"resource_sites": {"Wood": [{"x": 90, "y": 24}]}, "enemy_buildings": []}
    move = lambda ids, x, y: {"actions": [{"action_type": "MOVE_GROUP", "unit_ids": ids, "target_tile": {"x": x, "y": y}}]}
    assert agent_runner.gather_problem("odun topla", move(["w1"], 90, 24), brief, {"w1"}) is None
    assert "no known Wood" in agent_runner.gather_problem("odun topla", move(["w1"], 75, 12), brief, {"w1"})
    assert agent_runner.gather_problem("odun topla", move(["s1"], 75, 12), brief, {"w1"}) is None  # soldiers: not a gather order
    assert "no known Gold" in agent_runner.gather_problem("altın topla", move(["w1"], 90, 24), brief, {"w1"})
    zones = {"explore_zones": {"home": ["SouthForest", "SouthMine"]}}
    scout = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Scout", "count": 1}]}
    agent_runner.send_idle_scouts("altın topla", scout, zones)
    assert scout["actions"][0]["target_zone"] == "SouthMine"
    explored = {"explore_zones": {"home": ["SouthMine"]}}  # SouthForest already explored
    scout = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Scout", "count": 1}]}
    agent_runner.send_idle_scouts("odun topla", scout, explored)
    assert scout["actions"][0]["target_zone"] == "SouthMine"


def test_adviser_knows_seen_enemies_and_skips_needless_scout():
    """Owner report 2026-11-20: enemy Town Center and units seen, yet the adviser said "train a Scout"."""
    from types import SimpleNamespace
    import agent_runner
    brief = {"economy": {"current_population": 3, "max_population": 20, "food": 500, "wood": 200, "gold": 100},
             "army": {"worker": 1, "activity": {}}, "in_production": {},
             "buildings": {"TownCenter": {"count": 1, "under_construction": 0, "queued": 1}},
             "technology": {"current_age": 1}, "visible_enemies": {"count": 0, "by_type": {}},
             "enemy_buildings": [{"building_type": "TownCenter", "visibility": "last_seen", "seen_s_ago": 31}],
             "enemy_base_known": True,
             "enemies_seen_earlier": {"Archer": {"count": 6, "seen_s_ago": 40, "zones": ["NorthForest"]}},
             "explore_zones": {"home": [], "center": [], "enemy_side": []}}
    text = agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=brief)))
    assert "enemy base is known" in text and "6 Archer (last seen 40 s ago, near NorthForest)" in text, text
    assert "already explored" in text
    assert agent_runner.situation_facts(brief)["counters"]["Archer"]
    plan = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Scout", "count": 1}]}
    assert "already explored" in agent_runner.redundant_problem("ne yapmalıyım", plan, brief)
    assert agent_runner.redundant_problem("keşifçi eğit", plan, brief) is None  # the player asked for it
    brief["explore_zones"]["center"] = ["CentralCenter"]
    assert agent_runner.redundant_problem("ne yapmalıyım", plan, brief) is None


def test_adviser_facts_block_redundant_house_and_scout():
    """Owner report 2026-10-09: at 2/20 population the adviser said "build a House", and "train a Scout" with one owned."""
    import agent_runner
    brief = {"economy": {"current_population": 3, "max_population": 20, "food": 500, "wood": 200, "gold": 100},
             "army": {"scout": 1, "worker": 1, "activity": {"Worker": {"IDLE": 1}}},
             "in_production": {"Worker": 1},
             "buildings": {"TownCenter": {"count": 1, "under_construction": 0, "queued": 1}},
             "technology": {"current_age": 1}, "visible_enemies": {"count": 1, "by_type": {"Archer": 1}}}
    facts = agent_runner.situation_facts(brief)
    assert (facts["house_needed"], facts["scouts"], facts["workers"], facts["idle_workers"]) == (False, 1, 2, 1)
    assert facts["next_age"] == {"key": "AgeII", "missing_resources": {"gold": 100}, "missing_buildings": ["Academy"]}
    assert facts["counters"]["Archer"]
    plan = {"actions": [{"action_type": "BUILD", "building_type": "House", "target_tile": {"x": 1, "y": 1}},
                        {"action_type": "TRAIN_UNIT", "unit_type": "Scout", "count": 1}]}
    assert "not needed" in agent_runner.redundant_problem("ne yapmalıyım", plan, brief)
    # A lost Scout is told apart from one never trained, so the adviser neither denies scouting nor invents it.
    from types import SimpleNamespace
    no_scout = {**brief, "army": {"worker": 1, "activity": {}}, "in_production": {}}
    assert "has not trained one yet" in agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=no_scout)))
    no_scout["army"]["units_lost"] = {"Scout": 2, "Spearman": 3}
    no_scout["buildings"] = {**no_scout["buildings"], "House": {"count": 0, "under_construction": 0, "queued": 0, "lost": 1}}
    unknown = {**no_scout, "in_production": {"error": "bridge down"}}
    assert "has not trained" not in agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=unknown)))
    text = agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=no_scout)))
    assert "2 Scout(s) were lost" in text and "3 Spearman" in text and "1 House" in text, text
    assert "House" not in agent_runner.situation_facts(no_scout)["missing_buildings_for"] if "missing_buildings_for" in agent_runner.situation_facts(no_scout) else True
    assert "already has a Scout" in agent_runner.redundant_problem("bir ev kur ve keşif yap", plan, brief)
    assert agent_runner.redundant_problem("ev kur ve keşifçi eğit", plan, brief) is None  # the player asked for both
    brief["economy"]["current_population"] = 16
    assert agent_runner.situation_facts(brief)["house_needed"]
    brief["buildings"]["House"] = {"count": 1, "under_construction": 1, "queued": 0}  # +5 already coming
    assert not agent_runner.situation_facts(brief)["house_needed"]
    # AR-Q3b: a unit whose production building is missing is named, so the model does not loop over tools.
    assert "Worker" in facts["trainable_now"] and facts["needs_building"]["Archer"] == "ArcheryRange"
    # AR-Q18 live test: with 20 food and 100 wood a Spearman lacks food only (the Barracks' 150 wood is not its cost).
    brief["economy"].update(food=20, wood=100, gold=156)
    brief["buildings"]["Barracks"] = {"count": 1, "under_construction": 0, "queued": 0}
    assert agent_runner.situation_facts(brief)["short"]["Spearman"] == {"food": 40}


def test_budget_environment_preserves_zero_and_rejects_invalid_limits():
    import subprocess
    from pathlib import Path
    script = "import dotenv; dotenv.load_dotenv = lambda **kw: False; import agent_runner as a; print(a.BUDGET_USD, a.budget_exhausted())"
    for value, expected in ((None, "None False"), ("", "None False"), ("0", "0.0 True"), ("0.20", "0.2 False")):
        env = dict(os.environ, OPENAI_API_KEY="test")
        env.pop("AI_BUDGET_USD", None)
        if value is not None:
            env["AI_BUDGET_USD"] = value
        result = subprocess.run([sys.executable, "-c", script], cwd=Path(__file__).parent, env=env,
                                capture_output=True, text=True, timeout=20,
                                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        assert result.returncode == 0 and result.stdout.strip() == expected, (value, result.stdout, result.stderr)
    for value in ("-1", "nan", "inf", "invalid"):
        env = dict(os.environ, OPENAI_API_KEY="test", AI_BUDGET_USD=value)
        result = subprocess.run([sys.executable, "-c", script], cwd=Path(__file__).parent, env=env,
                                capture_output=True, text=True, timeout=20,
                                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        assert result.returncode != 0 and "ValueError" in result.stderr, value


@pytest.mark.parametrize("budget,seed,expected", [(0, "0", "budget_exhausted"), (.20, None, "budget_unavailable")])
def test_budget_blocks_all_paid_gateway_entries(monkeypatch, budget, seed, expected):
    import io
    import agent_runner
    import agent_server
    monkeypatch.setenv("OPENAI_API_KEY", "test")
    monkeypatch.setattr(agent_runner, "BUDGET_USD", budget)
    if seed is None:
        monkeypatch.delenv("AI_BUDGET_USED_USD", raising=False)
    def forbidden(*args, **kwargs):
        raise AssertionError("Zero-budget request reached a model function")
    for name in ("selftest", "strategy_directive", "run_agent_traced"):
        monkeypatch.setattr(agent_server, name, forbidden)
    requests = (("/selftest", {}), ("/strategy", {"situation": {}, "postures": _POSTURES}),
                ("/query", {"query": "hello", "session_id": "Player1"}))
    for path, body in requests:
        raw = json.dumps(body).encode()
        handler = AgentGatewayHandler.__new__(AgentGatewayHandler)
        handler.path, handler.headers, handler.rfile = path, {"Content-Length": str(len(raw))}, io.BytesIO(raw)
        replies = []
        handler._send_json = lambda code, payload: replies.append((code, payload))
        handler.do_POST()
        assert replies[0][0] == 503 and replies[0][1]["error_code"] == expected, (path, replies)
    assert agent_runner.spend().get("calls", 0) == 0


def test_principles_can_be_turned_off_per_model(monkeypatch):
    import agent_runner
    assert agent_runner.principles_for("gpt-6-luna") == [agent_runner.PRINCIPLES_PROMPT]
    monkeypatch.setenv("AI_PRINCIPLES_OFF", "gpt-5.4-mini, other")
    assert agent_runner.principles_for("gpt-5.4-mini") == [] and agent_runner.principles_for("gpt-6-luna")
    monkeypatch.setenv("AI_PRINCIPLES_OFF", "all")
    assert agent_runner.principles_for("gpt-6-luna") == []


def test_list_price_reporting_is_separate_from_budget_authority():
    """Legacy report estimates retain their format; unknown models cannot use this fallback to spend."""
    import agent_runner
    tokens = {"input": 10_000, "cached": 8_000, "output": 500}
    assert abs(agent_runner.cost_usd(tokens, "gpt-6-luna") - (2_000 * 0.10 + 8_000 * 0.01 + 500 * 0.50) / 1e6) < 1e-12
    assert agent_runner.cost_usd(tokens, "unknown-model") == agent_runner.cost_usd(tokens, "gpt-5.4-mini")

def test_model_gets_fresh_outcomes_only_for_current_conversation(monkeypatch):
    instructions = []
    outcome = {"id": "entry-1", "planId": "plan-1", "actionIndex": 0,
               "actionType": "TRAIN_UNIT", "state": "Queued"}
    monkeypatch.setattr(_FakeBridge, "snapshot_facts", {
        "plan_decisions": [{"planId": "plan-1", "conversation": "first", "status": "accepted",
                            "actions": ["Worker"], "report": "Q"}],
        "action_outcomes": [outcome],
    })

    def body(url, _service):
        def ask(conversation):
            instructions.clear()
            reply = _post(url, "what happened to my order?", "Player1", conversation_id=conversation)
            assert reply["kind"] == "answer", reply
            assert instructions
            return instructions[-1]

        first = ask("first")
        assert '"state": "Queued"' in first and '"status": "accepted"' in first
        outcome["state"] = "Completed"
        current = ask("first")
        assert '"state": "Completed"' in current and '"state": "Queued"' not in current
        fresh = ask("second")
        assert '"plan_decisions": []' in fresh and '"action_outcomes": []' in fresh
        assert "plan-1" not in fresh

    _with_bridge_and_gateway(
        lambda: _scripted_service(lambda _: {"kind": "answer", "message": "ok"}, instructions.append),
        body,
    )


def test_direct_question_routing_keeps_every_tool_question_on_the_tool_path():
    """AI-SPEED-01: a benchmark prompt goes tool-free only when it is an answer needing no unit, enemy or tile tool."""
    import agent_runner
    root = os.path.join(os.path.dirname(__file__), "..", "..", "evaluation")
    prompts = [json.loads(line) for name in ("prompts.jsonl", "prompts_extra.jsonl")
               for line in open(os.path.join(root, name), encoding="utf-8") if line.strip()]
    covered = {"search_game_knowledge", "get_player_resources", "get_technology_status", "get_weather_forecast"}
    direct = [p for p in prompts if agent_runner.direct_question(p["prompt"])]
    for p in direct:
        assert set(p.get("expected_tools", [])) <= covered and "answer" in p["expected_kind"], p["id"]
        assert not p.get("expected_actions"), p["id"]
    ids = {p["id"] for p in direct}
    assert {"TR-K1", "TR-K2", "TR-L1", "EN-K1", "EN-K2", "EN-L1"} <= ids, ids
    for text in ("Kışladan 3 mızrakçı üret.", "Okçu eğit", "Altın madenine işçi gönder", "Tamam yap", "Yes do it",
                 "Ordumda kaç birim var?", "Where is the enemy base?", "Build a Barracks", "Bana bir şiir yaz",
                 # Verifier (2ee6d063): orders without a listed verb, and requests shaped like questions.
                 "Okçu bas", "5 okçu basar mısın?", "Okcu al", "Okçu çıkar", "Okçu ekle", "Okçu istiyorum",
                 "Okcu lazim", "Okçuları öne al", "Okçuları geliştir", "Okçu", "Archers", "Bana ev yapar mısın?",
                 "Feodal çağa geç", "Age up", "Kışlayı yükselt", "Upgrade archers", "Archer production please",
                 "produce archers", "spawn archers", "Recruit 3 spearmen", "hire archers", "get me archers",
                 "give me archers", "buy archers", "I want more archers", "I need 10 archers", "Idle villagers?",
                 "Rakibin altını ne kadar", "What is the opponent's gold?"):
        assert not agent_runner.direct_question(text), text


def test_direct_answer_takes_one_request_and_falls_back_when_facts_are_missing():
    """AI-SPEED-01: a routed question is one model request with no tools offered; `need_tools` reruns the tool path."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart, ToolReturnPart
    seen, caps = [], []

    def fn(messages, info):
        seen.append(([t.name for t in info.function_tools], info.instructions or ""))
        caps.append(info.model_settings["max_tokens"])
        if not info.function_tools:  # direct pass
            lacking = "ne kadar" in str(messages[-1].parts[-1].content)
            return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
                "kind": "answer", "message": "" if lacking else "Süvari.", "need_tools": lacking})])
        if not any(isinstance(p, ToolReturnPart) for p in messages[-1].parts):
            return ModelResponse(parts=[ToolCallPart("get_player_resources", {})])
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {"kind": "answer", "message": "3 altın."})])

    def body(url, svc):
        first = svc.ask("Okçulara karşı en iyi birim hangisi?", "Player1")
        assert first["route"] == "direct" and first["step_count"] == 1 and first["response"] == "Süvari.", first
        assert first["tools_called"] == ["search_game_knowledge"], first
        assert seen[0][0] == [] and "unit_archer" in seen[0][1] and "answered without tools" in seen[0][1], seen[0]
        second = svc.ask("Elimde ne kadar altın var?", "Player1")
        assert second["route"] == "direct_fallback" and second["step_count"] == 3, second
        assert second["response"] == "3 altın." and second["tools_called"] == ["get_player_resources"], second
        assert "answered without tools" not in seen[-1][1], "the tool path keeps its unchanged instructions"
        # T1.3: the static prefix comes first on both paths; only the tool loop is told to call tools.
        assert all(s[1].lstrip().startswith(agent_runner.SYSTEM_PROMPT.strip()) for s in (seen[0], seen[-1]))
        assert agent_runner.TOOL_PROMPT not in seen[0][1] and agent_runner.TOOL_PROMPT in seen[-1][1]
        # T2.4: the phase principles sit in the static prefix of both paths, before any per-request section.
        assert all(0 < s[1].find(agent_runner.PRINCIPLES_PROMPT) < s[1].find("## Live situation") for s in (seen[0], seen[-1]))
        assert caps == [agent_runner.MAX_TOKENS["answer"]] * 2 + [agent_runner.MAX_TOKENS["plan"]] * 2, caps
        third = svc.ask("Üssümün yanına bir ev inşa et.", "Player1")
        assert third["route"] == "tools" and third["step_count"] == 2, third
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, direct=True)


def test_direct_order_routing_only_plain_train_and_research_orders():
    """AI-SPEED-02: only a plain train/research order is planned without tools; every other plan prompt keeps them."""
    import agent_runner
    root = os.path.join(os.path.dirname(__file__), "..", "..", "evaluation")
    prompts = [json.loads(line) for name in ("prompts.jsonl", "prompts_extra.jsonl")
               for line in open(os.path.join(root, name), encoding="utf-8") if line.strip()]
    routed = [p for p in prompts if agent_runner.direct_order(p["prompt"])]
    for p in routed:
        assert not p.get("expected_tools") and "plan" in p["expected_kind"], p["id"]
        assert not agent_runner.direct_question(p["prompt"]), p["id"]
    assert {"TR-P1", "TR-P4", "EN-P1"} <= {p["id"] for p in routed}, [p["id"] for p in routed]
    for text in ("5 okçu bas", "Train 3 workers", "Research Wheelbarrow", "Demir Mızrakları araştır", "okcu uret"):
        assert agent_runner.direct_order(text), text
    for text in ("Kışladan 2 okçu üretmeli miyim?", "Should I train archers?", "Okçu üret ve saldır", "Biraz birlik üret.",
                 "Train 2 workers and send them to wood", "Build a Barracks", "Üssümün yanına bir ev inşa et.",
                 "Tamam yap", "Okçu", "Queue something", "Move my Spearmen to the nearest visible enemy.",
                 "Cast ADD on my strongest unit.", "Odun toplamak için 2 işçi üret",
                 # Verifier (4b0d5d0d): a number the code cannot read, negations, conditions, scope words.
                 "üç mızrakçı üret", "train three spearmen", "mızrakçı üret x3", "3x mızrakçı üret",
                 "mızrakçı üretme", "okçu üretme", "don't train archers", "okçu üretmeyi durdur", "stop training workers",
                 "altın yeterse okçu üret", "if we have gold train an archer", "mümkün olduğunca çok okçu üret",
                 "train as many archers as possible", "her kışlada okçu üret", "train archers in all barracks",
                 "okçu ve mızrakçı üret savunma için", "odun için 2 işçi üret", "train workers for gold"):
        assert not agent_runner.direct_order(text), text


def test_direct_order_plans_in_one_request_and_other_actions_fall_back():
    """AI-SPEED-02: a train order is one validated request; a plan with any other action reruns the tool path."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart, ToolReturnPart
    train = _plan(3)
    move = {"summary": "s", "confidence": 0.5, "actions": [
        {"action_type": "MOVE_GROUP", "unit_ids": ["u1"], "target_zone": "CentralCenter", "reason": "r"}]}
    seen = []

    def fn(messages, info):
        seen.append(([t.name for t in info.function_tools], info.instructions or ""))
        if not info.function_tools:
            plan = move if "okçu" in str(messages[-1].parts[-1].content) else train
            return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name,
                                                     {"kind": "plan", "message": "Plan.", "plan": plan})])
        if not any(isinstance(p, ToolReturnPart) for p in messages[-1].parts):
            return ModelResponse(parts=[ToolCallPart("get_player_resources", {})])
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {"kind": "answer", "message": "araçlı"})])

    def body(url, svc):
        _FakeBridge.verdict = lambda plan: {"all_valid": True, "actions": []}
        ready, agent_runner.order_ready = agent_runner.order_ready, lambda q, b: True  # fake bridge: no buildings
        facts, agent_runner.order_cost_facts = agent_runner.order_cost_facts, lambda q, b: ""
        first = svc.ask("Kışladan 3 mızrakçı üret.", "Player1")
        assert first["route"] == "direct" and first["step_count"] == 1 and first["kind"] == "plan", first
        assert first["action_plan"]["actions"][0]["unit_type"] == "Spearman" and first["tools_called"] == [], first
        assert "validate_plan" in " ".join(_FakeBridge.seen), "the host validator still checks a tool-free plan"
        assert seen[0][0] == [] and "planned without tools" in seen[0][1], seen[0]
        second = svc.ask("3 okçu üret", "Player1")
        assert second["route"] == "direct_fallback" and second["response"] == "araçlı", second
        agent_runner.order_ready = ready
        agent_runner.order_cost_facts = facts
        third = svc.ask("Kışladan 3 mızrakçı üret.", "Player1")
        assert third["route"] == "tools", "an order the brief cannot back keeps the tool path"
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, direct=True)


def test_order_ready_only_when_the_brief_shows_the_order_can_be_queued():
    """AI-SPEED-02: an order the validator would reject keeps the tool path (measured slower without tools)."""
    import agent_runner
    brief = {"economy": {"food": 200, "wood": 100, "gold": 100, "current_population": 10, "max_population": 20,
                         "current_age": 1},
             "technology": {"current_age": 1, "researched": []},
             "buildings": {"Barracks": {"count": 1, "under_construction": 0, "queued": 0},
                           "Academy": {"count": 1, "under_construction": 0, "queued": 0}}}
    ready = lambda q, **eco: agent_runner.order_ready(q, dict(brief, economy=dict(brief["economy"], **eco)))
    assert not ready("Train a spearman"), "no host legal_actions: no count may be claimed, keep the tools"
    # T2.3: a unit order is judged by the host validator's own count, never by a Python copy of its rules.
    brief["legal_actions"] = {"train": [{"unit_type": "Spearman", "max_count": 3}], "build": [], "operations": []}
    assert ready("Kışladan 3 mızrakçı üret.") and ready("Train a spearman") and ready("Research Wheelbarrow")
    facts = agent_runner.order_cost_facts("Kışladan 3 mızrakçı üret.", brief)
    assert "3 x Spearman" in facts and "180 food, 60 gold" in facts and "200 food, 100 gold" in facts, facts
    assert "uses 3, 10 free" in facts and "75 food, 50 wood" in agent_runner.order_cost_facts(
        "Research Wheelbarrow", brief), facts
    assert not ready("6 mızrakçı üret"), "more than the host accepts"
    assert not ready("Train 2 archers"), "not in the host's legal list"
    assert not ready("İkinci çağa geçmek için araştırmayı başlat."), "400 food needed"
    assert ready("İkinci çağa geçmek için araştırmayı başlat.", food=400, gold=200)
    assert not ready("Train 2 spearmen and 3 archers", food=999, gold=999), "two units, two numbers"
    assert not agent_runner.order_ready("Train a spearman", {"error": "bridge"})
    studying = dict(brief, buildings=dict(brief["buildings"], Academy={"count": 1, "under_construction": 0,
                                                                        "queued": 1, "researching": "IronSpears"}))
    assert not agent_runner.order_ready("Research Wheelbarrow", studying), "a research is already running"
    busy = dict(brief, legal_actions={"train": [{"unit_type": "Spearman", "max_count": 1}]})
    assert not agent_runner.order_ready("2 mızrakçı üret", busy), "queue room"


def test_reply_never_shows_tile_coordinates():
    import agent_runner
    """Owner playtest 2026-11-10: the adviser said "(68,24)". Shown text is checked; plan data keeps its tiles."""
    plan = {"summary": "Send the worker to (15, 12)", "actions": [
        {"action_type": "MOVE_GROUP", "description": "Move to x=15, y=12", "target_tile": {"x": 15, "y": 12}}]}
    reply = agent_runner.AiReply(kind="plan", message="İşçiyi (15,12) konumundaki oduna gönderiyorum.", plan=plan)
    assert agent_runner.has_coordinates(reply)
    agent_runner.strip_coordinates(reply)
    assert not agent_runner.has_coordinates(reply)
    assert reply.message == "İşçiyi konumundaki oduna gönderiyorum."
    assert plan["actions"][0]["target_tile"] == {"x": 15, "y": 12}, "plan data keeps the tile"
    # Verifier (ae28b9c7): other ways to write a tile, and a reply that was only a tile.
    for bad in ("[68, 24]", "68,24 karosuna git", "x 68 y 24", "x: 68, y: 24", "tile 68/24", "karo 68 24", "(68/24)"):
        assert agent_runner.has_coordinates(agent_runner.AiReply(kind="answer", message=bad)), bad
    only = agent_runner.AiReply(kind="answer", message="(68, 24)")
    agent_runner.strip_coordinates(only)
    assert only.message == "—"
    for ok in ("Nüfus 12/20.", "Okçu 25 odun, 45 altın.", "2 karo menzil", "Max 20 karo", "x2 hasar",
               "Odun 50, yiyecek 0, altın 5.", "Okçu 1,5 kat hasar verir.", "Nüfus 5/10 (5 boş).", "2 işçi (boşta) var."):
        assert not agent_runner.has_coordinates(agent_runner.AiReply(kind="answer", message=ok)), ok


def test_facts_say_what_was_scouted():
    import agent_runner
    """Owner playtest 2026-11-10: the adviser said the enemy was not scouted although a Tower had been found."""
    brief = {"economy": {}, "army": {}, "enemy_buildings": [
        {"building_type": "Tower", "visibility": "last_seen", "seen_s_ago": 40},
        {"building_type": "TownCenter", "visibility": "visible"}]}
    assert agent_runner.situation_facts(brief)["enemy_buildings"] == ["Tower (last seen 40 s ago)", "TownCenter (visible now)"]
    assert agent_runner.situation_facts(dict(brief, enemy_buildings=[]))["enemy_buildings"] == []
    assert agent_runner.situation_facts(dict(brief, enemy_buildings={"error": "x"}))["enemy_buildings"] is None


def test_plan_prefers_idle_units():
    """Owner playtest 2026-11-10: the adviser redirected a working worker while idle ones stood by."""
    import agent_runner
    units = {"w1": ("Worker", "GATHERING_WOOD"), "w2": ("Worker", "IDLE"), "s1": ("Spearman", "MOVING")}
    move = lambda *ids: {"actions": [{"action_type": "MOVE_GROUP", "unit_ids": list(ids), "target_tile": {"x": 1, "y": 1}}]}
    assert "w1 is GATHERING_WOOD" in agent_runner.busy_unit_problem(move("w1"), units)
    assert agent_runner.busy_unit_problem(move("w2"), units) is None
    assert agent_runner.busy_unit_problem(move("w1", "w2"), units) is None, "every idle worker is already in the plan"
    assert agent_runner.busy_unit_problem(move("s1"), units) is None, "no idle unit of that type"
    assert agent_runner.busy_unit_problem(move("ghost"), units) is None, "unknown ids are the validator's job"


def test_prefetched_request_is_one_model_request():
    """AI-PANEL-D: a plan request is tried once without tools, with army, enemies and build sites already read; the
    plan is checked as usual, and `need_tools` falls back to the unchanged tool loop."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart, ToolReturnPart
    seen = []
    canned = {"get_army_status": {"units": [{"unit_id": "w-idle", "unit_type": "Worker", "activity": "IDLE"}]},
              "get_visible_enemies": [], "get_build_sites": {"sites": {"House": [{"x": 7, "y": 9}]}}}

    def fn(messages, info):
        seen.append(([t.name for t in info.function_tools], info.instructions or ""))
        if not info.function_tools:  # prefetched pass
            if "hava" in str(messages[-1].parts[-1].content).lower():
                return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
                    "kind": "answer", "message": "", "need_tools": True})])
            return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
                "kind": "plan", "message": "Ev kuruyorum.", "plan": {"summary": "Ev", "confidence": 0.8, "actions": [
                    {"action_type": "BUILD", "building_type": "House", "target_tile": {"x": 7, "y": 9},
                     "reason": "Nüfus"}]}})])
        if not any(isinstance(p, ToolReturnPart) for p in messages[-1].parts):
            return ModelResponse(parts=[ToolCallPart("get_player_resources", {})])
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {"kind": "answer", "message": "araçlı"})])

    def body(url, svc):
        real = svc._toolset.direct_call_tool

        reads = []

        async def call(name, args, **kw):
            reads.append(name)
            if name in canned:
                assert kw["metadata"]["session_id"] == "Player1", "a prefetched read carries the asking session"
            return canned[name] if name in canned else await real(name, args, **kw)
        svc._toolset.direct_call_tool = call
        first = svc.ask("Üssümün yanına bir ev inşa et.", "Player1")
        assert first["route"] == "prefetch" and first["step_count"] == 1 and first["kind"] == "plan", first
        assert first["tools_called"] == list(agent_runner.PREFETCH_TOOLS) + ["get_weather_forecast",
                                                                              "search_game_knowledge"], first
        assert "### search_game_knowledge" in seen[0][1], "the request's knowledge records ride along"
        assert "### get_weather_forecast" not in seen[0][1], "T1.3: the brief's weather is not repeated"
        assert seen[0][0] == [] and "w-idle" in seen[0][1] and "handled without tool calls" in seen[0][1], seen[0]
        assert first["action_plan"]["actions"][0]["target_tile"] == {"x": 7, "y": 9}, "a prefetched tile is a known tile"
        assert '"x": 7' in first["tool_outputs"], "prefetched data counts as tool data for the number check"
        del reads[:]
        canned["get_army_status"] = {"units": [{"unit_id": "w-later", "unit_type": "Worker", "activity": "IDLE"}]}
        second = svc.ask("Hava nasıl olacak, ona göre asker gönder.", "Player1")
        assert reads.count("get_army_status") == 2 and reads.count("get_situation_brief") == 2, \
            "the fallback reads the game again: " + str(reads)
        assert "w-later" in seen[-1][1] and "w-idle" not in seen[-1][1], "the tool loop sees the state after the first try"
        assert second["route"] == "prefetch_fallback" and second["response"] == "araçlı", second
        assert second["tools_called"] == list(agent_runner.PREFETCH_TOOLS) + ["get_weather_forecast",
                                                                               "get_player_resources"], second
        assert "handled without tool calls" not in seen[-1][1] and "Already read for this request" in seen[-1][1]
        assert seen[-1][0] and not set(seen[-1][0]) & set(agent_runner.PREFETCH_TOOLS), "and is not offered it again"

        async def broken(name, args, **kw):
            if name == "get_army_status":
                raise RuntimeError("bridge down")
            return await call(name, args, **kw)
        svc._toolset.direct_call_tool = broken
        third = svc.ask("Üssümün yanına bir ev inşa et.", "Player1")
        assert third["route"] == "tools", "a failed read keeps the tool loop"

    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, prefetch=True)


def test_follow_up_gets_its_context_in_the_first_request():
    """T1.2 K1: a follow-up's first, tool-less request already carries what the previous turn was about and how the
    last plan stands now, so a model that would otherwise ask for tools answers at once."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart
    seen = []
    canned = {"get_army_status": {"units": []}, "get_visible_enemies": [],
              "get_build_sites": {"sites": {"House": [{"x": 7, "y": 9}]}}}
    house = {"summary": "Ev", "confidence": 0.8, "actions": [
        {"action_type": "BUILD", "building_type": "House", "target_tile": {"x": 7, "y": 9}, "reason": "Nüfus"}]}

    def fn(messages, info):
        seen.append(info.instructions or "")
        if "Üssümün" in str(messages[-1].parts[-1].content):
            return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
                "kind": "plan", "message": "Ev kuruyorum.", "plan": house})])
        knows = "checked against the game just now: valid now" in seen[-1]  # else it would need a tool round
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
            "kind": "answer", "message": "Plan hâlâ geçerli." if knows else "", "need_tools": not knows})])

    def body(url, svc):
        real = svc._toolset.direct_call_tool

        async def call(name, args, **kw):
            return canned[name] if name in canned else await real(name, args, **kw)
        svc._toolset.direct_call_tool = call
        _FakeBridge.verdict = lambda plan: {"all_valid": True, "results": [
            {"action_type": a["action_type"], "valid": True} for a in plan["actions"]]}
        assert svc.ask("Üssümün yanına bir ev inşa et.", "Player1", "c1")["kind"] == "plan"
        assert "Earlier in this chat" not in seen[-1], "a first turn has no earlier turn"
        follow = svc.ask("I waited a while. Is that plan still valid?", "Player1", "c1")
        assert follow["route"] == "prefetch" and follow["step_count"] == 1, follow
        assert "Your previous reply was about: House." in seen[-1], seen[-1]
        assert '"name": "House"' in seen[-1].split("### search_game_knowledge")[1], "searched with the earlier topic"
        assert svc.ask("Is that plan still valid?", "Player1")["route"] == "prefetch_fallback", "no memory, no context"
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, prefetch=True)


def test_turn_measurements_reach_qa_log(tmp_path, monkeypatch):
    """T0.1: a turn logs brief/prefetch ms, model requests, retry reasons, cached tokens and why it left the tool-less
    try; the discarded try's requests count too. T5.1 (AI_OTEL=1) adds the span durations."""
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, RetryPromptPart, ToolCallPart, ToolReturnPart
    canned = {"get_army_status": {"units": []}, "get_visible_enemies": [], "get_build_sites": {"sites": {}}}

    def fn(messages, info):
        if not info.function_tools:  # prefetched pass: the facts are not enough
            return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
                "kind": "answer", "message": "", "need_tools": True})])
        last = messages[-1].parts
        if not any(isinstance(p, (ToolReturnPart, RetryPromptPart)) for p in last):
            return ModelResponse(parts=[ToolCallPart("get_player_resources", {})])
        retried = any(isinstance(p, RetryPromptPart) for p in last)
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {
            "kind": "answer", "message": "Altın yeterli." if retried else "Altın (68, 24) yanında."})])

    def body(url, svc):
        real = svc._toolset.direct_call_tool

        async def call(name, args, **kw):
            return canned[name] if name in canned else await real(name, args, **kw)
        svc._toolset.direct_call_tool = call
        svc.ask("Elimde ne kadar altın var?", "Player1")
        row = json.loads((tmp_path / "qa.jsonl").read_text(encoding="utf-8"))
        assert row["route"] == "prefetch_fallback" and row["need_tools_reason"] == "model_asked", row
        assert row["step_count"] == 4 and row["tokens"]["cached"] == 0, row
        assert [r.split(":")[0] for r in row["retry_reasons"]] == ["COORDINATES_IN_TEXT"], row
        assert row["brief_ms"] >= 0 and row["prefetch_ms"] >= 0, row
        # T5.1: the spans time each request and tool call of both runs (the discarded try too)
        names = [s["name"] for s in row["spans"]]
        assert sum(n.startswith("chat ") for n in names) == 4 and names.count("invoke_agent agent") == 2, names
        assert "execute_tool get_player_resources" in names, names

    from pydantic_ai import Agent
    from otel_turns import TurnSpans
    monkeypatch.setattr(Agent, "_instrument_default", False)  # restored after the test
    monkeypatch.setattr(agent_runner, "TURN_SPANS", TurnSpans())
    monkeypatch.setenv("AI_QA_LOG", str(tmp_path / "qa.jsonl"))
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, prefetch=True)


def test_facts_say_how_many_units_fit_and_follow_up_names_the_house():
    """AI-SPEED-03: a rejected first plan costs a whole extra request, so the facts give the count that fits, and a
    follow-up ("okay, plan it") is judged by what the player named earlier in the conversation."""
    import agent_runner
    from types import SimpleNamespace
    from pydantic_ai.messages import ModelRequest, UserPromptPart
    brief = {"economy": {"food": 200, "gold": 30, "wood": 500, "current_population": 18, "max_population": 20, "current_age": 1},
             "army": {}, "buildings": {"Barracks": {"count": 1, "under_construction": 0, "queued": 4}}}
    assert agent_runner.situation_facts(brief)["max_now"] is None, "no host legal_actions: no count is claimed"
    # T2.3: the count is the host validator's (GameActionValidator.LegalActions), not recomputed here.
    brief["legal_actions"] = {"train": [{"unit_type": "Spearman", "max_count": 1}], "build": [], "operations": []}
    facts = agent_runner.situation_facts(brief)
    assert facts["max_now"]["Spearman"] == 1
    text = agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=brief)))
    assert "Spearman (up to 1 now, limited by resources)" in text, text  # 30 gold = one Spearman
    brief["legal_actions"]["train"] = []  # the Barracks queue is full: still trainable later, none now
    assert "Spearman (up to 0 now, limited by queue room" in agent_runner._facts_instructions(
        SimpleNamespace(deps=SimpleNamespace(brief=brief)))
    # Luna TR-P1: plenty of resources and population but a full queue is not a resource shortfall.
    rich = dict(brief, economy=dict(brief["economy"], food=480, gold=320, current_population=5),
                legal_actions={"train": [{"unit_type": "Spearman", "max_count": 2}]})
    assert "Spearman (up to 2 now, limited by queue room (resources and population allow more; nothing is missing))" \
        in agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=rich)))
    plan = {"actions": [{"action_type": "BUILD", "building_type": "House", "target_tile": {"x": 1, "y": 1}}]}
    roomy = dict(brief, economy=dict(brief["economy"], current_population=5))
    assert agent_runner.redundant_problem("Okay, go ahead and plan it.", plan, roomy)
    ctx = SimpleNamespace(prompt="Okay, go ahead and plan it.",
                          messages=[ModelRequest(parts=[UserPromptPart(content="Can I build a House?")])])
    assert agent_runner.redundant_problem(agent_runner._asked(ctx), plan, roomy) is None
    for need in ("Should I put up a House now?", "ok, bir de house lazım mı?"):  # luna MT-F2 #2, MT-M1 #3
        ctx = SimpleNamespace(prompt="ok, plan it", messages=[ModelRequest(parts=[UserPromptPart(content=need)])])
        assert agent_runner.redundant_problem(agent_runner._asked(ctx), plan, roomy), need


def test_failed_mcp_open_is_retried():
    """Verifier (a0e84b10): a failed warm-up must not fail every later question."""
    import asyncio
    import agent_runner
    calls = []

    class Toolset:
        async def __aenter__(self):
            calls.append(1)
            if len(calls) == 1:
                raise RuntimeError("process did not start")

    svc = agent_runner.AgentService.__new__(agent_runner.AgentService)
    svc._toolset, svc._opening = Toolset(), None

    async def run():
        try:
            await svc._open()
            raise AssertionError("the first open fails")
        except RuntimeError:
            pass
        await svc._open()
        await svc._open()
    asyncio.run(run())
    assert len(calls) == 2, "retried once after the failure, then kept"


def test_v2_set_checks():
    """Second prompt set (2026-11-11): idle-only orders, an order with no place, and the "cannot refresh" excuse."""
    import agent_runner
    units = {"w1": ("Worker", "GATHERING_FOOD"), "w2": ("Worker", "IDLE")}
    move = lambda *ids: {"actions": [{"action_type": "MOVE_GROUP", "unit_ids": list(ids), "target_tile": {"x": 1, "y": 1}}]}
    assert "IDLE units only" in agent_runner.idle_only_problem("Boştaki işçilerin hepsini altına gönder.", move("w1", "w2"), units)
    assert agent_runner.idle_only_problem("Send my idle workers to gold.", move("w2"), units) is None
    assert agent_runner.idle_only_problem("İşçileri altına gönder.", move("w1"), units) is None, "no idle word, no rule"
    reply = agent_runner.AiReply(kind="plan", message="x", plan=move("w1", "w2"))
    agent_runner.keep_idle_only("Boştaki işçileri gönder", reply, units)
    assert reply.kind == "plan" and reply.plan["actions"][0]["unit_ids"] == ["w2"], reply
    reply = agent_runner.AiReply(kind="plan", message="x", plan=move("w1"))
    agent_runner.keep_idle_only("Boştaki işçileri gönder", reply, units)
    assert reply.kind == "answer" and reply.plan is None and "Boşta birim yok" in reply.message, reply

    assert agent_runner.no_place_problem("Hepsini oraya topla, sonra saldır.", False, move("w2"))
    assert agent_runner.no_place_problem("Send them over there.", False, move("w2"))
    assert agent_runner.no_place_problem("Hepsini oraya topla.", True, move("w2")) is None, "an earlier turn may name it"
    assert agent_runner.no_place_problem("Build a Barracks, then queue three Spearmen there.", False,
                                         {"actions": [{"action_type": "TRAIN_UNIT"}]}) is None

    hit = agent_runner._REFRESH_EXCUSE.search
    assert hit("I can’t refresh the live state for this request.") and hit("Güncel durumu yenileyemem.")
    assert hit("I can’t confirm the site because build sites have not been refreshed.")
    assert hit("Son bilinen duruma göre nüfusun 15.") and hit("In the last known state you had 3 workers.")
    assert not hit("Düşman Şehir Merkezi en son 115 sn önce görüldü.")
    assert not hit("Your current state is 18/20 population.") and not hit("I can't target an enemy hidden by fog.")
    # AI-CONTEXT-FIX: real replies from a live match (2026-11-16) and a privacy refusal that must still pass
    assert hit("I can’t verify your current worker count from the latest available information.")
    assert hit("Şu an saldırı olup olmadığını mevcut bilgilerden doğrulayamıyorum.")
    assert hit("Okçuluk Alanı’nı ekleyemiyorum çünkü güncel uygun inşa yeri bilgisi yok.")
    assert hit("Güncel kaynak ve uygun inşa yeri bilgisi olmadan güvenilir bir plan sunamam.")
    assert hit("No current army or build-site data is available for this request.")
    assert not hit("Düşmanın altın miktarı ve görünmeyen birlikleri hakkında bilgi veremem; keşfedilmemiş bölgeler sisin arkasında korunur.")
    assert not hit("Bunu bilmiyorum; keşfedilmemiş alanlar sisin arkasında.")

    names = agent_runner._TURKISH_NAMES
    assert "Barracks = Kışla" in names and "TownCenter = Merkez" in names and "NumericAdept = Sayı Ustası" in names, names
    # The six non-unit terms come from the game's UI strings, so they match what the player sees.
    for term in ("Obelisk = Sayı Dikilitaşı", "Seal = Mühür", "Number Essence = Esans", "Food = Yiyecek", "Wood = Odun", "Gold = Altın"):
        assert term in names, (term, names)


def test_knowledge_names_match_the_game_ui():
    """T5.4: the Turkish name the game shows (Strings.json, resolved like UiText.Translate) is the one the AI is told to
    use and one of the record's knowledge aliases, so a player who types it is understood."""
    import agent_runner
    records = [r["data"] for r in agent_runner.knowledge_base.records() if r["type"] in ("unit", "building")]
    assert records and agent_runner._UI_TR
    for record in records:
        shown = agent_runner._UI_TR.get(record["name"])
        assert shown, f"{record['name']} has no UI name"
        assert shown.casefold() in {a.casefold() for a in record.get("aliases", [])}, (record["name"], shown)
        assert f"{record['name']} = {shown}" in agent_runner._TURKISH_NAMES
    assert agent_runner.knowledge_base.search("Merkez kaç can?")[0]["source_id"] == "building_town_center_v1"


def test_old_readings_leave_the_chat_memory():
    """A tool's game data is true only for its own request; the memory keeps the talk, not the readings."""
    import agent_runner
    from pydantic_ai.messages import ModelRequest, ToolReturnPart, UserPromptPart
    kept = agent_runner._forget_readings([
        ModelRequest(parts=[UserPromptPart(content="q")]),
        ModelRequest(parts=[ToolReturnPart(tool_name="get_player_resources", content={"food": 690}, tool_call_id="a"),
                            ToolReturnPart(tool_name="final_result", content="Final result processed.", tool_call_id="b"),
                            ToolReturnPart(tool_name="search_game_knowledge", content="rule", tool_call_id="c")])])
    assert kept[0].parts[0].content == "q"
    assert "690" not in str(kept[1].parts[0].content) and kept[1].parts[0].tool_call_id == "a"
    assert kept[1].parts[1].content == "Final result processed." and kept[1].parts[2].content == "rule"


def test_history_note_reaches_the_model_but_not_the_memory():
    """AI-CONTEXT-FIX: the fresh-data note sits right before the question only when there is history."""
    import agent_runner
    from pydantic_ai.messages import ModelRequest, SystemPromptPart, UserPromptPart
    assert agent_runner._with_history_note([]) == []
    history = [ModelRequest(parts=[UserPromptPart(content="q")])]
    sent = agent_runner._with_history_note(history)
    assert sent[-1].parts[0].content == agent_runner._HISTORY_NOTE and len(sent) == 2
    merged = ModelRequest(parts=[SystemPromptPart(content=agent_runner._HISTORY_NOTE), UserPromptPart(content="q2")])
    kept = agent_runner._forget_readings([*sent, merged])
    assert agent_runner._HISTORY_NOTE not in str(kept) and [p.content for m in kept for p in m.parts] == ["q", "q2"]


def test_win_request_with_one_action_goes_back_once():
    import agent_runner
    one = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 5}]}
    two = {"actions": one["actions"] + [{"action_type": "BUILD", "building_type": "ArcheryRange"}]}
    assert agent_runner.win_plan_problem("plan ver kazanalım", one)
    assert agent_runner.win_plan_problem("What should I do now?", one)
    assert agent_runner.win_plan_problem("plan ver kazanalım", two) is None
    assert agent_runner.win_plan_problem("5 mızrakçı üret", one) is None


def test_shortfall_amount_in_message_is_computed_by_the_game():
    import agent_runner
    brief = {"economy": {"food": 500, "wood": 200, "gold": 100, "current_population": 3, "max_population": 10}}
    plan = {"actions": [{"action_type": "BUILD", "building_type": "ArcheryRange"},
                        {"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 2}]}
    check = lambda m: agent_runner.shortfall_problem(m, plan, brief)
    assert check("Okçuluk Alanı bitince 5 Okçu için 100 Altın daha gerekir.") is None  # 200 - 100 now
    assert check("Bu plandan sonra 5 Okçu için 140 Altın daha gerekir.") is None  # 200 - (100 - 40)
    assert "200 gold" in check("Okçuluk Alanı bitince 5 Okçu için 120 Altın daha gerekir.")
    assert check("You need 60 more gold for 5 archers.") and check("You need 100 more gold for 5 archers.") is None
    assert check("Kışla için 50 Odun eksik.")  # 150 wood after this plan leaves 50: 100 short
    assert check("Biraz daha, 50 altın eksik.") is None  # nothing named: nothing to check against
    assert agent_runner.shortfall_problem("5 Okçu için 120 Altın daha gerekir.", None, {}) is None


def test_enemy_army_destroyed_masks_soldier_suggestions():
    """T2.5 observation scenario: the enemy army is gone, Archers were seen before; no Archer/counter is offered."""
    from types import SimpleNamespace
    import agent_runner
    brief = {"phase": "ENEMY_ARMY_DESTROYED",
             "economy": {"current_population": 12, "max_population": 30, "food": 900, "wood": 600, "gold": 400},
             "army": {"worker": 8, "spearman": 6, "activity": {}}, "in_production": {},
             "buildings": {"TownCenter": {"count": 1, "under_construction": 0},
                           "Barracks": {"count": 1, "under_construction": 0},
                           "ArcheryRange": {"count": 1, "under_construction": 0}},
             "technology": {"current_age": 1}, "visible_enemies": {"count": 0, "by_type": {}},
             "enemies_seen_earlier": {"Spearman": {"count": 5, "seen_s_ago": 30, "zones": []}},
             "enemy_buildings": [{"building_type": "TownCenter", "visibility": "last_seen", "seen_s_ago": 31}]}
    text = agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=brief)))
    assert "Phase ENEMY_ARMY_DESTROYED" in text and "raid" in text and "countered by" not in text, text
    trainable = next(line for line in text.splitlines() if line.startswith("- Trainable now"))
    assert "Archer" not in trainable.split("Not trainable")[0], trainable
    archers = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Archer", "count": 5}]}
    assert "ENEMY_ARMY_DESTROYED" in agent_runner.redundant_problem("ne yapmalıyım?", archers, brief)
    assert agent_runner.redundant_problem("5 okçu üret", archers, brief) is None  # the player asked for it
    assert agent_runner.redundant_problem("asker üret", archers, brief) is None
    workers = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Worker", "count": 2}]}
    assert agent_runner.redundant_problem("ne yapmalıyım?", workers, brief) is None
    brief["phase"] = "ARMY_ADVANTAGE"
    assert "countered by" in agent_runner._facts_instructions(SimpleNamespace(deps=SimpleNamespace(brief=brief)))
    assert agent_runner.redundant_problem("ne yapmalıyım?", archers, brief) is None


def test_reply_message_is_capped_at_a_sentence_end():
    import agent_runner
    long = "Bir cümle burada bitiyor. " * 40
    capped = agent_runner.AiReply(kind="answer", message=long).message
    assert len(capped) <= agent_runner.MESSAGE_MAX and capped.endswith("."), capped
    assert agent_runner.AiReply(kind="answer", message="Kısa.").message == "Kısa."
    assert agent_runner.cap_message("x" * 900).endswith("…")


def test_bare_move_order_is_always_a_clarify():
    """T3.4: "Ordu gitsin." with no place has one intent, so a plan for it goes back as NO_PLACE every run."""
    import agent_runner
    train = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "Spearman", "count": 5, "target_zone": "CentralCenter"}]}
    for q in ("Ordu gitsin.", "ordu gitsin", "Go!", "send them", "Askerler ilerlesin."):
        assert agent_runner.no_place_problem(q, False, train), q
    for q in ("Ordu düşman merkezine gitsin.", "Send the army to the Obelisk", "5 mızrakçı üret"):
        assert agent_runner.no_place_problem(q, False, train) is None, q
    assert agent_runner.no_place_problem("Ordu gitsin.", True, train) is None  # an earlier turn named the place


def test_tool_free_path_streams_stages_within_a_second():
    """T1.4: the tool-free path names its stages (reading → preparing → checking) while a slow model works; the first
    line reaches the player within 1 s. The visible text (message, then the plan's summary) is generated first."""
    import time
    import agent_runner
    from pydantic_ai.models.function import FunctionModel
    from pydantic_ai.messages import ModelResponse, ToolCallPart

    def fn(messages, info):
        time.sleep(1.5)  # a slow provider: the player must not wait on silence
        return ModelResponse(parts=[ToolCallPart(info.output_tools[0].name, {"kind": "answer", "message": "Süvari."})])

    def body(url, svc):
        start, lines = time.perf_counter(), []
        reply = svc.ask("Okçulara karşı en iyi birim hangisi?", "Player1",
                        on_partial=lambda text: lines.append((time.perf_counter() - start, text)))
        assert reply["route"] == "direct" and reply["response"] == "Süvari.", reply
        assert [t for _, t in lines] == list(agent_runner._STAGES["Turkish"]), lines
        assert lines[0][0] < 1.0 and lines[2][0] - lines[1][0] >= 1.5, lines  # stage 2 waits on the model
    _with_bridge_and_gateway(lambda: agent_runner.AgentService(model=FunctionModel(fn)), body, direct=True)
    props = list(agent_runner.AiReply.model_json_schema()["properties"])
    assert props[:2] == ["kind", "message"] and list(agent_runner._MODEL_PLAN_SCHEMA["properties"])[0] == "summary"


def test_static_prefix_gets_a_cache_breakpoint_only_where_supported():
    """T1.5: luna (GPT-5.6+) caches only up to breakpoints; mini's request stays as it was."""
    import asyncio
    import agent_runner
    prefix = agent_runner._static_prefix("m")

    class Base:
        def __init__(self, supports):
            self.model_name, self.profile = "m", {"openai_supports_prompt_cache_breakpoints": supports}

        async def _map_messages(self, *a, **kw):
            return prefix + "\n\nbrief", [{"role": "user", "content": "q"}]

    model = agent_runner._CachedPrefixModel(Base)
    instructions, items = asyncio.run(model(True)._map_messages([], {}, None))
    assert not isinstance(instructions, str)
    assert items[0]["content"][0] == {"type": "input_text", "text": prefix, "prompt_cache_breakpoint": {"mode": "explicit"}}
    assert items[1:] == [{"role": "developer", "content": "brief"}, {"role": "user", "content": "q"}]
    assert asyncio.run(model(False)._map_messages([], {}, None)) == (prefix + "\n\nbrief", [{"role": "user", "content": "q"}])


def _eval_turns():
    root = os.path.join(os.path.dirname(__file__), "..", "..", "evaluation")
    turns = []
    for name in sorted(os.listdir(root)):
        if name.startswith("prompts") and name.endswith(".jsonl"):
            for line in open(os.path.join(root, name), encoding="utf-8"):
                if line.strip():
                    p = json.loads(line)
                    turns += p["turns"] if "turns" in p else [p]
    return turns


def test_fast_route_gate_sends_only_answer_turns_to_the_llm_free_path():
    """LLM-LAYA-TOGGLE A3: no benchmark turn that needs a plan/clarify, and no logged question any model planned or
    clarified, takes the knowledge-only reply."""
    import glob
    import agent_runner
    turns = _eval_turns()
    routed = [t for t in turns if agent_runner.fast_answer(t["prompt"])]
    assert len(turns) == 143 and routed, len(turns)
    assert [t["prompt"] for t in routed if "answer" not in t["expected_kind"]] == []
    assert [t["prompt"] for t in routed if t["expected_kind"] != ["answer"]] == []
    root = os.path.join(os.path.dirname(__file__), "..", "..", "evaluation")
    kinds = {}
    for path in glob.glob(os.path.join(root, "**", "*.jsonl"), recursive=True):
        for line in open(path, encoding="utf-8"):
            try:
                row = json.loads(line)
            except ValueError:
                continue
            if isinstance(row, dict) and row.get("query") and row.get("kind") in ("answer", "plan", "clarify", "refuse"):
                kinds.setdefault(row["query"], set()).add(row["kind"])
    logged = [q for q in kinds if agent_runner.fast_answer(q)]
    assert [q for q in logged if kinds[q] & {"plan", "clarify"}] == []
    kind_of = lambda q: ("counter" if agent_runner.counter_question(q)[1] else
                         next(r["type"] for r in agent_runner.knowledge_base.entity_matches(q) if r["data"] is not None))
    from collections import Counter
    print(f"fast route: {len(routed)}/{len(turns)} turns {dict(Counter(kind_of(t['prompt']) for t in routed))}; "
          f"{len(logged)}/{len(kinds)} logged questions {dict(Counter(kind_of(q) for q in logged))}")


def test_fast_answer_reads_costs_from_the_knowledge_files():
    """LLM-LAYA-TOGGLE A4: each record type answers in Turkish and English from its own JSON file, no copied numbers."""
    import agent_runner
    knowledge = os.path.join(os.path.dirname(__file__), "..", "rag", "knowledge")
    load = lambda f: json.load(open(os.path.join(knowledge, f), encoding="utf-8"))
    archer = next(u for u in load("units.json") if u["name"] == "Archer")
    barracks = next(b for b in load("buildings.json") if b["name"] == "Barracks")
    wheel = next(t for t in load("technologies.json") if t.get("name") == "Wheelbarrow")
    cases = [(archer, "How much does an Archer cost?", "Okçu maliyeti nedir?", "units.json"),
             (barracks, "What does a Barracks cost?", "Kışla maliyeti nedir?", "buildings.json"),
             (wheel, "What does Wheelbarrow cost?", "El arabası maliyeti nedir?", "technologies.json")]
    for record, en, tr, source in cases:
        for question in (en, tr):
            reply = agent_runner.fast_answer(question)
            assert reply and source in reply, (question, reply)
            for resource, amount in record["cost"].items():
                if amount:
                    assert str(amount) in reply, (question, resource, reply)
        assert "costs" in agent_runner.fast_answer(en) and "maliyeti" in agent_runner.fast_answer(tr)
    assert f"population {archer['populationCost']}" in agent_runner.fast_answer("How much does an Archer cost?")
    assert "Spearman" in agent_runner.fast_answer("What beats cavalry?")
    for text in ("Okçunun maliyeti ne, alabilir miyim?", "Can I afford an Archer now?", "Okçu bas",
                 "How much does an archery range cost and what does it unlock?", "Ordumda kaç birim var?",
                 "Should I train archers?", "Town Center maliyeti nedir?"):
        assert agent_runner.fast_answer(text) is None, text


def test_fast_query_needs_no_model_key_or_budget():
    """LLM-LAYA-TOGGLE A1/A2: `fast` answers a counter/cost question with zero model calls, no key and no budget;
    without the flag the same question takes today's path."""
    import agent_server, tempfile
    calls = []
    saved_run, saved_key = agent_server.run_agent_traced, os.environ.pop("OPENAI_API_KEY", None)
    saved_qa, qa = os.environ.get("AI_QA_LOG"), os.path.join(tempfile.mkdtemp(), "qa.jsonl")
    agent_server.run_agent_traced = lambda *a, **k: calls.append(a) or {}
    os.environ["AI_QA_LOG"] = qa
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 7), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{TEST_PORT + 7}/query"
    try:
        out = _post(url, "What beats cavalry?", "player1", fast=True)
        assert out["route"] == "fast" and out["usd"] == 0 and out["model"] == "rules" and out["kind"] == "answer", out
        assert out["action_plan"] is None and "Spearman" in out["response"] and calls == [], out
        assert json.loads(open(qa, encoding="utf-8").readline())["route"] == "fast"
        assert _post_error(url, {"query": "Build a Barracks", "session_id": "player1", "fast": True}) == (503, "no_api_key")
        assert _post_error(url, {"query": "What beats cavalry?", "session_id": "player1"}) == (503, "no_api_key")
        assert _post_error(url, {"query": "What beats cavalry?", "session_id": "Player9", "fast": True})[0] == 400
        assert calls == []
    finally:
        agent_server.run_agent_traced = saved_run
        if saved_key is not None:
            os.environ["OPENAI_API_KEY"] = saved_key
        if saved_qa is None: os.environ.pop("AI_QA_LOG", None)
        else: os.environ["AI_QA_LOG"] = saved_qa
        server.shutdown()
        server.server_close()


def test_posture_hint_english_only_and_reports_laya_state():
    """LLM-LAYA-TOGGLE A11: Turkish never reaches the sidecar; absent/unfitted sidecar gives a reason; no model, no
    budget and no teach. /health carries providers, timeout and Laya state (A6 via /health)."""
    import agent_server, laya_client
    seen, reply = [], {"posture": "Rush", "route": "review", "fitted": True}

    class FakeLaya(http.server.BaseHTTPRequestHandler):
        def _send(self, body):
            data = json.dumps(body).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def do_GET(self):
            seen.append((self.path, None))
            self._send({"ok": True, "fitted": reply.get("fitted", True), "labels": 73})

        def do_POST(self):
            seen.append((self.path, json.loads(self.rfile.read(int(self.headers["Content-Length"])))))
            self._send(reply)

        def log_message(self, *_):
            pass

    laya = http.server.ThreadingHTTPServer(("127.0.0.1", TEST_PORT + 9), FakeLaya)
    gateway = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 8), AgentGatewayHandler)
    for s in (laya, gateway):
        threading.Thread(target=s.serve_forever, daemon=True).start()
    base = f"http://127.0.0.1:{TEST_PORT + 8}"
    saved = {k: os.environ.get(k) for k in ("AI_LAYA_URL", "OPENAI_API_KEY")}
    saved_fn, saved_teach = agent_server.strategy_directive, laya_client.teach
    model_calls = []
    agent_server.strategy_directive = lambda *a: model_calls.append(a)
    laya_client.teach = lambda *a: model_calls.append(("teach", a))

    def hint(query, **extra):
        body = {"session_id": "player1", "situation": {"army": 3}, "postures": _POSTURES, "query": query, **extra}
        req = urllib.request.Request(base + "/posture_hint", data=json.dumps(body).encode("utf-8"),
                                     headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=5) as resp:
            return json.loads(resp.read().decode("utf-8"))

    try:
        os.environ.pop("OPENAI_API_KEY", None)
        os.environ.pop("AI_LAYA_URL", None)
        assert hint("Should I attack now?")["reason"] == "unavailable" and seen == []
        with urllib.request.urlopen(base + "/health", timeout=3) as resp:
            health = json.loads(resp.read().decode("utf-8"))
        assert health["laya"] == {"enabled": False, "fitted": False, "labels": 0}, health
        assert {p["name"] for p in health["providers"]} == {"openai", "mistral", "gemini", "evren"}, health
        assert health["provider"] in {"openai", "mistral", "gemini", "evren"} and health["request_timeout_s"] in (60, 300)
        os.environ["AI_LAYA_URL"] = f"http://127.0.0.1:{TEST_PORT + 9}"
        assert hint("Saldırmalı mıyım?") == {"laya": None, "reason": "turkish", "ok": True} and seen == []
        out = hint("Should I attack now?")
        assert out["laya"] == "Rush" and out["route"] == "review" and out["reason"] is None, out
        assert seen[-1] == ("/posture", {"situation": {"army": 3}, "postures": ["Boom", "Rush"]})
        reply.update(posture=None, fitted=False)
        assert hint("Should I attack now?") == {"laya": None, "reason": "not_fitted", "labels": 73, "ok": True}
        reply.update(posture="Tech", fitted=True)
        assert hint("Should I attack now?")["reason"] == "unavailable", "a posture not offered is never shown"
        with urllib.request.urlopen(base + "/health", timeout=3) as resp:
            assert json.loads(resp.read().decode("utf-8"))["laya"] == {"enabled": True, "fitted": True, "labels": 73}
        assert _post_error(base + "/posture_hint", {"session_id": "player1", "situation": "x", "postures": _POSTURES,
                                                     "query": "q"}) == (400, "bad_request")
        assert model_calls == [] and not [p for p, _ in seen if p == "/teach"]
    finally:
        agent_server.strategy_directive, laya_client.teach = saved_fn, saved_teach
        for k, v in saved.items():
            if v is None: os.environ.pop(k, None)
            else: os.environ[k] = v
        for s in (laya, gateway):
            s.shutdown()
            s.server_close()


def test_router_shadow_logs_only(monkeypatch, tmp_path):
    """LLM-ROUTER-SHADOW: off → no sidecar call and the old run_agent_traced call; on → the guess reaches only the
    qa.jsonl extra; no router (404) or error → silently skipped. The reply is the same in all three."""
    import agent_server, agent_runner, laya_client, urllib.error
    runs, posts = [], []
    monkeypatch.setenv("OPENAI_API_KEY", "test")
    monkeypatch.setenv("AI_LAYA_URL", "http://127.0.0.1:9")
    monkeypatch.setattr(agent_server, "run_agent_traced",
                        lambda *a, **k: runs.append(k) or {"kind": "answer", "response": "Spearman."})
    reply = {"kind": "plan", "route": "auto"}

    def fake_post(path, body, timeout_s):
        posts.append((path, body))
        if reply is None:
            raise urllib.error.HTTPError("http://127.0.0.1:9/kind", 404, "no router", {}, None)
        return reply
    monkeypatch.setattr(laya_client, "_post", fake_post)
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT + 10), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{TEST_PORT + 10}/query"
    try:
        monkeypatch.delenv("AI_ROUTER_SHADOW", raising=False)
        off = _post(url, "What beats cavalry?", "player1")
        assert posts == [] and runs == [{}], (posts, runs)
        monkeypatch.setenv("AI_ROUTER_SHADOW", "1")
        on = _post(url, "What beats cavalry?", "player1")
        assert posts == [("/kind", {"query": "What beats cavalry?"})], posts
        extra = runs[-1]["log_extra"]
        assert extra["router_kind"] == "plan" and extra["router_route"] == "auto" and extra["router_ms"] >= 0, extra
        reply = None
        missing = _post(url, "What beats cavalry?", "player1")
        assert runs[-1] == {} and len(posts) == 2, runs
        assert off["response"] == on["response"] == missing["response"] and off["kind"] == on["kind"] == "answer"
        assert "router_kind" not in on
    finally:
        server.shutdown()
        server.server_close()
    qa = tmp_path / "qa.jsonl"
    monkeypatch.setenv("AI_QA_LOG", str(qa))
    agent_runner.log_qa({"query": "q", "kind": "answer"}, "player1", extra)
    agent_runner.log_qa({"query": "q", "kind": "answer"}, "player1")
    rows = [json.loads(x) for x in qa.read_text("utf-8").splitlines()]
    assert rows[0]["router_kind"] == "plan" and "router_kind" not in rows[1]
