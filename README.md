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

The AI runs only on the host PC (owner decision D-AI-2). Every AI panel asks through `AiRequestRouter`: on the
host it calls the local agent gateway (`127.0.0.1:8766`) directly; on the client it sends the question to the host
over Photon Fusion (reliable data `AiQuery`) and gets `AiProgress` / `AiReply` back. The client runs no Python, holds
no API key and opens no port.

On the host, the router takes the asking team from the Fusion connection (`FusionSession.TeamOf`), never from the
message; allows one pending question per team, at least 2 s apart and at most 20 a minute; and issues a random
ticket for that team (60 s, revoked with the reply). The ticket travels gateway → agent → MCP `_meta` → the
`X-NumerForge-Ticket` header of every bridge read and of the `/validate_plan` dry-run. Unity's loopback bridge
(`127.0.0.1:8765`) serves the ticket's team, fog-filtered by `VisibilityService`; a request without a ticket gets
the host's own team, and an unknown or expired ticket gets 403. A team named in the query string never selects a team.

The host never shows the client's question or reply: the reply goes only to the asking connection, and the router
and gateway log metadata (team, length, timing), not text. Host Mode trust limit: the host process holds all game
state anyway (plan §3.2). With the gateway or Unity down, the panel shows an error and offers no plan; there is no
stand-in rule engine.

The host game owns the AI service (A5, `AiServiceHost`): it starts the gateway when it is host or offline, polls
`/health`, restarts it after a crash (backoff, at most 5 in a row), and stops it on quit or when it becomes a client;
the gateway also exits by itself once the game process is gone. The OpenAI key and model come from
**Ayarlar → Yapay Zekâ** (key kept in the user profile, never in the repo, PlayerPrefs, logs or Photon); its
"Kaydet ve test et" button restarts the service and makes one tiny model call (`POST /selftest`).

## Setup and run

[docs/setup.md](docs/setup.md) covers the Python environment, RAG index, start
order (Unity host, which starts the AI gateway → client), the Windows build
(`Builds/NumerForge.exe`), the two-instance Fusion launch (`-host` / `-client`),
tests and the evaluation run. Versions are in [VERSION_PINS.md](VERSION_PINS.md).
