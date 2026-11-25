"""
Knowledge base — NumerForge (Section 53-56)
Loads ai/rag/knowledge/ (the single source of truth) and serves it three ways, with no index and no build step:
  search()        entity match on names/aliases (Turkish suffixes tolerated), then BM25; whole records, never cut
  rule_summary()  compact rule table for the agent's fixed instruction prefix
  write_manifest() RAG_MANIFEST.md

Usage:
    python ai/rag/knowledge_base.py --manifest
    python ai/rag/knowledge_base.py "Süvariye karşı ne iyi?"
"""

import json
import math
import re
import sys
from functools import lru_cache
from pathlib import Path

KNOWLEDGE_DIR = Path(__file__).resolve().parent / "knowledge"
MANIFEST = Path(__file__).resolve().parent / "RAG_MANIFEST.md"

_FOLD = str.maketrans({"ı": "i", "İ": "i", "ş": "s", "Ş": "s", "ğ": "g", "Ğ": "g", "ü": "u", "Ü": "u",
                       "ö": "o", "Ö": "o", "ç": "c", "Ç": "c", "â": "a", "î": "i", "û": "u"})
# Case endings, plurals, possessives and common verb endings a name may carry ("süvariye", "kışlayı", "kazanırım").
_SUFFIXES = {"", "s", "es", "e", "a", "ye", "ya", "i", "yi", "u", "yu", "in", "nin", "un", "nun", "de", "da", "te",
             "ta", "den", "dan", "ten", "tan", "le", "la", "yle", "yla", "ler", "lar", "leri", "lari", "lerin",
             "larin", "lere", "lara", "ne", "na", "si", "su", "ni", "nu", "sin", "sun", "nden", "ndan",
             "ir", "ar", "er", "ur", "irim", "arim", "erim", "urum", "mak", "mek", "ma", "me", "abilir", "ebilir"}
_STOPWORDS = set("""a an and are as at be can do does for from how i in is it me my of on or should the to what when
where which who why with you your ne nasil bir ve mi mu icin ile bu su o ben benim neden hangi kac daha en cok
gibi ama veya ya da de ki iyi""".split())
_ALIAS_COMMENT = re.compile(r"<!--\s*aliases:(.*?)-->", re.S)


def fold(text: str) -> str:
    return (text or "").translate(_FOLD).lower()


def tokens(text: str) -> list[str]:
    return re.findall(r"[a-z0-9]+", fold(text))


