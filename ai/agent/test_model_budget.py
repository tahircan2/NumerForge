"""No network/key: exercise reservations at the same boundary used by every provider call."""
import asyncio
import json
import os
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from types import SimpleNamespace

import pytest
from pydantic_ai import Agent, ModelRetry
from pydantic_ai.messages import ModelRequest, ModelResponse, TextPart, UserPromptPart
from pydantic_ai.models import ModelRequestParameters
from pydantic_ai.models.function import FunctionModel
from pydantic_ai.usage import RequestUsage

import model_budget
from model_budget import BudgetError, BudgetModel, Ledger, MAX_OUTPUT_TOKENS, _charge, _settled

PRICES = {"gpt-6-luna": (0.10, 0.01, 0.50), "gpt-5.4-mini": (0.75, 0.075, 4.50)}


def test_reservation_is_atomic_and_survives_a_fresh_process(tmp_path):
    ledger = Ledger(tmp_path / "budget.db", .001, 0)
    def attempt(_):
        try:
            ledger.reserve(750_000)
            return True
        except BudgetError as e:
            assert e.code == "budget_exhausted"
            return False
    with ThreadPoolExecutor(max_workers=2) as pool:
        assert sorted(pool.map(attempt, range(2))) == [False, True]
    script = ("from model_budget import Ledger, BudgetError; import sys; "
              "l=Ledger(sys.argv[1], .001); print(l.status()['reserved']); l.reserve(750000)")
    result = subprocess.run([sys.executable, "-c", script, str(ledger.path)], cwd=Path(__file__).parent,
                            capture_output=True, text=True, timeout=10,
                            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    assert result.returncode != 0 and result.stdout.strip() == "750000"
    assert "budget_exhausted" in result.stderr
    assert ledger.status()["calls"] == 1


def test_bootstrap_is_explicit_and_does_not_reset_history(tmp_path):
    path = tmp_path / "budget.db"
    with pytest.raises(BudgetError):
        Ledger(path, .20).reserve(1)
    ledger = Ledger(path, .20, .197200)
    assert ledger.status()["charged"] == 197_200_000
    with pytest.raises(BudgetError):
        ledger.reserve(2_800_001)
    ledger.reserve(2_800_000)
    assert Ledger(path, .20, 0).status()["charged"] == 197_200_000
    with pytest.raises(BudgetError):
        Ledger(path, .20, 0).reserve(1)


@pytest.mark.parametrize("model_name", PRICES)
def test_settled_usage_releases_only_unused_output_reservation(tmp_path, model_name):
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    settings_seen = []
    def respond(messages, info):
        settings_seen.append(info.model_settings)
        return ModelResponse([TextPart("OK")], usage=RequestUsage(input_tokens=100, output_tokens=10))
    model = BudgetModel(FunctionModel(respond, model_name=model_name), lambda: ledger, PRICES)
    result = asyncio.run(Agent(model).run("ping"))
    assert result.output == "OK"
    assert settings_seen[0]["max_tokens"] == MAX_OUTPUT_TOKENS
    assert settings_seen[0]["openai_service_tier"] == "default"
    assert settings_seen[0]["openai_store"] is False
    assert ledger.status()["charged"] == _settled(100, 0, 10, PRICES[model_name])
    assert ledger.status()["reserved"] == 0


def test_agent_retry_is_a_separate_reservation(tmp_path):
    ledger = Ledger(tmp_path / "budget.db", .0045, 0)  # One full Luna request fits; a second does not.
    calls = []
    def respond(messages, info):
        calls.append(1)
        raise TimeoutError("usage unknown")
    model = BudgetModel(FunctionModel(respond, model_name="gpt-6-luna"), lambda: ledger, PRICES)
    for expected in (TimeoutError, BudgetError):
        with pytest.raises(expected):
            asyncio.run(Agent(model).run("ping"))
    assert len(calls) == 1 and ledger.status()["pending"] == 1
    # A validation retry after a known successful response is independently counted, too.
    clean = Ledger(tmp_path / "retry.db", .20, 0)
    model = BudgetModel(FunctionModel(lambda m, i: ModelResponse([TextPart("OK")],
                       usage=RequestUsage(input_tokens=100, output_tokens=10)), model_name="gpt-6-luna"),
                       lambda: clean, PRICES)
    agent = Agent(model, retries=1)
    @agent.output_validator
    def retry_once(ctx, value):
        if ctx.retry == 0:
            raise ModelRetry("again")
        return value
    asyncio.run(agent.run("ping"))
    assert clean.status()["calls"] == 2


@pytest.mark.parametrize("failure", [asyncio.CancelledError, TimeoutError, OSError])
def test_interrupted_request_keeps_full_reservation(monkeypatch, tmp_path, failure):
    monkeypatch.setattr(model_budget, "_input_bound", lambda *args: 100)
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    async def respond(messages, info):
        raise failure()
    model = BudgetModel(FunctionModel(respond, model_name="gpt-6-luna"), lambda: ledger, PRICES)
    with pytest.raises(failure):
        asyncio.run(Agent(model).run("ping"))
    assert ledger.status()["reserved"] == _charge(100, MAX_OUTPUT_TOKENS, PRICES["gpt-6-luna"])
    assert ledger.status()["pending"] == 1


def test_stream_completion_and_cancellation(tmp_path):
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    async def stream(messages, info):
        yield "OK"
    raw = FunctionModel(stream_function=stream, model_name="gpt-6-luna")
    model = BudgetModel(raw, lambda: ledger, PRICES)
    async def run(cancel):
        async with model.request_stream([], {}, ModelRequestParameters()) as response:
            async for event in response:
                if cancel:
                    raise asyncio.CancelledError()
    asyncio.run(run(False))
    assert ledger.status()["pending"] == 0
    with pytest.raises(asyncio.CancelledError):
        asyncio.run(run(True))
    assert ledger.status()["pending"] == 1


def test_missing_or_invalid_usage_never_releases_money(tmp_path):
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    for inp, cached, out in ((0, 0, 0), (101, 0, 1), (100, 101, 1), (100, 0, MAX_OUTPUT_TOKENS + 1)):
        reservation = ledger.reserve(1000)
        with pytest.raises(BudgetError):
            ledger.settle(reservation, SimpleNamespace(input_tokens=inp, cache_read_tokens=cached, output_tokens=out),
                          PRICES["gpt-6-luna"], 100)
    assert ledger.status()["reserved"] == 4000


def test_unpriced_zero_overlong_and_corrupt_ledger_fail_before_generation(monkeypatch, tmp_path):
    calls = []
    raw = FunctionModel(lambda m, i: calls.append(1), model_name="unknown-model")
    for limit, name, count in ((.20, "unknown-model", 100), (0, "gpt-6-luna", 100),
                               (.20, "gpt-6-luna", 272_001)):
        raw._model_name = name
        monkeypatch.setattr(model_budget, "_input_bound", lambda *args, count=count: count)
        model = BudgetModel(raw, lambda: Ledger(tmp_path / "budget.db", limit, 0), PRICES)
        with pytest.raises(BudgetError):
            asyncio.run(model.request([], {}, ModelRequestParameters()))
    assert not calls
    corrupt = tmp_path / "corrupt.db"
    corrupt.write_bytes(b"not a database")
    with pytest.raises(BudgetError):
        Ledger(corrupt, .20, 0).reserve(1)


def test_all_paid_entry_points_use_guarded_model(monkeypatch, tmp_path):
    import agent_runner as a
    ledger = Ledger(tmp_path / "budget.db", 0, 0)
    model = BudgetModel(FunctionModel(lambda m, i: pytest.fail("generation started"), model_name="gpt-6-luna"),
                        lambda: ledger, PRICES)
    monkeypatch.setattr(a, "_paid_model", lambda: model)
    assert a.selftest()["error_code"] == "budget_exhausted"
    assert a.strategy_directive({}, [{"name": "Boom"}])["error_code"] == "budget_exhausted"
    service = a.AgentService()
    assert service._agent.model is model  # Query's model is the identical guarded object.
    service._loop.call_soon_threadsafe(service._loop.stop)


def test_default_client_disables_sdk_retry_and_uses_responses(monkeypatch):
    import agent_runner as a
    monkeypatch.setenv("OPENAI_API_KEY", "test-not-a-real-key")
    monkeypatch.delenv("OPENAI_BASE_URL", raising=False)
    model = a._paid_model()
    assert model.wrapped.client.max_retries == 0
    from pydantic_ai.models.openai import OpenAIResponsesModel
    assert isinstance(model.wrapped, OpenAIResponsesModel)
    monkeypatch.setenv("OPENAI_BASE_URL", "https://example.invalid/v1")
    with pytest.raises(BudgetError):
        a._paid_model()


def test_dev_provider_is_free_chat_through_the_same_gate(monkeypatch, tmp_path):
    import agent_runner as a
    import httpx2
    import openai
    import pydantic_ai.models
    monkeypatch.setattr(pydantic_ai.models, "ALLOW_MODEL_REQUESTS", True)
    monkeypatch.setattr(a, "DEV_PROVIDER", "mistral")
    monkeypatch.setattr(a, "MODEL_NAME", "ministral-14b-latest")
    monkeypatch.setitem(a.LIST_PRICES, "ministral-14b-latest", (0.0, 0.0, 0.0))
    monkeypatch.setenv("MISTRAL_API_KEY", "fixture-not-a-key")
    monkeypatch.setenv("AI_BUDGET_LEDGER", str(tmp_path / "dev.db"))
    monkeypatch.setenv("AI_BUDGET_USED_USD", "0")
    requests = []
    def handle(request):
        requests.append(request)
        if len(requests) == 3:
            return httpx2.Response(429, json={"message": "Requests rate limit exceeded"})
        return httpx2.Response(200, json={
            "id": "c-fixture", "object": "chat.completion", "created": 0, "model": "ministral-14b-latest",
            "choices": [{"index": 0, "finish_reason": "stop", "message": {"role": "assistant", "content": "OK"}}],
            "usage": {"prompt_tokens": len(request.content), "completion_tokens": 10,
                      "total_tokens": len(request.content) + 10}})
    real = openai.AsyncOpenAI
    monkeypatch.setattr(openai, "AsyncOpenAI", lambda **kw: real(
        **kw, http_client=openai.DefaultAsyncHttpxClient(transport=httpx2.MockTransport(handle))))
    monkeypatch.delenv("AI_DEV_RPM", raising=False)
    assert a._paid_model().interval == 30  # Measured free limit: 2 requests/minute.
    monkeypatch.setenv("AI_DEV_RPM", "0")
    model = a._paid_model()
    assert model.wrapped.__class__.__name__ == "OpenAIChatModel" and model.wrapped.client.max_retries == 0
    agent = Agent(model, instructions="Answer using only known facts.")
    @agent.tool_plain
    def inspect_army() -> str:
        """Read the visible army."""
        return "fixture"
    first = asyncio.run(agent.run("first question"))
    asyncio.run(agent.run("follow-up", message_history=first.all_messages()))
    with pytest.raises(Exception) as limited:
        asyncio.run(agent.run("third"))
    assert a._error_code(limited.value) == "rate_limited"
    assert [str(r.url) for r in requests] == ["https://api.mistral.ai/v1/chat/completions"] * 3
    assert requests[0].headers["authorization"] == "Bearer fixture-not-a-key"
    body = json.loads(requests[0].content)  # Mistral answers 422 to these OpenAI-only fields.
    assert "service_tier" not in body and "store" not in body and body["max_completion_tokens"] == MAX_OUTPUT_TOKENS
    status = a._ledger().status()
    assert status["calls"] == 3 and status["charged"] == 0 and status["reserved"] == 0
    monkeypatch.setattr(a, "DEV_PROVIDER", "gemini")
    monkeypatch.setenv("GEMINI_API_KEY", "fixture-gemini")
    monkeypatch.delenv("AI_DEV_RPM", raising=False)
    gemini = a._paid_model()
    assert gemini.wrapped.__class__.__name__ == "GoogleModel" and gemini.interval == 12
    assert gemini.wrapped.client._api_client.api_key == "fixture-gemini"
    monkeypatch.setattr(a, "DEV_PROVIDER", "evren")
    monkeypatch.setenv("EVREN_API_KEY", "fixture-evren")
    monkeypatch.setattr(a, "_EVREN_CREDITS", {})
    evren_requests = []
    def evren(request):
        evren_requests.append(request)
        return httpx2.Response(200, headers={"X-Evren-Credits-Remaining": str(100 - len(evren_requests) // 2)}, json={
            "id": "c-fixture", "object": "chat.completion", "created": 0, "model": "glm-5.3",
            "choices": [{"index": 0, "finish_reason": "stop", "message": {"role": "assistant", "content": "OK"}}],
            "usage": {"prompt_tokens": 5, "completion_tokens": 1, "total_tokens": 6}})
    real_http = openai.DefaultAsyncHttpxClient
    monkeypatch.setattr(openai, "DefaultAsyncHttpxClient", lambda **kw: real_http(
        **kw, transport=httpx2.MockTransport(evren)))
    monkeypatch.setattr(openai, "AsyncOpenAI", real)
    evren_model = a._paid_model()
    assert str(evren_model.wrapped.client.base_url) == "https://evren-llmapi.ssyz.org.tr/v1/"
    assert evren_model.interval == 3
    monkeypatch.setenv("AI_DEV_RPM", "0")
    evren_agent = Agent(a._paid_model())
    asyncio.run(evren_agent.run("first"))  # balance 100
    assert json.loads(evren_requests[0].content)["thinking"] is False
    assert evren_requests[0].headers["authorization"] == "Bearer fixture-evren"
    with pytest.raises(BudgetError):
        asyncio.run(evren_agent.run("second"))  # balance 99: a charge, so the dev provider halts
    with pytest.raises(BudgetError):
        asyncio.run(Agent(a._paid_model()).run("third"))
    assert len(evren_requests) == 2, "after a charge no request leaves the process"
    monkeypatch.setattr(a, "DEV_PROVIDER", "unknown")  # Fails closed, never the paid endpoint.
    with pytest.raises(BudgetError):
        a._paid_model()


@pytest.mark.parametrize("model_name", PRICES)
@pytest.mark.parametrize("structured", [False, True])
def test_local_bound_covers_the_wire_request_without_a_count_call(monkeypatch, tmp_path, model_name, structured):
    import httpx2
    import pydantic_ai.models
    from openai import AsyncOpenAI, DefaultAsyncHttpxClient
    from pydantic_ai.models.openai import OpenAIResponsesModel
    from pydantic_ai.providers.openai import OpenAIProvider
    from pydantic import BaseModel
    # Only the in-process transport below can receive these requests. No real key/network is present.
    monkeypatch.setattr(pydantic_ai.models, "ALLOW_MODEL_REQUESTS", True)
    requests, wires = [], []
    def handle(request):
        body = json.loads(request.content)
        requests.append((request.url.path, body))
        assert request.url.path == "/v1/responses"
        # Billed input never exceeds the wire bytes (>= 1 byte per token): settle rejects a bound below them.
        wire = len(request.content)
        wires.append(wire)
        output = [{"id": "msg-fixture", "type": "message", "status": "completed", "role": "assistant",
                   "content": [{"type": "output_text", "text": "OK", "annotations": []}]}]
        if structured:
            output = [{"id": "fc-fixture", "type": "function_call", "call_id": "call-fixture",
                       "name": "final_result", "arguments": '{"message":"OK"}', "status": "completed"}]
        return httpx2.Response(200, json={
            "id": "resp-fixture", "object": "response", "created_at": 0, "model": model_name,
            "status": "completed", "parallel_tool_calls": True, "tool_choice": "auto", "tools": [],
            "output": output,
            "usage": {"input_tokens": wire, "output_tokens": 10, "total_tokens": wire + 10,
                      "input_tokens_details": {"cached_tokens": 0}, "output_tokens_details": {"reasoning_tokens": 4}},
        })
    client = AsyncOpenAI(api_key="fixture-not-a-key", max_retries=0,
                         http_client=DefaultAsyncHttpxClient(transport=httpx2.MockTransport(handle)))
    ledger = Ledger(tmp_path / "sdk.db", .20, 0)
    model = BudgetModel(OpenAIResponsesModel(model_name, provider=OpenAIProvider(openai_client=client)),
                        lambda: ledger, PRICES)
    class Reply(BaseModel):
        message: str
    # T0.5: a task ceiling reaches the wire; a tier the ledger has no price for cannot.
    agent = Agent(model, output_type=Reply if structured else str, instructions="Answer using only known facts.",
                  model_settings={"openai_reasoning_effort": "low", "max_tokens": 2048, "openai_service_tier": "priority"})
    @agent.tool_plain
    def inspect_army() -> str:
        """Read the visible army."""
        return "fixture"
    async def run():
        async with client:
            first = await agent.run("first question")
            await agent.run("follow-up", message_history=first.all_messages())
    asyncio.run(run())
    assert len(requests) == 2  # One HTTP request per model request: no token-count round trip.
    status = ledger.status()
    assert status["calls"] == 2 and status["pending"] == 0 and status["input"] == sum(wires)
    for _, generation in requests:
        assert generation["tools"][0]["name"] == "inspect_army" and generation["instructions"]
        assert generation["max_output_tokens"] == 2048
        assert generation["service_tier"] == "default" and generation["store"] is False
    assert len(requests[1][1]["input"]) > len(requests[0][1]["input"])


def test_spacing_delays_only_the_next_request_start(monkeypatch, tmp_path):
    clock, waits = [1000.0], []
    async def fake_sleep(seconds):
        waits.append(seconds)
        clock[0] += seconds
    monkeypatch.setattr(model_budget, "time", SimpleNamespace(monotonic=lambda: clock[0]))
    monkeypatch.setattr(model_budget, "sleep", fake_sleep)
    monkeypatch.setattr(BudgetModel, "_last_start", float("-inf"))
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    reply = lambda m, i: ModelResponse([TextPart("OK")], usage=RequestUsage(input_tokens=100, output_tokens=10))
    for interval in (0.0, 30.0, 30.0):
        model = BudgetModel(FunctionModel(reply, model_name="gpt-6-luna"), lambda: ledger, PRICES, interval=interval)
        asyncio.run(model.request([], {}, ModelRequestParameters()))
    assert waits == [30.0]


def test_cancelled_or_refused_request_releases_its_pacing_slot(monkeypatch, tmp_path):
    clock, waits, blocked = [1000.0], [], [True]
    async def fake_sleep(seconds):
        waits.append(seconds)
        if blocked[0]:
            await asyncio.sleep(3600)
        clock[0] += seconds
    monkeypatch.setattr(model_budget, "time", SimpleNamespace(monotonic=lambda: clock[0]))
    monkeypatch.setattr(model_budget, "sleep", fake_sleep)
    monkeypatch.setattr(BudgetModel, "_last_start", float("-inf"))
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    reply = lambda m, i: ModelResponse([TextPart("OK")], usage=RequestUsage(input_tokens=100, output_tokens=10))
    model = BudgetModel(FunctionModel(reply, model_name="gpt-6-luna"), lambda: ledger, PRICES, interval=30.0)
    unpriced = BudgetModel(FunctionModel(reply, model_name="unpriced"), lambda: ledger, PRICES, interval=30.0)
    async def scenario():
        await model.request([], {}, ModelRequestParameters())  # Sent at t=1000.
        with pytest.raises(asyncio.TimeoutError):  # Caller timeout while waiting for its slot.
            await asyncio.wait_for(model.request([], {}, ModelRequestParameters()), 0.05)
        blocked[0] = False
        clock[0] += 30
        with pytest.raises(BudgetError):  # Refused before reaching the provider.
            await unpriced.request([], {}, ModelRequestParameters())
        await model.request([], {}, ModelRequestParameters())
    asyncio.run(scenario())
    assert waits == [30.0] and clock[0] == 1030.0  # Old queue: the third request waited until t=1090.


def test_bound_counts_only_the_instructions_that_are_sent():
    old = [ModelRequest([UserPromptPart("q")], instructions="x" * 50_000), ModelResponse([TextPart("a")])]
    now = [ModelRequest([UserPromptPart("q")], instructions="y" * 50_000)]
    assert 50_000 < model_budget._input_bound(old * 6 + now, ModelRequestParameters()) < 60_000


def test_rounding_never_increases_the_allowed_cap(tmp_path):
    with pytest.raises(BudgetError):
        Ledger(tmp_path / "tiny.db", .0000000001, 0).reserve(1)


def test_zero_budget_health_cannot_silently_bootstrap_past_spending(monkeypatch, tmp_path):
    import agent_runner as a
    monkeypatch.setenv("AI_BUDGET_LEDGER", str(tmp_path / "zero-first.db"))
    monkeypatch.delenv("AI_BUDGET_USED_USD", raising=False)
    monkeypatch.setattr(a, "BUDGET_USD", 0)
    assert a.budget_exhausted() and a.spend()["history_initialized"] is False
    monkeypatch.setattr(a, "BUDGET_USD", .20)
    assert a.spend()["error_code"] == "budget_unavailable"
    monkeypatch.setenv("AI_BUDGET_USED_USD", ".197200")
    assert a.spend()["charged_usd"] == .1972 and a.spend()["history_initialized"] is True


def test_tiny_selftest_uses_its_own_output_reservation(monkeypatch, tmp_path):
    import agent_runner as a
    ledger = Ledger(tmp_path / "tiny-selftest.db", .20, .197200)
    settings = []
    def reply(messages, info):
        settings.append(info.model_settings)
        return ModelResponse([TextPart("OK")], usage=RequestUsage(input_tokens=100, output_tokens=10))
    model = BudgetModel(FunctionModel(reply, model_name="gpt-6-luna"), lambda: ledger, PRICES)
    monkeypatch.setattr(a, "_paid_model", lambda: model)
    assert a.selftest()["ok"]
    assert settings[0]["max_tokens"] == 256 and ledger.status()["calls"] == 1
    assert ledger.status()["charged"] < 200_000_000
    with pytest.raises(BudgetError):
        asyncio.run(model.request([], {"max_tokens": 0}, ModelRequestParameters()))


def test_uncapped_first_use_does_not_bypass_later_history_migration(tmp_path):
    path = tmp_path / "uncapped.db"
    ledger = Ledger(path, None)
    ledger.reserve(100_000)
    assert ledger.status()["history_initialized"] is False and ledger.status()["pending"] == 1
    with pytest.raises(BudgetError):
        Ledger(path, .20).reserve(1)
    carried = Ledger(path, .20, .197207)
    assert carried.status()["charged"] == 197_207_000 and carried.status()["reserved"] == 100_000
    assert carried.status()["history_initialized"] is True


def test_cached_input_settles_at_cached_rate():
    p = PRICES["gpt-5.4-mini"]
    assert _settled(1000, 900, 0, p) == _settled(100, 0, 0, p) + _settled(900, 900, 0, p)
    assert _settled(1000, 900, 0, p) < _charge(1000, 0, p) // 10


def test_session_spend_warns_once_near_and_at_the_session_cap(monkeypatch, tmp_path, caplog):
    monkeypatch.setattr(BudgetModel, "_session_nanos", 0)
    monkeypatch.setattr(model_budget, "SESSION_CAP_USD", 0.00004)  # 40_000 nanos: warn at 32_000 and 40_000
    ledger = Ledger(tmp_path / "budget.db", .20, 0)
    reply = lambda m, i: ModelResponse([TextPart("OK")], usage=RequestUsage(input_tokens=100, output_tokens=10))
    paid = BudgetModel(FunctionModel(reply, model_name="gpt-6-luna"), lambda: ledger, PRICES)  # 15_000 nanos each
    free = BudgetModel(FunctionModel(reply, model_name="free"), lambda: ledger, {"free": (0.0, 0.0, 0.0)})
    warnings = []
    for model in (paid, paid, free, paid, paid):
        caplog.clear()
        with caplog.at_level("WARNING", logger="model_budget"):
            asyncio.run(model.request([], {}, ModelRequestParameters()))
        warnings.append(len(caplog.records))
    assert warnings == [0, 0, 0, 1, 0]  # 15k, 30k, 30k, 45k crosses both marks in one warning, 60k stays quiet
    assert BudgetModel._session_nanos == 60_000 == ledger.status()["charged"]


def _provider_probe(env: dict, code: str, frozen: bool = False) -> subprocess.CompletedProcess:
    """PROVIDER is read at import, so each choice runs in a fresh process (no network: models are only built)."""
    env = {k: v for k, v in os.environ.items()
           if not k.endswith("_API_KEY") and k not in ("AI_PROVIDER", "AI_DEV_PROVIDER")} | env
    # pywin32 refuses to load once sys.frozen is set, so its importer runs first.
    script = "\n".join(["import sys, fastmcp.client.transports", "sys.frozen = True" if frozen else "",
                        "import agent_runner as a", code])
    return subprocess.run([sys.executable, "-c", script], cwd=Path(__file__).parent, env=env, capture_output=True,
                          text=True, timeout=60, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))


def test_ai_provider_allowlist_fails_closed_and_never_reaches_openai():
    """LLM-LAYA-TOGGLE A5: AI_PROVIDER picks only an allowlisted fixed URL; unknown is a BudgetError, not OpenAI."""
    refused = "from model_budget import BudgetError\ntry:\n    a._paid_model()\nexcept BudgetError as e:\n    print('closed', e.code)"
    unknown = _provider_probe({"AI_PROVIDER": "unknown", "OPENAI_API_KEY": "fixture-openai"}, refused)
    assert unknown.stdout.strip() == "closed budget_unavailable", unknown.stderr[-2000:]
    mistral = _provider_probe({"AI_PROVIDER": "Mistral", "MISTRAL_API_KEY": "fixture-mistral",
                               "OPENAI_API_KEY": "fixture-openai", "OPENAI_BASE_URL": "https://api.openai.com/v1"},
                              "m = a._paid_model().wrapped\nprint(a.PROVIDER, m.client.base_url, m.client.api_key)",
                              frozen=True)  # read in the packaged build too
    assert mistral.stdout.split() == ["mistral", "https://api.mistral.ai/v1/", "fixture-mistral"], mistral.stderr[-2000:]
    # AI_DEV_PROVIDER is a source-run alias only; the packaged build ignores it and stays on OpenAI.
    alias = _provider_probe({"AI_DEV_PROVIDER": "mistral"}, "print(a.PROVIDER)", frozen=True)
    assert alias.stdout.strip() == "openai", alias.stderr[-2000:]
    locked = _provider_probe({"OPENAI_API_KEY": "fixture-openai", "OPENAI_BASE_URL": "https://example.invalid/v1"},
                             refused)
    assert locked.stdout.strip() == "closed budget_unavailable", locked.stderr[-2000:]


def test_evren_expires_on_the_single_python_date(monkeypatch):
    """LLM-LAYA-TOGGLE A6: from 2026-12-01 Evren is refused and listed unavailable; before it, it builds as usual."""
    import agent_runner as a
    from datetime import date
    monkeypatch.setattr(a, "DEV_PROVIDER", "evren")
    monkeypatch.setattr(a, "MODEL_NAME", "glm-5.3")
    monkeypatch.setitem(a.LIST_PRICES, "glm-5.3", (0.0, 0.0, 0.0))
    monkeypatch.setattr(a, "_today", lambda: date(2026, 11, 30))
    assert a._paid_model().wrapped.__class__.__name__ == "OpenAIChatModel"
    assert {s["name"]: s["available"] for s in a.provider_status()} == {
        "openai": True, "mistral": True, "gemini": True, "evren": True}
    monkeypatch.setattr(a, "_today", lambda: date(2026, 12, 1))
    with pytest.raises(BudgetError) as expired:
        a._paid_model()
    assert expired.value.code == "provider_expired"
    assert [s for s in a.provider_status() if s["name"] == "evren"] == [
        {"name": "evren", "available": False, "reason": "expired"}]


def test_gemini_correction_round_sends_the_thought_signature_back(monkeypatch, tmp_path):
    """LLM-LAYA-TOGGLE A7: the native GoogleModel returns the signature the OpenAI-compatible URL dropped (T4.L1b 400)."""
    import agent_runner as a
    import httpx2
    import pydantic_ai.models
    import pydantic_ai.providers.google as google_provider
    monkeypatch.setattr(pydantic_ai.models, "ALLOW_MODEL_REQUESTS", True)
    monkeypatch.setattr(a, "DEV_PROVIDER", "gemini")
    monkeypatch.setattr(a, "MODEL_NAME", "gemini-3.5-flash-lite")
    monkeypatch.setitem(a.LIST_PRICES, "gemini-3.5-flash-lite", (0.0, 0.0, 0.0))
    monkeypatch.setenv("GEMINI_API_KEY", "fixture-gemini")
    monkeypatch.setenv("AI_DEV_RPM", "0")
    monkeypatch.setenv("AI_BUDGET_LEDGER", str(tmp_path / "gemini.db"))
    monkeypatch.setenv("AI_BUDGET_USED_USD", "0")
    bodies = []

    def handle(request):
        bodies.append(json.loads(request.content))
        return httpx2.Response(200, json={
            "candidates": [{"content": {"role": "model", "parts": [
                {"text": "thinking", "thought": True, "thoughtSignature": "c2lnLWZpeHR1cmU="},
                {"text": f"reply {len(bodies)}"}]}, "finishReason": "STOP"}],
            "usageMetadata": {"promptTokenCount": 5, "candidatesTokenCount": 2, "totalTokenCount": 7},
            "modelVersion": "gemini-3.5-flash-lite"})
    monkeypatch.setattr(google_provider, "create_async_httpx2_client",
                        lambda **kw: httpx2.AsyncClient(transport=httpx2.MockTransport(handle)))
    agent = Agent(a._paid_model(), retries=1)

    @agent.output_validator
    def once(text: str) -> str:
        if text == "reply 1":
            raise ModelRetry("correct it")
        return text
    assert asyncio.run(agent.run("q")).output == "reply 2"
    assert len(bodies) == 2
    replayed = [p for c in bodies[1]["contents"] if c["role"] == "model" for p in c["parts"]]
    assert any(p.get("thoughtSignature") == "c2lnLWZpeHR1cmU=" for p in replayed), replayed
    assert a._ledger().status()["charged"] == 0
