"""LLM-T4.L0: does a Laya agent (fitted, as in the gate) on the GPU disturb the game? Runs the game's visual benchmark while the
agent decides one posture every --every seconds, then reports frame times next to the decision latencies.

  python gpu_share.py --exe <NumerForge.exe> --out <dir> [--every 30] [--seconds 90] [--baseline]

--baseline runs the same benchmark without Laya. Writes results/gpu_share[_baseline].json; the benchmark's
own JSON and log stay in --out (outside the repo).
"""
import argparse
import json
import subprocess
import time
from pathlib import Path

from run_spike import QUESTIONS, ROWS, pct

HERE = Path(__file__).resolve().parent


def gpu_used_mb():
    out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                         capture_output=True, text=True, check=True).stdout
    return int(out.split()[0])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--every", type=float, default=30)
    ap.add_argument("--seconds", type=int, default=90)
    ap.add_argument("--baseline", action="store_true")
    a = ap.parse_args()
    out_dir = Path(a.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    tag = "baseline" if a.baseline else f"laya_e{a.every:g}"
    res = {"mode": tag, "every_s": a.every, "gpu_used_before_mb": gpu_used_mb()}
    learner = None
    if not a.baseline:
        import laya
        import torch

        rows = [r for r in ROWS if r["split"] in ("fit", "calibrate")]
        learner = laya.Agent(device="cuda")  # the gate candidate: Agent.fit on the derived text
        learner.fit([{"state": r["derived"], "gold": {q: r[q] for q in QUESTIONS}} for r in rows], questions=QUESTIONS)
        learner.predict(ROWS[0]["derived"], {"posture": QUESTIONS["posture"]})  # warm-up outside the window
        res["gpu_used_laya_resident_mb"] = gpu_used_mb()
    bench = out_dir / f"bench_{tag}.json"
    cmd = [a.exe, "-visualbench", "-bench-match", "-bench-map", "small", "-bench-seconds", str(a.seconds),
           "-bench-quality", "5", "-fps", "60", "-bench-output", str(bench), "-logFile", str(out_dir / f"bench_{tag}.log")]
    game = subprocess.Popen(cmd, cwd=str(Path(a.exe).parent))
    ms, peak, i = [], 0, 0
    next_at = time.time() + a.every
    while game.poll() is None:
        peak = max(peak, gpu_used_mb())
        if learner is not None and time.time() >= next_at:
            row = ROWS[i % len(ROWS)]
            t = time.perf_counter()
            learner.predict(row["derived"], {"posture": QUESTIONS["posture"]})
            ms.append(round(1000 * (time.perf_counter() - t), 1))
            i, next_at = i + 1, next_at + a.every
        time.sleep(1)
    res.update(game_exit=game.returncode, gpu_used_peak_mb=peak, decisions_ms=ms,
               decision_p50_ms=pct(ms, 50), bench=json.loads(bench.read_text("utf-8")) if bench.exists() else None)
    if learner is not None:
        res["torch_vram_peak_mb"] = round(torch.cuda.max_memory_allocated() / 2**20)
    out = HERE / "results" / f"gpu_share_{tag}.json"
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(res, indent=1) + "\n", "utf-8")
    print(json.dumps({k: v for k, v in res.items() if k != "bench"}, indent=1))


if __name__ == "__main__":
    main()
