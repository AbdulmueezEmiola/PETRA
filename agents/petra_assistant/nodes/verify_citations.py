"""Fourth graph node: wraps the programmatic citation check as a graph step.

Every citation's chunk_id must exist in the evidence bundle retrieve_context
actually assembled this run - never trusted on the model's say-so.
"""

from __future__ import annotations

from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_node
from petra_assistant.tools.schemas import Recommendation
from petra_assistant.verification.citation_verifier import verify_citations as _verify


@traced_node("verify_citations")
async def verify_citations(state: TriageState) -> dict:
    recommendation = Recommendation.model_validate(state["recommendation"])
    retrieved_chunk_ids = {chunk["chunk_id"] for chunk in state["evidence"]}

    verified, flagged = _verify(recommendation, retrieved_chunk_ids)

    return {
        "citations_verified": [c.model_dump() for c in verified],
        "citations_flagged": [c.model_dump() for c in flagged],
    }
