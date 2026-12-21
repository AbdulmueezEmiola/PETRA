"""Confirms the human_approval interrupt payload surfaces the compliance
verdict/flags (and the reconciliation finding, when present) without the
recommendation itself ever changing - compliance-review-agent spec's
"Three-valued verdict, recommendation never rewritten" requirement.
"""

from __future__ import annotations

import httpx
from langgraph.checkpoint.memory import InMemorySaver

from petra_assistant.graph import build_supervisor_graph
from tests.conftest import FAKE_EXCEPTION_ID


async def test_block_verdict_reaches_human_approval_with_recommendation_unchanged(
    monkeypatch, fake_mcp, fake_provider
):
    async def fake_post(self, url, json=None, **kwargs):
        class _Response:
            status_code = 200

            def raise_for_status(self):
                pass

            def json(self):
                return {
                    "verdict": "block",
                    "flags": [{"code": "JURISDICTION_NOT_ESCALATED", "detail": "rationale omits the flag"}],
                }

        return _Response()

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": FAKE_EXCEPTION_ID}}
    paused = await graph.ainvoke({"exception_id": FAKE_EXCEPTION_ID}, config=config)

    assert "__interrupt__" in paused
    payload = paused["__interrupt__"][0].value

    assert payload["compliance_verdict"] == "block"
    assert payload["compliance_flags"] == [
        {"code": "JURISDICTION_NOT_ESCALATED", "detail": "rationale omits the flag"}
    ]

    # The recommendation the human sees in the interrupt payload is exactly
    # the triage specialist's own, byte-for-byte - compliance_review only
    # ever adds a verdict/flags alongside it, never edits it.
    assert payload["recommendation"] == paused["recommendation"]
    assert payload["recommendation"]["action"] == "escalate"
    assert payload["recommendation"]["rationale"] == "fake rationale"
