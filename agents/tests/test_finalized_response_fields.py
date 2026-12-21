"""Confirms the FastAPI layer stops dropping the reconciliation finding and
compliance verdict/flags once a triage run reaches `finalized` -
surface-specialist-findings-in-triage-ui's "Finalized triage records retain
every specialist's finding" requirement.
"""

from __future__ import annotations

import copy

import httpx
import pytest
from langgraph.checkpoint.memory import InMemorySaver
from langgraph.types import Command

from petra_assistant.api.main import _summarize_invoke_result
from petra_assistant.graph import build_supervisor_graph
from tests.conftest import FAKE_EXCEPTION, FAKE_EXCEPTION_ID


class _FakeComplianceResponse:
    def __init__(self, verdict: str, flags: list[dict]):
        self.status_code = 200
        self._verdict = verdict
        self._flags = flags

    def raise_for_status(self):
        pass

    def json(self):
        return {"verdict": self._verdict, "flags": self._flags}


def _fake_get_exception_for(monkeypatch, rule_code: str):
    from petra_assistant.tools import mcp_client

    exception = copy.deepcopy(FAKE_EXCEPTION)
    exception["ruleCode"] = rule_code

    async def fake_get_exception(exception_id: str):
        return exception

    monkeypatch.setattr(mcp_client, "get_exception", fake_get_exception)


async def _run_to_finalized(config: dict, graph) -> dict:
    paused = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)
    assert "__interrupt__" in paused, "run should be paused at the human_approval interrupt"

    finalized = await graph.ainvoke(
        Command(resume={"decision": "Approved", "decided_by": "test-approver", "decision_reason": "looks fine"}),
        config=config,
    )
    assert "__interrupt__" not in finalized
    return finalized


async def test_finalized_response_includes_reconciliation_and_compliance_fields(
    monkeypatch, fake_mcp, fake_provider
):
    """DUPLICATE triggers the reconciliation specialist; compliance-review
    returns flags - both must survive into the finalized response body."""
    from petra_assistant.tools import mcp_client

    _fake_get_exception_for(monkeypatch, "DUPLICATE")

    async def fake_find_expected_payment_matches(**kwargs):
        return {
            "exactMatch": {
                "id": "33333333-3333-3333-3333-333333333333",
                "endToEndId": "INV-ABCDEF12",
                "clientId": "ACME",
                "amount": 1500.0,
                "currency": "EUR",
                "amountMismatch": False,
                "currencyMismatch": False,
                "clientMismatch": False,
            },
            "nearMatches": [],
        }

    monkeypatch.setattr(mcp_client, "find_expected_payment_matches", fake_find_expected_payment_matches)

    async def fake_post(self, url, json=None, **kwargs):
        return _FakeComplianceResponse(
            "flags", [{"code": "LARGE_AMOUNT", "detail": "exceeds the default review threshold"}]
        )

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}
    finalized = await _run_to_finalized(config, graph)

    response = _summarize_invoke_result(finalized)

    assert response["status"] == "finalized"
    assert response["reconciliation_finding"] == finalized["reconciliation_finding"]
    assert response["reconciliation_finding"]["match_status"] == "exact_match"
    assert response["compliance_verdict"] == "flags"
    assert response["compliance_flags"] == [
        {"code": "LARGE_AMOUNT", "detail": "exceeds the default review threshold"}
    ]


async def test_finalized_response_reconciliation_finding_is_null_when_not_triggered(
    monkeypatch, fake_mcp, fake_provider
):
    """IBAN_CHECKSUM never dispatches reconciliation - the finalized response
    must show reconciliation_finding as null, not omit it or error."""
    _fake_get_exception_for(monkeypatch, "IBAN_CHECKSUM")

    async def fake_post(self, url, json=None, **kwargs):
        return _FakeComplianceResponse("pass", [])

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}
    finalized = await _run_to_finalized(config, graph)

    response = _summarize_invoke_result(finalized)

    assert response["status"] == "finalized"
    assert response["reconciliation_finding"] is None
    assert response["compliance_verdict"] == "pass"
    assert response["compliance_flags"] == []
