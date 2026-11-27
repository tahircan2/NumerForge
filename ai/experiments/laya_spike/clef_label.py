"""LLM-T4.L1f: Clef (Evren /v1/systemone, free until 2026-12-01) labels the bot's logged situations for Laya (0 USD).
Clef passed the 83-row luna gold gate (60/83 vs rule 52/83, teacher_gold.py); chat teachers did not.

  uv run --project ai python <wrapper loading EVREN_API_KEY> clef_label.py <out.jsonl> <strategy.jsonl> [...]

Skips gold situations (luna rows and the luna_gate lines of the gold log, matched by situation, so no leakage into the
gold measurement), duplicates and situations already in <out.jsonl>. Each label row is sidecar-readable:
{"situation", "posture", "provider": "evren", "model": "clef", "confidence", "src"}. Stops if a credit is charged.
"""
import json
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "laya_sidecar")]
from gold_gate import gold_rows  # noqa: E402
from laya_sidecar import POSTURE  # noqa: E402
from systemone_gate import call  # noqa: E402
from teacher_gold import ask_clef  # noqa: E402

GOLD_LOG = Path("C:/Users/user/Documents/game/CSE377-RTS/evaluation/logs/strategy.jsonl")


def key(s):
    return json.dumps(s, sort_keys=True)


def main():
    out, logs = Path(sys.argv[1]), sys.argv[2:]
    gold_log = [json.loads(line) for line in GOLD_LOG.read_text("utf-8").splitlines() if line.strip()]
    seen = {key(g["situation"]) for g in gold_rows(gold_log)}
    if out.exists():
        seen |= {key(json.loads(line)["situation"]) for line in out.read_text("utf-8").splitlines() if line.strip()}
    credits, n = None, 0
    for log in logs:
        for i, line in enumerate(Path(log).read_text("utf-8").splitlines()):
            r = json.loads(line) if line.strip() else {}
            s, offered = r.get("situation"), [p for p in r.get("postures") or [] if p in POSTURE["criteria"]]
            if not isinstance(s, dict) or not offered or key(s) in seen:
                continue
            seen.add(key(s))
            choice, conf, remaining = ask_clef(s, offered, call)
            if credits is not None and remaining < credits:
                raise SystemExit(f"stopped: credits fell {credits} -> {remaining}")
            credits = remaining
            if choice not in offered:
                continue
            with out.open("a", encoding="utf-8") as f:
                f.write(json.dumps({"ts": time.strftime("%Y-%m-%dT%H:%M:%S"), "situation": s, "posture": choice,
                                    "provider": "evren", "model": "clef", "confidence": conf,
                                    "src": f"{Path(log).name}:{i + 1}:{(r.get('trace') or {}).get('runId')}"}) + "\n")
            n += 1
    print(json.dumps({"new_labels": n, "evren_credits_remaining": credits}))


if __name__ == "__main__":
    main()
