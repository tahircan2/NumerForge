"""LLM-T4.L0: can `laya` pick the LLM Komutan bot's posture? Free, local; runs in its own venv, never in ai/.

  python -I run_spike.py classic|agent|learner [--device cpu|cuda] [--variant state|derived]

classic: the English encoder (convaiinnovations/laya), zero-shot. agent: laya.Agent() (0.8B reader),
zero-shot, then Agent.fit + calibrate on the fit+calibrate rows. learner: laya.Learner fitted on the fit rows,
calibrated on the calibrate rows, routed by an Escalator (line="calibrated", no audit, a teacher that never
answers, so nothing is learned during the test). Writes results/<engine>_<device>_<variant>.json.
"""
import argparse
import json
import statistics
import time
from pathlib import Path

import psutil

HERE = Path(__file__).resolve().parent
ROWS = [json.loads(line) for line in (HERE / "situations.jsonl").read_text("utf-8").splitlines()]
COUNTERS = "Spearman counters Cavalry, Archer counters Spearman, Cavalry counters Archer."
QUESTIONS = {
    "posture": {
        "type": "choice",
        "instructions": "The state is a real-time strategy bot's own fog-limited situation. Which posture should "
                        "the bot play for the next half minute?",
        "criteria": {
            "Boom": "Economy first: workers are below workerTarget. Trains workers, advances age and researches; "
                    "does not attack. Weaker when the seen enemy army is larger than the own army.",
            "Rush": "Early raid: still age 1 and under 5 minutes, with little or no seen enemy army. Fewer "
                    "workers, cheap army, attacks.",
            "Timing": "Timing attack: age 2 or higher, or the own army has reached waveSize. Masses a mixed "
                      "army and attacks; the bigger the army, the better.",
            "Tech": "Technology: below age 3 with a large bank (food + wood + gold above 600). Researches and "
                    "advances age, then attacks.",
            "Defend": "Defence: the seen enemy army clearly outnumbers the own army (more than 1.5 times it "
                      "plus 2). No attack, age-up or research.",
        },
    },
    "focus": {
        "type": "choice",
        "instructions": "Which unit type should the bot mass now to counter the enemy it expects? " + COUNTERS,
        "criteria": {
            "Spearman": "The most seen enemy type is Cavalry (a seen Stable counts as one Cavalry).",
            "Archer": "The most seen enemy type is Spearman (a seen Barracks counts as one Spearman).",
            "Cavalry": "The most seen enemy type is Archer (a seen ArcheryRange counts as one Archer).",
            "auto": "No enemy army or production building seen, or the most seen type is Scout, Siege or "
                    "NumericAdept, which nothing counters.",
        },
    },
}


def pct(xs, p):
    xs = sorted(xs)
    return round(xs[min(len(xs) - 1, int(round(p / 100 * (len(xs) - 1))))], 1) if xs else None


def mem(device):
    info = psutil.Process().memory_info()
    out = {"rss_mb": round(info.rss / 2**20), "peak_wset_mb": round(getattr(info, "peak_wset", 0) / 2**20)}
    if device == "cuda":
        import torch
        out["vram_peak_mb"] = round(torch.cuda.max_memory_allocated() / 2**20)
        out["vram_reserved_mb"] = round(torch.cuda.max_memory_reserved() / 2**20)
    return out


def score(rows, preds, auto=None):
    """Accuracy per question; with `auto` (row id -> {q: bool}), also the auto share and accuracy inside it."""
    out = {}
    for q in QUESTIONS:
        right = [preds[r["id"]][q] == r[q] for r in rows]
        res = {"n": len(rows), "accuracy": round(sum(right) / len(rows), 3)}
        if auto is not None:
            sub = [ok for r, ok in zip(rows, right, strict=True) if auto[r["id"]][q]]
            res.update(auto_share=round(len(sub) / len(rows), 3), auto_n=len(sub),
                       auto_accuracy=round(sum(sub) / len(sub), 3) if sub else None)
        out[q] = res
    return out


def timed(fn, rows, text, questions=QUESTIONS):
    """Run fn(text, questions) per row; the first call is reported apart (warm-up), not in P50/P95."""
    outs, ms = {}, []
    for r in rows:
        t = time.perf_counter()
        outs[r["id"]] = fn(r[text], questions)
        ms.append(1000 * (time.perf_counter() - t))
    rest = ms[1:]
    return outs, {"first_ms": round(ms[0], 1), "p50_ms": pct(rest, 50), "p95_ms": pct(rest, 95),
                  "mean_ms": round(statistics.mean(rest), 1), "calls": len(rest)}


