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

sys.path.insert(0, os.path.dirname(__file__))

from agent_server import AgentGatewayHandler, PORT
import http.server

TEST_PORT = 8798


def test_agent_server():
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT), AgentGatewayHandler)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()

    try:
        # 1. Health check
        health_url = f"http://127.0.0.1:{TEST_PORT}/health"
        req = urllib.request.Request(health_url)
        with urllib.request.urlopen(req, timeout=3) as resp:
            assert resp.status == 200
            data = json.loads(resp.read().decode("utf-8"))
            assert data["status"] == "ok"
            print("Health check passed! ✅")

        # 2. Query: "What counters Cavalry?"
        query_url = f"http://127.0.0.1:{TEST_PORT}/query"
        payload = json.dumps({"query": "What counters Cavalry?", "session_id": "player1"}).encode("utf-8")
        req = urllib.request.Request(query_url, data=payload, headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=15) as resp:
            assert resp.status == 200
            data = json.loads(resp.read().decode("utf-8"))
            assert "response" in data
            assert "spearman" in data["response"].lower() or "cavalry" in data["response"].lower()
            print("Query 'What counters Cavalry?' passed! ✅")

        # 3. Query: "How should I defend North Gate?"
        payload = json.dumps({"query": "How should I defend North Gate?", "session_id": "player1"}).encode("utf-8")
        req = urllib.request.Request(query_url, data=payload, headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=15) as resp:
            assert resp.status == 200
            data = json.loads(resp.read().decode("utf-8"))
            plan = data.get("action_plan")
            assert plan is not None
            assert len(plan["actions"]) > 0
            assert plan["actions"][0]["action_type"] in ("MOVE_GROUP", "TRAIN_UNIT")
            print("Query 'How should I defend North Gate?' passed! ✅")

        # 4. Session whitelist + browser guard
        for body, headers, code in [
            ({"query": "hi"}, {}, 400),
            ({"query": "hi", "session_id": "client"}, {}, 400),
            ({"query": "hi", "session_id": "Player1"}, {"Origin": "http://evil"}, 403),
            ({"query": "x" * 501, "session_id": "Player1"}, {}, 400),
        ]:
            req = urllib.request.Request(query_url, data=json.dumps(body).encode("utf-8"),
                                         headers={"Content-Type": "application/json", **headers})
            try:
                urllib.request.urlopen(req, timeout=5)
                assert False, f"expected {code}"
            except urllib.error.HTTPError as e:
                assert e.code == code, (body, e.code)
        from agent_server import generate_fallback_response
        offline = generate_fallback_response("How should I defend North Gate?", "Player2")
        assert offline["action_plan"] is None and offline["tools_called"] == [] and offline["response"].startswith("[fallback_rules]")
        print("Session whitelist / Origin guard passed! ✅")

    finally:
        server.shutdown()
        server.server_close()
        print("Server shutdown cleanly. ✅")


def test_schema_gate():
    import agent_server
    for q in ["What counters Cavalry?", "How should I defend North Gate?", "build a barracks", "economy", "archers?"]:
        data = agent_server.generate_fallback_response(q, "Player1")
        if data.get("action_plan") is not None:
            assert agent_server.gate_action_plan(dict(data))["action_plan"] is not None, q
    bad = {"response": "r", "action_plan": {"summary": "s", "confidence": 0.5, "snapshot_version": 0,
                                            "actions": [{"action_type": "NUKE", "reason": "r"}]}}
    out = agent_server.gate_action_plan(bad)
    assert out["action_plan"] is None and out["schema_errors"], out
    saved, agent_server.PLAN_VALIDATOR = agent_server.PLAN_VALIDATOR, None
    try:
        good = agent_server.generate_fallback_response("economy", "Player1")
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
        a = agent_server.stamp_action_plan(agent_server.generate_fallback_response("economy", "Player2"), "Player2")
        b = agent_server.stamp_action_plan(agent_server.generate_fallback_response("economy", "Player2"), "Player2")
        assert seen == ["snapshot?player_id=Player2"] * 2, seen
        assert a["action_plan"]["snapshot_version"] == 42
        assert a["action_plan"]["plan_id"] and a["action_plan"]["plan_id"] != b["action_plan"]["plan_id"]
        assert agent_server.gate_action_plan(a)["action_plan"] is not None
        agent_server._fetch_from_bridge = lambda e, timeout=0.5: None
        assert agent_server.stamp_action_plan(agent_server.generate_fallback_response("economy", "Player1"),
                                              "Player1")["action_plan"]["snapshot_version"] == 0
    finally:
        agent_server._fetch_from_bridge = saved
    print("Plan metadata stamping passed! ✅")


def _post(url, query, session_id):
    payload = json.dumps({"query": query, "session_id": session_id}).encode("utf-8")
    req = urllib.request.Request(url, data=payload, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=15) as resp:
        return json.loads(resp.read().decode("utf-8"))


def test_two_players_one_gateway_isolated():
    """Each HUD's session reaches the bridge as its own player_id through the MCP server (stdio)."""
    import agent_server
    import agent_runner
    from langchain_core.messages import AIMessage, ToolMessage

    class ScriptedLLM:
        def __init__(self, *a, **k): pass
        def bind_tools(self, tools): return self
        def invoke(self, messages):
            if any(isinstance(m, ToolMessage) for m in messages):
                return AIMessage(content="ok")
            return AIMessage(content="", tool_calls=[{"name": "get_player_resources", "args": {}, "id": "c1"}])

    seen = []
    class FakeBridge(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            seen.append(self.path.lstrip("/"))
            body = json.dumps({"wood": 1}).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()
            self.wfile.write(body)
        def log_message(self, *a): pass

    bridge = http.server.HTTPServer(("127.0.0.1", 0), FakeBridge)
    threading.Thread(target=bridge.serve_forever, daemon=True).start()
    saved = (agent_runner.ChatOpenAI, agent_server.HAVE_AGENT_RUNNER,
             os.environ.get("OPENAI_API_KEY"), os.environ.get("UNITY_BRIDGE_URL"))
    agent_runner.ChatOpenAI, agent_server.HAVE_AGENT_RUNNER = ScriptedLLM, True
    os.environ["OPENAI_API_KEY"] = "test"
    os.environ["UNITY_BRIDGE_URL"] = f"http://127.0.0.1:{bridge.server_port}"
    server = http.server.HTTPServer(("127.0.0.1", TEST_PORT), AgentGatewayHandler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    try:
        url = f"http://127.0.0.1:{TEST_PORT}/query"
        assert _post(url, "status?", "Player1")["engine"] == "langgraph"
        assert _post(url, "status?", "Player2")["engine"] == "langgraph"
        assert seen == ["resources?player_id=Player1", "resources?player_id=Player2"], seen
        print("Two players on one gateway isolated! ✅")
    finally:
        server.shutdown()
        server.server_close()
        bridge.shutdown()
        bridge.server_close()
        agent_runner.ChatOpenAI, agent_server.HAVE_AGENT_RUNNER = saved[0], saved[1]
        for name, value in (("OPENAI_API_KEY", saved[2]), ("UNITY_BRIDGE_URL", saved[3])):
            if value is None: os.environ.pop(name, None)
            else: os.environ[name] = value


if __name__ == "__main__":
    test_agent_server()
    test_two_players_one_gateway_isolated()
    test_schema_gate()
    test_stamp_plan_metadata()
    print("ALL AGENT SERVER TESTS PASSED! 🎉")
