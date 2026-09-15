# VERSION PINS — İki Masa / CSE-377

> Section 95 + Section 120 of the master design doc require all versions to be
> pinned here. AI coding assistants must NOT treat these as fixed until verified.
> Update this file whenever a version is confirmed during setup.

## Game Engine

| Tool | Target | Verified (fill in) |
|------|--------|--------------------|
| Unity | 6000.6.0f1 (Unity 6) | ✅ confirmed |
| Photon Fusion | 2.x (latest stable) | ⬜ |
| Photon SDK install method | Package Manager / manual | ⬜ |

## Python Backend

| Library | Target | Verified |
|---------|--------|-|
| Python | 3.11+ | ⬜ |
| MCP Python SDK | v2 (2026-07-28 spec) | ⬜ |
| openai | latest stable | ⬜ |
| langgraph | latest stable | ⬜ |
| langchain-openai | latest stable | ⬜ |
| pydantic | v2 | ⬜ |
| jsonschema | latest stable | ⬜ |
| RAG library | TBD (ChromaDB / FAISS / other) | ⬜ |

## LLM

| Item | Value |
|------|-------|
| Provider | OpenAI |
| Model | TBD (gpt-4o / gpt-4o-mini) |
| API Key env var | `OPENAI_API_KEY` |

## MCP Protocol

| Item | Value |
|------|-------|
| Spec release | 2026-07-28 |
| Python SDK major | v2 |

## Notes

- The design doc mentions specific version numbers in Sections 95, 114, 120.
  Those are aspirational targets. **Always run `pip show <pkg>` and `unity --version`
  after installation to confirm and update this table.**
- Photon App ID is stored in `.env` (never in Git).
