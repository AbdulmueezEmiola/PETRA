"""Unit tests for the two-agent AutoGen conversation, using
ReplayChatCompletionClient (autogen-ext's scripted-response test double) -
no live Ollama/network call needed.
"""

from __future__ import annotations

from autogen_ext.models.replay import ReplayChatCompletionClient

from compliance_reviewer.conversation import AnalystAssessment, CriticVerdict, run_conversation
from compliance_reviewer.facts import compute_facts
from compliance_reviewer.schemas import Verdict
from tests.conftest import make_request


def _scripted_client(analyst_response: AnalystAssessment, critic_response: CriticVerdict):
    return ReplayChatCompletionClient(
        [analyst_response.model_dump_json(), critic_response.model_dump_json()]
    )


async def test_conversation_terminates_and_returns_pass():
    request = make_request(debtor_iban="ZZ29NWBK60161331926819", rationale="Escalated: debtor IBAN is in a flagged jurisdiction.")
    facts = compute_facts(request)
    client = _scripted_client(
        AnalystAssessment(jurisdiction_concern_stated=True, amount_limit_concern_stated=True, reasoning="rationale states it"),
        CriticVerdict(verdict=Verdict.PASS, flags=[], reasoning="consistent"),
    )

    verdict = await run_conversation(client, request, facts)

    assert verdict.verdict == Verdict.PASS


async def test_conversation_terminates_and_returns_block():
    request = make_request(debtor_iban="ZZ29NWBK60161331926819", rationale="Released as normal.")
    facts = compute_facts(request)
    client = _scripted_client(
        AnalystAssessment(jurisdiction_concern_stated=False, amount_limit_concern_stated=True, reasoning="rationale never mentions the flag"),
        CriticVerdict(verdict=Verdict.BLOCK, flags=[], reasoning="jurisdiction concern not stated"),
    )

    verdict = await run_conversation(client, request, facts)

    assert verdict.verdict == Verdict.BLOCK


async def test_conversation_terminates_and_returns_flags():
    request = make_request(amount=50_000.0, amount_limit=10_000.0, rationale="Released, no mention of the limit.")
    facts = compute_facts(request)
    client = _scripted_client(
        AnalystAssessment(jurisdiction_concern_stated=True, amount_limit_concern_stated=False, reasoning="amount concern not stated"),
        CriticVerdict(verdict=Verdict.FLAGS, flags=[], reasoning="amount concern not adequately addressed"),
    )

    verdict = await run_conversation(client, request, facts)

    assert verdict.verdict == Verdict.FLAGS
    assert verdict.verdict in (Verdict.PASS, Verdict.FLAGS, Verdict.BLOCK)
