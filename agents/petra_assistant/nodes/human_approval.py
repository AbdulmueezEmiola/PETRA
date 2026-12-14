"""Sixth graph node: a genuine LangGraph interrupt, not a polling loop.

The payload is what the agent prepared for a human to review; the resume
value is the decision a human actually made out-of-band, through the
existing .NET ApprovalsController, relayed back in here by the FastAPI
service's Kafka consumer on the real exception.resolved event.
"""

from __future__ import annotations

from langgraph.types import interrupt

from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_node


@traced_node("human_approval")
async def human_approval(state: TriageState) -> dict:
    decision = interrupt(
        {
            "exception_id": state["exception_id"],
            "severity": state["severity"],
            "data_sensitive": state["data_sensitive"],
            "recommendation": state["recommendation"],
            "citations_verified": state["citations_verified"],
            "citations_flagged": state["citations_flagged"],
            "critique": state.get("critique"),
            "escalated": state.get("escalated", False),
        }
    )
    return {
        "decision": decision["decision"],
        "decided_by": decision.get("decided_by"),
        "decision_reason": decision.get("decision_reason"),
    }
