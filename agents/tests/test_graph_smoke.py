"""Drives one exception through every node to the human_approval interrupt,
confirms the run is genuinely paused there, then resumes it with the same
payload shape kafka_resume.py's consumer would produce from a real
exception.resolved event, and confirms the run reaches finalize with the
decision recorded.

Uses an in-memory checkpointer, not Redis - this tests the graph's shape
and interrupt/resume behavior, not Redis persistence (the plan's manual
end-to-end check covers that against the real stack). MCP and the model
provider are faked (see conftest.py); retrieval runs for real, against the
real local policy corpus.
"""

from __future__ import annotations

from langgraph.checkpoint.memory import InMemorySaver
from langgraph.types import Command

from petra_assistant.graph import build_supervisor_graph
from petra_assistant.triage_graph import build_triage_subgraph
from tests.conftest import FAKE_EXCEPTION_ID


async def test_graph_pauses_at_human_approval_then_resumes_to_finalize(fake_mcp, fake_provider):
    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}

    paused = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)

    assert "__interrupt__" in paused, "run should be paused at the human_approval interrupt"
    payload = paused["__interrupt__"][0].value
    assert payload["exception_id"] == FAKE_EXCEPTION_ID
    assert payload["recommendation"]["action"] == "escalate"
    assert len(payload["citations_verified"]) == 1
    assert payload["citations_flagged"] == []

    snapshot = await graph.aget_state(config)
    assert any(task.interrupts for task in snapshot.tasks), "checkpoint should still show a pending interrupt"

    finalized = await graph.ainvoke(
        Command(resume={"decision": "Approved", "decided_by": "test-approver", "decision_reason": "looks fine"}),
        config=config,
    )

    assert finalized["final_status"] == "Approved"
    assert finalized["decided_by"] == "test-approver"
    assert "__interrupt__" not in finalized


async def test_triage_subgraph_runs_standalone_to_completion_with_no_interrupt(fake_mcp, fake_provider):
    """The triage specialist no longer owns human_approval/finalize - run on
    its own (no supervisor wrapping it), it should run straight through to
    its own END and produce a recommendation, with nothing left pending."""
    subgraph = build_triage_subgraph().compile()

    result = await subgraph.ainvoke({"exception_id": FAKE_EXCEPTION_ID})

    assert "__interrupt__" not in result
    assert result["recommendation"]["action"] == "escalate"
    assert len(result["citations_verified"]) == 1
    assert result["citations_flagged"] == []
    assert "final_status" not in result, "finalize is the supervisor's job, not the triage specialist's"
