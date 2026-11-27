"""LLM-T4.L1f: free Evren teachers on the 83-row luna gold set of gold_gate.py (0 USD). LLMs go through the live
/strategy prompt (luna_gate.replay, AI_DEV_PROVIDER=evren + AI_DEV_MODEL); Clef through /v1/systemone with the raw
situation JSON (best zero-shot form in T4.L1d). Pass for posture training: agreement >= the rule table (52/83).

  uv run --project ai python ai/experiments/laya_spike/teacher_gold.py <strategy.jsonl> --teacher glm-5.3 [--retry]
Writes results/teacher_gold_<teacher>.json; --retry asks again only rows without an answer.
"""
import argparse
import json
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "laya_sidecar")]
from gold_gate import gold_rows, rule, score, wilson_lb  # noqa: E402
from laya_sidecar import POSTURE  # noqa: E402

STOP = ("rate_limited", "budget_unavailable", "credits_charged", "invalid_key", "model_not_found")


def ask_clef(situation, offered, call):
    question = {**POSTURE, "criteria": {p: POSTURE["criteria"][p] for p in offered}}
    res, headers = call("systemone", {"model": "clef", "state": situation, "questions": {"posture": question}})
    if float(headers.get("x-evren-credits-charged", 0)) > 0:
        raise SystemExit(f"stopped: credits charged {headers}")
    ans = res["answers"]["posture"]
    return ans.get("choice"), ans.get("confidence"), float(headers.get("x-evren-credits-remaining", "nan"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--teacher", required=True)
    ap.add_argument("--retry", action="store_true")
    a = ap.parse_args()
    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines() if line.strip()]
    gold = gold_rows(rows)
    path = HERE / "results" / f"teacher_gold_{a.teacher}.json"
    last = {(o["src"], o["line"]): o for o in json.loads(path.read_text("utf-8"))["rows"]} if a.retry else {}
    if a.teacher == "clef":
        from systemone_gate import call
    else:
        from luna_gate import replay  # puts ai/agent on sys.path
        import agent_runner
        assert agent_runner.DEV_PROVIDER == "evren" and agent_runner.MODEL_NAME == a.teacher
    out, credits = [], None
    for g in gold:
        prev = last.get((g["src"], g["line"]))
        if prev and prev["teacher"]:
            out.append(prev)
            continue
        t = time.perf_counter()
        o = {"src": g["src"], "line": g["line"], "luna": g["luna"], "rule": rule(g["situation"], g["offered"])}
        if a.teacher == "clef":
            choice, conf, remaining = ask_clef(g["situation"], g["offered"], call)
            if credits is not None and remaining < credits:
                raise SystemExit(f"stopped: credits fell {credits} -> {remaining}")
            credits = remaining
            o.update(teacher=choice, confidence=conf, error_code=None)
        else:
            _, res = replay({**rows[g["line"] - 1], "postures": g["offered"]})
            o.update(teacher=res.get("posture") if res["ok"] else None, error_code=res.get("error_code"))
        o["latency_ms"] = round(1000 * (time.perf_counter() - t), 1)
        out.append(o)
        print(json.dumps(o), flush=True)
        if a.teacher != "clef" and (res.get("error_code") in STOP or agent_runner._EVREN_CREDITS.get("halted")):
            # Keep what was answered so --retry resumes; unanswered gold rows are written as such.
            done = {(x["src"], x["line"]) for x in out}
            out += [last.get((g["src"], g["line"])) or {"src": g["src"], "line": g["line"], "luna": g["luna"],
                    "rule": rule(g["situation"], g["offered"]), "teacher": None, "error_code": "not_asked",
                    "latency_ms": 0.0} for g in gold if (g["src"], g["line"]) not in done]
            path.write_text(json.dumps({"summary": {"stopped": res.get("error_code")}, "rows": out}, indent=1) + "\n",
                            "utf-8")
            raise SystemExit(f"stopped: {res.get('error_code')} {dict(agent_runner._EVREN_CREDITS)}")
    preds = [(o["teacher"] or "none", "auto") for o in out]
    k = sum(o["teacher"] == o["luna"] for o in out)
    rule_k = sum(o["rule"] == o["luna"] for o in out)
    lat = sorted(o["latency_ms"] for o in out)
    summary = {"teacher": a.teacher, "answered": f"{sum(o['teacher'] is not None for o in out)}/{len(out)}",
               "agree": f"{k}/{len(out)}", "agree_lb": round(wilson_lb(k, len(out)), 3),
               "rule": f"{rule_k}/{len(out)}", "passed": k >= rule_k,
               "luna_to_teacher": score(preds, gold)["luna_to_pred"], "by_src": score(preds, gold)["by_src"],
               "p50_ms": lat[len(lat) // 2]}
    if a.teacher != "clef":
        summary["evren_credits_last"] = dict(agent_runner._EVREN_CREDITS)
    else:
        summary["evren_credits_remaining"] = credits
    path.write_text(json.dumps({"summary": summary, "rows": out}, indent=1) + "\n", "utf-8")
    print(json.dumps(summary, indent=1))


if __name__ == "__main__":
    main()
