"""Fifth graph node: a second, cheaper-tier pass reflects on the draft.

Always runs on the "critic" tier regardless of the severity-driven tier
draft_recommendation used - a genuinely different/cheaper model doing the
reviewing, not the same call repeated.
"""

from __future__ import annotations

from petra_assistant.providers import router
from petra_assistant.retrieval.policy_store import PolicyChunk
from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_node
from petra_assistant.tools.schemas import Recommendation
from petra_assistant.verification.critic import critique as _critique

_CRITIC_TIER = "critic"
_CONFIDENCE_THRESHOLD = 0.6
_MAX_RETRIES = 1


@traced_node("critique")
async def critique(state: TriageState) -> dict:
    recommendation = Recommendation.model_validate(state["recommendation"])
    evidence = [
        PolicyChunk(doc_id=chunk["doc_id"], chunk_id=chunk["chunk_id"], text=chunk["text"])
        for chunk in state["evidence"]
    ]

    provider = router.get_provider(_CRITIC_TIER)
    result = await _critique(
        provider,
        recommendation=recommendation,
        evidence=evidence,
        exception_message=state["exception"]["message"],
        tier=_CRITIC_TIER,
    )

    low_confidence = result.confidence < _CONFIDENCE_THRESHOLD or result.contradicts_policy
    retry_count = state.get("retry_count", 0)
    escalated = low_confidence and retry_count >= _MAX_RETRIES

    return {
        "critique": result.model_dump(),
        "retry_count": retry_count + 1 if low_confidence else retry_count,
        "escalated": escalated,
    }


def should_retry(state: TriageState) -> str:
    critique_result = state.get("critique")
    if not critique_result:
        return "human_approval"
    low_confidence = critique_result["confidence"] < _CONFIDENCE_THRESHOLD or critique_result["contradicts_policy"]
    if low_confidence and not state.get("escalated") and state.get("retry_count", 0) <= _MAX_RETRIES:
        return "retrieve_context"
    return "human_approval"
