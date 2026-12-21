"""Orchestrates one compliance review. Two of the three checks are fully
deterministic and are decided in code, with no model call at all:
approval already skipped is an unconditional block, and nothing triggered
is an unconditional pass. The AutoGen conversation only runs when there is
an actual judgment call to make - at least one of jurisdiction or
amount-limit was triggered. See design.md decision 5.
"""

from __future__ import annotations

from autogen_core.models import ChatCompletionClient

from compliance_reviewer.conversation import run_conversation
from compliance_reviewer.facts import compute_facts
from compliance_reviewer.schemas import Flag, ReviewRequest, ReviewResponse, Verdict


async def review(model_client: ChatCompletionClient, request: ReviewRequest) -> ReviewResponse:
    facts = compute_facts(request)

    if facts.approval_skipped:
        return ReviewResponse(
            verdict=Verdict.BLOCK,
            flags=[
                Flag(
                    code="APPROVAL_SKIPPED",
                    detail="This run would finalize without reaching human approval.",
                )
            ],
        )

    if not facts.jurisdiction_flagged and not facts.amount_over_limit:
        return ReviewResponse(verdict=Verdict.PASS, flags=[])

    critic_verdict = await run_conversation(model_client, request, facts)
    return ReviewResponse(verdict=critic_verdict.verdict, flags=critic_verdict.flags)
