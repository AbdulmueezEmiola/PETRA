"""Programmatic citation check - not a trust-the-model step.

A citation is verified only if its chunk_id matches a chunk actually retrieved
this run. The model never gets the benefit of the doubt: an unverifiable
citation is stripped from what reaches a human, not silently kept.
"""

from __future__ import annotations

from petra_assistant.tools.schemas import Citation, Recommendation


def verify_citations(
    recommendation: Recommendation, retrieved_chunk_ids: set[str]
) -> tuple[list[Citation], list[Citation]]:
    verified: list[Citation] = []
    flagged: list[Citation] = []
    for citation in recommendation.citations:
        if citation.chunk_id in retrieved_chunk_ids:
            verified.append(citation)
        else:
            flagged.append(citation)
    return verified, flagged
