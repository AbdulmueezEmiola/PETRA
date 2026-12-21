"""The supervisor's human-approval node: a genuine LangGraph interrupt, not
a polling loop.

The payload is what the agent prepared for a human to review - the triage
specialist's recommendation plus whatever reconciliation and compliance
review found, unaltered by either (see the compliance-review-agent spec's
"Three-valued verdict, recommendation never rewritten" requirement: this
node does not touch state["recommendation"], it only reads it). The resume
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
            "reconciliation_finding": state.get("reconciliation_finding"),
            "compliance_verdict": state.get("compliance_verdict"),
            "compliance_flags": state.get("compliance_flags", []),
        }
    )
    return {
        "decision": decision["decision"],
        "decided_by": decision.get("decided_by"),
        "decision_reason": decision.get("decision_reason"),
    }
