"""Shared fixtures: a scripted fake LLM provider and a fake MCP exception
payload, so the graph smoke test exercises real graph wiring, real hybrid
retrieval and a real interrupt/resume cycle without needing a live
Anthropic key, a running Petra.Mcp server, or a Kafka broker.
"""

from __future__ import annotations

import re

import pytest

from petra_assistant.tools.schemas import (
    Action,
    Citation,
    Critique,
    Recommendation,
    SeverityAssessment,
)

FAKE_EXCEPTION_ID = "11111111-1111-1111-1111-111111111111"

FAKE_EXCEPTION = {
    "exceptionId": FAKE_EXCEPTION_ID,
    "paymentId": "22222222-2222-2222-2222-222222222222",
    "ruleCode": "IBAN_CHECKSUM",
    "severity": "Medium",
    "status": "Open",
    "message": "IBAN checksum failed for the creditor account.",
    "raisedAt": "2026-12-01T00:00:00+00:00",
    "payment": {
        "endToEndId": "INV-ABCDEF12",
        "debtorIban": "GB29NWBK60161331926819",
        "creditorIban": "DE89370400440532013000",
        "amount": 1500.0,
        "currency": "EUR",
        "valueDate": "2026-12-01",
        "status": "PendingReview",
        "clientId": "ACME",
    },
    "ledger": [],
}


class FakeProvider:
    """Stand-in for AnthropicProvider: returns a fixed, schema-valid instance
    for whatever schema is requested, with no network call. For a
    Recommendation it cites whichever chunk_id actually appears in the
    prompt (draft_recommendation embeds real chunk_ids from retrieval into
    the evidence tags), so citation verification is exercised against real
    retrieval output rather than a hardcoded id that might not exist.
    """

    name = "fake"

    async def complete_structured(self, *, system, user, schema, tier):
        if schema is SeverityAssessment:
            return SeverityAssessment(severity="Medium", data_sensitive=False, rationale="fake triage")
        if schema is Recommendation:
            match = re.search(r'chunk_id="([^"]+)"', user)
            citations = (
                [Citation(doc_id=match.group(1).split(":")[0], chunk_id=match.group(1), quote="fake quote")]
                if match
                else []
            )
            return Recommendation(
                action=Action.ESCALATE, rationale="fake rationale", citations=citations, confidence=0.9
            )
        if schema is Critique:
            return Critique(confidence=0.9, contradicts_policy=False, notes="fake critique: high confidence")
        raise AssertionError(f"FakeProvider got an unexpected schema: {schema}")


@pytest.fixture
def fake_mcp(monkeypatch):
    from petra_assistant.tools import mcp_client

    async def fake_get_exception(exception_id: str):
        assert exception_id == FAKE_EXCEPTION_ID
        return FAKE_EXCEPTION

    async def fake_get_similar_resolved_exceptions(exception_id: str, top_k: int = 5):
        return []

    monkeypatch.setattr(mcp_client, "get_exception", fake_get_exception)
    monkeypatch.setattr(mcp_client, "get_similar_resolved_exceptions", fake_get_similar_resolved_exceptions)


@pytest.fixture
def fake_provider(monkeypatch):
    from petra_assistant.providers import router

    provider = FakeProvider()
    monkeypatch.setattr(router, "get_provider", lambda tier: provider)
