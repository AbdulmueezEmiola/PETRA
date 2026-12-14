"""Hybrid retrieval over the synthetic policy corpus: Chroma vector search
(local ONNX embeddings, no API key) fused with BM25 keyword search via
reciprocal rank fusion (RRF) - the standard way to combine two rankers whose
raw scores aren't on comparable scales (BM25's unbounded keyword weights vs.
Chroma's embedding distances). A cross-encoder reranker is a later upgrade;
RRF is proportionate for a corpus this size.

The corpus is a handful of static markdown files, so the Chroma collection
is rebuilt in memory on every PolicyStore() construction - re-embedding it
is milliseconds of local work, so persisting it to disk would only add a
stale-index risk for no real benefit.
"""

from __future__ import annotations

import re
from dataclasses import dataclass
from pathlib import Path

import chromadb
from rank_bm25 import BM25Okapi

_CORPUS_DIR = Path(__file__).parent / "policy_corpus"
_RRF_K = 60


@dataclass(frozen=True)
class PolicyChunk:
    doc_id: str
    chunk_id: str
    text: str


def _parse_frontmatter(raw: str) -> tuple[dict[str, str], str]:
    _, frontmatter, body = raw.split("---", 2)
    meta = dict(
        (line.split(":", 1)[0].strip(), line.split(":", 1)[1].strip())
        for line in frontmatter.strip().splitlines()
        if ":" in line
    )
    return meta, body.strip()


def _chunk_body(doc_id: str, body: str) -> list[PolicyChunk]:
    sections = [s for s in re.split(r"(?m)^## ", body) if s.strip()]
    return [
        PolicyChunk(doc_id=doc_id, chunk_id=f"{doc_id}:{i}", text=section.strip())
        for i, section in enumerate(sections)
    ]


def load_corpus() -> list[PolicyChunk]:
    chunks: list[PolicyChunk] = []
    for path in sorted(_CORPUS_DIR.glob("*.md")):
        meta, body = _parse_frontmatter(path.read_text())
        chunks.extend(_chunk_body(meta["doc_id"], body))
    return chunks


def _tokenize(text: str) -> list[str]:
    return re.findall(r"[a-z0-9]+", text.lower())


class PolicyStore:
    def __init__(self) -> None:
        self._chunks = load_corpus()
        self._by_chunk_id = {c.chunk_id: c for c in self._chunks}
        self._by_doc_id: dict[str, list[PolicyChunk]] = {}
        for chunk in self._chunks:
            self._by_doc_id.setdefault(chunk.doc_id, []).append(chunk)

        client = chromadb.Client()
        self._collection = client.get_or_create_collection("petra_policy")
        self._collection.add(
            ids=[c.chunk_id for c in self._chunks],
            documents=[c.text for c in self._chunks],
        )

        self._bm25 = BM25Okapi([_tokenize(c.text) for c in self._chunks])

    def known_chunk_ids(self) -> set[str]:
        return set(self._by_chunk_id)

    def chunks_for_doc(self, doc_id: str) -> list[PolicyChunk]:
        return list(self._by_doc_id.get(doc_id, []))

    def search(self, query: str, k: int = 5) -> list[PolicyChunk]:
        return [chunk for chunk, _score in self.search_scored(query, k)]

    def search_scored(self, query: str, k: int = 5) -> list[tuple[PolicyChunk, float]]:
        n_results = min(k * 2, len(self._chunks))
        vector_hits = self._collection.query(query_texts=[query], n_results=n_results)
        vector_ranked = vector_hits["ids"][0]

        bm25_scores = self._bm25.get_scores(_tokenize(query))
        bm25_ranked = [
            self._chunks[i].chunk_id
            for i in sorted(range(len(bm25_scores)), key=lambda i: bm25_scores[i], reverse=True)
        ][:n_results]

        rrf: dict[str, float] = {}
        for rank, chunk_id in enumerate(vector_ranked):
            rrf[chunk_id] = rrf.get(chunk_id, 0.0) + 1.0 / (_RRF_K + rank)
        for rank, chunk_id in enumerate(bm25_ranked):
            rrf[chunk_id] = rrf.get(chunk_id, 0.0) + 1.0 / (_RRF_K + rank)

        top_ids = sorted(rrf, key=lambda cid: rrf[cid], reverse=True)[:k]
        return [(self._by_chunk_id[cid], rrf[cid]) for cid in top_ids]
