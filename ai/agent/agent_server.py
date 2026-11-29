"""
NumerForge — AI Agent Gateway HTTP Server
Section 41, 50, 64, 65, 101:
Provides an HTTP endpoint (http://127.0.0.1:8766/query) for the Unity HUD
AiCommanderPanel to send queries to the AI Commander agent (Pydantic AI, agent_runner.py)
and receive ActionPlan proposals for Human-in-the-Loop (HITL) approval.
"""

import sys
import os
import json
import time
import logging
import http.server
import threading
import re
import uuid
from pathlib import Path

# Setup paths
sys.path.insert(0, str(Path(__file__).parent))
sys.path.insert(0, str(Path(__file__).parent.parent / "mcp-server"))

logging.basicConfig(level=logging.INFO, format="%(asctime)s [%(levelname)s] %(message)s")
logger = logging.getLogger("agent_server")

from tools.live_state_tools import resolve_player, _fetch_from_bridge, bridge_ticket
import laya_client

PORT = int(os.getenv("AGENT_SERVER_PORT", "8766"))
MAX_QUERY_CHARS = 500  # keep in sync with AiCommanderPanel.MaxQueryChars
CONVERSATION_ID = re.compile(r"^[A-Za-z0-9_-]{1,64}$")
TICKET = re.compile(r"^[A-Za-z0-9]{16,64}$")
# T5.2 (OWASP LLM10): questions per player per minute that reach the model; one in flight was already the rule.
PLAYER_QUESTIONS_PER_MIN = int(os.getenv("AI_PLAYER_RPM", "10"))
_asked_at: dict[str, list[float]] = {}
_asked_lock = threading.Lock()


def player_rate_limited(player: str, now: float | None = None) -> bool:
    """True when this player already sent PLAYER_QUESTIONS_PER_MIN questions in the last 60 s; else counts this one."""
    now = time.monotonic() if now is None else now
    with _asked_lock:
        recent = [t for t in _asked_at.get(player, []) if now - t < 60]
        limited = len(recent) >= PLAYER_QUESTIONS_PER_MIN
        _asked_at[player] = recent if limited else recent + [now]
        return limited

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

def stamp_action_plan(response_data: dict, player: str, planned_on: int | None = None) -> dict:
    """The gateway, not the model, sets plan metadata: the snapshot version the plan was made from (the brief's;
    a later snapshot only without one) and a fresh plan_id. The host revalidates against current state anyway."""
    plan = response_data.get("action_plan")
    if isinstance(plan, dict):
        version = planned_on
        if not isinstance(version, int):
            try:
                snap = _fetch_from_bridge(f"snapshot?player_id={player}")
            except Exception:
                snap = None
            version = snap.get("snapshot_version") if isinstance(snap, dict) else None
        plan["snapshot_version"] = version if isinstance(version, int) and version >= 0 else 0
        plan["plan_id"] = uuid.uuid4().hex
    return response_data

# Attempt to import agent runner
AGENT_IMPORT_ERROR = None
MODEL_NAME = None
try:
    from agent_runner import (MODEL_NAME, _error_code, budget_exhausted, rejection_reasons, run_agent_traced, selftest,
                              spend, strategy_directive, log_strategy, cancel_question, DEV_PROVIDER, DEV_PROVIDERS,
                              REQUEST_TIMEOUT_S, provider_status, fast_answer, question_language, log_qa)
except Exception as e:
    AGENT_IMPORT_ERROR = str(e)
    DEV_PROVIDER, DEV_PROVIDERS, REQUEST_TIMEOUT_S = "", {}, 60
    logger.error(f"Could not import agent_runner ({e}); /query answers 503 until it loads.")

POSTURE_NAME = re.compile(r"^[A-Za-z]{1,32}$")
MAX_SITUATION_CHARS = 4000


