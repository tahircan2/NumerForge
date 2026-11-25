"""T5.1: per-turn phase durations from pydantic-ai's built-in OpenTelemetry spans (agent run, model requests, tool
calls). Kept in this process: no exporter, no Logfire, nothing leaves the machine; spans carry no content."""
from opentelemetry import trace
from opentelemetry.sdk.trace import SpanProcessor, TracerProvider
from pydantic_ai import Agent, InstrumentationSettings

TURN = "numerforge turn"


class TurnSpans(SpanProcessor):
    """Durations of the finished spans under each open turn. A turn's list is dropped when its root span ends; spans
    outside a turn (bot strategy, self-test) are never kept."""

    def __init__(self):
        self._turns = {}
        provider = TracerProvider()  # its own provider: the global one (and any library using it) stays a no-op
        provider.add_span_processor(self)
        self._tracer = provider.get_tracer("numerforge")
        Agent.instrument_all(InstrumentationSettings(include_content=False, tracer_provider=provider))

    def turn(self):
        return self._tracer.start_as_current_span(TURN)

    def current(self) -> list[dict] | None:
        spans = self._turns.get(trace.get_current_span().get_span_context().trace_id)
        return None if spans is None else list(spans)

    def on_start(self, span, parent_context=None):
        if span.parent is None and span.name == TURN:
            self._turns[span.context.trace_id] = []

    def on_end(self, span):
        if span.parent is None:
            self._turns.pop(span.context.trace_id, None)
        elif (spans := self._turns.get(span.context.trace_id)) is not None:
            spans.append({"name": span.name, "ms": round((span.end_time - span.start_time) / 1e6, 1)})
