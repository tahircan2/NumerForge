"""Zero-shot Evren decision models (Clef, laya) on the 18 luna posture decisions of results/luna_gate.json (LLM-T4.L1d).
POST /v1/systemone with the sidecar's typed posture question (criteria limited to the offered postures); no training.
Measures agreement k/18, coverage/accuracy above confidence thresholds, latency. Stops on any credit charge.

  EVREN_API_KEY=... uv run --project ai python ai/experiments/laya_spike/systemone_gate.py <strategy.jsonl> --model clef
"""
import argparse
import json
import os
import ssl
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1] / "laya_sidecar"))
from laya_sidecar import POSTURE, describe  # noqa: E402

URL = "https://evren-llmapi.ssyz.org.tr/v1/"
CTX = ssl.create_default_context()  # TÜBİTAK Kamu SM root: Windows store, not certifi.


def call(path, body=None):
    req = urllib.request.Request(URL + path, json.dumps(body).encode() if body else None,
                                 {"Authorization": "Bearer " + os.environ["EVREN_API_KEY"],
                                  "Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60, context=CTX) as r:
        return json.load(r), {k.lower(): v for k, v in r.headers.items() if k.lower().startswith("x-evren")}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--model", default="clef")
    ap.add_argument("--state", choices=["text", "json"], default="text", help="sidecar summary or the raw situation")
    a = ap.parse_args()
    card, _ = call(f"models/{a.model}")
    prices = [v for k, v in card["pricing"].items() if k.endswith("_price")]
    if not prices or any(float(p) for p in prices):
        raise SystemExit(f"stopped: {a.model} not listed as free: {card['pricing']}")
    rows = [json.loads(line) for line in Path(a.log).read_text("utf-8").splitlines()]
    gate = [g for g in json.loads((HERE / "results/luna_gate.json").read_text("utf-8"))["rows"] if g["mistral"]]
    out, credits = [], None
    for g in gate:
        r = rows[g["line"] - 1]
        question = {**POSTURE, "criteria": {p: POSTURE["criteria"][p] for p in r["postures"]}}
        state = describe(r["situation"]) if a.state == "text" else r["situation"]
        start = time.perf_counter()
        try:
            res, headers = call("systemone", {"model": a.model, "state": state, "questions": {"posture": question}})
        except urllib.error.HTTPError as e:
            raise SystemExit(f"stopped: line {g['line']} HTTP {e.code} {e.read()[:300]!r}")
        ms = round(1000 * (time.perf_counter() - start), 1)
        remaining = float(headers.get("x-evren-credits-remaining", "nan"))
        if float(headers.get("x-evren-credits-charged", 0)) > 0 or (credits is not None and remaining < credits):
            raise SystemExit(f"stopped: credits charged {headers}")
        credits = remaining if credits is None else credits
        ans = res["answers"]["posture"]
        o = {"line": g["line"], "luna": g["luna"], "choice": ans.get("choice"),
             "confidence": ans.get("answer_confidence", ans.get("confidence")), "route": ans.get("route"),
             "latency_ms": ms, "raw": ans}
        out.append(o)
        print(json.dumps({k: v for k, v in o.items() if k != "raw"}), flush=True)
    hits = sum(o["choice"] == o["luna"] for o in out)
    curve = []
    for t in (0.0, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9):
        kept = [o for o in out if isinstance(o["confidence"], (int, float)) and o["confidence"] >= t]
        curve.append({"threshold": t, "coverage": f"{len(kept)}/{len(out)}",
                      "correct": f"{sum(o['choice'] == o['luna'] for o in kept)}/{len(kept)}"})
    lat = sorted(o["latency_ms"] for o in out)
    summary = {"model": a.model, "state": a.state, "agree": f"{hits}/{len(out)}", "passed": hits >= 14,
               "confidence_curve": curve, "latency_p50_ms": lat[len(lat) // 2],
               "latency_p95_ms": lat[min(len(lat) - 1, round(0.95 * (len(lat) - 1)))],
               "credits_remaining": credits, "source_model": card.get("source_model"), "license": card.get("license")}
    (HERE / "results" / f"systemone_{a.model}_{a.state}.json").write_text(
        json.dumps({"summary": summary, "rows": out}, indent=1, ensure_ascii=False) + "\n", "utf-8")
    print(json.dumps(summary, indent=1))


if __name__ == "__main__":
    main()
