"""Tests for review.py's orchestration: the two fully-deterministic paths
never call the model at all, and no path ever echoes the submitted
recommendation back in the response (ReviewResponse has no field for it -
this asserts that holds end to end, not just by schema inspection).
"""

from __future__ import annotations

from autogen_ext.models.replay import ReplayChatCompletionClient

from compliance_reviewer.conversation import AnalystAssessment, CriticVerdict
from compliance_reviewer.review import review
from compliance_reviewer.schemas import Verdict
from tests.conftest import make_request

_DISTINCTIVE_RATIONALE = "RATIONALE-MARKER-6f3a: released per policy, nothing unusual here."


class _ModelClientThatMustNotBeCalled:
    async def create(self, *args, **kwargs):
        raise AssertionError("the model must not be called for a fully-deterministic verdict")


async def test_approval_skipped_blocks_without_calling_the_model():
    request = make_request(approval_pending=False, rationale=_DISTINCTIVE_RATIONALE)

    response = await review(_ModelClientThatMustNotBeCalled(), request)

    assert response.verdict == Verdict.BLOCK
    assert any(f.code == "APPROVAL_SKIPPED" for f in response.flags)


async def test_nothing_triggered_passes_without_calling_the_model():
    request = make_request(rationale=_DISTINCTIVE_RATIONALE)  # no flagged jurisdiction, under limit

    response = await review(_ModelClientThatMustNotBeCalled(), request)

    assert response.verdict == Verdict.PASS
    assert response.flags == []


async def test_response_never_echoes_the_submitted_recommendation():
    request = make_request(
        debtor_iban="ZZ29NWBK60161331926819",
        rationale=_DISTINCTIVE_RATIONALE,
    )
    client = ReplayChatCompletionClient(
        [
            AnalystAssessment(
                jurisdiction_concern_stated=False, amount_limit_concern_stated=True, reasoning="not stated"
            ).model_dump_json(),
            CriticVerdict(verdict=Verdict.BLOCK, flags=[], reasoning="jurisdiction concern unstated").model_dump_json(),
        ]
    )

    response = await review(client, request)

    assert _DISTINCTIVE_RATIONALE not in response.model_dump_json()
    assert "recommendation" not in response.model_dump()
