"""Free teacher gate (LLM-T4.L2): does a dev-provider teacher agree with gpt-6-luna on the 18 posture decisions of
results/luna_gate.json (Mistral: 9/18)? Pass bar 14/18. Same rows, same live prompt (luna_gate.replay).

  AI_DEV_PROVIDER=gemini uv run --project ai python ai/experiments/laya_spike/teacher_gate.py <strategy.jsonl>
  uv run --project ai python ai/experiments/laya_spike/teacher_gate.py <strategy.jsonl> --offline

--offline makes no call: it only checks whether a rule-bot filter makes the logged Mistral labels usable.
Writes results/teacher_gate_<model>.json (AI_DEV_MODEL picks another free model).
"""
import argparse
import json
import re
from pathlib import Path

from luna_gate import HERE, replay
from make_dataset import rule_posture

PASS = 14


def rule_choice(row):
    """ChoosePosture over the offered postures; enemy army = visible non-worker sightings (the log keeps no count)."""
    s = dict(row["situation"])
    s["_enemyArmy"] = sum(int(n) for kind, n in (re.match(r"(\w+) x(\d+)", e).groups() for e in s.get("seenEnemies") or [])
                          if kind != "Worker")
    best, _ = rule_posture(s)
    return best if best in row["postures"] else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--offline", action="store_true")
    ap.add_argument("--retry", action="store_true", help="ask again only rows without an answer in the last result")
    a = ap.parse_args()
    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines()]
    gate = [g for g in json.loads((HERE / "results/luna_gate.json").read_text("utf-8"))["rows"] if g["mistral"]]
    out, last = [], {}
    if a.retry:
        from agent_runner import MODEL_NAME
        last = {o["line"]: o for o in json.loads((HERE / f"results/teacher_gate_{MODEL_NAME}.json").read_text("utf-8"))["rows"]}
    for g in gate:
        if last.get(g["line"], {}).get("ok"):
            out.append(last[g["line"]])
            continue
        r = rows[g["line"] - 1]
        assert r.get("posture") == g["mistral"], f"log line {g['line']} is not the luna gate row"
        o = {"line": g["line"], "luna": g["luna"], "mistral": g["mistral"], "rule": rule_choice(r)}
        if not a.offline:
            _, res = replay(r)
            o.update(teacher=res.get("posture"), ok=res["ok"], error_code=res.get("error_code"),
                     reason=res.get("reason"), latency_ms=res.get("latency_ms"), usd=res.get("usd"))
            if res.get("error_code") in ("rate_limited", "budget", "auth", "billing"):
                print(json.dumps(o, ensure_ascii=False), flush=True)
                raise SystemExit(f"stopped: {res.get('error_code')} {res.get('reason')}")
        out.append(o)
        print(json.dumps(o, ensure_ascii=False), flush=True)
    agree = lambda key, subset: f"{sum(o[key] == o['luna'] for o in subset)}/{len(subset)}"
    filtered = [o for o in out if o["mistral"] == o["rule"]]
    summary = {"n": len(out), "pass_bar": f"{PASS}/18", "mistral_vs_luna": agree("mistral", out),
               "rule_vs_luna": agree("rule", out),
               "mistral_where_rule_agrees_vs_luna": agree("mistral", filtered)}
    if not a.offline:
        from agent_runner import DEV_PROVIDER, MODEL_NAME
        hits = sum(o["teacher"] == o["luna"] for o in out)
        summary.update(provider=DEV_PROVIDER or "openai", model=MODEL_NAME, ok=sum(o["ok"] for o in out),
                       teacher_vs_luna=f"{hits}/{len(out)}", passed=hits >= PASS,
                       usd=round(sum(o["usd"] or 0 for o in out), 6))
    name = "offline" if a.offline else summary["model"]
    (HERE / "results" / f"teacher_gate_{name}.json").write_text(
        json.dumps({"summary": summary, "rows": out}, indent=1, ensure_ascii=False) + "\n", "utf-8")
    print(json.dumps(summary, indent=1))


if __name__ == "__main__":
    main()
