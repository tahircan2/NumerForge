# T4.L1 acceptance arena summary: win/loss from metrics.jsonl, Laya/LLM/fallback shares and latency from strategy log.
import json, sys, statistics as st
runs, metrics, strat = sys.argv[1:4]; runs = runs.split(",")
m = [json.loads(l) for l in open(metrics, encoding='utf-8') if any(f'"runId":"{x}"' in l for x in runs)]
for r in m:
    print(r["seed"], r["winner"], r["reason"], round(r["elapsedSeconds"]), r["player1"]["difficulty"], r["player2"]["difficulty"])
rows = [json.loads(l) for l in open(strat, encoding="utf-8")]
rows = [r for r in rows if (r.get("trace") or {}).get("runId") in runs]
def res(r): return r.get("result", r)
laya = [r for r in rows if r.get("model") == "laya"]
fail = [r for r in rows if r.get("error_code")]
llm = [r for r in rows if r.get("model") not in ("laya", None) and not r.get("error_code")]
def pct(v, q): v = sorted(v); return round(v[min(len(v) - 1, int(q * len(v)))]) if v else None
lat = [r["latency_ms"] for r in rows if r.get("latency_ms") is not None]
print(f"rows {len(rows)} laya {len(laya)} ({len(laya)/max(1,len(rows)):.1%}) llm_ok {len(llm)} fallback {len(fail)} ({len(fail)/max(1,len(rows)):.1%})")
print("errors", {c: sum(r.get("error_code") == c for r in fail) for c in {r.get('error_code') for r in fail}})
print("P50/P95 all", pct(lat, .5), pct(lat, .95), "laya", pct([r["latency_ms"] for r in laya], .5), pct([r["latency_ms"] for r in laya], .95),
      "llm", pct([r["latency_ms"] for r in llm if r.get("latency_ms")], .5), pct([r["latency_ms"] for r in llm if r.get("latency_ms")], .95))
from collections import Counter
print("postures laya", Counter(r["posture"] for r in laya), "llm", Counter(r.get("posture") for r in llm))
per = Counter((r["trace"]["runId"][-4:], r["trace"].get("seed")) for r in llm); print("llm calls/match", dict(per))