@lru_cache(maxsize=1)
def records() -> tuple:
    """Every JSON record and every `## ` section of the markdown files, each with its searchable names."""
    out = []
    for path in sorted(KNOWLEDGE_DIR.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        for item in data if isinstance(data, list) else [data]:
            names = [n for n in [item.get("name"), item.get("key")] + item.get("aliases", []) if n]
            text = json.dumps(item, ensure_ascii=False)
            if item.get("weaknesses"):  # "counters" reads both ways; small models flip it, so spell out the direction
                text += (f"\n{item['name']} is strong against: {', '.join(item.get('counters') or ['-'])}. "
                         f"Best unit against {item['name']}: {', '.join(item['weaknesses'])}.")
            out.append({"id": item.get("id", path.stem), "type": item.get("type", "unknown"),
                        "source_file": path.name, "names": names, "data": item, "text": text})
    for path in sorted(KNOWLEDGE_DIR.glob("*.md")):
        for section in path.read_text(encoding="utf-8").split("\n## ")[1:]:
            title = section.split("\n", 1)[0].strip()
            aliases = [a.strip() for m in _ALIAS_COMMENT.findall(section) for a in m.split(",") if a.strip()]
            slug = "_".join(tokens(re.sub(r"\(.*?\)", "", title)))
            out.append({"id": f"{path.stem}_{slug}", "type": "rule", "source_file": path.name, "names": aliases,
                        "data": None, "text": "## " + _ALIAS_COMMENT.sub("", section).strip()})
    return tuple(out)


def _alias_matches(query_tokens: list[str], alias: str) -> list[int]:
    """Start positions where every alias token matches; tokens of 3+ letters may carry a known suffix."""
    want = tokens(alias)
    hits = []
    for i in range(len(query_tokens) - len(want) + 1):
        if all(q == w or (len(w) >= 3 and q.startswith(w) and q[len(w):] in _SUFFIXES)
               for q, w in zip(query_tokens[i:i + len(want)], want)):
            hits.append(i)
    return hits


def entity_matches(query: str) -> list[dict]:
    """Records named in the query, longest name first so "Siege Workshop" does not also count as "Siege"."""
    q = tokens(query)
    candidates = sorted(((len(tokens(name)), pos, rec) for rec in records() for name in rec["names"]
                         for pos in _alias_matches(q, name)), key=lambda c: (-c[0], c[1]))
    used, found = set(), []
    for length, pos, rec in candidates:
        span = set(range(pos, pos + length))
        if span & used:
            continue
        used |= span
        if rec not in found:
            found.append(rec)
    json_first = [r for r in found if r["data"] is not None] + [r for r in found if r["data"] is None]
    return json_first


@lru_cache(maxsize=1)
def _bm25_index():
    docs = [[t for t in tokens(r["text"]) if t not in _STOPWORDS] for r in records()]
    df = {}
    for d in docs:
        for t in set(d):
            df[t] = df.get(t, 0) + 1
    avg = sum(len(d) for d in docs) / max(len(docs), 1)
    return docs, df, avg


def bm25(query: str, k1: float = 1.2, b: float = 0.75) -> list[tuple[float, dict]]:
    docs, df, avg = _bm25_index()
    n = len(docs)
    q = [t for t in tokens(query) if t not in _STOPWORDS]
    scored = []
    for d, rec in zip(docs, records()):
        s = 0.0
        for t in q:
            tf = d.count(t)
            if tf:
                idf = math.log(1 + (n - df[t] + 0.5) / (df[t] + 0.5))
                s += idf * tf * (k1 + 1) / (tf + k1 * (1 - b + b * len(d) / avg))
        if s > 0:
            scored.append((s, rec))
    return sorted(scored, key=lambda x: -x[0])


def search(query: str, top_k: int = 3) -> list[dict]:
    """[{source_id, score, text}]: named entities first (score 1.0), then BM25 (scaled below 1)."""
    hits = [(1.0, r) for r in entity_matches(query)]
    ranked = bm25(query)
    best = ranked[0][0] if ranked else 1.0
    hits += [(round(0.9 * s / best, 3), r) for s, r in ranked]
    out, seen = [], set()
    for score, rec in hits:
        if rec["id"] in seen:
            continue
        seen.add(rec["id"])
        out.append({"source_id": rec["id"], "score": score, "text": rec["text"]})
        if len(out) == top_k:
            break
    return out


def _cost(c: dict) -> str:
    parts = [f"{v}{k[0].upper()}" for k, v in c.items() if v]
    return "/".join(parts) or "free"


def rule_summary() -> str:
    """Compact rule table built only from the knowledge files (agent's fixed, cacheable instruction prefix)."""
    by_type = {}
    for r in records():
        by_type.setdefault(r["type"], []).append(r["data"])
    lines = ["## Game rule summary (from ai/rag/knowledge; costs as F=food W=wood G=gold)", "",
             "Units: name | cost | pop | hp | dmg | armor | range | trained at | age | strong vs | weak vs"]
    for u in by_type.get("unit", []):
        lines.append(f"- {u['name']} | {_cost(u['cost'])} | {u['populationCost']} | {u['hp']} | {u['baseDamage']} | "
                     f"{u['armor']} | {u['attackRange']} | {u['trainedAt']} | {u['minAge']} | "
                     f"{', '.join(u['counters']) or '-'} | {', '.join(u['weaknesses']) or '-'}")
    # Spelled out: small models misread the strong/weak columns ("Spearman beats Archer").
    best = [f"against {c} → {u['name']}" for u in by_type.get("unit", []) for c in u["counters"] if c != "Buildings"]
    if best:
        lines.append("Best unit to train against an enemy type: " + "; ".join(best) + ".")
    lines += ["", "Buildings: name | cost | hp | age | needs | trains"]
    for b in by_type.get("building", []):
        lines.append(f"- {b['name']} | {_cost(b['cost'])} | {b['hp']} | {b['minAge']} | "
                     f"{', '.join(b.get('prerequisites') or []) or '-'} | {', '.join(b.get('produces') or []) or '-'}")
        if b['name'] == 'Farm':
            field_rules = {k: v for k, v in b.items() if k in
                           {'renewableFood', 'foodCapacity', 'reseedWood', 'reseedSeconds', 'maxGatherers', 'gatherYield'}}
            lines.append("Farm field rules (buildings.json): " + json.dumps(field_rules, ensure_ascii=False))
    lines += ["", "Ages and technologies: key | cost | age | needs | unlocks / effect"]
    for t in by_type.get("age", []) + by_type.get("technology", []):
        unlocks = t.get("unlocksUnits", []) + t.get("unlocksBuildings", []) + t.get("unlocksOperations", [])
        lines.append(f"- {t['key']} | {_cost(t['cost'])} | {t['age']} | {', '.join(t.get('prerequisites') or []) or '-'}"
                     f" | {', '.join(unlocks) or t.get('effect', '-')}")
    lines += ["", "Operations (Numeric Adept): name | essence | age | target | N range | cooldown s"]
    for o in by_type.get("operation", []):
        n = f"{o['paramMin']}-{o['paramMax']}" if o.get("paramMax") else "-"
        lines.append(f"- {o['name']} | {o['essenceCost']} | {o['age']} | {o['target']} | {n} | {o['cooldown']}")
    if by_type.get("macro"):
        lines += ["", "Goal macros (action GOAL with this `goal`; the game picks units, target and tile): name | effect"]
        lines += [f"- {m['name']} | {m['description'].removeprefix('Goal macro: ')}" for m in by_type["macro"]]
    weather = next((r["data"].get("weatherEffects") for r in records() if r["id"] == "game_constants_v1"), None)
    if weather:
        lines += ["", "Weather in the Contested Center (multipliers; Clear = 1.0):"]
        for effects in weather:
            changed = {k: v for k, v in effects.items() if k != "weather" and v != 1.0}
            if changed:
                lines.append(f"- {effects['weather']}: " + ", ".join(f"{k} {v}" for k, v in changed.items()))
    return "\n".join(lines)


def write_manifest() -> None:
    by_type = {}
    for r in records():
        by_type.setdefault((r["type"], r["source_file"]), []).append(r["id"])
    rows = "\n".join(f"| {t} | `{f}` | {len(ids)} |" for (t, f), ids in sorted(by_type.items()))
    lists = "\n\n".join(f"## {t} ({f})\n\n" + ", ".join(f"`{i}`" for i in sorted(ids))
                        for (t, f), ids in sorted(by_type.items()))
    MANIFEST.write_text(f"""# RAG Manifest — NumerForge

Generated by `python ai/rag/knowledge_base.py --manifest` from `ai/rag/knowledge/` ({len(records())} records).
Retrieval: name/alias match (Turkish suffixes tolerated) then BM25; no vector index, no build step, whole records.
Audit minimum: ≥6 units, ≥4 technologies, ≥5 rules.

| Type | Source | Records |
|---|---|---:|
{rows}

{lists}
""", encoding="utf-8")


if __name__ == "__main__":
    if sys.argv[1:] == ["--manifest"]:
        write_manifest()
        print(f"Wrote {MANIFEST}")
    else:
        for hit in search(" ".join(sys.argv[1:]) or "What counters Cavalry?", 5):
            print(hit["score"], hit["source_id"], hit["text"][:100].replace("\n", " "))
