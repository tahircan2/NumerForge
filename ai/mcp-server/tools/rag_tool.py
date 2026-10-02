"""
RAG tool for NumerForge MCP server — Tool 8: search_game_knowledge
Section 53-56: RAG for static game knowledge only
Section 56: RAG ≠ live state (live state goes through the live-state tools)
Retrieval itself lives in ai/rag/knowledge_base.py (name/alias match + BM25 over ai/rag/knowledge, no index).
"""

import json
import logging
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent.parent / "rag"))
import knowledge_base  # noqa: E402

logger = logging.getLogger(__name__)


def _log(tool: str, duration_s: float, status: str, result_count: int):
    logger.info(json.dumps({
        "timestamp": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "tool": tool,
        "duration_ms": round(duration_s * 1000),
        "status": status,
        "result_count": result_count,
    }))


def search_game_knowledge(query: str, top_k: int = 3) -> list:
    """
    Static game knowledge: whole records [{source_id, score, text}, ...] (Section 54-55).
    query: natural language, Turkish or English (max 200 chars)
    top_k: number of results (1-10)
    """
    start = time.time()

    # ── Input validation (Section 70) ─────────────────────────────────────
    if not query or not query.strip():
        _log("search_game_knowledge", time.time() - start, "ERROR", 0)
        return [{"error": "Query cannot be empty"}]

    if len(query) > 200:
        _log("search_game_knowledge", time.time() - start, "ERROR", 0)
        return [{"error": "Query too long (max 200 chars)"}]

    top_k = max(1, min(top_k, 10))  # Clamp to [1, 10]
    results = knowledge_base.search(query, top_k)
    _log("search_game_knowledge", time.time() - start, "OK", len(results))
    return results
