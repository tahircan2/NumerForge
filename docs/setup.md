# Setup Guide — İki Masa / CSE-377

> See also: [`VERSION_PINS.md`](../VERSION_PINS.md) for exact versions.

## Prerequisites

- Windows 10/11
- Unity Hub + Unity 6 LTS
- Python 3.11+
- Node.js (for context7 MCP)
- Git

## Python Environment Setup

```powershell
cd ai/mcp-server
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
cp .env.example .env
# Edit .env: add OPENAI_API_KEY
```

## Build RAG Index

```powershell
cd ai/rag
python build_index.py
# Output: ai/rag/index/knowledge_index.json (placeholder until Phase 4)
```

## Run MCP Server

```powershell
cd ai/mcp-server
.\.venv\Scripts\Activate.ps1
python server.py
```

## Run Agent (test)

```powershell
cd ai/agent
python agent_runner.py "What counters Cavalry?"
python agent_runner.py "How should I defend North Gate?"
```

## Run Tests

```powershell
cd ai/mcp-server
pytest tests/ -v
```

## Unity Setup (Phase 1)

1. Open Unity Hub → Add → select `UnityRTS/` folder
2. Package Manager → Install:
   - `com.unity.ide.antigravity` (External Script Editor)
   - Photon Fusion 2.x only after the F7 architecture decision in
     `docs/KAPSAMLI_EKSIK_GIDERME_PLANI_v1.md`
3. ProjectSettings → AI → Unity MCP Server → Integrations → Gemini → Configure
4. Add Photon App ID to `.env` and to PhotonAppSettings asset

## Two-Instance Demo (Phase 2+)

1. Run Unity Editor as Player 1 (host)
2. Build standalone .exe → run as Player 2 (client)
3. Both connect to same Photon session via App ID

## Git Setup

```bash
git init
git add .
git commit -m "feat: project skeleton (Phase 0)"
```

Never commit `.env` files or `UnityRTS/Library/`.
