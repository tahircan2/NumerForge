"""LLM-T4.L1 luna gate (paid, ~0.01 USD): does gpt-6-luna give valid /strategy postures (Laya teach labels) on logged
real situations, how often does it agree with the Mistral teacher, and does it pick Defend when Defend is offered?

  uv run --project ai python ai/experiments/laya_spike/luna_gate.py <strategy.jsonl> --lines 156-159 --spread 16

Rows are replayed through parse_strategy_request + strategy_directive (the live prompt); posture effects come from
bot_profiles.json because the log keeps only posture names. Units are not logged, so focus is not offered.
Writes results/luna_gate.json.
"""
import argparse
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(ROOT / "ai" / "agent"))
sys.path.insert(0, str(ROOT / "ai" / "mcp-server"))
from agent_server import parse_strategy_request  # noqa: E402
from agent_runner import MODEL_NAME, strategy_directive  # noqa: E402

PROFILE = {p["name"]: p for p in json.loads((ROOT / "ai/bot/bot_profiles.json").read_text("utf-8"))["postures"]}


def replay(r):
    """One logged row through the live /strategy prompt; returns (parsed situation, strategy_directive result)."""
    body = {"situation": r["situation"], "investments": r.get("investments") or [],
            "postures": [{k: PROFILE[n][k] for k in ("name", "label", "attacks", "advanceAge", "research", "workerDelta")
                          if k in PROFILE[n]} for n in r["postures"]]}
    situation, postures, investments, units = parse_strategy_request(body)
    return situation, strategy_directive(situation, postures, investments, units)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--lines", default="156-159", help="1-based rows always included (Defend offered)")
    ap.add_argument("--spread", type=int, default=16, help="further labelled rows, evenly spaced over the rest")
    a = ap.parse_args()
    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines()]
    lo, hi = (int(x) for x in a.lines.split("-"))
    fixed = list(range(lo - 1, hi))
    rest = [i for i, r in enumerate(rows) if r.get("ok") and r.get("posture") and i not in fixed]
    picked = fixed + [rest[round(j * (len(rest) - 1) / max(1, a.spread - 1))] for j in range(a.spread)]
    out, usd = [], 0.0
    for i in picked:
        r = rows[i]
        situation, res = replay(r)
        usd += res.get("usd") or 0.0
        out.append({"line": i + 1, "phase": situation.get("phase"), "offered": r["postures"], "mistral": r.get("posture"),
                    "luna": res.get("posture"), "ok": res["ok"], "error_code": res.get("error_code"),
                    "reason": res.get("reason"), "latency_ms": res.get("latency_ms"), "usd": res.get("usd")})
        print(json.dumps(out[-1], ensure_ascii=False), flush=True)
    both = [o for o in out if o["ok"] and o["mistral"]]
    defend = [o for o in out if "Defend" in o["offered"]]
    summary = {"model": MODEL_NAME, "n": len(out), "ok": sum(o["ok"] for o in out), "usd": round(usd, 6),
               "agree_with_mistral": f"{sum(o['luna'] == o['mistral'] for o in both)}/{len(both)}",
               "defend_offered": len(defend), "luna_defend": sum(o["luna"] == "Defend" for o in defend),
               "mistral_defend": sum(o["mistral"] == "Defend" for o in defend)}
    (HERE / "results" / "luna_gate.json").write_text(json.dumps({"summary": summary, "rows": out}, indent=1,
                                                                ensure_ascii=False) + "\n", "utf-8")
    print(json.dumps(summary, indent=1))


if __name__ == "__main__":
    main()
