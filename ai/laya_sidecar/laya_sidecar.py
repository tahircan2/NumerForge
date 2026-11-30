"""T4.L1: Laya System 1 sidecar for the solo bot's posture (plan §7). Runs in its own venv (`pip install laya`, CUDA torch
from download.pytorch.org); never part of numerforge-ai.spec. laya-serve only hosts the classic encoder, which has no
route, so this serves laya.Agent() fitted on validated LLM labels (Agent.fit's conformal route; T4.L0 report).

  python -I laya_sidecar.py --labels <strategy.jsonl> [--labels ...] --teach-file <labels.jsonl> [--device cuda]
  gateway: AI_LAYA_URL=http://127.0.0.1:8791

Labels: AI_STRATEGY_LOG rows with ok, a posture and provider "openai" (paid teacher), rows of a free Evren teacher that
passed the luna gold gate (provider "evren", model in EVREN_TEACHERS; clef_label.py writes them) plus the teach file. POST /teach appends a
validated LLM posture to the teach file. Under --min-labels it stays unfitted and answers route "review" (zero-shot is
chance level), so the gateway keeps using the LLM.

LLM-ROUTER-SHADOW: --router-train <router_train.jsonl> also fits the T4.L1f reply-kind head (KIND from
ai/experiments/laya_spike/router_laya.py); POST /kind {"query"} answers {kind, route}. Measurement only.
"""
import argparse
import http.server
import importlib.util
import json
import threading
import time
from pathlib import Path

POSTURE = {
    "type": "choice",
    "instructions": "The state is a real-time strategy bot's own fog-limited situation. Which posture should the bot "
                    "play for the next half minute?",
    "criteria": {
        "Boom": "Economy first: workers are below the worker target. Trains workers, advances age and researches; "
                "does not attack. Weaker when the seen enemy army is larger than the own army.",
        "Rush": "Early raid: still age 1 and early in the match, with little or no seen enemy army. Fewer workers, "
                "cheap army, attacks.",
        "Timing": "Timing attack: age 2 or higher, or the own army has reached the wave size. Masses a mixed army "
                  "and attacks; the bigger the army, the better.",
        "Tech": "Technology: below age 3 with a large bank. Researches and advances age, then attacks.",
        "Defend": "Defence: the seen enemy army clearly outnumbers the own army. No attack, age-up or research.",
    },
}
MAX_BODY = 8000
EVREN_TEACHERS = {"clef"}  # T4.L1f best teacher: Clef 60/83 on luna gold (rule 52, glm 57)


def describe(s: dict) -> str:
    """The situation as the plain-English summary the T4.L0 gate was measured on."""
    def count(items):
        total = 0
        for e in items:
            part = str(e).split(" (")[0].rsplit(" x", 1)
            total += int(part[1]) if len(part) == 2 and part[1].isdigit() else 1
        return total
    num = lambda k: s.get(k) if isinstance(s.get(k), (int, float)) else 0
    gap = num("workerTarget") - num("workers")
    enemies, buildings = s.get("seenEnemies") or [], s.get("seenEnemyBuildings") or []
    return (f"Age {num('age')}, minute {num('minutes')}. Workers {num('workers')} of target {num('workerTarget')}"
            f" ({'short by ' + str(gap) if gap > 0 else 'target reached'}). Own army {num('army')}, wave size"
            f" {num('waveSize')}. Seen enemy army {count(enemies)}. Bank {num('food') + num('wood') + num('gold')}"
            f" (food {num('food')}, wood {num('wood')}, gold {num('gold')}). Seen enemy units: "
            f"{', '.join(str(e).split(' (')[0] for e in enemies) or 'none'}. Seen enemy buildings: "
            f"{', '.join(str(b).split(' x')[0] for b in buildings) or 'none'}.")


def label_of(row) -> tuple[dict, str] | None:
    if not isinstance(row, dict) or not isinstance(row.get("situation"), dict):
        return None
    # Owner 2026-11-25: paid teacher (mini/luna) or a gold-gated free teacher; Mistral, glm and Laya rows do not label.
    teacher = row.get("provider") == "openai" or (row.get("provider") == "evren" and row.get("model") in EVREN_TEACHERS)
    if row.get("ok") is False or not teacher or row.get("posture") not in POSTURE["criteria"]:
        return None
    return row["situation"], row["posture"]


def load_labels(paths) -> list[tuple[dict, str]]:
    out = []
    for p in paths:
        if Path(p).exists():
            for line in Path(p).read_text("utf-8").splitlines():
                try:
                    lab = label_of(json.loads(line))
                except ValueError:
                    continue
                if lab:
                    out.append(lab)
    return out


