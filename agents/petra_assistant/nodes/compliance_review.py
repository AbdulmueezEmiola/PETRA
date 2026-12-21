"""The compliance-review specialist's graph node: an HTTP call to the
self-contained AutoGen compliance-reviewer service (agents/compliance_reviewer/),
run after triage (and reconciliation, when it ran) and before human_approval.

Fail-closed: any timeout, connection error, or non-2xx response is treated
as a forced escalation (an implicit "block"), never as a pass - see
design.md decision 7. The service itself has no database/MCP/Kafka access,
so everything it needs is sent in the request body, including the
flagged-jurisdiction list (reused from classify_severity.py, not
duplicated) and the amount limit (this module's own mirrored copy of
PaymentReceivedHandler.cs's constant - a documented, accepted duplication;
see design.md's risk note).

approval_pending is always True here: this node only runs on an edge that
leads to human_approval next (see graph.py), so there is no path through
this graph where it would be false. It is still sent, rather than hardcoded
service-side, so the request shape stays an honest contract - a future
graph change that could bypass approval would have somewhere real to say so.
"""

from __future__ import annotations

import os

import httpx
from opentelemetry.propagate import inject

from petra_assistant.nodes.classify_severity import FLAGGED_JURISDICTIONS
from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_agent, traced_node

# Mirrors PaymentReceivedHandler.cs's hardcoded amount limit - this service
# has no MCP/DB access to read the real configured value, the same named
# gap router.py's own docstring already flags for tier routing.
_AMOUNT_LIMIT = 10_000.0

_DEFAULT_TIMEOUT_SECONDS = 15.0
_DEFAULT_SERVICE_URL = "http://localhost:8100"


def _service_url() -> str:
    base = os.environ.get("COMPLIANCE_REVIEWER_URL", _DEFAULT_SERVICE_URL)
    return f"{base.rstrip('/')}/review"


def _timeout_seconds() -> float:
    return float(
        os.environ.get("COMPLIANCE_REVIEWER_TIMEOUT_SECONDS", _DEFAULT_TIMEOUT_SECONDS)
    )


def _escalated_response(reason: str) -> dict:
    return {
        "compliance_verdict": "block",
        "compliance_flags": [
            {"code": "COMPLIANCE_REVIEWER_UNAVAILABLE", "detail": reason}
        ],
    }


def _build_request(state: TriageState) -> dict:
    exception = state["exception"]
    payment = exception["payment"]
    recommendation = state["recommendation"]

    return {
        "exception_id": state["exception_id"],
        "rule_code": exception["ruleCode"],
        "payment": {
            "end_to_end_id": payment["endToEndId"],
            "debtor_iban": payment["debtorIban"],
            "creditor_iban": payment["creditorIban"],
            "amount": payment["amount"],
            "currency": payment["currency"],
        },
        "recommendation": {
            "action": recommendation["action"],
            "rationale": recommendation["rationale"],
            "confidence": recommendation["confidence"],
        },
        "approval_pending": True,
        "flagged_jurisdictions": sorted(FLAGGED_JURISDICTIONS),
        "amount_limit": _AMOUNT_LIMIT,
    }


@traced_agent("compliance_review")
@traced_node("compliance_review")
async def compliance_review(state: TriageState) -> dict:
    request_body = _build_request(state)

    # Carries this run's trace context across the process boundary (same
    # W3C traceparent approach as the Kafka header in kafka_resume.py), so
    # the compliance-reviewer service's own span lands as a child of this
    # node's span in Jaeger, not a disconnected second trace.
    headers: dict[str, str] = {}
    inject(headers)

    try:
        async with httpx.AsyncClient(timeout=_timeout_seconds()) as client:
            response = await client.post(
                _service_url(), json=request_body, headers=headers
            )
            response.raise_for_status()
    except httpx.HTTPError as exc:
        return _escalated_response(
            f"compliance-reviewer call failed: {type(exc).__name__}: {exc}"
        )

    body = response.json()
    return {
        "compliance_verdict": body["verdict"],
        "compliance_flags": body.get("flags", []),
    }
