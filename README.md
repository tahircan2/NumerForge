# İKİ MASA — Agentic Multiplayer RTS
### CSE-377 Game Programming — Final Project

> **Master Design Doc:** `CSE377_Iki_Masa_MASTER_v1_2.md` (project root, one level up)

## Version Pins

See [`VERSION_PINS.md`](VERSION_PINS.md) for exact versions used. Versions listed
in the design doc (Section 95, 114, 120) are **targets, not guarantees** — always
verify against the pins file before implementing.

## Project Structure

```
CSE377-RTS/              ← Unity 6 project ROOT (opened directly in Unity Hub)
├── Assets/
│   └── Scripts/          C# source (Core, Units, Buildings, Combat, AI, ...)
├── ProjectSettings/      Unity auto-generated
├── Packages/             Unity auto-generated
├── ai/
│   ├── mcp-server/       Python MCP server (8 tools)
│   ├── agent/            LangGraph agent + ActionPlan schema
│   └── rag/              Knowledge base + index builder
├── evaluation/           14-prompt test set + results
├── docs/                 Architecture + setup docs
├── AGENTS.md             AI coding assistant rules
└── .agents/              Antigravity skill files + MCP config
```

## Quick Setup

### Python (MCP Server + Agent)

```bash
cd ai/mcp-server
python -m venv .venv
.\.venv\Scripts\Activate.ps1    # Windows PowerShell
pip install -r requirements.txt
cp .env.example .env
# Edit .env: add OPENAI_API_KEY
```

```bash
cd ai/rag
python build_index.py           # Build RAG index from knowledge/
```

```bash
cd ai/mcp-server
python server.py                # Start MCP server
```

### Unity

1. Open Unity Hub → Add → select the `CSE377-RTS/` root folder (NOT a subfolder)
2. Install Package Manager packages (see `docs/setup.md`)
3. Photon Fusion: add App ID from Photon Dashboard to `PhotonAppSettings`

## Secrets — NEVER commit to Git

- `OPENAI_API_KEY`
- `PHOTON_APP_ID`
- `.env` files

## Development Phases (Section 97)

| Phase | Focus | Status |
|-------|-------|--------|
| 0 | Project skeleton (this file!) | ✅ |
| 1 | Unity core: grid, A*, worker, combat, fog | ⬜ |
| 2 | Photon Fusion integration | ⬜ |
| 3 | VisibilityService + SafeSnapshot | ⬜ |
| 4 | MCP server + LangGraph agent + RAG | ⬜ |
| 5 | HITL approval UI + security tests | ⬜ |
| 6 | Evaluation + report + final demo | ⬜ |
