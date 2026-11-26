"""LLM-LAYA-TOGGLE A14 (0 USD, no model API call): per-row rule margin vs Laya on the luna gold rows of gold_gate.py;
picks the "Laya is wrong" override threshold (C# LayaOverrideMargin). Margin = best / second rule score among the
offered postures. Override: Laya != rule and margin >= t -> rule; else Laya.

  HF_HOME=%LOCALAPPDATA%/laya-spike/hf HF_HUB_OFFLINE=1 "%LOCALAPPDATA%/laya-spike/.venv-gpu/Scripts/python.exe" -I
      ai/experiments/laya_spike/margin_gate.py evaluation/logs/strategy.jsonl > ai/experiments/laya_spike/results/margin_gate.json
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import gold_gate as G  # noqa: E402


def margin(g):
    s = G.posture_scores({**g["situation"], "_enemyArmy": G.enemy_army(g["situation"])})
    v = sorted((s.get(p, -1) for p in g["offered"]), reverse=True)
    return v[0] / max(v[1], 1e-9) if len(v) > 1 else 99.0


def main():
    rows = [json.loads(line) for line in Path(sys.argv[1]).read_text("utf-8").splitlines() if line.strip()]
    gold = G.gold_rows(rows)
    mistral = [(r["situation"], r["posture"]) for r in rows if r.get("ok") and r.get("provider") is None
               and str(r.get("model", "")).startswith("ministral") and r.get("posture") in G.POSTURE["criteria"]]
    rule = [G.rule(g["situation"], g["offered"]) for g in gold]
    mar = [margin(g) for g in gold]
    luna = [g["luna"] for g in gold]
    sits = [g["situation"] for g in gold]
    models = {"laya_m": [p for p, _ in G.laya_preds(mistral, sits, "cuda")[0]]}
    cv = [None] * len(gold)
    for test in G.folds(gold):
        held = set(test)
        out, _ = G.laya_preds(mistral + [(g["situation"], g["luna"]) for i, g in enumerate(gold) if i not in held],
                              [sits[i] for i in test], "cuda")
        for i, o in zip(test, out):
            cv[i] = o[0]
    models["laya_ml_cv"] = cv
    res = {"rule": sum(a == b for a, b in zip(rule, luna)), "rows": len(gold)}
    for name, lp in models.items():
        conf = [i for i in range(len(gold)) if lp[i] != rule[i]]
        curve = []
        for t in sorted(set([1.0, 1.10] + [mar[i] for i in conf] + [99.1])):
            final = [rule[i] if (lp[i] != rule[i] and mar[i] >= t) else lp[i] for i in range(len(gold))]
            curve.append({"t": round(t, 3), "agree": sum(a == b for a, b in zip(final, luna)),
                          "laya_shown": sum(1 for i in range(len(gold)) if final[i] == lp[i] and lp[i] != rule[i])})
        res[name] = {"laya": sum(a == b for a, b in zip(lp, luna)), "conflicts": len(conf),
                     "conflict_laya_right": sum(lp[i] == luna[i] for i in conf),
                     "conflict_rule_right": sum(rule[i] == luna[i] for i in conf), "curve": curve}
    res["margins_rule_wrong"] = sorted(round(mar[i], 2) for i in range(len(gold)) if rule[i] != luna[i])
    res["margins_rule_right"] = sorted(round(mar[i], 2) for i in range(len(gold)) if rule[i] == luna[i])
    print(json.dumps(res, indent=1))


if __name__ == "__main__":
    main()
