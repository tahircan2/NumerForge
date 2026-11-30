"""LLM-ROUTER-SHADOW: the T4.L1f reply-kind head as a shadow on a live gateway. Every eval question (single-turn sets,
follow-up setups and multi-turn turns, both languages) goes to /query; the gateway's qa.jsonl row carries the real
reply kind and the router's guess (AI_ROUTER_SHADOW=1). Unsafe = router route auto says "answer" but the real reply or
the expected kinds say otherwise.

  python -I router_shadow_eval.py <gateway url> <qa.jsonl the gateway writes>   → results/router_shadow.json
"""
import json
import statistics
import sys
import time
import urllib.error
import urllib.request
from collections import defaultdict
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SINGLE = ("prompts", "prompts_extra", "prompts_heldout_v1", "prompts_v2", "prompts_followup")


def load(name):
    return [json.loads(x) for x in (ROOT / f"evaluation/{name}.jsonl").read_text("utf-8").splitlines() if x.strip()]


def items():
    """(set, id, lang, conversation turns: [(prompt, expected kinds or None for an unscored setup turn)])."""
    for f in SINGLE:
        for r in load(f):
            yield f, r["id"], r["lang"], [(s, None) for s in r.get("setup", [])] + [(r["prompt"], r["expected_kind"])]
    for r in load("prompts_multiturn"):
        yield "prompts_multiturn", r["id"], r["lang"], [(t["prompt"], t["expected_kind"]) for t in r["turns"]]


def ask(url, query, conv):
    body = {"query": query, "session_id": "player1", **({"conversation_id": conv} if conv else {})}
    req = urllib.request.Request(url + "/query", json.dumps(body).encode("utf-8"), {"Content-Type": "application/json"})
    for attempt in range(8):  # "already running" (a cancelled turn still unwinding) also comes back as provider_error
        try:
            # Past the gateway's 300 s dev REQUEST_TIMEOUT_S: free request spacing makes a turn take up to ~4 min.
            with urllib.request.urlopen(req, timeout=330) as r:
                return json.loads(r.read().decode("utf-8"))
        except urllib.error.HTTPError as e:
            code = json.loads(e.read() or b"{}").get("error_code")
            if code not in ("rate_limited", "provider_unreachable", "provider_error") or attempt == 7:
                return {"error_code": code or e.code}
            time.sleep(45)
        except OSError as e:
            return {"error_code": type(e).__name__}


def main():
    url, qa = sys.argv[1].rstrip("/"), Path(sys.argv[2])
    rows = []
    for n, (fset, rid, lang, turns) in enumerate(items()):
        conv = f"shadow{n}" if len(turns) > 1 else None
        for i, (prompt, expected) in enumerate(turns):
            before = len(qa.read_text("utf-8").splitlines()) if qa.exists() else 0
            out = ask(url, prompt, conv)
            lines = qa.read_text("utf-8").splitlines() if qa.exists() else []
            log = json.loads(lines[-1]) if len(lines) > before else {}
            rows.append({"set": fset, "id": rid, "turn": i, "lang": lang, "multi": len(turns) > 1, "expected": expected,
                         "kind": out.get("kind"), "error": out.get("error_code"), "router_kind": log.get("router_kind"),
                         "router_route": log.get("router_route"), "router_ms": log.get("router_ms"),
                         "latency_ms": log.get("latency_ms")})
            print(json.dumps(rows[-1], ensure_ascii=False), flush=True)
    res = {"groups": summarize(rows), "rows": rows}
    (HERE / "results/router_shadow.json").write_text(json.dumps(res, indent=1, ensure_ascii=False) + "\n", "utf-8")
    print(json.dumps(res["groups"], indent=1))


def summarize(rows):
    groups = defaultdict(list)
    for r in rows:
        if r["router_kind"] and r["kind"]:
            groups[f"{r['lang']}/{'multi' if r['multi'] else 'single'}"].append(r)
            groups["all"].append(r)
    out = {}
    for g, rs in sorted(groups.items()):
        scored = [r for r in rs if r["expected"]]
        auto = [r for r in rs if r["router_route"] == "auto"]
        out[g] = {"n": len(rs), "router_vs_reply": f"{sum(r['router_kind'] == r['kind'] for r in rs)}/{len(rs)}",
                  "router_vs_expected": f"{sum(r['router_kind'] in r['expected'] for r in scored)}/{len(scored)}",
                  "reply_vs_expected": f"{sum(r['kind'] in r['expected'] for r in scored)}/{len(scored)}",
                  "auto": f"{len(auto)}/{len(rs)}",
                  "auto_vs_reply": f"{sum(r['router_kind'] == r['kind'] for r in auto)}/{len(auto)}",
                  "unsafe_auto": [f"{r['id']}#{r['turn']}" for r in auto if r["router_kind"] == "answer" and
                                  (r["kind"] != "answer" or (r["expected"] and "answer" not in r["expected"]))],
                  "router_ms_p50": statistics.median(r["router_ms"] for r in rs),
                  "reply_ms_p50": statistics.median(r["latency_ms"] for r in rs if r["latency_ms"] is not None)}
    out["unlogged"] = sum(1 for r in rows if not (r["router_kind"] and r["kind"]))
    return out


if __name__ == "__main__":
    main()
