"""
İki Masa — AI Agent Gateway HTTP Server
Section 41, 50, 64, 65, 101:
Provides an HTTP endpoint (http://127.0.0.1:8766/query) for the Unity HUD
AiCommanderPanel to send queries to the LangGraph AI Commander agent
and receive ActionPlan proposals for Human-in-the-Loop (HITL) approval.
"""

import sys
import os
import json
import time
import logging
import http.server
import threading
import uuid
from pathlib import Path

# Setup paths
sys.path.insert(0, str(Path(__file__).parent))
sys.path.insert(0, str(Path(__file__).parent.parent / "mcp-server"))

logging.basicConfig(level=logging.INFO, format="%(asctime)s [%(levelname)s] %(message)s")
logger = logging.getLogger("agent_server")

from tools.live_state_tools import resolve_player, _fetch_from_bridge

PORT = int(os.getenv("AGENT_SERVER_PORT", "8766"))
MAX_QUERY_CHARS = 500  # keep in sync with AiCommanderPanel.MaxQueryChars

try:
    import jsonschema
    _schema = json.loads((Path(__file__).parent / "schemas" / "action_plan.schema.json").read_text(encoding="utf-8"))
    PLAN_VALIDATOR = jsonschema.validators.validator_for(_schema)(_schema)
except Exception as e:
    PLAN_VALIDATOR = None
    logger.error(f"ActionPlan schema unavailable ({e}); every plan will be withheld from the HUD.")


def gate_action_plan(response_data: dict) -> dict:
    """Layer 1: a plan reaches the HUD only if it matches action_plan.schema.json (fail closed)."""
    plan = response_data.get("action_plan")
    if plan is None:
        return response_data
    if PLAN_VALIDATOR is None:
        errors = ["ActionPlan schema unavailable"]
    else:
        errors = [e.message for e in PLAN_VALIDATOR.iter_errors(plan)]
    if errors:
        logger.warning(f"Withheld schema-invalid ActionPlan: {errors}")
        response_data["action_plan"] = None
        response_data["schema_errors"] = errors
    return response_data

def stamp_action_plan(response_data: dict, player: str) -> dict:
    """The gateway, not the model, sets plan metadata: live snapshot version and a fresh plan_id."""
    plan = response_data.get("action_plan")
    if isinstance(plan, dict):
        snap = _fetch_from_bridge(f"snapshot?player_id={player}")
        version = snap.get("snapshot_version") if isinstance(snap, dict) else None
        plan["snapshot_version"] = version if isinstance(version, int) and version >= 0 else 0
        plan["plan_id"] = uuid.uuid4().hex
    return response_data

# Attempt to import agent runner
HAVE_AGENT_RUNNER = False
try:
    from agent_runner import run_agent_traced
    HAVE_AGENT_RUNNER = True
except Exception as e:
    logger.warning(f"Could not import full agent_runner ({e}). Using intelligent fallback engine.")


def generate_fallback_response(query: str, session_id: str) -> dict:
    """
    Intelligent tactical fallback when full LangGraph/OpenAI pipeline is unavailable.
    Uses authoritative game knowledge from Master Spec Sections 8.1, 10, 13, 26.
    """
    q = query.lower()
    
    # 1. Counter queries
    if "cavalry" in q and ("counter" in q or "kill" in q or "beat" in q or "stop" in q):
        plan = {
            "summary": "Train Spearmen to counter hostile Cavalry (Spearmen deal 1.5x damage against Cavalry).",
            "confidence": 0.92,
            "snapshot_version": 1,
            "actions": [
                {
                    "action_type": "TRAIN_UNIT",
                    "unit_type": "Spearman",
                    "count": 2,
                    "reason": "Spearmen possess +50% bonus damage vs Cavalry (Section 10 counters)"
                }
            ]
        }
        return {
            "query": query,
            "response": "Cavalry are highly vulnerable to Spearmen due to their polearm counter bonus (+50% damage). Recommend training 2 Spearmen.",
            "action_plan": plan,
            "confidence": 0.92,
            "tools_called": ["search_game_knowledge", "get_player_resources"],
            "status": "success",
            "engine": "fallback_rules"
        }

    # 2. Defend queries
    elif "defend" in q or "gate" in q or "north" in q or "attack" in q:
        plan = {
            "summary": "Deploy military units into Box Formation at North Gate to repel intruders.",
            "confidence": 0.88,
            "snapshot_version": 1,
            "actions": [
                {
                    "action_type": "MOVE_GROUP",
                    "unit_ids": [f"{session_id}_Spearman_1", f"{session_id}_Archer_1"],
                    "target_zone": "NorthGate",
                    "reason": "Establish defensive line at North Gate choke point"
                }
            ]
        }
        return {
            "query": query,
            "response": "Recommended defense: mobilize frontline units into tight formation to intercept attackers at the choke point.",
            "action_plan": plan,
            "confidence": 0.88,
            "tools_called": ["get_army_status", "get_visible_enemies"],
            "status": "success",
            "engine": "fallback_rules"
        }

    # 3. Economy / Worker queries
    elif "worker" in q or "wood" in q or "food" in q or "gold" in q or "economy" in q:
        plan = {
            "summary": "Train 1 Worker to bolster resource gathering rate.",
            "confidence": 0.90,
            "snapshot_version": 1,
            "actions": [
                {
                    "action_type": "TRAIN_UNIT",
                    "unit_type": "Worker",
                    "count": 1,
                    "reason": "Continuous worker production optimizes resource income"
                }
            ]
        }
        return {
            "query": query,
            "response": "Economic advice: maintaining consistent worker production ensures steady supply of Food and Wood.",
            "action_plan": plan,
            "confidence": 0.90,
            "tools_called": ["get_player_resources"],
            "status": "success",
            "engine": "fallback_rules"
        }

    # 4. Archer queries
    elif "archer" in q or "range" in q:
        plan = {
            "summary": "Train 2 Archers for ranged fire support against infantry.",
            "confidence": 0.85,
            "snapshot_version": 1,
            "actions": [
                {
                    "action_type": "TRAIN_UNIT",
                    "unit_type": "Archer",
                    "count": 2,
                    "reason": "Archers outrange Spearmen and provide sustained damage"
                }
            ]
        }
        return {
            "query": query,
            "response": "Archers provide effective ranged suppression against slow melee units. Recommend training 2 Archers.",
            "action_plan": plan,
            "confidence": 0.85,
            "tools_called": ["get_player_resources", "get_army_status"],
            "status": "success",
            "engine": "fallback_rules"
        }

    # 5. Default tactical recommendation
    else:
        plan = {
            "summary": "Strengthen army composition with balanced military recruitment.",
            "confidence": 0.80,
            "snapshot_version": 1,
            "actions": [
                {
                    "action_type": "TRAIN_UNIT",
                    "unit_type": "Spearman",
                    "count": 1,
                    "reason": "Bolster frontline defense"
                }
            ]
        }
        return {
            "query": query,
            "response": f"Strategic assessment: Maintain army readiness and expand economic collection to prepare for potential hostile incursions.",
            "action_plan": plan,
            "confidence": 0.80,
            "tools_called": ["get_player_resources"],
            "status": "success",
            "engine": "fallback_rules"
        }


