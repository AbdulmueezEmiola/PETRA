"""Second graph node: hybrid policy retrieval + semantic memory of past cases.

Builds the evidence bundle draft_recommendation must cite from and
verify_citations will check against - citations are only ever checked against
what was actually retrieved in *this* run, so this node's output is the
source of truth for that check.

For a data-sensitive exception, POL-JURISDICTION's chunks are merged in
unconditionally rather than left to hybrid search's ranking: the query is
built from the rule code and exception message, neither of which mentions
jurisdiction, so POL-JURISDICTION can rank outside the top-k purely because
nothing in the query matches it - even though POL-JURISDICTION itself says a
flagged-jurisdiction payment must never skip human review with that context
made explicit. A probabilistic retrieval fix isn't a strong enough guarantee
for a policy phrased that way.
"""

from __future__ import annotations

from petra_assistant.retrieval.policy_store import PolicyStore
from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_node
from petra_assistant.tools import mcp_client
from petra_assistant.tools.schemas import EvidenceChunk, SimilarCase

_store = PolicyStore()


@traced_node("retrieve_context")
async def retrieve_context(state: TriageState) -> dict:
    exception = state["exception"]
    query = f"{exception['ruleCode']} {exception['message']}"

    scored_chunks = _store.search_scored(query, k=5)
    evidence = [
        EvidenceChunk(doc_id=chunk.doc_id, chunk_id=chunk.chunk_id, text=chunk.text, score=score)
        for chunk, score in scored_chunks
    ]

    if state.get("data_sensitive"):
        seen_chunk_ids = {chunk.chunk_id for chunk in evidence}
        for chunk in _store.chunks_for_doc("POL-JURISDICTION"):
            if chunk.chunk_id not in seen_chunk_ids:
                evidence.append(
                    EvidenceChunk(doc_id=chunk.doc_id, chunk_id=chunk.chunk_id, text=chunk.text, score=1.0)
                )

    raw_cases = await mcp_client.get_similar_resolved_exceptions(state["exception_id"], top_k=3)
    similar_cases = [
        SimilarCase(
            exception_id=case["case"]["exceptionId"],
            rule_code=case["case"]["ruleCode"],
            message=case["case"]["message"],
            decision=case["case"]["decision"],
            reason=case["case"].get("reason"),
            decided_at=case["case"]["decidedAt"],
            score=case["score"],
        )
        for case in raw_cases
    ]

    return {
        "evidence": [chunk.model_dump() for chunk in evidence],
        "similar_cases": [case.model_dump() for case in similar_cases],
    }
