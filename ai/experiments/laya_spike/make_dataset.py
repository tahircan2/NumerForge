"""LLM-T4.L0: synthetic bot situations in the /strategy input shape, labelled by the rule strategist.

No (situation, LLM directive) pair was ever logged (AI_STRATEGY_LOG only exists in arena runs and no
strategy.jsonl survives), so the labels come from SoloBotController.ChoosePosture (posture, argmax without
the 1.15 switch hysteresis) and MostSeenEnemy + units.json counters (focus). Invest has no rule label.
Run: uv run --no-project python ai/experiments/laya_spike/make_dataset.py [per-label rows, default 24]
"""
import json
import random
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
PER_LABEL = int(sys.argv[1]) if __name__ == "__main__" and len(sys.argv) > 1 else 24
OUT = Path(__file__).with_name("situations.jsonl" if PER_LABEL == 24 else f"situations_{PER_LABEL * 5}.jsonl")
PROFILE = next(d for d in json.loads((ROOT / "ai/bot/bot_profiles.json").read_text("utf-8"))["difficulties"]
               if d.get("llmStrategist"))
UNITS = {u["name"]: u for u in json.loads((ROOT / "ai/rag/knowledge/units.json").read_text("utf-8"))}
TECH = json.loads((ROOT / "ai/rag/knowledge/technologies.json").read_text("utf-8"))
TECH = TECH.get("technologies", TECH) if isinstance(TECH, dict) else TECH
PROOFS_TO_WIN = json.loads((ROOT / "ai/rag/knowledge/game_constants.json").read_text("utf-8"))["obeliskProof"]["proofsToWin"]
POP_CAP = {t["age"]: t["populationCap"] for t in TECH if t.get("populationCap")}
POSTURES = PROFILE["postures"]  # order matters: ties go to the first, as in ChoosePosture
WAVE, WORKER_TARGET = PROFILE["waveSize"], PROFILE["workerTarget"]
ARMY_TYPES = ["Spearman", "Archer", "Cavalry", "Scout", "Siege", "NumericAdept"]
BUILDING_UNIT = {u["trainedAt"]: n for n, u in UNITS.items() if n not in ("Worker", "Scout")}
MARGIN = 1.05


def outnumbered(own, enemy):
    return enemy > own * 1.5 + 2


def posture_scores(s):
    """ChoosePosture with threatCount 0 (the LLM is only asked with no threat at the base)."""
    own, enemy, wb = s["army"], s["_enemyArmy"], s["workerTarget"]
    bank = s["food"] + s["wood"] + s["gold"]
    boom = (1 + (wb - s["workers"]) / wb if s["workers"] < wb else 0.4) * (0.5 if enemy > own else 1)
    return {
        "Boom": boom,
        "Rush": 1.2 - 0.1 * enemy if s["age"] == 1 and s["minutes"] < 5 else 0.2,
        "Timing": 1 + 0.5 * own / max(1, WAVE) if s["age"] >= 2 or own >= WAVE else 0.4,
        "Tech": 1.3 if s["age"] < 3 and bank > 600 else 0.5,
        "Defend": 1.2 if outnumbered(own, enemy) else 0.1,
    }


def rule_posture(s):
    scores = posture_scores(s)
    best = max(POSTURES, key=lambda p: (scores[p], -POSTURES.index(p)))
    second = max(v for p, v in scores.items() if p != best)
    return best, scores[best] / max(second, 1e-9)


def rule_focus(counts):
    """MostSeenEnemy (sightings + one per production building) -> the unit that counters it, else auto."""
    if not counts:
        return "auto"
    enemy = max(counts, key=counts.get)
    return next((n for n, u in UNITS.items() if enemy in u["counters"]), "auto")


