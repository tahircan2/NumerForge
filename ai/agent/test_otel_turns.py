"""T5.1 K0: a turn's spans are durations only, kept in process, and dropped when the turn ends."""
import asyncio

from pydantic_ai import Agent
from pydantic_ai.messages import ModelResponse, TextPart, ToolCallPart
from pydantic_ai.models.function import FunctionModel

from otel_turns import TurnSpans


def test_turn_spans_time_requests_and_tools_without_content():
    seen = []

    class Keep(TurnSpans):
        def on_end(self, span):
            seen.append(span)
            super().on_end(span)

    def respond(messages, info):
        return ModelResponse([ToolCallPart("peek", {})] if len(messages) == 1 else [TextPart("done")])

    def peek() -> str:
        return "SECRET-TOOL-OUTPUT"

    try:
        spans = Keep()
        agent = Agent(FunctionModel(respond), tools=[peek])

        async def turn():
            with spans.turn():
                await agent.run("SECRET-PROMPT")
                return spans.current()

        timed = asyncio.run(turn())
        names = [s["name"] for s in timed]
        assert sum(n.startswith("chat") for n in names) == 2 and any("peek" in n for n in names), names
        assert all(type(s["ms"]) is float and s["ms"] >= 0 for s in timed)
        assert spans._turns == {}  # the turn's list goes with its root span
        asyncio.run(agent.run("outside a turn"))
        assert spans._turns == {} and spans.current() is None
        recorded = str([(dict(s.attributes), [dict(e.attributes or {}) for e in s.events]) for s in seen])
        assert "SECRET-PROMPT" not in recorded and "SECRET-TOOL-OUTPUT" not in recorded
    finally:
        Agent.instrument_all(False)
