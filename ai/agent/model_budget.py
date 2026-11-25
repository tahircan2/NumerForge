"""Durable reservations for individual provider requests, including agent retries."""
import logging
import sqlite3
import threading
import time
from asyncio import sleep
from contextlib import asynccontextmanager, closing
from decimal import Decimal, ROUND_CEILING
from pathlib import Path

from pydantic_ai.messages import ModelMessagesTypeAdapter
from pydantic_ai.models import Model
from pydantic_ai.models.wrapper import WrapperModel
from pydantic_core import to_json

MAX_OUTPUT_TOKENS = 8192
MAX_INPUT_TOKENS = 272_000  # Stay below long-context pricing; checked against the local upper bound.
PER_MESSAGE_TOKENS = 16  # Role/separator framing per message, plus one allowance for the request itself.
SESSION_CAP_USD = 0.20  # Plan §8 session ceiling (T5.3): warned, not enforced; AI_BUDGET_USD is the hard cap.

logger = logging.getLogger(__name__)


class BudgetError(RuntimeError):
    def __init__(self, code="budget_unavailable"):
        self.code = code
        super().__init__(code)


def _nanos(usd):
    return int((Decimal(str(usd)) * 1_000_000_000).to_integral_value(rounding=ROUND_CEILING))


def _input_bound(messages, parameters):
    # Byte-level BPE (OpenAI o200k, Mistral tekken) never packs less than one UTF-8 byte into a token, so the
    # provider-neutral JSON of history, instructions, tools and output schema bounds the input tokens from above;
    # its keys and quotes cover the provider's framing. Settle releases the excess. Only the current instructions are
    # sent; remembered turns keep stale copies that would otherwise multiply the bound past MAX_INPUT_TOKENS.
    sent = (ModelMessagesTypeAdapter.dump_json(messages, exclude={"__all__": {"instructions"}}),
            to_json(Model._get_instruction_parts(messages, parameters)),
            to_json(parameters, exclude={"instruction_parts"}, fallback=repr))
    return sum(map(len, sent)) + PER_MESSAGE_TOKENS * (len(messages) + 1)


def _charge(input_tokens, output_tokens, prices):
    # Reservation upper bound only (released at settle): even a 12-hour cache write (2.5x input) fits.
    value = (Decimal(input_tokens) * Decimal(str(prices[0])) * Decimal("2.5")
             + Decimal(output_tokens) * Decimal(str(prices[2]))) / 1_000_000
    return _nanos(value)


def _settled(input_tokens, cached_tokens, output_tokens, prices):
    # Actual list-price cost: cached input at the cached rate, no cache-write premium.
    value = (Decimal(input_tokens - cached_tokens) * Decimal(str(prices[0]))
             + Decimal(cached_tokens) * Decimal(str(prices[1]))
             + Decimal(output_tokens) * Decimal(str(prices[2]))) / 1_000_000
    return _nanos(value)


class Ledger:
    def __init__(self, path, limit, initial=None):
        self.path, self.limit, self.initial = Path(path), limit, initial

    def _connect(self):
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            db = sqlite3.connect(self.path, timeout=5)
            db.execute("BEGIN IMMEDIATE")
            db.execute("CREATE TABLE IF NOT EXISTS charges (id INTEGER PRIMARY KEY, reserved INTEGER NOT NULL, "
                       "charged INTEGER, input INTEGER NOT NULL DEFAULT 0, cached INTEGER NOT NULL DEFAULT 0, "
                       "output INTEGER NOT NULL DEFAULT 0)")
            seed_row = db.execute("SELECT charged FROM charges WHERE id=0").fetchone()
            if seed_row is None:
                if self.initial is None and self.limit is not None:
                    raise BudgetError()  # An upgrade must explicitly carry over previous spending.
                seed = _nanos(self.initial or 0)
                db.execute("INSERT INTO charges (id,reserved,charged) VALUES (0,?,?)",
                           (seed, seed if self.initial is not None else None))
            elif seed_row[0] is None and self.limit is not None and self.limit > 0:
                if self.initial is None:
                    raise BudgetError()
                seed = _nanos(self.initial)
                db.execute("UPDATE charges SET reserved=?,charged=? WHERE id=0", (seed, seed))
            return db
        except BaseException:
            if "db" in locals():
                db.close()
            raise

    def status(self):
        try:
            with closing(self._connect()) as db, db:
                row = db.execute("SELECT COUNT(*)-1, SUM(input), SUM(cached), SUM(output), "
                                 "SUM(COALESCE(charged,0)), "
                                 "SUM(CASE WHEN charged IS NULL AND id>0 THEN reserved ELSE 0 END), "
                                 "SUM(CASE WHEN charged IS NULL AND id>0 THEN 1 ELSE 0 END) FROM charges").fetchone()
                initialized = db.execute("SELECT charged IS NOT NULL FROM charges WHERE id=0").fetchone()[0]
            return dict(zip(("calls", "input", "cached", "output", "charged", "reserved", "pending"), row),
                        history_initialized=bool(initialized))
        except (OSError, sqlite3.Error) as e:
            raise BudgetError() from e

    def reserve(self, amount):
        if type(amount) is not int or amount < 0:  # Zero only from an explicitly free (dev) price.
            raise BudgetError()
        try:
            with closing(self._connect()) as db, db:
                used = db.execute("SELECT SUM(COALESCE(charged,reserved)) FROM charges").fetchone()[0]
                if self.limit is not None and used + amount > int(Decimal(str(self.limit)) * 1_000_000_000):
                    raise BudgetError("budget_exhausted")
                return db.execute("INSERT INTO charges (reserved) VALUES (?)", (amount,)).lastrowid
        except (OSError, sqlite3.Error) as e:
            raise BudgetError() from e

    def settle(self, reservation, usage, prices, input_bound, output_bound=MAX_OUTPUT_TOKENS):
        values = (usage.input_tokens, usage.cache_read_tokens, usage.output_tokens)
        if (any(type(v) is not int or v < 0 for v in values) or not values[0]
                or values[1] > values[0] or values[0] > input_bound or values[2] > output_bound):
            raise BudgetError()  # Missing/inconsistent usage leaves the full reservation committed.
        cost = _settled(values[0], values[1], values[2], prices)
        try:
            with closing(self._connect()) as db, db:
                db.execute("UPDATE charges SET charged=?, input=?, cached=?, output=? WHERE id=? AND charged IS NULL",
                           (cost, *values, reservation))
        except (OSError, sqlite3.Error) as e:
            raise BudgetError() from e
        return cost


