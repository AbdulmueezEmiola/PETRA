"""The reconciliation specialist's graph node.

Dispatched by the supervisor only for RECON_MISMATCH/DUPLICATE exceptions
(see graph.py's conditional fan-out) - this node itself does not check the
rule code again. Deterministic: calls the read-only find_expected_payment_matches
MCP tool and builds the finding in code (matcher.py), with no model call -
see design.md decision 3.
"""

from __future__ import annotations

from petra_assistant.reconciliation.matcher import build_finding
from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_agent, traced_node
from petra_assistant.tools import mcp_client


@traced_agent("reconciliation")
@traced_node("reconciliation")
async def reconciliation(state: TriageState) -> dict:
    exception = state["exception"]
    payment = exception["payment"]

    match_result = await mcp_client.find_expected_payment_matches(
        end_to_end_id=payment["endToEndId"],
        client_id=payment["clientId"],
        currency=payment["currency"],
        amount=payment["amount"],
    )
    finding = build_finding(ledger=exception.get("ledger", []), match_result=match_result)

    return {
        "expected_payment_match": match_result,
        "reconciliation_finding": finding.model_dump(),
    }
