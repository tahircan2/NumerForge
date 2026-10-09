# VERSION PINS — NumerForge / CSE-377

> Section 95 + Section 120 of the master design doc require all versions to be
> pinned here. AI coding assistants must NOT treat these as fixed until verified.
> Update this file whenever a version is confirmed during setup.

## Game Engine

| Tool | Target | Verified (fill in) |
|------|--------|--------------------|
| Unity | 6000.6.0f1 (Unity 6) | ✅ 6000.6.0f1 confirmed |
| Photon Fusion | 2 (Host Mode) | ✅ Fusion 2.1.3 Stable 2390 (F7-01) |
| Photon SDK install method | `.unitypackage` import into `Assets/Photon/` | ✅ F7-01 |
| PrimeTween | npm scoped registry `com.kyrylokuzyk` (`registry.npmjs.org`) | ✅ com.kyrylokuzyk.primetween 1.4.11 (PT-1) |

## Python Backend

| Library | Target | Verified |
|---------|--------|----------|
| Python | 3.11+ | ✅ 3.14.5 |
| MCP Python SDK | v2 (2026-07-28 spec) | ✅ mcp 2.2.0 |
| openai | latest stable | ✅ 3.23.0 |
| pydantic-ai-slim[openai,mcp] | 2.x | ✅ 2.53.0 (MCP client via fastmcp-slim 4.0.10) |
| pydantic | v2 | ✅ 2.13.5 |
| jsonschema | latest stable | ✅ 4.26.0 |
| RAG library | none (owner D-AI-4): `ai/rag/knowledge_base.py`, alias match + BM25, stdlib only | ✅ |

## LLM

| Item | Value |
|------|-------|
| Provider | OpenAI |
| Model | `gpt-5.4-mini` presentation/play (code default, owner D-AI-3); `gpt-6-luna` development/tests (owner 2026-10-09, AR-Q3) |
| Model config | `OPENAI_MODEL` in `ai/mcp-server/.env` → `agent_runner.MODEL_NAME` (single source per run) |
| API Key env var | `OPENAI_API_KEY` |

## MCP Protocol

| Item | Value |
|------|-------|
| Spec release | 2026-07-28 |
| Python SDK major | v2 (2.2.0) |

## Notes

- The design doc mentions specific version numbers in Sections 95, 114, 120.
  Those are aspirational targets. **Always run `pip show <pkg>` and `unity --version`
  after installation to confirm and update this table.**
- The Photon Fusion App ID is set through the Fusion Hub
  (`Assets/Photon/Fusion/Resources/PhotonAppSettings.asset`), not in `.env`.
- Evaluation rows record the model name; re-run `ai/agent/evaluation_runner.py`
  whenever `OPENAI_MODEL` changes.