def parse_strategy_request(data: dict) -> tuple[dict, list[dict], list[dict], list[dict]]:
    """/strategy body → (situation, postures, investments, units); ValueError on anything the bot would not send."""
    situation, postures = data.get("situation"), data.get("postures")
    if not isinstance(situation, dict) or len(json.dumps(situation)) > MAX_SITUATION_CHARS:
        raise ValueError("situation must be an object of at most 4000 characters")
    if not isinstance(postures, list) or not 1 <= len(postures) <= 8:
        raise ValueError("postures must list 1-8 postures")
    clean = []
    for p in postures:
        name, label = p.get("name"), p.get("label", "")
        if not (isinstance(name, str) and POSTURE_NAME.match(name)) or not isinstance(label, str) or len(label) > 40:
            raise ValueError("posture needs a plain name and a short label")
        effects = {k: p[k] for k in ("attacks", "advanceAge", "research") if isinstance(p.get(k), bool)}
        if isinstance(p.get("workerDelta"), int) and not isinstance(p.get("workerDelta"), bool) and -20 <= p["workerDelta"] <= 20:
            effects["workerDelta"] = p["workerDelta"]
        clean.append({"name": name, "label": label, **effects})
    # AR-Q13: age-ups/technologies the host offers to save for, with cost, effect and still-missing prerequisites.
    investments = data.get("investments", [])
    if not isinstance(investments, list) or len(investments) > 12:
        raise ValueError("investments must list at most 12 options")
    invest = []
    for t in investments:
        key, kind, effect, missing = t.get("key"), t.get("kind"), t.get("effect", ""), t.get("missing", [])
        if not (isinstance(key, str) and POSTURE_NAME.match(key)) or kind not in ("age", "technology")                 or not isinstance(effect, str) or len(effect) > 300 or not isinstance(missing, list)                 or not all(isinstance(m, str) and POSTURE_NAME.match(m) for m in missing):
            raise ValueError("investment needs a plain key, kind age|technology, a short effect and plain missing names")
        cost = {r: t[r] for r in ("food", "wood", "gold")
                if isinstance(t.get(r), int) and not isinstance(t.get(r), bool) and 0 <= t[r] <= 10000}
        invest.append({"key": key, "kind": kind, **cost, "effect": effect, "missing": missing})
    # AR-Q16: military units the bot can train now, with what each counters (units.json), for the `focus` choice.
    units = data.get("units", [])
    if not isinstance(units, list) or len(units) > 12:
        raise ValueError("units must list at most 12 options")
    trainable = []
    for u in units:
        name, counters = u.get("unit"), u.get("counters", [])
        if not (isinstance(name, str) and POSTURE_NAME.match(name)) or not isinstance(counters, list) \
                or not all(isinstance(c, str) and POSTURE_NAME.match(c) for c in counters):
            raise ValueError("unit option needs a plain name and plain counter names")
        cost = {r: u[r] for r in ("food", "wood", "gold")
                if isinstance(u.get(r), int) and not isinstance(u.get(r), bool) and 0 <= u[r] <= 10000}
        trainable.append({"unit": name, "counters": counters, **cost})
    return situation, clean, invest, trainable


AGENT_ERRORS = {
    "invalid_key": "API anahtarı geçersiz (Ayarlar → Yapay Zekâ).",
    "model_not_found": "Model bulunamadı (Ayarlar → Yapay Zekâ).",
    "rate_limited": "Sağlayıcı limiti/kotası doldu; biraz sonra tekrar dene.",
    "provider_unreachable": "Sağlayıcıya ulaşılamadı veya zamanında cevap gelmedi (internet?).",
    "step_limit": "AI cevabı adım sınırını aştı; soruyu daraltıp tekrar dene.",
    "player_rate_limited": "Bir dakikada çok fazla soru soruldu; biraz bekleyip tekrar dene.",
    "budget_exhausted": "AI bütçesinde bu istek için yeterli tutar yok; rakip yerel botla oynamaya devam eder.",
    "budget_unavailable": "AI bütçe kaydı veya güvenli maliyet hesabı doğrulanamadı; yeni model isteği başlatılmadı.",
    "provider_expired": "Evren'in ücretsiz dönemi 1 Aralık 2026'da bitti; Ayarlar → Yapay Zekâ'dan başka sağlayıcı seç.",
    "unknown_provider": "Bilinmeyen yapay zekâ sağlayıcısı; Ayarlar → Yapay Zekâ'dan seç.",
}


