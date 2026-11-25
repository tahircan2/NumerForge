"""LLM-T4.L1: Agent.fit on the real (situation, LLM posture) labels from AI_STRATEGY_LOG, stratified k-fold.

  python -I real_labels_cv.py <strategy.jsonl> [--device cuda] [--folds 5]

Same input text and question as the sidecar (laya_sidecar.describe / POSTURE; phase and events are not in the text,
so T4.1 and T4.2 rows read alike). Per fold: a fresh laya.Agent fitted on the other folds, then every held-out row is
predicted once. Writes results/real_cv_<device>.json.
"""
import argparse
import json
import sys
import time
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1] / "laya_sidecar"))
from laya_sidecar import POSTURE, describe, label_of  # noqa: E402
from run_spike import mem, pct  # noqa: E402


def folds_of(labels, k):
    """Round-robin per posture, so every fold keeps the label mix."""
    out, seen = [[] for _ in range(k)], Counter()
    for i, (_, p) in enumerate(labels):
        out[seen[p] % k].append(i)
        seen[p] += 1
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--device", default="cuda", choices=["cpu", "cuda"])
    ap.add_argument("--folds", type=int, default=5)
    ap.add_argument("--latency", action="store_true",
                    help="one fit on all labels, then time a prediction per label (in-sample: latency/VRAM only)")
    a = ap.parse_args()
    import laya

    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines() if line.strip()]
    labels, runs = [], []
    for r in rows:
        lab = label_of(r)
        if lab:
            labels.append(lab)
            runs.append((r.get("trace") or {}).get("runId", "?"))
    res = {"device": a.device, "laya": laya.__version__, "rows": len(rows), "labels": len(labels),
           "label_mix": dict(Counter(p for _, p in labels)), "runs": dict(Counter(runs)), "folds": a.folds}
    preds, ms, fit_s = {}, [], []
    t0 = time.perf_counter()
    if a.latency:  # the CV loop keeps old agents' VRAM on a 4 GB card, so its timings are not clean
        agent = laya.Agent(device=a.device)
        res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        t = time.perf_counter()
        agent.fit([{"state": describe(s), "gold": {"posture": p}} for s, p in labels], questions={"posture": POSTURE})
        res["fit_s"] = round(time.perf_counter() - t, 1)
        agent.predict(describe(labels[0][0]), {"posture": POSTURE})
        for s, _ in labels:
            t = time.perf_counter()
            agent.predict(describe(s), {"posture": POSTURE})
            ms.append(1000 * (time.perf_counter() - t))
        res.update(p50_ms=pct(ms, 50), p95_ms=pct(ms, 95), calls=len(ms), mem_end=mem(a.device))
        (HERE / "results" / f"real_latency_{a.device}.json").write_text(json.dumps(res, indent=1) + "\n", "utf-8")
        print(json.dumps(res, indent=1))
        return
    for k, test in enumerate(folds_of(labels, a.folds)):
        train = [labels[i] for i in range(len(labels)) if i not in set(test)]
        agent = laya.Agent(device=a.device)
        if k == 0:
            res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        t = time.perf_counter()
        agent.fit([{"state": describe(s), "gold": {"posture": p}} for s, p in train], questions={"posture": POSTURE})
        fit_s.append(round(time.perf_counter() - t, 1))
        agent.predict(describe(labels[test[0]][0]), {"posture": POSTURE})  # warm-up, not timed
        for i in test:
            t = time.perf_counter()
            out = agent.predict(describe(labels[i][0]), {"posture": POSTURE})
            ms.append(1000 * (time.perf_counter() - t))
            ans = out.get("answers", out)["posture"]
            preds[i] = (ans.get("choice"), ans.get("route"))
        del agent
        if a.device == "cuda":
            import torch
            torch.cuda.empty_cache()
    right = [preds[i][0] == labels[i][1] for i in range(len(labels))]
    auto = [i for i in range(len(labels)) if preds[i][1] == "auto"]
    res.update(
        accuracy=round(sum(right) / len(labels), 3),
        routes=dict(Counter(r for _, r in preds.values())),
        auto_n=len(auto), auto_share=round(len(auto) / len(labels), 3),
        auto_right=sum(right[i] for i in auto),
        auto_accuracy=round(sum(right[i] for i in auto) / len(auto), 3) if auto else None,
        auto_by_label={p: [sum(1 for i in auto if labels[i][1] == p), sum(1 for i in auto if labels[i][1] == p and right[i])]
                       for p in res["label_mix"]},
        by_run={run: {"n": sum(1 for x in runs if x == run),
                      "auto": sum(1 for i in auto if runs[i] == run),
                      "auto_right": sum(1 for i in auto if runs[i] == run and right[i])} for run in res["runs"]},
        p50_ms=pct(ms, 50), p95_ms=pct(ms, 95), calls=len(ms), fit_s=fit_s, mem_end=mem(a.device),
        total_s=round(time.perf_counter() - t0, 1))
    out = HERE / "results" / f"real_cv_{a.device}.json"
    out.write_text(json.dumps(res, indent=1) + "\n", "utf-8")
    print(json.dumps(res, indent=1))


if __name__ == "__main__":
    main()
