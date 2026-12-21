"""Builds the triage specialist's subgraph: classify_severity ->
retrieve_context -> draft_recommendation -> verify_citations -> critique,
with critique able to route back to retrieve_context once on low confidence
or policy contradiction.

This is everything the single triage graph used to be, minus human_approval
and finalize - those now live one level up, in the supervisor graph
(graph.py), which owns the only human-approval gate for every run regardless
of which specialists it dispatches alongside this one. This subgraph shares
its state schema (TriageState) with the supervisor, so the supervisor adds
the compiled result of build_triage_subgraph() as a single node and the
supervisor's own checkpointer covers it - this subgraph needs no checkpointer
of its own, since it never pauses.
"""

from __future__ import annotations

from langgraph.graph import END, StateGraph

from petra_assistant.nodes.classify_severity import classify_severity
from petra_assistant.nodes.critique import critique, should_retry
from petra_assistant.nodes.draft_recommendation import draft_recommendation
from petra_assistant.nodes.retrieve_context import retrieve_context
from petra_assistant.nodes.verify_citations import verify_citations
from petra_assistant.state import TriageState


def build_triage_subgraph() -> StateGraph:
    graph = StateGraph(TriageState)

    graph.add_node("classify_severity", classify_severity)
    graph.add_node("retrieve_context", retrieve_context)
    graph.add_node("draft_recommendation", draft_recommendation)
    graph.add_node("verify_citations", verify_citations)
    graph.add_node("critique", critique)

    graph.set_entry_point("classify_severity")
    graph.add_edge("classify_severity", "retrieve_context")
    graph.add_edge("retrieve_context", "draft_recommendation")
    graph.add_edge("draft_recommendation", "verify_citations")
    graph.add_edge("verify_citations", "critique")
    graph.add_conditional_edges(
        "critique",
        should_retry,
        {"retrieve_context": "retrieve_context", "human_approval": END},
    )

    return graph
