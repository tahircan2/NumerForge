"""T4.L1: optional Laya System 1 for the solo bot's posture (plan §7). Stdlib only, so the packaged gateway never needs
torch; the Laya model runs in its own venv behind ai/laya_sidecar (localhost). With AI_LAYA_URL unset nothing here
runs and /strategy behaves exactly as before. Laya only advises: an answer counts only with route "auto" and a posture
the host offered; anything else (review, abstain, error, timeout) falls through to the LLM path."""
import json
import logging
import os
import threading
import time
import urllib.parse
import urllib.request

logger = logging.getLogger(__name__)


def _url() -> str:
    url = os.getenv("AI_LAYA_URL", "").rstrip("/")
    # Security boundary: the sidecar is local only; a remote URL would send the bot's situation off the machine.
    try:
        u = urllib.parse.urlparse(url)
        local = u.scheme == "http" and u.hostname in ("127.0.0.1", "localhost") and not u.username and u.port
    except ValueError:
        local = False
    return url if local else ""


def _post(path: str, body: dict, timeout_s: float) -> dict:
    req = urllib.request.Request(_url() + path, data=json.dumps(body).encode("utf-8"),
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout_s) as r:
        return json.loads(r.read().decode("utf-8"))


def enabled() -> bool:
    return bool(_url())


def ask_posture(situation: dict, postures: list[dict]) -> dict | None:
    """A /strategy directive from Laya, or None to use the LLM."""
    if not enabled():
        return None
    names = [p["name"] for p in postures]
    start = time.time()
    try:
        out = _post("/posture", {"situation": situation, "postures": names},
                    float(os.getenv("AI_LAYA_TIMEOUT_MS", "400")) / 1000.0)
    except Exception as e:  # down, slow or broken sidecar: the LLM path is the fallback, never an error to the bot
        logger.info(f"Laya unavailable ({type(e).__name__}); LLM path")
        return None
    if not isinstance(out, dict) or out.get("route") != "auto" or out.get("posture") not in names:
        return None
    return {"ok": True, "posture": out["posture"], "invest": "", "focus": "", "reason": "laya", "model": "laya",
            "usd": 0.0, "latency_ms": round((time.time() - start) * 1000.0, 1)}


def teach(situation: dict, result: dict) -> None:
    """LLM teaching: a validated LLM posture becomes a Laya label. Background and best effort; never delays the reply."""
    if not (enabled() and result.get("ok") and result.get("model") != "laya" and result.get("posture")):
        return
    body = {"situation": situation, "posture": result["posture"], "provider": result.get("provider")}

    def send():
        try:
            _post("/teach", body, 2.0)
        except Exception as e:
            logger.info(f"Laya teach not sent ({type(e).__name__})")

    threading.Thread(target=send, daemon=True).start()


def _timeout_s() -> float:
    return float(os.getenv("AI_LAYA_TIMEOUT_MS", "400")) / 1000.0


def status() -> dict:
    """/health `laya`: whether a local sidecar answers and is fitted. The label set is the sidecar's own start-up
    choice (laya_sidecar.py --labels/--min-labels); nothing here depends on which labels it loaded."""
    if not enabled():
        return {"enabled": False, "fitted": False, "labels": 0}
    try:
        with urllib.request.urlopen(_url() + "/health", timeout=_timeout_s()) as r:
            out = json.loads(r.read().decode("utf-8"))
        return {"enabled": True, "fitted": bool(out.get("fitted")), "labels": int(out.get("labels") or 0)}
    except Exception:
        return {"enabled": False, "fitted": False, "labels": 0}


def router_shadow(query: str) -> dict | None:
    """LLM-ROUTER-SHADOW: with AI_ROUTER_SHADOW=1, the sidecar's reply-kind guess for the qa.jsonl row only; None when
    off, without a router (404) or on any error. Never reaches the reply."""
    if os.getenv("AI_ROUTER_SHADOW") != "1" or not enabled():
        return None
    start = time.perf_counter()
    try:
        out = _post("/kind", {"query": query}, _timeout_s())
    except Exception:
        return None
    return {"router_kind": out.get("kind"), "router_route": out.get("route"),
            "router_ms": round((time.perf_counter() - start) * 1000.0, 1)} if isinstance(out, dict) else None


def posture_choice(situation: dict, postures: list[dict]) -> dict:
    """LLM-LAYA-TOGGLE A3: Laya's raw choice for the advisor hint, whatever its route; Unity's rule table decides
    whether it is shown. Never teaches and never touches the bot path."""
    if not enabled():
        return {"laya": None, "reason": "unavailable"}
    names = [p["name"] for p in postures]
    try:
        out = _post("/posture", {"situation": situation, "postures": names}, _timeout_s())
    except Exception as e:
        logger.info(f"Laya hint unavailable ({type(e).__name__})")
        return {"laya": None, "reason": "unavailable"}
    if not isinstance(out, dict):
        return {"laya": None, "reason": "unavailable"}
    if out.get("fitted") is False:
        return {"laya": None, "reason": "not_fitted", "labels": status()["labels"]}
    if out.get("posture") not in names:
        return {"laya": None, "reason": "unavailable"}
    return {"laya": out["posture"], "route": out.get("route"), "reason": None}