def answers_of(out):
    return out.get("answers", out)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("engine", choices=["classic", "agent", "learner"])
    ap.add_argument("--device", default="cpu", choices=["cpu", "cuda"])
    ap.add_argument("--variant", default="state", choices=["state", "derived"])
    ap.add_argument("--threads", type=int, default=0, help="CPU torch threads (0: torch default)")
    ap.add_argument("--data", default="situations.jsonl", help="rows file next to this script")
    ap.add_argument("--latency-only", type=int, default=0, metavar="N",
                    help="classic/agent: only cold load, memory and posture latency on N test rows (accuracy does not "
                         "depend on the device, so the slow CPU pass skips it)")
    a = ap.parse_args()
    import laya

    if a.threads:
        import torch
        torch.set_num_threads(a.threads)
    global ROWS
    ROWS = [json.loads(line) for line in (HERE / a.data).read_text("utf-8").splitlines()]

    text = a.variant
    split = {s: [r for r in ROWS if r["split"] == s] for s in ("fit", "calibrate", "test")}
    posture_only = {"posture": QUESTIONS["posture"]}
    res = {"engine": a.engine, "device": a.device, "variant": a.variant, "laya": laya.__version__,
           "rows": {s: len(v) for s, v in split.items()}}
    t0 = time.perf_counter()

    if a.latency_only and a.engine != "learner":
        agent = laya.Agent("convaiinnovations/laya", device=a.device) if a.engine == "classic" else laya.Agent(device=a.device)
        res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        res["mem_after_load"] = mem(a.device)
        _, res["latency_posture"] = timed(agent.predict, split["test"][:a.latency_only], text, posture_only)
        a.engine += "-latency"

    elif a.engine == "classic":
        agent = laya.Agent("convaiinnovations/laya", device=a.device)
        res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        res["mem_after_load"] = mem(a.device)
        outs, res["latency_both"] = timed(agent.predict, ROWS, text)
        _, res["latency_posture"] = timed(agent.predict, split["test"], text, posture_only)
        preds = {i: {q: v["choice"] for q, v in answers_of(o).items()} for i, o in outs.items()}
        res["zero_shot_all"] = score(ROWS, preds)
        res["zero_shot_test"] = score(split["test"], preds)
        res["route"] = "not returned by the classic encoder"
        res["sample_answer"] = answers_of(outs[ROWS[0]["id"]])

    elif a.engine == "agent":
        agent = laya.Agent(device=a.device)
        res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        res["mem_after_load"] = mem(a.device)
        outs, res["latency_both"] = timed(agent.predict, ROWS, text)
        _, res["latency_posture"] = timed(agent.predict, split["test"], text, posture_only)
        preds = {i: {q: v["choice"] for q, v in answers_of(o).items()} for i, o in outs.items()}
        auto = {i: {q: v.get("route") == "auto" for q, v in answers_of(o).items()} for i, o in outs.items()}
        res["zero_shot_all"] = score(ROWS, preds, auto)
        res["zero_shot_test"] = score(split["test"], preds, auto)
        res["sample_answer"] = answers_of(outs[ROWS[0]["id"]])
        t = time.perf_counter()
        report = agent.fit([{"state": r[text], "gold": {q: r[q] for q in QUESTIONS}}
                            for r in split["fit"] + split["calibrate"]], questions=QUESTIONS)
        res["fit_s"] = round(time.perf_counter() - t, 1)
        res["fit_report"] = json.loads(json.dumps(report, default=str))
        outs, res["latency_fitted"] = timed(agent.predict, split["test"], text)
        preds = {i: {q: v["choice"] for q, v in answers_of(o).items()} for i, o in outs.items()}
        auto = {i: {q: v.get("route") == "auto" for q, v in answers_of(o).items()} for i, o in outs.items()}
        res["fitted_test"] = score(split["test"], preds, auto)
        res["fitted_sample_answer"] = answers_of(outs[split["test"][0]["id"]])

    else:
        learner = laya.Learner(QUESTIONS, examples=[(r[text], {q: r[q] for q in QUESTIONS}) for r in split["fit"]],
                               device=a.device, auto=False, cache=0)  # game states never repeat; no cache hits
        res["cold_load_s"] = round(time.perf_counter() - t0, 1)
        res["mem_after_load"] = mem(a.device)
        res["heads"] = {q: {k: h.get(k) for k in ("cv", "engine", "cv_balanced", "engine_balanced", "usable", "rows")}
                        for q, h in learner.heads.items() if h}
        t = time.perf_counter()
        res["calibration"] = json.loads(json.dumps(
            learner.calibrate([(r[text], {q: r[q] for q in QUESTIONS}) for r in split["calibrate"]]), default=str))
        res["calibrate_s"] = round(time.perf_counter() - t, 1)
        esc = laya.Escalator(learner, teacher=lambda _t, _q: None, line="calibrated", audit=0.0)
        outs, res["latency_both"] = timed(lambda s, qs: esc.decide(s), split["test"], text)
        _, res["latency_posture"] = timed(lambda s, qs: learner.decide(s, ["posture"]), split["test"], text)
        preds = {i: {q: v["answer"] for q, v in answers_of(o).items()} for i, o in outs.items()}
        auto = {i: {q: "escalated" not in v for q, v in answers_of(o).items()} for i, o in outs.items()}
        res["test"] = score(split["test"], preds, auto)
        res["escalator"] = json.loads(json.dumps(esc.report(), default=str)) if hasattr(esc, "report") else None
        res["sample_answer"] = answers_of(outs[split["test"][0]["id"]])
        learner.close()

    res["mem_end"] = mem(a.device)
    res["total_s"] = round(time.perf_counter() - t0, 1)
    suffix = ("" if a.data == "situations.jsonl" else "_" + Path(a.data).stem) + (f"_t{a.threads}" if a.threads else "")
    res["threads"] = a.threads
    res["data"] = a.data
    out = HERE / "results" / f"{a.engine}_{a.device}_{a.variant}{suffix}.json"
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(res, indent=1, default=str) + "\n", "utf-8")
    keys = ("zero_shot_all", "zero_shot_test", "fitted_test", "test", "latency_both", "latency_posture",
            "cold_load_s", "mem_end")
    print(json.dumps({k: res[k] for k in keys if k in res}, indent=1))


if __name__ == "__main__":
    main()
