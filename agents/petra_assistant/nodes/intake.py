"""The supervisor's own first node: one get_exception call, so the
supervisor knows the rule code before deciding whether to dispatch the
reconciliation specialist alongside triage (see graph.py's conditional
fan-out). classify_severity reuses state["exception"] once this has run,
rather than fetching it a second time - see design.md decision 2.
"""

from __future__ import annotations

from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_agent, traced_node
from petra_assistant.tools import mcp_client


@traced_agent("supervisor")
@traced_node("intake")
async def intake(state: TriageState) -> dict:
    exception = await mcp_client.get_exception(state["exception_id"])
    return {"exception": exception}
