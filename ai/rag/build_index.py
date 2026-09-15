"""
RAG Index Builder — İki Masa
Section 55: Knowledge files → Normalize → Chunk → Embedding / hybrid index → Search

Usage:
    cd ai/rag
    python build_index.py

This script reads knowledge/ files and builds a vector search index.
RAG library: TBD (ChromaDB or FAISS — see VERSION_PINS.md)

Current state: Naive keyword index (placeholder until RAG library is chosen).
Phase 4: Replace with real vector embeddings using OpenAI embeddings API.
"""

import os
import json
import logging
from pathlib import Path
from dotenv import load_dotenv

load_dotenv()
logger = logging.getLogger(__name__)
logging.basicConfig(level=logging.INFO)

KNOWLEDGE_DIR = Path(__file__).parent / "knowledge"
INDEX_DIR = Path(__file__).parent / "index"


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
                    "id": item.get("id", json_file.stem),
                    "source_file": json_file.name,
                    "type": item.get("type", "unknown"),
                    "text": json.dumps(item, ensure_ascii=False),
                    "metadata": item,
                })
        else:
            records.append({
                "id": json_file.stem,
                "source_file": json_file.name,
                "type": "unknown",
                "text": json.dumps(data, ensure_ascii=False),
                "metadata": data,
            })

    # Load markdown files (rules)
    for md_file in sorted(KNOWLEDGE_DIR.glob("*.md")):
        logger.info(f"Loading {md_file.name}...")
        with open(md_file, "r", encoding="utf-8") as f:
            content = f.read()

        # Chunk by section (split on "## " headings)
        sections = content.split("\n## ")
        for i, section in enumerate(sections):
            if not section.strip():
                continue
            records.append({
                "id": f"{md_file.stem}_section_{i}",
                "source_file": md_file.name,
                "type": "rule",
                "text": section[:2000],  # Chunk size limit
                "metadata": {"section_index": i},
            })

    logger.info(f"Total records loaded: {len(records)}")
    return records


def build_index(records: list[dict]):
    """
    Build search index from records.

    TODO Phase 4: Replace naive JSON dump with vector index.

    Option A — ChromaDB:
        import chromadb
        client = chromadb.PersistentClient(path=str(INDEX_DIR))
        collection = client.get_or_create_collection("iki_masa_knowledge")
        collection.upsert(
            ids=[r["id"] for r in records],
            documents=[r["text"] for r in records],
            metadatas=[r["metadata"] for r in records],
        )

    Option B — FAISS:
        from openai import OpenAI
        import faiss, numpy as np, pickle
        client = OpenAI()
        embeddings = [
            client.embeddings.create(input=r["text"], model="text-embedding-3-small").data[0].embedding
            for r in records
        ]
        index = faiss.IndexFlatL2(len(embeddings[0]))
        index.add(np.array(embeddings).astype("float32"))
        faiss.write_index(index, str(INDEX_DIR / "knowledge.faiss"))
        with open(INDEX_DIR / "metadata.pkl", "wb") as f:
            pickle.dump(records, f)
    """
    INDEX_DIR.mkdir(parents=True, exist_ok=True)

    # Naive placeholder: dump records to JSON
    index_path = INDEX_DIR / "knowledge_index.json"
    with open(index_path, "w", encoding="utf-8") as f:
        json.dump(records, f, ensure_ascii=False, indent=2)

    logger.info(f"Index written to {index_path}")
    logger.info(f"Records indexed: {len(records)}")
    logger.info("NOTE: This is a naive JSON index. Replace with vector index in Phase 4.")


if __name__ == "__main__":
    logger.info("Building RAG knowledge index...")
    records = load_knowledge_records()
    build_index(records)
    logger.info("Done.")
