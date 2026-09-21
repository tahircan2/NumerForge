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

    finally:
        server.shutdown()
        server.server_close()
        print("Server shutdown cleanly. ✅")


if __name__ == "__main__":
    test_agent_server()
    print("ALL AGENT SERVER TESTS PASSED! 🎉")