# The only service-tier source: the ledger's list prices are Standard-tier prices, so no setting may override it (T0.5).
OPENAI_FORCED = {"openai_service_tier": "default", "openai_store": False}


class BudgetModel(WrapperModel):
    _last_start = float("-inf")  # Last request sent, shared by every instance: questions, bot strategy and self-test.
    _session_nanos = 0  # Settled spend of this process; one process (game service or eval run) is one session.
    _session_lock = threading.Lock()
    _pace_lock = threading.Lock()  # Strategy and question requests run asyncio.run on separate server threads.

    def __init__(self, model, ledger, prices, forced=OPENAI_FORCED, interval=0.0):
        super().__init__(model)
        self.ledger, self.prices, self.forced, self.interval = ledger, prices, forced, interval

    async def _pace(self):
        # shortcut: spacing is per process, not per provider account; a 429 still surfaces as rate_limited.
        # A waiter holds no slot: it claims one only when due, so a request cancelled or timed out while waiting
        # never pushes later ones out (T4.1 queue growth); _start hands back the claim of a refused request.
        while self.interval > 0:
            with BudgetModel._pace_lock:
                previous, now = BudgetModel._last_start, time.monotonic()
                if (wait := previous + self.interval - now) <= 0:
                    BudgetModel._last_start = now
                    return previous, now
            await sleep(wait)
        return None

    async def _start(self, messages, settings, parameters):
        claim = await self._pace()
        try:
            return self._reserve(messages, settings, parameters)
        except Exception:
            with BudgetModel._pace_lock:
                if claim and BudgetModel._last_start == claim[1]:
                    BudgetModel._last_start = claim[0]
            raise

    def _settle(self, ledger, reservation, usage, prices, count, max_tokens):
        cost = ledger.settle(reservation, usage, prices, count, max_tokens)
        with BudgetModel._session_lock:
            before = BudgetModel._session_nanos
            BudgetModel._session_nanos = after = before + cost
        cap = _nanos(SESSION_CAP_USD)
        if any(before < mark <= after for mark in (cap * 4 // 5, cap)):
            logger.warning(f"AI session spend {after / 1e9:.4f} USD of the {SESSION_CAP_USD} USD session cap")

    def _reserve(self, messages, settings, parameters):
        ledger = self.ledger()
        if ledger.limit == 0:
            raise BudgetError("budget_exhausted")
        if self.model_name not in self.prices:
            raise BudgetError()
        ledger.status()  # Fail before contacting the provider if previous spend cannot be recovered.
        count = _input_bound(messages, parameters)  # Local: no extra provider round trip per request.
        if count > MAX_INPUT_TOKENS:
            raise BudgetError()
        prices = self.prices[self.model_name]
        reservation = ledger.reserve(_charge(count, settings["max_tokens"], prices))
        return ledger, reservation, prices, count

    async def request(self, messages, model_settings, model_request_parameters):
        settings = self._bounded_settings(model_settings)
        ledger, reservation, prices, count = await self._start(messages, settings, model_request_parameters)
        response = await self.wrapped.request(messages, settings, model_request_parameters)
        self._settle(ledger, reservation, response.usage, prices, count, settings["max_tokens"])
        return response

    @asynccontextmanager
    async def request_stream(self, messages, model_settings, model_request_parameters, run_context=None):
        settings = self._bounded_settings(model_settings)
        ledger, reservation, prices, count = await self._start(messages, settings, model_request_parameters)
        async with self.wrapped.request_stream(messages, settings, model_request_parameters, run_context) as response:
            yield response
            self._settle(ledger, reservation, response.get().usage, prices, count, settings["max_tokens"])

    def _bounded_settings(self, model_settings):
        settings = dict(model_settings or {}, **self.forced)
        limit = settings.get("max_tokens", MAX_OUTPUT_TOKENS)
        if type(limit) is not int or limit <= 0:
            raise BudgetError()
        settings["max_tokens"] = min(limit, MAX_OUTPUT_TOKENS)
        return settings