def not_ready():
    """(error_code, Turkish message) when the agent cannot answer, else None. There is no stand-in engine."""
    if AGENT_IMPORT_ERROR is not None:
        return "agent_unavailable", f"AI ajanı yüklenemedi: {AGENT_IMPORT_ERROR}"
    if DEV_PROVIDER and DEV_PROVIDER not in DEV_PROVIDERS:
        return "unknown_provider", AGENT_ERRORS["unknown_provider"]
    if not next((s["available"] for s in provider_status() if s["name"] == (DEV_PROVIDER or "openai")), False):
        return "provider_expired", AGENT_ERRORS["provider_expired"]
    key_env = DEV_PROVIDERS[DEV_PROVIDER][0] if DEV_PROVIDER else "OPENAI_API_KEY"
    if not os.getenv(key_env):
        return "no_api_key", f"{key_env} tanımlı değil; AI Komutan kapalı."
    if spend().get("error_code"):
        return "budget_unavailable", AGENT_ERRORS["budget_unavailable"]
    if budget_exhausted():
        return "budget_exhausted", AGENT_ERRORS["budget_exhausted"]
    return None


class AgentGatewayHandler(http.server.BaseHTTPRequestHandler):
    def _send_json(self, code: int, payload: dict):
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(json.dumps(payload).encode("utf-8"))

    def do_GET(self):
        """Health check endpoint."""
        if self.path in ("/health", "/"):
            blocked = not_ready()
            self._send_json(200, {
                "status": "ok",
                "service": "NumerForge-Agent-Gateway",
                "ready": blocked is None,
                "reason": blocked[0] if blocked else None,
                "model": MODEL_NAME,
                "spend": spend() if AGENT_IMPORT_ERROR is None else None,
                "port": PORT,
                # LLM-LAYA-TOGGLE: Unity sizes its request timeout and greys out expired providers from these.
                "provider": DEV_PROVIDER or "openai",
                "request_timeout_s": REQUEST_TIMEOUT_S,
                "providers": provider_status() if AGENT_IMPORT_ERROR is None else [],
                "laya": laya_client.status(),
            })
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
        if self.path == "/selftest":
            # Ayarlar → Yapay Zekâ → Test (A5): one tiny model call proves key + model. Codes only, no provider text.
            blocked = not_ready()
            if blocked is not None:
                self._send_json(503, {"ok": False, "error": blocked[1], "error_code": blocked[0]})
                return
            result = selftest()
            logger.info(f"Selftest {'OK' if result['ok'] else result['error_code']} (model {result.get('model')})")
            self._send_json(200 if result["ok"] else 502, result)
            return
        if self.path == "/strategy":
            # LLM Komutan (A6-03): the host's solo bot asks for a posture from its own fog-fair situation.
            try:
                data = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))).decode("utf-8") or "{}")
                situation, postures, investments, units = parse_strategy_request(data)
            except (ValueError, TypeError, AttributeError) as e:
                self._send_json(400, {"ok": False, "error": str(e), "error_code": "bad_request"})
                return
            # T4.L1: a local Laya answer (route auto, offered posture) skips the LLM; free, so no key/budget gate.
            result = laya_client.ask_posture(situation, postures)
            blocked = None if result else not_ready()
            # T0.1: a bot turned away (budget spent, no key) falls back too, so the log keeps that decision as well.
            if result is None:
                result = ({"ok": False, "error": blocked[1], "error_code": blocked[0]} if blocked
                          else strategy_directive(situation, postures, investments, units))
                # T4.L1 labels: only a paid teacher's answer may train Laya, never the free dev provider's.
                result["provider"] = DEV_PROVIDER or "openai"
                laya_client.teach(situation, result)
            log_strategy(data.get("trace"), situation, postures, investments, result)
            logger.info(f"Strategy {result.get('posture') if result['ok'] else result['error_code']} "
                        f"({result.get('latency_ms', '-')} ms)")
            self._send_json(503 if blocked else 200 if result["ok"] else 502, result)
            return
        if self.path == "/posture_hint":
            # LLM-LAYA-TOGGLE A3: Laya's raw posture for the advisor hint. No model, budget or teach; English only.
            try:
                length = int(self.headers.get("Content-Length", 0))
                if not 0 < length <= 16384:
                    raise ValueError("bad length")
                data = json.loads(self.rfile.read(length).decode("utf-8"))
                player = resolve_player(data.get("session_id"))
                situation, postures, _, _ = parse_strategy_request(data)
                query = data.get("query", "")
                if not isinstance(query, str) or len(query) > MAX_QUERY_CHARS:
                    raise ValueError("bad query")
            except (ValueError, TypeError, AttributeError):
                self._send_json(400, {"ok": False, "error_code": "bad_request"})
                return
            if player_rate_limited(player + ":hint"):  # own window: a hint must not eat the question quota
                self._send_json(429, {"ok": False, "error_code": "player_rate_limited"})
                return
            if AGENT_IMPORT_ERROR is None and question_language(query) == "Turkish":
                result = {"laya": None, "reason": "turkish"}
            else:
                result = laya_client.posture_choice(situation, postures)
            self._send_json(200, dict(result, ok=True))
            return
        if self.path == "/cancel":
            try:
                length = int(self.headers.get("Content-Length", 0))
                if not 0 < length <= 512:
                    raise ValueError("Invalid cancellation")
                data = json.loads(self.rfile.read(length))
                player = resolve_player(data.get("session_id"))
                ticket = data.get("ticket")
                if not isinstance(ticket, str) or not TICKET.fullmatch(ticket):
                    raise ValueError("Invalid cancellation")
            except (ValueError, TypeError, AttributeError):
                self._send_json(400, {"ok": False})
                return
            self._send_json(200, {"ok": cancel_question(player, ticket) if AGENT_IMPORT_ERROR is None else False})
            return
        if self.path == "/query":
            content_length = int(self.headers.get("Content-Length", 0))
            body = self.rfile.read(content_length).decode("utf-8")

            try:
                data = json.loads(body) if body else {}
                query = data.get("query", "").strip()
                conversation_id = data.get("conversation_id")
                if not (isinstance(conversation_id, str) and CONVERSATION_ID.match(conversation_id)):
                    conversation_id = None
                # The host router's ticket (A4): the bridge maps it to the asking team. The gateway only forwards it.
                ticket = data.get("ticket")
                if not (isinstance(ticket, str) and TICKET.match(ticket)):
                    ticket = None
                bridge_ticket.set(ticket)  # this request's thread only (stamp_action_plan reads the bridge)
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

                # Metadata only: on the host this may be the other player's question (plan §7).
                logger.info(f"Query from session '{session_id}' ({len(query)} chars, ticket={'yes' if ticket else 'no'})")

                # AI04/AR-Q2: with "stream": true progress lines (never unverified reply text) arrive as NDJSON {"partial"}
                # before the final JSON line.
                # The 200 header goes out with the first partial; until then errors keep their status codes.
                lock = threading.Lock()
                state = {"open": False, "closed": False}

                def on_partial(text: str):
                    with lock:
                        if state["closed"]:
                            return
                        try:
                            if not state["open"]:
                                self.send_response(200)
                                self.send_header("Content-Type", "application/x-ndjson")
                                self.end_headers()
                                state["open"] = True
                            self.wfile.write((json.dumps({"partial": text}) + "\n").encode("utf-8"))
                            self.wfile.flush()
                        except OSError:
                            state["closed"] = True

                def finish(code: int, payload: dict):
                    with lock:
                        streamed, state["closed"] = state["open"], True
                    if not streamed:
                        self._send_json(code, payload)
                        return
                    try:
                        self.wfile.write((json.dumps(payload) + "\n").encode("utf-8"))
                    except OSError:
                        logger.warning("Client disconnected before the final line.")

                # LLM-LAYA-TOGGLE A8: knowledge-only reply when the advisor's Laya switch is on; no key or budget needed.
                fast = fast_answer(query) if data.get("fast") is True and AGENT_IMPORT_ERROR is None else None
                blocked = None if fast else not_ready()
                if blocked is None and player_rate_limited(session_id):
                    logger.warning(f"Question rate limit reached for '{session_id}'")
                    finish(429, {"error": AGENT_ERRORS["player_rate_limited"], "error_code": "player_rate_limited"})
                    return
                if fast:
                    traced = {"query": query, "kind": "answer", "response": fast, "model": "rules", "route": "fast",
                              "latency_ms": 0.0, "tokens": {}, "step_count": 0, "tools_called": []}
                    log_qa(traced, session_id)
                    finish(200, dict(traced, action_plan=None, evidence=[], assumptions=[], tool_trace=[], usd=0.0,
                                     validation=None, validation_status="unchecked", validation_reasons="",
                                     validation_results=[], status="success", engine="rules"))
                    return
                if blocked is None:
                    # LLM-ROUTER-SHADOW: opt-in kind guess, logged next to the real reply only.
                    shadow = laya_client.router_shadow(query)
                    try:
                        traced = run_agent_traced(query, session_id, conversation_id, ticket,
                                                  on_partial if data.get("stream") is True else None,
                                                  **({"log_extra": shadow} if shadow else {}))
                    except Exception as ex:
                        # Provider text stays in the log; the player gets a stable code and message.
                        logger.error(f"Agent run failed: {type(ex).__name__}: {ex}")
                        code = _error_code(ex)
                        blocked = code, AGENT_ERRORS.get(code, f"AI ajanı hata verdi ({code}).")
                if blocked is not None:
                    finish(503, {"error": blocked[1], "error_code": blocked[0]})
                    return

                response_data = {
                    "query": query,
                    "kind": traced["kind"],
                    "response": traced["response"],
                    "action_plan": traced.get("action_plan"),
                    "evidence": traced.get("evidence", []),
                    "assumptions": traced.get("assumptions", []),
                    "tools_called": traced.get("tools_called", []),
                    "tool_trace": traced.get("tool_trace", []),
                    "model": traced.get("model"),
                    "latency_ms": traced.get("latency_ms"),
                    "tokens": traced.get("tokens"),
                    "validation": traced.get("validation"),
                    "status": "success",
                    "engine": "pydantic_ai"
                }
                response_data = gate_action_plan(stamp_action_plan(response_data, session_id, traced.get("snapshot_version")))
                # A string, not an object: JsonUtility turns a null object into a default one (all_valid false).
                verdict = response_data["validation"] if response_data["action_plan"] else None
                response_data["validation_status"] = ("unchecked" if verdict is None else
                                                      "valid" if verdict.get("all_valid") else "invalid")
                response_data["validation_reasons"] = ("\n".join(rejection_reasons(verdict))
                                                       if response_data["validation_status"] == "invalid" else "")
                response_data["validation_results"] = verdict["results"] if verdict else []  # per action, plan order

                try:
                    finish(200, response_data)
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


