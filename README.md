# NumerForge — Agentic Multiplayer RTS

Unity 6 CSE-377 project: a two-player RTS (Photon Fusion 2 Host Mode) with an AI commander
(Pydantic AI agent → MCP tools → human-approved ActionPlan → host validation → execution).
Current implementation work follows the remediation plan, not historical completion reports.

## Start here

- [Current status](docs/ops/CURRENT_STATUS.md) (names the active task)
- [Remediation plan](docs/KAPSAMLI_EKSIK_GIDERME_PLANI_v1.md)
- [Project rules](AGENTS.md)
- [Document map](docs/ops/DOCUMENT_MAP.md)

## Project layout

`Assets/` contains the Unity game, `ai/` contains MCP/RAG/agent code, and
`ai/rag/knowledge/` is the canonical static game-data source. `evaluation/`
holds the 14 benchmark prompts and the raw results. Historical reports live in
`docs/archive/` and are not current specifications.

## AI topology

Each player runs their own AI stack on their own PC: Unity's loopback bridge (`127.0.0.1:8765`) → MCP server →
agent gateway → HUD. The bridge serves only the local session's team and ignores any team named in the query
(a mismatch gets 403). The host bridge reads Unity state directly; a client's bridge is fed by the fog-filtered
Player2 snapshot the host sends over Fusion (`ClientNetworkSync`). With no bridge, live-state tools return
"Live game data is temporarily unavailable" and the offline rule engine is tagged `[fallback_rules]`.

## Setup and run

[docs/setup.md](docs/setup.md) covers the Python environment, RAG index, start
order (Unity host → AI gateway → client), the Windows build
(`Builds/NumerForge.exe`), the two-instance Fusion launch (`-host` / `-client`),
tests and the evaluation run. Versions are in [VERSION_PINS.md](VERSION_PINS.md).
