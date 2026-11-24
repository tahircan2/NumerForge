"""LLM-T4.L0: localhost HTTP latency of `laya-serve` (classic English encoder) on the posture question.

  python -I serve_latency.py [--device cpu|cuda] [--variant state|derived] [--port 8790]

Starts laya-serve itself (LAYA_MODELS=english, preloaded, 127.0.0.1 only), times the cold start until
/health answers, sends every test row once as POST /v1/systemone, then stops the server.
Writes results/serve_<device>_<variant>.json.
"""
import argparse
import json
import os
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

from run_spike import QUESTIONS, ROWS, pct

HERE = Path(__file__).resolve().parent


def call(url, body=None, timeout=60):
    req = urllib.request.Request(url, data=None if body is None else json.dumps(body).encode(),
                                 headers={"content-type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return json.loads(r.read())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--device", default="cpu", choices=["cpu", "cuda"])
    ap.add_argument("--variant", default="state", choices=["state", "derived"])
    ap.add_argument("--port", type=int, default=8790)
    a = ap.parse_args()
    base = f"http://127.0.0.1:{a.port}"
    env = dict(os.environ, LAYA_HOST="127.0.0.1", LAYA_PORT=str(a.port), LAYA_MODELS="english",
               LAYA_DEFAULT_MODEL="english", LAYA_DEVICE=a.device, LAYA_PRELOAD="1", LAYA_LOG_LEVEL="warning")
    exe = Path(sys.executable).with_name("laya-serve.exe")
    t0 = time.perf_counter()
    server = subprocess.Popen([str(exe)], env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        while True:
            if server.poll() is not None:
                raise SystemExit(f"laya-serve exited with {server.returncode}")
            try:
                health = call(base + "/health", timeout=2)
                break
            except OSError:
                time.sleep(0.5)
        cold = time.perf_counter() - t0
        test = [r for r in ROWS if r["split"] == "test"]
        q = {"posture": QUESTIONS["posture"]}
        ms, right = [], 0
        for r in test:
            t = time.perf_counter()
            out = call(base + "/v1/systemone", {"state": r[a.variant], "questions": q})
            ms.append(1000 * (time.perf_counter() - t))
            right += out["answers"]["posture"]["choice"] == r["posture"]
        rest = ms[1:]
        res = {"device": a.device, "variant": a.variant, "cold_start_s": round(cold, 1), "health": health,
               "first_ms": round(ms[0], 1), "p50_ms": pct(rest, 50), "p95_ms": pct(rest, 95), "calls": len(rest),
               "posture_accuracy_test": round(right / len(test), 3)}
    finally:
        server.terminate()
        server.wait(timeout=30)
    out = HERE / "results" / f"serve_{a.device}_{a.variant}.json"
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(res, indent=1) + "\n", "utf-8")
    print(json.dumps({k: v for k, v in res.items() if k != "health"}, indent=1))


if __name__ == "__main__":
    main()
