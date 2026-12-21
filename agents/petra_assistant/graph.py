"""Builds the supervisor graph: the top-level graph FastAPI compiles and
invokes, which owns the only human_approval(interrupt) and finalize step for
every run, regardless of which specialists ran.

Flow: intake -> triage (+ reconciliation, in parallel, only when the rule
code is RECON_MISMATCH or DUPLICATE) -> compliance_review -> human_approval
-> finalize.

intake makes one get_exception call so the supervisor knows the rule code
before deciding whether to also dispatch reconciliation - see
nodes/intake.py and design.md decision 2. Triage and reconciliation run
independently (reconciliation's output is never fed into triage's own
drafting/critique), so triage's decision is unaffected by whether
reconciliation ran - see the triage-supervisor spec's "Triage specialist's
own decision is unaffected by the split" requirement. Both have an edge to
compliance_review; LangGraph only runs compliance_review once every branch
dispatched this run has finished, so one dispatch or two still produces
exactly one compliance-review call and exactly one human gate.

compliance_review calls the self-contained AutoGen service over HTTP and
fails closed (see nodes/compliance_review.py); whatever it returns, the run
always proceeds to human_approval next - a failed or blocking compliance
review escalates, it never skips the human gate and never finalizes on its
own.

Compiling requires a checkpointer (see checkpoint/redis_checkpointer.py) -
without one, interrupt() has nothing to persist the paused state into. The
triage subgraph needs no checkpointer of its own: it never pauses, and runs
to completion as a single step of this graph.
"""

from __future__ import annotations

from langgraph.graph import END, StateGraph

from petra_assistant.nodes.compliance_review import compliance_review
from petra_assistant.nodes.finalize import finalize
from petra_assistant.nodes.human_approval import human_approval
from petra_assistant.nodes.intake import intake
from petra_assistant.nodes.reconciliation import reconciliation
from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_agent
from petra_assistant.triage_graph import build_triage_subgraph

_RECONCILIATION_RULE_CODES = {"RECON_MISMATCH", "DUPLICATE"}

# Exactly the TriageState keys the triage subgraph's own nodes populate
# (see state.py's comments). Because the subgraph shares the supervisor's
# full flat schema, its ainvoke() return value is the *entire* resulting
# state, including any reconciliation_finding/expected_payment_match left
# over from an earlier run on this same thread - passing those through
# unfiltered would make triage a second writer of the same channel
# reconciliation writes in the very same fan-out step (LangGraph raises
# InvalidUpdateError on two writes to one channel in one step). Restricting
# the update to only triage's own keys keeps triage's write set disjoint
# from reconciliation's, regardless of what the thread's checkpoint already
# holds.
_TRIAGE_OWNED_KEYS = {
    "exception",
    "severity",
    "data_sensitive",
    "provider_tier",
    "evidence",
    "similar_cases",
    "recommendation",
    "citations_verified",
    "citations_flagged",
    "critique",
    "retry_count",
    "escalated",
}


def _route_after_intake(state: TriageState) -> list[str]:
    rule_code = state["exception"]["ruleCode"]
    if rule_code in _RECONCILIATION_RULE_CODES:
        return ["triage", "reconciliation"]
    return ["triage"]


def _make_traced_triage_node():
    """A thin wrapper so the whole triage subgraph run sits under one
    agent.triage span, instead of its five graph.node.* spans appearing
    as top-level siblings of the other agents' spans."""
    triage_subgraph = build_triage_subgraph().compile()

    @traced_agent("triage")
    async def run_triage(state: TriageState, config=None) -> dict:
        result = await triage_subgraph.ainvoke(state, config=config)
        return {key: result[key] for key in _TRIAGE_OWNED_KEYS if key in result}

    return run_triage


def build_supervisor_graph() -> StateGraph:
    graph = StateGraph(TriageState)

    graph.add_node("intake", intake)
    graph.add_node("triage", _make_traced_triage_node())
    graph.add_node("reconciliation", reconciliation)
    graph.add_node("compliance_review", compliance_review)
    graph.add_node("human_approval", human_approval)
    graph.add_node("finalize", finalize)

    graph.set_entry_point("intake")
    graph.add_conditional_edges("intake", _route_after_intake)
    graph.add_edge("triage", "compliance_review")
    graph.add_edge("reconciliation", "compliance_review")
    graph.add_edge("compliance_review", "human_approval")
    graph.add_edge("human_approval", "finalize")
    graph.add_edge("finalize", END)

    return graph