def situation(rng):
    age = rng.choices([1, 2, 3], [5, 4, 2])[0]
    minutes = round(rng.uniform(0.5, 7) if age == 1 else rng.uniform(5, 16) if age == 2 else rng.uniform(10, 25), 1)
    max_pop = POP_CAP[age] + 5 * rng.randint(0, 3 + 2 * age)
    wb = round(WORKER_TARGET * max_pop / POP_CAP[1])
    workers = rng.randint(3, wb + 4)
    army = rng.choice([0, 0, rng.randint(1, 6), rng.randint(3, 12), rng.randint(6, 20)])
    seen = {t: rng.randint(1, 9) for t in rng.sample(ARMY_TYPES[:3], rng.randint(0, 3))}
    if rng.random() < 0.25:
        seen[rng.choice(ARMY_TYPES[3:])] = rng.randint(1, 3)
    buildings = {b: 1 for b in rng.sample(["Barracks", "ArcheryRange", "Stable", "SiegeWorkshop"], rng.randint(0, 2))}
    counts = dict(seen)
    for b in buildings:
        counts[BUILDING_UNIT[b]] = counts.get(BUILDING_UNIT[b], 0) + 1
    if counts and list(counts.values()).count(max(counts.values())) > 1:
        return None  # MostSeenEnemy breaks ties by dictionary order; keep the focus label unambiguous
    own = {}
    for _ in range(army):
        t = rng.choice(["Spearman", "Spearman", "Archer", "Cavalry"])
        own[t] = own.get(t, 0) + 1
    attacks = rng.randint(0, 4) if minutes > 6 else 0
    s = {
        "minutes": minutes, "age": age,
        "food": rng.randint(0, 900), "wood": rng.randint(0, 700), "gold": rng.randint(0, 600),
        "population": min(max_pop, workers + army), "maxPopulation": max_pop, "workers": workers,
        "idleWorkers": rng.randint(0, 2), "army": army, "armyHpPercent": rng.randint(55, 100) if army else 100,
        "waveSize": WAVE, "attacksSoFar": attacks, "workerTarget": wb,
        "secondsSinceWave": rng.randint(10, 240) if attacks else -1,
        "proofsOwn": rng.randint(0, 2), "proofsEnemy": rng.randint(0, 2), "proofsToWin": PROOFS_TO_WIN,
        "proofTarget": 0, "proofSecondsLeft": 0,
        "seenEnemies": [f"{t} x{n} (seen {rng.randint(5, 170)}s ago)" for t, n in seen.items()],
        "ownArmy": [f"{t} x{n}" for t, n in own.items()],
        "seenEnemyBuildings": [f"{b} x1 (seen {rng.randint(10, 300)}s ago)" for b in buildings],
        "secondsSinceScout": rng.choice([-1, rng.randint(5, 200)]),
        "weather": rng.choice(["Clear", "Clear", "Rain", "Storm"]),
        "currentPosture": rng.choice(POSTURES), "currentInvest": "", "currentFocus": "",
        "investFoodLeft": 0, "investWoodLeft": 0, "investGoldLeft": 0,
        "_enemyArmy": sum(seen.values()),
    }
    return s, rule_focus(counts)


def derived(s):
    """What a host could add in plain English (T4.2-style derived signals); rule thresholds are not named."""
    bank = s["food"] + s["wood"] + s["gold"]
    gap = s["workerTarget"] - s["workers"]
    return (f"Age {s['age']}, minute {s['minutes']}. Workers {s['workers']} of target {s['workerTarget']}"
            f" ({'short by ' + str(gap) if gap > 0 else 'target reached'}). Own army {s['army']}, wave size"
            f" {s['waveSize']}. Seen enemy army {s['_enemyArmy']}. Bank {bank} (food {s['food']}, wood"
            f" {s['wood']}, gold {s['gold']}). Seen enemy units: "
            f"{', '.join(e.split(' (')[0] for e in s['seenEnemies']) or 'none'}. Seen enemy buildings: "
            f"{', '.join(b.split(' x')[0] for b in s['seenEnemyBuildings']) or 'none'}.")


def self_check():
    base = {"army": 0, "_enemyArmy": 0, "workerTarget": 9, "workers": 9, "food": 0, "wood": 0, "gold": 0,
            "age": 2, "minutes": 8}
    assert rule_posture({**base, "age": 1, "minutes": 2})[0] == "Rush"
    assert rule_posture({**base, "workers": 3})[0] == "Boom"
    assert rule_posture({**base, "food": 700})[0] == "Tech"
    assert rule_posture({**base, "army": 9})[0] == "Timing"
    assert rule_posture({**base, "army": 2, "_enemyArmy": 9})[0] == "Defend"
    assert rule_focus({"Cavalry": 4, "Archer": 1}) == "Spearman" and rule_focus({}) == "auto"
    assert rule_focus({"Siege": 3}) == "auto"


def main():
    self_check()
    rng = random.Random(377)
    by_label = {p: [] for p in POSTURES}
    while any(len(v) < PER_LABEL for v in by_label.values()):
        made = situation(rng)
        if not made:
            continue
        s, focus = made
        label, margin = rule_posture(s)
        if margin < MARGIN or len(by_label[label]) >= PER_LABEL:
            continue  # near-ties make the label arbitrary; balance the five postures
        by_label[label].append((s, focus))
    rows = []
    for label, items in by_label.items():
        for i, (s, focus) in enumerate(items):
            split = "fit" if i < round(PER_LABEL * 10 / 24) else "calibrate" if i < round(PER_LABEL * 17 / 24) else "test"
            text = json.dumps({k: v for k, v in s.items() if not k.startswith("_")}, separators=(",", ":"))
            rows.append({"id": f"{label}-{i:02d}", "split": split, "posture": label, "focus": focus,
                         "state": text, "derived": derived(s)})
    with OUT.open("w", encoding="utf-8", newline="\n") as f:
        for r in rows:
            f.write(json.dumps(r) + "\n")
    print(f"{len(rows)} rows -> {OUT.name}; per split:",
          {sp: sum(r["split"] == sp for r in rows) for sp in ("fit", "calibrate", "test")},
          "focus:", {f: sum(r["focus"] == f for r in rows) for f in sorted({r["focus"] for r in rows})})


if __name__ == "__main__":
    main()
