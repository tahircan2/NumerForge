"""
RAG tool for İki Masa MCP server — Tool 8: search_game_knowledge
Section 53-56: RAG for static game knowledge only
Section 56: RAG ≠ live state (live state goes through tools 1-7)
"""

import os
import time
import json
import logging
from pathlib import Path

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
    RAG retrieval from static game knowledge base.
    Returns [{source_id, score, text}, ...] (Section 54-55).
    
    Phase 4: Replace placeholder with actual vector search via chosen RAG library.
    query: natural language search (max 200 chars)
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

    try:
        # TODO Phase 4: Replace with actual RAG index lookup
        # Example with ChromaDB:
        #   collection = chroma_client.get_collection("iki_masa_knowledge")
        #   results = collection.query(query_texts=[query], n_results=top_k)
        # Example with FAISS:
        #   embeddings = openai_client.embeddings.create(...)
        #   distances, indices = faiss_index.search(...)

        # Placeholder: naive keyword search over knowledge files
        results = _naive_keyword_search(query, top_k)
        
        _log("search_game_knowledge", time.time() - start, "OK", len(results))
        return results

    except Exception as e:
        _log("search_game_knowledge", time.time() - start, "ERROR", 0)
        return [{"error": str(e)}]


def _naive_keyword_search(query: str, top_k: int) -> list:
    """
    Temporary keyword search used until RAG library is chosen.
    Phase 4: Replace this entire function with vector similarity search.
    """
    knowledge_dir = Path(__file__).parent.parent.parent / "rag" / "knowledge"
    results = []
    query_lower = query.lower()

    # Search JSON files
    for json_file in knowledge_dir.glob("*.json"):
        try:
            with open(json_file, "r", encoding="utf-8") as f:
                records = json.load(f)
            if not isinstance(records, list):
                records = [records]
            for record in records:
                text = json.dumps(record).lower()
                # Simple relevance: count keyword matches
                score = sum(word in text for word in query_lower.split()) / max(len(query_lower.split()), 1)
                if score > 0:
                    results.append({
                        "source_id": record.get("id", json_file.stem),
                        "score": round(score, 3),
                        "text": json.dumps(record, ensure_ascii=False)[:500],
                    })
        except Exception:
            continue

    # Search markdown files
    for md_file in knowledge_dir.glob("*.md"):
        try:
            with open(md_file, "r", encoding="utf-8") as f:
                content = f.read()
            paragraphs = content.split("\n\n")
            for i, para in enumerate(paragraphs):
                para_lower = para.lower()
                score = sum(word in para_lower for word in query_lower.split()) / max(len(query_lower.split()), 1)
                if score > 0:
                    results.append({
                        "source_id": f"{md_file.stem}_p{i}",
                        "score": round(score, 3),
                        "text": para[:500],
                    })
        except Exception:
            continue

    # Sort by score, return top_k
    results.sort(key=lambda x: x["score"], reverse=True)
    return results[:top_k]