def router_kind_question() -> dict:
    path = Path(__file__).resolve().parents[1] / "experiments/laya_spike/router_laya.py"
    spec = importlib.util.spec_from_file_location("router_laya", path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod.KIND


class Sidecar:
    def __init__(self, labels, teach_file, device, min_labels, agent_factory=None, router_rows=None):
        self.teach_file, self.n = Path(teach_file), len(labels)
        self.lock, self.file_lock = threading.Lock(), threading.Lock()  # teach never waits for a running decision
        self.fitted = len(labels) >= min_labels
        self.agent = None
        if self.fitted:
            if agent_factory is None:
                import laya
                agent_factory = lambda: laya.Agent(device=device)
            self.agent = agent_factory()
            self.agent.fit([{"state": describe(s), "gold": {"posture": p}} for s, p in labels],
                           questions={"posture": POSTURE})
        self.router = self.kind_q = None
        if router_rows:
            if agent_factory is None:
                import laya
                agent_factory = lambda: laya.Agent(device=device)
            self.kind_q = router_kind_question()
            self.router = agent_factory()
            self.router.fit([{"state": r["q"], "gold": {"kind": r["kind"]}} for r in router_rows],
                            questions={"kind": self.kind_q})

    def kind(self, query: str) -> dict | None:
        if self.router is None:
            return None
        with self.lock:
            out = self.router.predict(query, {"kind": self.kind_q})
        ans = out.get("answers", out)["kind"]
        return {"kind": ans.get("choice"), "route": ans.get("route")}

    def posture(self, situation: dict) -> dict:
        if not self.fitted:
            return {"posture": None, "route": "review", "fitted": False}
        start = time.perf_counter()
        with self.lock:  # one model, one GPU: decisions are serialized
            out = self.agent.predict(describe(situation), {"posture": POSTURE})
        ans = out.get("answers", out)["posture"]
        return {"posture": ans.get("choice"), "route": ans.get("route"), "fitted": True,
                "latency_ms": round(1000 * (time.perf_counter() - start), 1)}

    def teach(self, row: dict) -> bool:
        # shortcut: labels take effect on the next sidecar start (Agent.fit takes ~2 min on GPU); refit live if needed.
        lab = label_of(row)
        if not lab:
            return False
        with self.file_lock:
            self.teach_file.parent.mkdir(parents=True, exist_ok=True)
            with self.teach_file.open("a", encoding="utf-8") as f:
                f.write(json.dumps({"ts": time.strftime("%Y-%m-%dT%H:%M:%S"), "situation": lab[0], "posture": lab[1],
                                    "provider": "openai"}) + "\n")
        return True


def handler(side: Sidecar):
    class H(http.server.BaseHTTPRequestHandler):
        def _send(self, code, body):
            data = json.dumps(body).encode("utf-8")
            self.send_response(code)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def do_GET(self):
            if self.path == "/health":
                return self._send(200, {"ok": True, "fitted": side.fitted, "labels": side.n})
            self._send(404, {"ok": False})

        def do_POST(self):
            if self.headers.get("Origin"):  # a browser page, not the gateway
                return self._send(403, {"ok": False})
            try:
                length = int(self.headers.get("Content-Length", 0))
                if not 0 < length <= MAX_BODY:
                    raise ValueError
                body = json.loads(self.rfile.read(length))
                if not isinstance(body, dict) or not isinstance(body.get("query" if self.path == "/kind" else "situation"),
                                                                str if self.path == "/kind" else dict):
                    raise ValueError
            except ValueError:
                return self._send(400, {"ok": False})
            if self.path == "/kind":
                out = side.kind(body["query"])
                return self._send(200, out) if out else self._send(404, {"ok": False})
            if self.path == "/posture":
                return self._send(200, side.posture(body["situation"]))
            if self.path == "/teach":
                return self._send(200, {"ok": side.teach(body)})
            self._send(404, {"ok": False})

        def log_message(self, *_):
            pass

    return H


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--labels", action="append", default=[])
    ap.add_argument("--teach-file", required=True)
    ap.add_argument("--device", default="cuda", choices=["cpu", "cuda"])
    ap.add_argument("--port", type=int, default=8791)
    ap.add_argument("--router-train", help="router_train.jsonl: also serve the reply-kind head on /kind")
    ap.add_argument("--min-labels", type=int, default=200)  # T4.L1: 73 real labels gave auto 2/12 right; 285 gave 45/49
    a = ap.parse_args()
    labels = load_labels([*a.labels, a.teach_file])
    router_rows = ([json.loads(x) for x in Path(a.router_train).read_text("utf-8").splitlines() if x.strip()]
                   if a.router_train else None)
    side = Sidecar(labels, a.teach_file, a.device, a.min_labels, router_rows=router_rows)
    print(f"laya sidecar: {len(labels)} labels, fitted={side.fitted}, router={side.router is not None}, "
          f"http://127.0.0.1:{a.port}", flush=True)
    http.server.ThreadingHTTPServer(("127.0.0.1", a.port), handler(side)).serve_forever()


if __name__ == "__main__":
    main()
