"""Builds the StateGraph: classify_severity -> retrieve_context ->
draft_recommendation -> verify_citations -> critique -> human_approval
(interrupt) -> finalize, with critique able to route back to
retrieve_context once on low confidence or policy contradiction.

Compiling requires a checkpointer (see checkpoint/redis_checkpointer.py) -
without one, interrupt() has nothing to persist the paused state into.
"""

from __future__ import annotations

from langgraph.graph import END, StateGraph

from petra_assistant.nodes.classify_severity import classify_severity
from petra_assistant.nodes.critique import critique, should_retry
from petra_assistant.nodes.draft_recommendation import draft_recommendation
from petra_assistant.nodes.finalize import finalize
from petra_assistant.nodes.human_approval import human_approval
from petra_assistant.nodes.retrieve_context import retrieve_context
from petra_assistant.nodes.verify_citations import verify_citations
from petra_assistant.state import TriageState


def build_graph() -> StateGraph:
    graph = StateGraph(TriageState)

    graph.add_node("classify_severity", classify_severity)
    graph.add_node("retrieve_context", retrieve_context)
    graph.add_node("draft_recommendation", draft_recommendation)
    graph.add_node("verify_citations", verify_citations)
    graph.add_node("critique", critique)
    graph.add_node("human_approval", human_approval)
    graph.add_node("finalize", finalize)

    graph.set_entry_point("classify_severity")
    graph.add_edge("classify_severity", "retrieve_context")
    graph.add_edge("retrieve_context", "draft_recommendation")
    graph.add_edge("draft_recommendation", "verify_citations")
    graph.add_edge("verify_citations", "critique")
    graph.add_conditional_edges(
        "critique",
        should_retry,
        {"retrieve_context": "retrieve_context", "human_approval": "human_approval"},
    )
    graph.add_edge("human_approval", "finalize")
    graph.add_edge("finalize", END)

    return graph
