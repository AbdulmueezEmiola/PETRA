"""Graph-level test for the supervisor's conditional reconciliation
dispatch (graph.py's _route_after_intake): reconciliation should run for
RECON_MISMATCH/DUPLICATE and not for the other four rule codes.
"""

from __future__ import annotations

import copy

import httpx
import pytest
from langgraph.checkpoint.memory import InMemorySaver

from petra_assistant.graph import build_supervisor_graph
from tests.conftest import FAKE_EXCEPTION, FAKE_EXCEPTION_ID


@pytest.fixture
def fake_find_expected_payment_matches(monkeypatch):
    from petra_assistant.tools import mcp_client

    calls: list[dict] = []

    async def fake(**kwargs):
        calls.append(kwargs)
        return {"exactMatch": None, "nearMatches": []}

    monkeypatch.setattr(mcp_client, "find_expected_payment_matches", fake)
    return calls


class _FakeComplianceResponse:
    status_code = 200

    def raise_for_status(self):
        pass

    def json(self):
        return {"verdict": "pass", "flags": []}


@pytest.fixture
def fake_compliance_review_call(monkeypatch):
    calls: list[dict] = []

    async def fake_post(self, url, json=None, **kwargs):
        calls.append(json)
        return _FakeComplianceResponse()

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)
    return calls


def _fake_get_exception_for(monkeypatch, rule_code: str):
    from petra_assistant.tools import mcp_client

    exception = copy.deepcopy(FAKE_EXCEPTION)
    exception["ruleCode"] = rule_code

    async def fake_get_exception(exception_id: str):
        return exception

    monkeypatch.setattr(mcp_client, "get_exception", fake_get_exception)


async def _run_to_pause(monkeypatch, rule_code: str):
    _fake_get_exception_for(monkeypatch, rule_code)

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}
    paused = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)

    assert "__interrupt__" in paused
    # Exactly one human gate per run (triage-supervisor spec: "Single
    # human-approval gate"), whether one branch dispatched or two.
    assert len(paused["__interrupt__"]) == 1
    return paused


@pytest.mark.parametrize("rule_code", ["RECON_MISMATCH", "DUPLICATE"])
async def test_reconciliation_runs_for_reconciliation_rule_codes(
    rule_code,
    monkeypatch,
    fake_mcp,
    fake_provider,
    fake_find_expected_payment_matches,
    fake_compliance_review_call,
):
    paused = await _run_to_pause(monkeypatch, rule_code)

    assert paused["reconciliation_finding"] is not None
    assert len(fake_find_expected_payment_matches) == 1
    # compliance_review joins both the triage and reconciliation branches -
    # it must still run exactly once, not once per branch.
    assert len(fake_compliance_review_call) == 1


@pytest.mark.parametrize("rule_code", ["IBAN_CHECKSUM", "VALUE_DATE", "AMOUNT_LIMIT", "CURRENCY"])
async def test_reconciliation_does_not_run_for_other_rule_codes(
    rule_code,
    monkeypatch,
    fake_mcp,
    fake_provider,
    fake_find_expected_payment_matches,
    fake_compliance_review_call,
):
    paused = await _run_to_pause(monkeypatch, rule_code)

    assert paused.get("reconciliation_finding") is None
    assert len(fake_find_expected_payment_matches) == 0
    assert len(fake_compliance_review_call) == 1


@pytest.mark.parametrize("rule_code", ["RECON_MISMATCH", "DUPLICATE"])
async def test_rerunning_the_same_thread_does_not_raise_invalid_update(
    rule_code,
    monkeypatch,
    fake_mcp,
    fake_provider,
    fake_find_expected_payment_matches,
    fake_compliance_review_call,
):
    """Regression test: once reconciliation has written reconciliation_finding
    /expected_payment_match for this thread, re-invoking the graph from
    scratch (e.g. an operator clicking "run triage" again) fans out triage
    and reconciliation together a second time. The triage subgraph shares
    TriageState's full schema, so without graph.py's _TRIAGE_OWNED_KEYS
    filter it would pass the thread's already-persisted reconciliation
    output straight back through as its own "update" in the same step
    reconciliation writes a fresh one, and LangGraph raises
    InvalidUpdateError (two writers, one channel, one step).
    """
    _fake_get_exception_for(monkeypatch, rule_code)

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}

    first = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)
    assert first["reconciliation_finding"] is not None

    second = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)

    assert "__interrupt__" in second
    assert len(second["__interrupt__"]) == 1
    assert second["reconciliation_finding"] is not None
