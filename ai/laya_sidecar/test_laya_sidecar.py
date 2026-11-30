"""T4.L1 sidecar without the model: labels, gate under --min-labels, teach file. Run: pytest ai/laya_sidecar"""
import json
import os
import sys
import tempfile

sys.path.insert(0, os.path.dirname(__file__))
from laya_sidecar import Sidecar, describe, load_labels


class FakeAgent:
    def __init__(self):
        self.fitted_on = None

    def fit(self, rows, questions):
        self.fitted_on = rows

    def predict(self, state, questions):
        return {"answers": {"posture": {"choice": "Timing", "route": "auto"}}}


SIT = {"age": 2, "minutes": 9.5, "workers": 7, "workerTarget": 9, "army": 4, "waveSize": 7, "food": 300, "wood": 200,
       "gold": 100, "seenEnemies": ["Cavalry x3 (seen 20s ago)", "Archer x2 (seen 5s ago)"],
       "seenEnemyBuildings": ["Stable x1 (seen 40s ago)"]}


def test_describe_and_labels():
    text = describe(SIT)
    assert "short by 2" in text and "Seen enemy army 5" in text and "Bank 600" in text and "Stable" in text
    d = tempfile.mkdtemp()
    log = os.path.join(d, "strategy.jsonl")
    rows = [{"situation": SIT, "ok": True, "posture": "Boom", "model": "gpt-6-luna", "provider": "openai"},
            {"situation": SIT, "ok": False, "posture": None, "provider": "openai"},
            {"situation": SIT, "ok": True, "posture": "Rush", "model": "laya"},
            {"situation": SIT, "ok": True, "posture": "Tech", "model": "ministral-14b-latest", "provider": "mistral"},
            {"situation": SIT, "ok": True, "posture": "Timing", "model": "ministral-14b-latest"},  # pre-filter Mistral row
            {"situation": SIT, "ok": True, "posture": "Defend", "model": "glm-5.3", "provider": "evren"},  # arena bot, not a teacher
            {"situation": SIT, "ok": True, "posture": "Defend", "model": "clef", "provider": "evren"},
            {"situation": SIT, "ok": True, "posture": "Invent", "model": "m", "provider": "openai"}]
    with open(log, "w", encoding="utf-8") as f:
        f.write("\n".join(json.dumps(r) for r in rows) + "\nnot json\n")
    assert load_labels([log, os.path.join(d, "missing.jsonl")]) == [(SIT, "Boom"), (SIT, "Defend")]


def test_gate_and_teach():
    d = tempfile.mkdtemp()
    teach = os.path.join(d, "labels.jsonl")
    cold = Sidecar([(SIT, "Boom")], teach, "cpu", min_labels=2, agent_factory=FakeAgent)
    assert cold.posture(SIT)["route"] == "review", "unfitted never answers auto"
    assert cold.teach({"situation": SIT, "posture": "Defend", "provider": "openai"})
    assert not cold.teach({"situation": SIT, "posture": "x", "provider": "openai"})
    assert not cold.teach({"situation": SIT, "posture": "Rush", "provider": "mistral"})
    labels = load_labels([teach])
    assert labels == [(SIT, "Defend")]
    warm = Sidecar(labels * 2, teach, "cpu", min_labels=2, agent_factory=FakeAgent)
    assert warm.agent.fitted_on[0]["gold"] == {"posture": "Defend"}
    out = warm.posture(SIT)
    assert out["posture"] == "Timing" and out["route"] == "auto"


def test_router_kind_head():
    """LLM-ROUTER-SHADOW: /kind only with --router-train; the head is fitted on the T4.L1f KIND question."""
    class KindAgent(FakeAgent):
        def fit(self, rows, questions):
            self.fitted_on, self.q = rows, questions

        def predict(self, state, questions):
            return {"answers": {"kind": {"choice": "plan", "route": "auto"}}}
    teach = os.path.join(tempfile.mkdtemp(), "teach.jsonl")
    assert Sidecar([], teach, "cpu", 200, agent_factory=FakeAgent).kind("Train 3 spearmen") is None
    side = Sidecar([], teach, "cpu", 200, agent_factory=KindAgent, router_rows=[{"q": "Build a farm", "kind": "plan"}])
    assert not side.fitted and side.router.fitted_on == [{"state": "Build a farm", "gold": {"kind": "plan"}}]
    assert set(side.router.q["kind"]["criteria"]) == {"answer", "plan", "clarify", "refuse"}
    assert side.kind("Train 3 spearmen") == {"kind": "plan", "route": "auto"}
