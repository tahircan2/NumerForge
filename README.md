<div align="center">

<img src="docs/assets/numerforge_logo.png" width="140" alt="NumerForge logo">

# NumerForge

**A 2-player real-time strategy game with an AI commander you can talk to.**
Ask in plain Turkish or English. The agent reads live game state through MCP tools and proposes a plan; you approve it, the host validates it, then it executes.

![Unity 6](https://img.shields.io/badge/Unity_6-000000?style=flat-square&logo=unity&logoColor=white)
![Photon Fusion](https://img.shields.io/badge/Photon_Fusion_2-00B0FF?style=flat-square)
![Python](https://img.shields.io/badge/Python-3776AB?style=flat-square&logo=python&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-000000?style=flat-square)
![RAG](https://img.shields.io/badge/RAG-6E56CF?style=flat-square)
![Pydantic AI](https://img.shields.io/badge/Pydantic_AI-E92063?style=flat-square)

<img src="docs/screenshots/map.png" alt="NumerForge gameplay" width="900">

</div>

## Features

| | |
|---|---|
| 🧠 **AI commander** | Pydantic AI agent → MCP tools → **human-approved ActionPlan** → host validation → execution |
| 🌐 **Multiplayer** | Photon Fusion 2 Host Mode; the AI runs only on the host, clients ask over the network and hold no API key |
| 🌫️ **Fog of war** | The agent sees only what the asking player sees; a per-team ticket enforces it |
| 📚 **RAG** | Game rules and unit data are retrieved from a local knowledge base, not guessed |
| 🛡️ **Validated by design** | Every plan is dry-run against the game's own rules before the player is shown it |
| 🤖 **Offline fallback** | Rule-based solo bot when no API key or no network |
## Gameplay


https://github.com/user-attachments/assets/83797c59-33ca-4b6f-82fb-c40cdb1914d8


## Screenshots

| Army and command HUD | Unit models |
|:---:|:---:|
| <img src="docs/screenshots/army.png" width="440"> | <img src="docs/screenshots/units.png" width="440"> |

## How the AI commander works

```mermaid
graph LR
    P["Player question (TR / EN)"] --> R["AiRequestRouter (Unity)"]
    R --> G["Agent gateway"]
    G --> A["Pydantic AI agent"]
    A <--> M["MCP tools: state, knowledge, cost"]
    M <--> U["Unity bridge (fog-filtered)"]
    A --> V["/validate_plan dry-run"]
    V --> H["Player approves"] --> X["Host executes"]
```

## Evaluation (40 prompts, TR + EN)

| Metric | Result |
|---|---|
| Intent accuracy | **95.0%** |
| Tool-call F1 (strict) | **86.3%** (recall 94.1%) |
| Plans schema-valid | **100%** |
| Plans valid after validator loop | **100%** (80% on first try) |
| Hidden-data leaks / unauthorized actions | **0 / 0** |
| Latency P50 / P95 | 4.9 s / 13.8 s |
| Cost per question | ≈ $0.01 |

Details: [`evaluation/evaluation_summary.md`](evaluation/evaluation_summary.md)

## Run it

Full guide: [`docs/setup.md`](docs/setup.md). In short: open the project in **Unity 6**, set up the Python env with `uv`, press Play on the host (it starts the AI gateway), or launch two builds with `-host` / `-client`.

## Docs

[Architecture & AI topology](docs/ARCHITECTURE.md) · [Build from source](docs/BUILD_FROM_SOURCE.md) · [Setup](docs/setup.md) · [Version pins](VERSION_PINS.md) · [Security tests](evaluation/SECURITY_TESTS.md)

## Download

A playable Windows build is on the [Releases](https://github.com/tahircan2/NumerForge/releases) page.

## What is in this repository

Game code (C#), scenes, project settings, the Python AI gateway/MCP server and the evaluation suite.
Third-party assets (Asset Store packs, Photon Fusion SDK, Mixamo animations) are **not** included because their licenses forbid redistribution, so the project will not open complete without them; the release build contains everything. **How to add them yourself:** [`docs/BUILD_FROM_SOURCE.md`](docs/BUILD_FROM_SOURCE.md). Credits and licenses for all third-party content: [`THIRD_PARTY_NOTICES.txt`](THIRD_PARTY_NOTICES.txt) · [`docs/assets/LICENSES.md`](docs/assets/LICENSES.md).

## License

© 2026 Tahircan Saçlı. All rights reserved.

The source is published for viewing and portfolio purposes only. No permission is granted to copy, modify, redistribute or use any part of it, commercially or otherwise, without written permission from the author. Third-party content keeps its own license.

<sub>Course project for CSE-377 (Akdeniz University).</sub>
