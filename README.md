<div align="center">

<img src="docs/readme/hero.jpg" alt="NumerForge — a night-lit stronghold under the fog of war" width="100%">

### Command the numbers.

**A real-time strategy game where mathematics is magic, the fog hides everything, and an AI commander takes your orders in plain English.**

![Unity 6](https://img.shields.io/badge/Unity_6-000000?style=for-the-badge&logo=unity&logoColor=white) ![Photon Fusion](https://img.shields.io/badge/Photon_Fusion_2-00B0FF?style=for-the-badge) ![Python](https://img.shields.io/badge/Python-3776AB?style=for-the-badge&logo=python&logoColor=white) ![MCP](https://img.shields.io/badge/MCP-000000?style=for-the-badge) ![Pydantic AI](https://img.shields.io/badge/Pydantic_AI-E92063?style=for-the-badge)

**[⬇️ Download for Windows](https://github.com/tahircan2/NumerForge/releases)**

</div>

<div align="center">

### 🎬 Trailer

</div>

https://github.com/user-attachments/assets/83797c59-33ca-4b6f-82fb-c40cdb1914d8


---

## ⚔️ Night falls. The fog rolls in.

You cannot see the enemy. You can only see what your scouts see. Somewhere past the treeline, an army is massing — and every soldier, every stone, every spell is a number you can bend.

<table>
<tr>
<td width="50%"><img src="docs/readme/fog.jpg" alt="Cavalry riding out of the fog"><br><sub><b>Fog of war.</b> Nothing is certain until your riders see it.</sub></td>
<td width="50%"><img src="docs/readme/night_keep.jpg" alt="A torch-lit keep at night"><br><sub><b>Raise your stronghold.</b> 12 buildings, from the Town Center to the Observatory.</sub></td>
</tr>
<tr>
<td><img src="docs/readme/adepts.jpg" alt="Numeric Adepts casting a burst of violet magic"><br><sub><b>Numbers are power.</b> Numeric Adepts cast <code>ADD</code>, <code>MULTIPLY</code>, <code>POWER</code> — even <code>DERIVATIVE</code>.</sub></td>
<td><img src="docs/readme/melee.jpg" alt="Spearmen locking shields against red knights"><br><sub><b>Every adept counts.</b> Spearmen, archers, cavalry, scouts and siege — each one a counter to another.</sub></td>
</tr>
<tr>
<td><img src="docs/readme/siege.jpg" alt="Catapults lined up before a fortress"><br><sub><b>Siege.</b> Bring catapults to the walls.</sub></td>
<td><img src="docs/readme/clash.jpg" alt="Two armies colliding in the dark"><br><sub><b>Clash.</b> Two armies, one contested field.</sub></td>
</tr>
</table>

<div align="center">
<img src="docs/readme/charge.webp" alt="Cavalry charge in slow motion" width="100%">
</div>

## 🏰 Three ages of war

| Age | Name | What it unlocks |
|---|---|---|
| **I** | Age of Addition | Workers, spearmen, archers, Numeric Adepts · <code>ADD</code> <code>SUBTRACT</code> <code>MEASURE</code> |
| **II** | Age of Multiplication | Cavalry and siege · <code>MULTIPLY</code> <code>DIVIDE</code> |
| **III** | Age of Derivatives | The largest armies · <code>POWER</code> <code>DERIVATIVE</code> |

Gather food, wood and gold, grow your population, and out-think the other player in a live 2-player match. Storms and heatwaves sweep the contested centre of the map.

---

## 🧠 The AI Commander

> *"Enemy cavalry keeps raiding us. Train the right counters and rally my army at the Town Center."*

Type an order in plain English or Turkish. The commander reads the battlefield **through your own eyes** — fog included — and answers with a concrete plan. **Nothing happens until you approve it.**

<table>
<tr>
<td width="33%"><img src="docs/readme/ai_ask.jpg" alt="Asking the AI commander a question"><br><sub><b>1 · Ask.</b> Plain language, no commands to learn.</sub></td>
<td width="33%"><img src="docs/readme/ai_plan.jpg" alt="The proposed plan with costs and a validated stamp"><br><sub><b>2 · It plans.</b> Every step is checked against the game's rules first.</sub></td>
<td width="33%"><img src="docs/readme/ai_approve.jpg" alt="The plan approved and executing"><br><sub><b>3 · You decide.</b> Approve, reject, ask why, or revise.</sub></td>
</tr>
</table>

| | |
|---|---|
| 🌫️ **Fair by design** | The agent sees only what the asking player sees; hidden state is filtered before it reaches the model |
| 🛡️ **Validated** | Every plan is schema-checked, dry-run against the game rules, re-validated on the current state, then executed by the host |
| 📚 **Grounded** | Rules and unit data come from a local knowledge base (RAG), not guesses |
| 🌐 **Multiplayer** | Photon Fusion 2 Host Mode; the AI runs only on the host, clients ask over the network and hold no API key |
| 🤖 **Offline fallback** | A rule-based solo bot plays when there is no API key or no network |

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

### Evaluation (40 prompts, TR + EN)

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

---

<div align="center">
<img src="docs/readme/volley.jpg" alt="An army at night lit by fire" width="100%">
</div>

## ▶️ Play it

**Just play:** grab the Windows build from [Releases](https://github.com/tahircan2/NumerForge/releases).

**From source:** [`docs/setup.md`](docs/setup.md). In short: open the project in **Unity 6**, set up the Python env with `uv`, press Play on the host (it starts the AI gateway), or launch two builds with `-host` / `-client`.

## 📖 Docs

[Architecture & AI topology](docs/ARCHITECTURE.md) · [Build from source](docs/BUILD_FROM_SOURCE.md) · [Setup](docs/setup.md) · [Version pins](VERSION_PINS.md) · [Security tests](evaluation/SECURITY_TESTS.md)

## What is in this repository

Game code (C#), scenes, project settings, the Python AI gateway/MCP server and the evaluation suite.
Third-party assets (Asset Store packs, Photon Fusion SDK, Mixamo animations) are **not** included because their licenses forbid redistribution, so the project will not open complete without them; the release build contains everything. **How to add them yourself:** [`docs/BUILD_FROM_SOURCE.md`](docs/BUILD_FROM_SOURCE.md). Credits and licenses for all third-party content: [`THIRD_PARTY_NOTICES.txt`](THIRD_PARTY_NOTICES.txt) · [`docs/assets/LICENSES.md`](docs/assets/LICENSES.md).

## License

© 2026 Tahircan Saçlı. All rights reserved.

The source is published for viewing and portfolio purposes only. No permission is granted to copy, modify, redistribute or use any part of it, commercially or otherwise, without written permission from the author. Third-party content keeps its own license.

<div align="center">
<img src="docs/readme/cavalry.jpg" alt="Cavalry at full gallop" width="100%">

<sub>Course project for CSE-377 (Akdeniz University).</sub>
</div>
