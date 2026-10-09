"""Summarize one native arena run. Python standard library only."""
import argparse
import json
import math
from collections import defaultdict
from pathlib import Path


def event(value):
    return "never observed" if value < 0 else f"{value:.1f}"


def wilson(wins, n, z=1.96):
    """95 % Wilson score interval for a win rate; honest at small n, unlike the normal approximation."""
    if n == 0:
        return 0.0, 0.0
    p, d = wins / n, 1 + z * z / n
    c, h = (p + z * z / (2 * n)) / d, z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return max(0.0, c - h), min(1.0, c + h)


def report(rows, run_id):
    rows = [row for row in rows if row["runId"] == run_id]
    if not rows:
        raise ValueError(f"No completed records for run {run_id}")
    counts = defaultdict(lambda: [0, 0, 0, 0])  # games, real wins, time-cap picks, draws
    llm = defaultdict(lambda: [0, 0])  # directives, fallbacks
    lines = [f"# Bot tempo run {run_id}", "", f"Completed records: {len(rows)}. Raw source: metrics.jsonl.", "",
             "Accelerated Editor simulation; this is not a real-time performance or human usability test. Sampling uses approximately one simulation second; short states and final partial intervals may be missed.", "",
             "| Seed | P1 | P2 | Preset | Scale | Seconds | End | Winner |", "|---|---|---|---|---|---|---|---|"]
    for row in rows:
        lines.append(f'| {row["seed"]} | {row["player1"]["difficulty"]} | {row["player2"]["difficulty"]} | {row["preset"]} | {row["timeScale"]} | {row["elapsedSeconds"]:.1f} | {row["reason"]} | {row["winner"] or "draw"} |')
        for team in ("player1", "player2"):
            data = row[team]
            counts[data["difficulty"]][0] += 1
            llm[data["difficulty"]][0] += data.get("llmDirectives", 0)
            llm[data["difficulty"]][1] += data.get("llmFallbacks", 0)
            if row["winner"] == data["team"]:
                if row["reason"] in ("victory", "proof"):
                    counts[data["difficulty"]][1] += 1
                elif row["reason"] == "timeout":
                    counts[data["difficulty"]][2] += 1
            elif not row["winner"] and row["reason"] == "timeout":
                counts[data["difficulty"]][3] += 1
    lines += ["", "| Difficulty | Games | Real victories | Time-cap score picks | Time-cap draws | Real win rate (95% Wilson) | LLM directives / fallbacks |", "|---|---|---|---|---|---|---|"]
    for name, values in sorted(counts.items()):
        lo, hi = wilson(values[1], values[0])
        lines.append(f'| {name} | ' + " | ".join(map(str, values)) + f" | {values[1] / values[0]:.0%} [{lo:.0%}, {hi:.0%}] | {llm[name][0]} / {llm[name][1]} |")
    lines += ["", "Small samples cannot establish a difficulty curve. Time-cap resource score picks are not victories.", "",
              "| Seed/team | First exploration/scout s | First combat s | First wave s | Longest wave gap s | Idle worker % | Food depleted s | Pop capped s | No military cost affordable s | Proofs / group decisions / adjustments | Cast success / attempts | Observed s |",
              "|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for row in rows:
        for team in ("player1", "player2"):
            data = row[team]
            idle = f'{100 * data["idleWorkerSeconds"] / data["workerSeconds"]:.1f}' if data["workerSeconds"] else "n/a"
            lines.append(f'| {row["seed"]}/{data["team"]} {data["difficulty"]} | {event(data["firstScoutSeconds"])} | {event(data["firstCombatSeconds"])} | {event(data["firstWaveSeconds"])} | {data["longestWaveGapSeconds"]:.1f} | {idle} | {data["foodDepletedSeconds"]:.1f} | {data["populationCappedSeconds"]:.1f} | {data["noMilitaryAffordableSeconds"]:.1f} | {data["proofs"]}/{data["proofGroupDecisions"]}/{data["proofAdjustments"]} | {data["operationSuccesses"]}/{data["operationAttempts"]} | {data["observedSeconds"]:.1f} |')
    lines += ["", "Idle worker ratio is weighted by active, ungarrisoned worker-seconds. Food depletion means no Food node remains anywhere on the authoritative map; it is observer telemetry, not knowledge supplied to the bot. Affordable military cost considers current age and stockpiles, not production prerequisites/queues/population. These are separate indicators, not a diagnosed cause. Exploration/scout includes resource-discovery worker moves as well as early/objective scouting in repaired code; zero can mean an immediate opening exploration. Baseline code did not explore with idle workers, so this event is not a like-for-like early-scout latency comparison. Proof group decisions count successful reservation ticks; casts count requests accepted by the existing host plan path. Never-observed events are not zero seconds.", "",
              "| UTC end | Unity | Version | Data fingerprint |", "|---|---|---|---|"]
    for row in rows:
        lines.append(f'| {row["dateUtc"]} | {row["unityVersion"]} | {row["version"]} | {row["dataFingerprint"]} |')
    return "\n".join(lines) + "\n"


def self_test():
    data = dict(team="Player1", difficulty="Easy", firstScoutSeconds=-1, firstCombatSeconds=-1, firstWaveSeconds=-1,
                longestWaveGapSeconds=25, idleWorkerSeconds=0, workerSeconds=0, foodDepletedSeconds=0, populationCappedSeconds=0,
                noMilitaryAffordableSeconds=0, proofs=0, proofGroupDecisions=0, proofAdjustments=0, operationSuccesses=0,
                operationAttempts=0, observedSeconds=0)
    row = dict(runId="current", seed=42, player1=data, player2={**data, "team": "Player2", "difficulty": "Hard"},
               preset="Small", timeScale=4, elapsedSeconds=25, reason="timeout", winner="Player1", dateUtc="test",
               unityVersion="test", version="test", dataFingerprint="test")
    text = report([row, {**row, "runId": "old"}], "current")
    assert "Completed records: 1" in text and "| Easy | 1 | 0 | 1 | 0 |" in text
    assert "never observed" in text and "n/a" in text
    victory = report([{**row, "reason": "proof"}], "current")
    assert "| Easy | 1 | 1 | 0 | 0 |" in victory
    try:
        report([row], "missing")
    except ValueError:
        pass
    else:
        raise AssertionError("Missing samples must not generate a successful empty report")
    lo, hi = wilson(10, 20)
    assert round(lo, 3) == 0.299 and round(hi, 3) == 0.701
    print("PASS Wilson interval / run isolation / timeout-victory distinction / absent events / empty samples")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-id")
    parser.add_argument("--source", type=Path, default=Path(__file__).with_name("metrics.jsonl"))
    parser.add_argument("--output", type=Path)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
    else:
        if not args.run_id:
            parser.error("--run-id is required to exclude historical samples")
        result = report([json.loads(line) for line in args.source.read_text(encoding="utf-8-sig").splitlines() if line.strip()], args.run_id)
        if args.output:
            args.output.write_text(result, encoding="utf-8")
        else:
            print(result)
