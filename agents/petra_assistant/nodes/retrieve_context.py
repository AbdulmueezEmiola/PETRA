"""Second graph node: hybrid policy retrieval + semantic memory of past cases.

Builds the evidence bundle draft_recommendation must cite from and
verify_citations will check against - citations are only ever checked against
what was actually retrieved in *this* run, so this node's output is the
source of truth for that check.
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