def _parent_alive(pid: int) -> bool:
    if os.name == "nt":
        import ctypes
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
        if not handle:
            return False
        try:
            return kernel32.WaitForSingleObject(handle, 0) == 0x102  # WAIT_TIMEOUT: still running
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)  # POSIX only: signal 0 tests existence (on Windows os.kill would terminate)
        return True
    except ProcessLookupError:
        return False
    except PermissionError:
        return True


def watch_parent():
    """A5: started by the game (NUMERFORGE_PARENT_PID) → exit when the game is gone, so no orphan keeps the port."""
    pid = os.getenv("NUMERFORGE_PARENT_PID", "")
    if not pid.isdigit():
        return

    def loop():
        while _parent_alive(int(pid)):
            time.sleep(2)
        logger.info("Game process gone; AI service exiting.")
        os._exit(0)

    threading.Thread(target=loop, name="parent-watch", daemon=True).start()


def run_server():
    watch_parent()
    # Windows SO_REUSEADDR lets a second server bind a port that is in use; a stale instance must fail this one loudly.
    http.server.ThreadingHTTPServer.allow_reuse_address = os.name != "nt"
    server = http.server.ThreadingHTTPServer(("127.0.0.1", PORT), AgentGatewayHandler)
    try:  # AI-SPEED-03: the first question should not wait for the MCP server process to start
        import agent_runner
        agent_runner.get_service().warm()
    except Exception as e:  # no key or budget yet: the first question opens it as before
        logger.info(f"Warm-up skipped: {type(e).__name__}")
    # AiServiceHost polls /health only after this line: it names the port this process actually holds.
    logger.info(f"🌐 AI Agent Gateway Server running at http://127.0.0.1:{server.server_address[1]}/")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        logger.info("Shutting down Agent Gateway Server.")
        server.server_close()


if __name__ == "__main__":
    run_server()
