"""
RAG tool for NumerForge MCP server — Tool 8: search_game_knowledge
Section 53-56: RAG for static game knowledge only
Section 56: RAG ≠ live state (live state goes through tools 1-7)
"""

import time
import json
import logging
from pathlib import Path

logger = logging.getLogger(__name__)

# Import before the MCP stdio loop starts: on Windows an import inside a tool call waited ~40 s behind the
# server's pending stdin read, so the agent timed out on every RAG question.
try:
    import chromadb
except ImportError:
    chromadb = None

INDEX_DIR = Path(__file__).resolve().parent.parent.parent / "rag" / "index"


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
    RAG retrieval from ChromaDB static game knowledge base.
    Returns [{source_id, score, text}, ...] (Section 54-55).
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
        if chromadb is None:
            raise ImportError("chromadb not installed")
        client = chromadb.PersistentClient(path=str(INDEX_DIR))
        collection = client.get_collection("iki_masa_knowledge")

        raw = collection.query(
            query_texts=[query],
            n_results=top_k,
        )

        results = []
        for i, doc in enumerate(raw["documents"][0]):
            meta = raw["metadatas"][0][i] if raw.get("metadatas") else {}
            dist = raw["distances"][0][i] if raw.get("distances") else 1.0
            score = round(max(0.0, 1.0 - dist), 3)  # cosine distance → similarity

            results.append({
                "source_id": raw["ids"][0][i],
                "score":     score,
                "text":      doc[:500],
            })

        _log("search_game_knowledge", time.time() - start, "OK", len(results))
        return results

    except Exception as e:
        # Fallback to naive keyword search if ChromaDB index not built yet
        logger.warning(f"ChromaDB unavailable ({e}), falling back to keyword search.")
        results = _naive_keyword_search(query, top_k)
        _log("search_game_knowledge", time.time() - start, "FALLBACK", len(results))
        return results


def _naive_keyword_search(query: str, top_k: int) -> list:
    """
    Fallback keyword search used when ChromaDB index is not yet built.
    Run build_index.py to create the ChromaDB index.
    """
    knowledge_dir = Path(__file__).parent.parent.parent / "rag" / "knowledge"
    results = []
    query_lower = query.lower()

    for json_file in knowledge_dir.glob("*.json"):
        try:
            with open(json_file, "r", encoding="utf-8") as f:
                records = json.load(f)
            if not isinstance(records, list):
                records = [records]
            for record in records:
                text = json.dumps(record).lower()
                score = sum(word in text for word in query_lower.split()) / max(len(query_lower.split()), 1)
                if score > 0:
                    results.append({
                        "source_id": record.get("id", json_file.stem),
                        "score":     round(score, 3),
                        "text":      json.dumps(record, ensure_ascii=False)[:500],
                    })
        except Exception:
            continue

    for md_file in knowledge_dir.glob("*.md"):
        try:
            with open(md_file, "r", encoding="utf-8") as f:
                content = f.read()
            paragraphs = content.split("\n\n")
            for i, para in enumerate(paragraphs):
                score = sum(word in para.lower() for word in query_lower.split()) / max(len(query_lower.split()), 1)
                if score > 0:
                    results.append({
                        "source_id": f"{md_file.stem}_p{i}",
                        "score":     round(score, 3),
                        "text":      para[:500],
                    })
        except Exception:
            continue

    results.sort(key=lambda x: x["score"], reverse=True)
    return results[:top_k]

