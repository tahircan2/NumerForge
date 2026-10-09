# Setup Guide — NumerForge / CSE-377

> Exact versions: [`VERSION_PINS.md`](../VERSION_PINS.md).

## Prerequisites

- Windows 10/11
- Unity Hub + Unity 6000.6.0f1
- Python 3.11+ (verified 3.14)
- Git, internet access (Photon Cloud)

## Python environment

```powershell
cd ai/mcp-server
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
copy .env.example .env
# Edit .env: set OPENAI_API_KEY. OPENAI_MODEL is the single model setting for agent, gateway and benchmark
# (gpt-6-luna for development/tests, gpt-5.4-mini for the presentation).
```

Every command below runs inside this venv.

Or with [uv](https://docs.astral.sh/uv/) (same pins, locked in `ai/uv.lock`): `uv sync --project ai` creates
`ai/.venv`, which the game's AI launcher also finds. Run commands with `uv run --project ai python …`.

## Game knowledge (RAG)

Nothing to build: `search_game_knowledge` reads `ai/rag/knowledge/` directly (name/alias match + BM25, Turkish and
English). After a knowledge change, refresh the manifest:

```powershell
python ai/rag/knowledge_base.py --manifest
```

## Unity project

1. Unity Hub → Add → the repository root (`CSE377-RTS/`), open with 6000.6.0f1.
2. Photon Fusion 2 is already in `Assets/Photon/`. The App ID is set in the Fusion Hub
   (Tools → Fusion → Fusion Hub) and stored in `PhotonAppSettings.asset`.
3. Open `Assets/Scenes/MainScene.unity`.

## Start order (one match)

1. **Unity host** — Editor Play Mode (or the build with `-host`). The host starts
   `UnityLiveStateBridge` on `http://127.0.0.1:8765` (read-only AI state + plan validation).
2. **AI gateway** — nothing to start (A5): the host game starts `ai/agent/agent_server.py` (port 8766) with the venv
   Python (`ai/mcp-server/.venv`, repo-root `.venv`, `NUMERFORGE_PYTHON`, else `python` on PATH), restarts it after a
   crash and stops it on quit; output goes to `ai_service.log` in the game's persistent data folder. A gateway you start
   yourself (`python ai/agent/agent_server.py`) is used as is ("harici servis"). Key and model: **Ayarlar → Yapay Zekâ**
   (key stored in the user profile, passed as `OPENAI_API_KEY`; `.env` only fills unset variables) → "Kaydet ve test et".
3. **MCP server** — nothing to start: the agent gateway starts `ai/mcp-server/server.py` over stdio on the first question and keeps that one session open.
   For a standalone inspection run: `python ai/mcp-server/server.py`.
4. **Client** — the standalone build with `-client` (see below). The client needs no Python, key or gateway: its
   AI panel asks the host's AI service over Photon.

CLI agent check: `python ai/agent/agent_runner.py "What counters Cavalry?"`.

## Windows build

Unity menu **Build → Build Windows Standalone (1920x1080)** (`Assets/Scripts/Editor/BuildScript.cs`) writes
`Builds/NumerForge.exe`. `Builds/` is local output and is not committed.

AI service package (host needs no Python): build it first on Windows with
`uv run --project ai --group package python ai/build_package.py` → `ai/dist/AiService/numerforge-ai.exe`
(PyInstaller one folder; knowledge + ActionPlan schema inside, no `.env` or key — the script fails if it finds one).
The build menu copies it to `Builds/AiService/`, where the game starts it first; without it the build logs a warning
and falls back to the repo's Python. `numerforge-ai mcp` is the MCP server sub-command the gateway uses itself.

## Two-instance launch (Fusion Host Mode)

1. Player 1 (host): Unity Editor Play Mode, or `Builds\NumerForge.exe -host`.
2. Player 2 (client): `Builds\NumerForge.exe -client`.
3. Both join the Fusion session `NumerForge_Room_1` (override with `-room <name>`); press Ready in both lobbies.
4. Over the internet: enter the same **Oda Kodu** in the lobby; the host presses **Oda Kur**, the friend
   **Odaya Katıl**. Everything (lobby, ready, map, commands, snapshots) goes through Photon Cloud; no IP, port or
   LAN setup. The HTTP bridge listens on `127.0.0.1` only, for the local AI/MCP stack.
5. Solo without Photon: `-offline`.

## Tests

```powershell
pytest ai/mcp-server/tests
pytest ai/agent
```

Unity self-checks run through the Unity CLI, e.g.
`unity command eval 'return PathfindingSelfCheckRunner.RunAllTests();'`.

Bot-vs-bot arena (A6-04; Editor open, not in Play Mode): `unity command eval 'return BotArenaRunner.Run("Easy,Normal,Hard", 4);'`
plays every difficulty pair on shared seeds with sides swapped (one Play Mode session per match, 4× time scale, 25-minute
cap) and appends to `evaluation/bot_arena/results.csv`; `…BotArenaRunner.Summary();` writes `evaluation/bot_arena/summary.md`
(win rate per difficulty + regression check Easy < Normal < Hard); `…BotArenaRunner.Stop();` cancels the queue.

## Evaluation (40 prompts, TR + EN)

With the Unity host in a match and the key set (`OPENAI_API_KEY` or `.env`):

```powershell
uv run --project ai python ai/agent/evaluation_runner.py
```

Runs `evaluation/prompts.jsonl` (20 Turkish + 20 English: knowledge, live state, plan, advice, clarify, out of scope,
security, follow-up, stale plan) and writes `evaluation/results.csv` (one row per prompt), `evaluation/evaluation_report.json`
and `evaluation/evaluation_summary.md`: intent accuracy, strict tool P/R/F1, plan validity before/after the validator
loop, numbers grounded in tool data, reply language, P50/P95 latency, cost per question and the security fields. Plans
are validated by the real Unity `GameActionValidator` through the bridge `/validate_plan` endpoint (validation only,
never executed). Cost uses the list price of `OPENAI_MODEL` (`LIST_PRICES` in `evaluation_runner.py`, cached input
counted separately); `EVAL_PRICE_IN_PER_M` / `EVAL_PRICE_CACHED_PER_M` / `EVAL_PRICE_OUT_PER_M` override it for other
models. `EVAL_IDS=TR-K1,EN-L2,...` runs only those prompts (cheap model A/B).

Never commit `.env` files, `Library/` or `Builds/`.