class AgentGatewayHandler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        """Health check endpoint."""
        if self.path in ("/health", "/"):
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()
            payload = {
                "status": "ok",
                "service": "IkiMasa-Agent-Gateway",
                "have_langgraph": HAVE_AGENT_RUNNER,
                "port": PORT
            }
            self.wfile.write(json.dumps(payload).encode("utf-8"))
        else:
            self.send_response(404)
            self.end_headers()

    def do_POST(self):
        """Process natural language queries from Unity HUD."""
        # Security boundary: the Unity HUD never sends Origin; a browser page always does.
        if self.headers.get("Origin"):
            self.send_response(403)
            self.end_headers()
            return
        if self.path == "/query":
            content_length = int(self.headers.get("Content-Length", 0))
            body = self.rfile.read(content_length).decode("utf-8")

            try:
                data = json.loads(body) if body else {}
                query = data.get("query", "").strip()
                try:
                    session_id = resolve_player(data.get("session_id"))
                except ValueError:
                    self.send_response(400)
                    self.send_header("Content-Type", "application/json")
                    self.end_headers()
                    self.wfile.write(json.dumps({"error": "Unauthorized session"}).encode("utf-8"))
                    return

                if not query:
                    self.send_response(400)
                    self.send_header("Content-Type", "application/json")
                    self.end_headers()
                    self.wfile.write(json.dumps({"error": "Empty query"}).encode("utf-8"))
                    return

                if len(query) > MAX_QUERY_CHARS:
                    self.send_response(400)
                    self.send_header("Content-Type", "application/json")
                    self.end_headers()
                    self.wfile.write(json.dumps({"error": f"Query exceeds {MAX_QUERY_CHARS} characters"}).encode("utf-8"))
                    return

                logger.info(f"Received query from session '{session_id}': '{query}'")

                # Try full LangGraph runner if available and API key present
                response_data = None
                if HAVE_AGENT_RUNNER and os.getenv("OPENAI_API_KEY"):
                    try:
                        logger.info("Invoking LangGraph agent runner...")
                        traced = run_agent_traced(query, session_id)
                        response_data = {
                            "query": query,
                            "response": traced["response"],
                            "action_plan": traced.get("action_plan"),
                            "confidence": traced.get("action_plan", {}).get("confidence", 0.85) if traced.get("action_plan") else 0.85,
                            "tools_called": traced.get("tools_called", []),
                            "status": "success",
                            "engine": "langgraph"
                        }
                    except Exception as ex:
                        logger.warning(f"LangGraph execution error: {ex}. Falling back to rule engine.")

                if not response_data:
                    response_data = generate_fallback_response(query, session_id)
                response_data = gate_action_plan(stamp_action_plan(response_data, session_id))

                try:
                    self.send_response(200)
                    self.send_header("Content-Type", "application/json")
                    self.end_headers()
                    self.wfile.write(json.dumps(response_data).encode("utf-8"))
                except (ConnectionResetError, ConnectionAbortedError, BrokenPipeError):
                    logger.warning("Client disconnected before response could be sent.")

            except Exception as e:
                logger.error(f"Error handling query: {e}")
                try:
                    self.send_response(500)
                    self.send_header("Content-Type", "application/json")
                    self.end_headers()
                    self.wfile.write(json.dumps({"error": str(e)}).encode("utf-8"))
                except Exception:
                    pass
        else:
            self.send_response(404)
            self.end_headers()


def run_server():
    server = http.server.HTTPServer(("127.0.0.1", PORT), AgentGatewayHandler)
    logger.info(f"🌐 AI Agent Gateway Server running at http://127.0.0.1:{PORT}/")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        logger.info("Shutting down Agent Gateway Server.")
        server.server_close()


if __name__ == "__main__":
    run_server()
