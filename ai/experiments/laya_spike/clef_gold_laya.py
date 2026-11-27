"""LLM-T4.L1f: Laya fitted on Clef labels (clef_label.py, gold situations excluded), scored on the 83-row luna gold set.

  "%LOCALAPPDATA%/laya-spike/.venv/Scripts/python.exe" -I ai/experiments/laya_spike/clef_gold_laya.py <strategy.jsonl> <labels.jsonl>

Methods: rule (gold_gate.rule), laya, laya+rule: the rule wins when it disagrees and its margin (best / second
offered rule score, as LayaOverrideMargin) is >= t. t is picked on the gold set (in-sample, reported as such)
and, as an honest estimate, by 5-fold CV over gold (t picked on 4 folds, scored on the fifth). Writes results/clef_gold_laya.json.
"""
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "laya_sidecar")]
from gold_gate import enemy_army, folds, gold_rows, laya_preds, rule, score  # noqa: E402
from laya_sidecar import load_labels  # noqa: E402
from make_dataset import posture_scores  # noqa: E402


def margin(situation, offered):
    """Best / second rule score among the offered postures, as margin_gate.py and C# LayaOverrideMargin."""
    s = posture_scores({**situation, "_enemyArmy": enemy_army(situation)})
    v = sorted((s.get(p, -1) for p in offered), reverse=True)
    return v[0] / max(v[1], 1e-9) if len(v) > 1 else 99.0


def corrected(laya, rules, margins, t):
    return [(r if r != p[0] and m >= t else p[0], p[1]) for p, r, m in zip(laya, rules, margins)]


def best_t(laya, rules, margins, luna, idx):
    cands = sorted({margins[i] for i in idx}) + [float("inf")]
    hits = lambda t: sum(c[0] == luna[i] for i, c in zip(idx, corrected([laya[i] for i in idx], [rules[i] for i in idx],
                                                                            [margins[i] for i in idx], t)))
    return max(cands, key=lambda t: (hits(t), t))  # ties: the larger t (fewer overrides)


def main():
    rows = [json.loads(line) for line in Path(sys.argv[1]).read_text("utf-8").splitlines() if line.strip()]
    gold = gold_rows(rows)
    gold_keys = {json.dumps(g["situation"], sort_keys=True) for g in gold}
    labels = load_labels([sys.argv[2]])
    assert not any(json.dumps(s, sort_keys=True) in gold_keys for s, _ in labels), "gold situation in training"
    luna = [g["luna"] for g in gold]
    rules = [rule(g["situation"], g["offered"]) for g in gold]
    margins = [margin(g["situation"], g["offered"]) for g in gold]
    laya, ms = laya_preds(labels, [g["situation"] for g in gold], "cuda")
    t_in = best_t(laya, rules, margins, luna, range(len(gold)))
    cv = [None] * len(gold)
    for test in folds(gold):
        train = [i for i in range(len(gold)) if i not in set(test)]
        t = best_t(laya, rules, margins, luna, train)
        for i, c in zip(test, corrected([laya[i] for i in test], [rules[i] for i in test], [margins[i] for i in test], t)):
            cv[i] = c
    from collections import Counter
    res = {"labels": len(labels), "label_mix": dict(Counter(p for _, p in labels)), "gold": len(gold),
           "rule": score([(r, "auto") for r in rules], gold), "laya": {**score(laya, gold),
           "p50_ms": round(sorted(ms)[len(ms) // 2], 1)},
           "laya_rule_in_sample": {"t": t_in, **score(corrected(laya, rules, margins, t_in), gold)},
           "laya_rule_cv5": score(cv, gold),
           "curve": {str(round(t, 3)): sum(c[0] == l for c, l in zip(corrected(laya, rules, margins, t), luna))
                     for t in sorted(set(margins))}}
    (HERE / "results" / "clef_gold_laya.json").write_text(json.dumps(res, indent=1) + "\n", "utf-8")
    print(json.dumps({k: v for k, v in res.items() if k != "curve"}, indent=1))


if __name__ == "__main__":
    main()
