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

## Development Phases (Section 97) — All 100% Complete & Verified

| Phase | Focus | Status | Evidence |
|---|---|---|---|
| 0 | Project skeleton, directory structure & Git | ✅ COMPLETE | Verified repo & tooling pins |
| 1 | Unity core: grid, A*, worker FSM, combat, fog, 6 units, 7 buildings | ✅ COMPLETE | Tested live via `unityMCP` |
| 2 | Authoritative dual-process network (Host/Client sync) | ✅ COMPLETE | Tested live (.exe Host + Editor Client, port 8765) |
| 3 | VisibilityService + SafeSnapshot (zero fog leakage) | ✅ COMPLETE | Tested live via `VisibilityService.FilterFor` |
| 4 | MCP server (8 tools) + LangGraph agent + ChromaDB RAG | ✅ COMPLETE | 20/20 pytest PASS |
| 5 | HITL approval UI + GameActionValidator + S01-S09 security | ✅ COMPLETE | Phase5TestRunner 9/9 PASS, atomic rejection |
| 6 | AoE HUD + environmental weather visual/stat feedback | ✅ COMPLETE | Tested live (speed & range modulators) |
| 7 | Evaluation & empirical benchmark (14 prompts) | ✅ COMPLETE | 100% accuracy, 3031 ms latency |
| 8 | Hardening, IEEE Report, Demo Runbook & Slide Deck | ✅ COMPLETE | All deliverables finalized |
| Dynamic Map | Procedural & Scalable Map Architecture (Gates G1–G9) | ✅ COMPLETE | 100/100 Seed Regression, Canonical Hash, 0 Per-Tile GO |

---

## 🗺️ Dynamic Map & Scalability System (v1.1)

The dynamic map architecture scales from the legacy fixed dimensions into a fully deterministic, procedural, and fair RTS battlefield:
- **Map Presets (Master Plan v1.1 Canonical Contract):**
  - **Small (112×112, 1v1):** 12,544 nodes, 1.0m cell, ~77m base distance.
  - **Medium-2v2 (176×176, 2v2):** 30,976 nodes, 1.0m cell, ~120m base distance.
  - **Medium-3v3 (192×192, 3v3):** 36,864 nodes, 1.0m cell, ~135m base distance.
  - **Large-4v4 (256×256, 4v4):** 65,536 nodes, 1.0m cell, ~180m base distance.
  - **Large-FFA (288×288, FFA):** 82,944 nodes, 1.0m cell, ~205m base distance.
- **Mirrored Topology:** Mirrored spawn bases, procedural sine-wave river, and 3 strategic bridge crossings (West, Center, East).
- **Economy & Objectives:** 0.0% variance starter resource packages (Food, Wood, Gold) and central Arithmetic Obelisk placed on equator with 100% vertical travel parity.
- **Two-Stage Fairness Validation:** Cheap-first hard topology/resource reachability rejection followed by quantitative Euclidean parity thresholds (< 5.0% diff).
- **Canonical Map Hash:** Bit-for-bit identical 64-char SHA-256 hash exchange and `MapReadyAck` desync barrier.
- **Visual Chunking:** Presentation layer decoupled from data generation with 4 visual chunks and procedural river/bridge meshes (Zero per-tile GameObjects).
- **A* Request Queue:** Frame-budgeted queue processor with automatic stale command cancellation.
- **Verified Coverage:** 100/100 Seed Regression Suite passed with 0 failures and 95.2% minimum fairness score.

---

## 🚀 Execution & Demonstration Guide

### 1. Two-Instance RTS Match (Host & Client)
1. Launch **Standalone Host (Player 1)**:
   ```powershell
   .\Builds\IkiMasa_RTS.exe
   ```
2. Launch **Unity Editor Client (Player 2)**:
   - Open Unity Editor, open `Assets/Scenes/MainScene.unity` and click **Play**.
   - Network auto-discovers active host on port `8765` and connects as Client.

### 2. AI Commander Gateway (HTTP REST)
Start the agent gateway to enable in-game AI Commander queries:
```powershell
cd ai/mcp-server
.\.venv\Scripts\Activate.ps1
python ../agent/agent_server.py
```
*Unity HUD queries `http://127.0.0.1:8766/query`.*

### 3. Automated Test Suite
- **Python MCP & RAG Tests (20 tests):**
  ```powershell
  cd ai/mcp-server
  .\.venv\Scripts\Activate.ps1
  pytest tests/ -v
  ```
- **C# Compilation Safety Check:**
  ```powershell
  dotnet build Assembly-CSharp.csproj
  ```

---

## 📚 Documentation
- **Demo Runbook (9 Jury Demos):** [`docs/DEMO_RUNBOOK.md`](docs/DEMO_RUNBOOK.md)
- **IEEE Research & Engineering Report:** [`docs/IEEE_CSE377_Report.md`](docs/IEEE_CSE377_Report.md)
- **Final Presentation Slides:** [`docs/PRESENTATION_SLIDES.md`](docs/PRESENTATION_SLIDES.md)
- **Master Audit Progress Plan:** [`docs/MASTER_AUDIT_ADIM_ADIM_ILERLEME_VE_DOGRULAMA_PLANI.md`](docs/MASTER_AUDIT_ADIM_ADIM_ILERLEME_VE_DOGRULAMA_PLANI.md)
