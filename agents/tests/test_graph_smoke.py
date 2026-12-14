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

from petra_assistant.graph import build_graph
from tests.conftest import FAKE_EXCEPTION_ID


async def test_graph_pauses_at_human_approval_then_resumes_to_finalize(fake_mcp, fake_provider):
    graph = build_graph().compile(checkpointer=InMemorySaver())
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
