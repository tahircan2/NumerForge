"""
RAG Index Builder — NumerForge
Section 55: Knowledge files → Normalize → Chunk → ChromaDB vector index → Search

Usage:
    cd ai/rag
    python build_index.py

Reads knowledge/ files and builds a ChromaDB persistent index.
ChromaDB uses its own embedding model (all-MiniLM-L6-v2) — no OpenAI API key needed for indexing.
"""

import os
import json
import logging
from pathlib import Path
from dotenv import load_dotenv

load_dotenv()
logger = logging.getLogger(__name__)
logging.basicConfig(level=logging.INFO, format="%(message)s")

KNOWLEDGE_DIR = Path(__file__).parent / "knowledge"
INDEX_DIR     = Path(__file__).parent / "index"


def load_knowledge_records() -> list[dict]:
    """Load all knowledge records from JSON and markdown files."""
    records = []

    # Load JSON files (units, buildings, technologies)
    for json_file in sorted(KNOWLEDGE_DIR.glob("*.json")):
        logger.info(f"Loading {json_file.name}...")
        with open(json_file, "r", encoding="utf-8") as f:
            data = json.load(f)
        if isinstance(data, list):
            for item in data:
                records.append({
                    "id":          item.get("id", json_file.stem),
                    "source_file": json_file.name,
                    "type":        item.get("type", "unknown"),
                    "text":        json.dumps(item, ensure_ascii=False),
                    "metadata":    item,
                })
        else:
            records.append({
                "id":          json_file.stem,
                "source_file": json_file.name,
                "type":        "unknown",
                "text":        json.dumps(data, ensure_ascii=False),
                "metadata":    data,
            })

    # Load markdown files (rules) — chunk by section headings
    for md_file in sorted(KNOWLEDGE_DIR.glob("*.md")):
        logger.info(f"Loading {md_file.name}...")
        with open(md_file, "r", encoding="utf-8") as f:
            content = f.read()

        sections = content.split("\n## ")
        for i, section in enumerate(sections):
            if not section.strip():
                continue
            records.append({
                "id":          f"{md_file.stem}_section_{i}",
                "source_file": md_file.name,
                "type":        "rule",
                "text":        section[:2000],
                "metadata":    {"section_index": i},
            })

    logger.info(f"Total records loaded: {len(records)}")
    return records


def build_index(records: list[dict]):
    """
    Build ChromaDB persistent vector index from records.
    ChromaDB auto-downloads all-MiniLM-L6-v2 embedding model on first run.
    No OpenAI API key required for indexing.
    """
    import chromadb

    INDEX_DIR.mkdir(parents=True, exist_ok=True)

    client = chromadb.PersistentClient(path=str(INDEX_DIR))

    # Delete existing collection to allow clean rebuild
    try:
        client.delete_collection("iki_masa_knowledge")
        logger.info("Existing collection deleted — rebuilding.")
    except Exception:
        pass

    collection = client.get_or_create_collection(
        name="iki_masa_knowledge",
        metadata={"hnsw:space": "cosine"},
    )

    ids       = [r["id"] for r in records]
    documents = [r["text"] for r in records]
    metadatas = [{"source_file": r["source_file"], "type": r["type"]} for r in records]

    # ChromaDB accepts max 5461 items per batch — chunk if needed
    batch_size = 500
    for i in range(0, len(records), batch_size):
        collection.upsert(
            ids       = ids[i:i+batch_size],
            documents = documents[i:i+batch_size],
            metadatas = metadatas[i:i+batch_size],
        )
        logger.info(f"  Upserted batch {i//batch_size + 1} ({min(i+batch_size, len(records))} / {len(records)})")

    count = collection.count()
    logger.info(f"ChromaDB index built: {count} records in '{INDEX_DIR}'")


if __name__ == "__main__":
    logger.info("Building RAG knowledge index (ChromaDB)...")
    records = load_knowledge_records()
    build_index(records)
    logger.info("Done.")

