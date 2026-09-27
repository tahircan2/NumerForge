# VERSION PINS — İki Masa / CSE-377

> Section 95 + Section 120 of the master design doc require all versions to be
> pinned here. AI coding assistants must NOT treat these as fixed until verified.
> Update this file whenever a version is confirmed during setup.

## Game Engine

| Tool | Target | Verified (fill in) |
|------|--------|--------------------|
| Unity | 6000.6.0f1 (Unity 6) | ✅ 6000.6.0f1 confirmed |
| Photon Fusion / Netcode | 2.x (Host Mode architecture) | ⏸ Not installed; F7 decision pending |
| Photon SDK install method | Package Manager | ⏸ Not verified |

## Python Backend

| Library | Target | Verified |
|---------|--------|----------|
| Python | 3.11+ | ✅ 3.14.5 |
| MCP Python SDK | v2 (2026-07-28 spec) | ✅ mcp 2.2.0 |
| openai | latest stable | ✅ 3.14.1 |
| langgraph | latest stable | ✅ 1.2.11 |
| langchain-openai | latest stable | ✅ 1.6.2 |
| pydantic | v2 | ✅ 2.13.5 |
| jsonschema | latest stable | ✅ 4.26.0 |
| RAG library | ChromaDB | ✅ chromadb 1.5.9 |

## LLM

| Item | Value |
|------|-------|
| Provider | OpenAI |
| Model | gpt-4o (pinned) |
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
- Photon App ID is required only if the deferred F7 decision adopts Fusion; it
  must never be committed.
