"""LLM-T4.L1e gold gate (0 USD, no model API call): agreement with gpt-6-luna's own posture decisions, not with a teacher.

  "%LOCALAPPDATA%/laya-spike/.venv/Scripts/python.exe" -I ai/experiments/laya_spike/gold_gate.py <strategy.jsonl>
  ... --no-laya   (rule table only; any Python)

Gold = luna rows of the strategy log (sidecar label_of: provider openai, ok, posture) + the luna replies of
results/luna_gate.json (luna on logged Mistral situations). Methods, scored on the gold rows:
  rule      make_dataset.posture_scores (the posture definitions as a score table), argmax over the offered postures
  laya_m    laya.Agent fitted on the 73 Mistral labels, predicts every gold row (luna_gate situations are in training)
  laya_l    5-fold CV over gold: fitted on the other luna folds only (what the sidecar does today)
  laya_ml   5-fold CV over gold: Mistral labels + the other luna folds
Gate: Wilson 95% lower bound of agreement on route=auto rows >= 0.80 (T4.L0 bar 80%, now as a bound), coverage reported.
Writes results/gold_gate.json.
"""
import argparse
import gc
import json
import math
import re
import sys
import time
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "laya_sidecar")]  # -I drops the script dir
from laya_sidecar import POSTURE, describe, label_of  # noqa: E402
from make_dataset import posture_scores  # noqa: E402

BAR = 0.80


def wilson_lb(k, n, z=1.96):
    if n == 0:
        return 0.0
    p = k / n
    return (p + z * z / (2 * n) - z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n))) / (1 + z * z / n)


def enemy_army(s):
    """Visible non-worker sightings; the log keeps no enemy army count (same as teacher_gate.rule_choice)."""
    return sum(int(n) for kind, n in (re.match(r"(\w+) x(\d+)", e).groups() for e in s.get("seenEnemies") or [])
               if kind != "Worker")


def rule(situation, offered):
    scores = posture_scores({**situation, "_enemyArmy": enemy_army(situation)})
    return max(offered, key=lambda p: (scores.get(p, -1), -offered.index(p)))


def gold_rows(rows):
    gold = [{"src": "log", "line": i + 1, "situation": r["situation"], "offered": r["postures"], "luna": r["posture"]}
            for i, r in enumerate(rows) if label_of(r)]
    for g in json.loads((HERE / "results/luna_gate.json").read_text("utf-8"))["rows"]:
        r = rows[g["line"] - 1]
        assert g["mistral"] in (None, r.get("posture")), f"log line {g['line']} is not the luna gate row"
        if g["ok"] and g["luna"]:
            gold.append({"src": "luna_gate", "line": g["line"], "situation": r["situation"], "offered": g["offered"],
                         "luna": g["luna"]})
    return gold


def score(preds, gold):
    right = [p[0] == g["luna"] for p, g in zip(preds, gold)]
    auto = [i for i, p in enumerate(preds) if p[1] == "auto"]
    ka = sum(right[i] for i in auto)
    return {"agree": f"{sum(right)}/{len(gold)}", "agree_lb": round(wilson_lb(sum(right), len(gold)), 3),
            "auto": f"{len(auto)}/{len(gold)}", "auto_agree": f"{ka}/{len(auto)}",
            "auto_lb": round(wilson_lb(ka, len(auto)), 3), "passed": wilson_lb(ka, len(auto)) >= BAR,
            "luna_to_pred": {f"{a}>{b}": n for (a, b), n in sorted(Counter((g["luna"], p[0]) for p, g in zip(preds, gold)).items())},
            "by_src": {s: f"{sum(right[i] for i, g in enumerate(gold) if g['src'] == s)}/"
                          f"{sum(g['src'] == s for g in gold)}" for s in ("log", "luna_gate")}}


def folds(gold, k=5):
    out, seen = [[] for _ in range(k)], Counter()
    for i, g in enumerate(gold):
        out[seen[g["luna"]] % k].append(i)
        seen[g["luna"]] += 1
    return out


def laya_preds(train, test, device):
    import laya
    agent = laya.Agent(device=device)
    agent.fit([{"state": describe(s), "gold": {"posture": p}} for s, p in train], questions={"posture": POSTURE})
    out, ms = [], []
    for s in test:
        t = time.perf_counter()
        ans = agent.predict(describe(s), {"posture": POSTURE})
        ms.append(1000 * (time.perf_counter() - t))
        ans = ans.get("answers", ans)["posture"]
        out.append((ans.get("choice"), ans.get("route")))
    del agent
    gc.collect()  # agents hold reference cycles; without this the 4 GB card fills up across folds
    if device == "cuda":
        import torch
        torch.cuda.empty_cache()
    return out, ms


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--device", default="cuda", choices=["cpu", "cuda"])
    ap.add_argument("--no-laya", action="store_true")
    a = ap.parse_args()
    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines() if line.strip()]
    gold = gold_rows(rows)
    mistral = [(r["situation"], r["posture"]) for r in rows
               if r.get("ok") and r.get("provider") is None and str(r.get("model", "")).startswith("ministral")
               and r.get("posture") in POSTURE["criteria"]]
    res = {"rows": len(rows), "gold": len(gold), "gold_src": dict(Counter(g["src"] for g in gold)),
           "gold_mix": dict(Counter(g["luna"] for g in gold)), "mistral_labels": len(mistral), "bar_auto_lb": BAR,
           "runs": dict(Counter((rows[g["line"] - 1].get("trace") or {}).get("runId", "?") for g in gold))}
    t = time.perf_counter()
    preds = [(rule(g["situation"], g["offered"]), "auto") for g in gold]
    res["rule"] = {**score(preds, gold), "latency_ms": round(1000 * (time.perf_counter() - t) / len(gold), 3)}
    if not a.no_laya:
        situations = [g["situation"] for g in gold]
        p, ms = laya_preds(mistral, situations, a.device)
        res["laya_m"] = {**score(p, gold), "p50_ms": round(sorted(ms)[len(ms) // 2], 1)}
        for name, base in (("laya_l", []), ("laya_ml", mistral)):
            p, ms = [None] * len(gold), []
            for test in folds(gold):
                held = set(test)
                train = base + [(g["situation"], g["luna"]) for i, g in enumerate(gold) if i not in held]
                out, m = laya_preds(train, [situations[i] for i in test], a.device)
                ms += m
                for i, o in zip(test, out):
                    p[i] = o
            res[name] = {**score(p, gold), "p50_ms": round(sorted(ms)[len(ms) // 2], 1)}
    # Mistral's own label on the luna_gate situations, for scale (that is the old 9/18).
    lg = [g for g in gold if g["src"] == "luna_gate" and rows[g["line"] - 1].get("posture")]
    res["mistral_vs_gold_same_situation"] = f"{sum(rows[g['line'] - 1]['posture'] == g['luna'] for g in lg)}/{len(lg)}"
    (HERE / "results" / "gold_gate.json").write_text(json.dumps(res, indent=1) + "\n", "utf-8")
    print(json.dumps(res, indent=1))


if __name__ == "__main__":
    assert abs(wilson_lb(18, 18) - 0.824) < 1e-3 and abs(wilson_lb(9, 18) - 0.290) < 1e-3 and wilson_lb(0, 0) == 0.0
    main()
