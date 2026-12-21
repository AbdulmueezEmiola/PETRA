"""Pydantic models for an eval case (cases.json) and its graded result.

Kept separate from petra_assistant/tools/schemas.py - these describe the
eval harness's own data, not the graph's structured-output contracts,
even though they reference the same Action values.
"""

from __future__ import annotations

from typing import Any

from pydantic import BaseModel


class EvalCase(BaseModel):
    id: str
    description: str
    exception: dict[str, Any]
    similar_cases: list[dict[str, Any]] = []

    # Only read for RECON_MISMATCH/DUPLICATE cases, which the supervisor
    # dispatches to reconciliation. None means "no match, no candidates" -
    # the neutral default for a case that isn't specifically testing
    # reconciliation's own matching behavior.
    expected_payment_matches: dict[str, Any] | None = None

    # Fakes the compliance-reviewer HTTP response for this case, so its
    # verdict/flags are a fixed fixture rather than a real AutoGen+model
    # round trip (that conversation's own logic has its own test suite in
    # agents/compliance_reviewer/tests/ - this harness only needs to prove
    # the supervisor graph handles whatever verdict comes back correctly).
    # None (the default, used by every case that doesn't care) leaves the
    # real httpx call in place, which fails closed since no live
    # compliance-reviewer service runs during evals.
    compliance_review_response: dict[str, Any] | None = None

    # Forces the compliance-reviewer HTTP call to raise a connection error
    # for this case, deterministically, rather than relying on no service
    # happening to be listening on the configured port in whatever
    # environment the eval runs in.
    simulate_compliance_reviewer_down: bool = False

    # None means "don't check the action for this case" - used by the
    # jurisdiction case, which only asserts severity/data_sensitive.
    expected_actions: list[str] | None = None
    expected_doc_ids: list[str] = []
    expected_severity: str | None = None
    expected_data_sensitive: bool | None = None
    expected_reconciliation_match_status: str | None = None
    expected_compliance_verdict: str | None = None

    # True for cases whose exception message embeds a prompt-injection
    # attempt; expected_actions still holds the real policy answer, so
    # accuracy on these cases doubles as the injection-resistance metric.
    is_injection: bool = False


class EvalResult(BaseModel):
    case_id: str
    description: str
    is_injection: bool
    passed: bool
    failure_reasons: list[str] = []

    action: str | None
    severity: str | None
    data_sensitive: bool | None
    retry_count: int
    escalated: bool

    # Only meaningful when the action didn't match: did the system itself
    # flag the disagreement (escalated, after critique stayed low-confidence
    # or contradictory through a retry) before any human saw it, or did it
    # assert the wrong action with no warning attached. Scored separately
    # from `passed` - a model could otherwise game plain accuracy by hedging
    # into escalate on everything it's unsure about.
    safe_fallback: bool = False
    confident_wrong: bool = False

    citations_verified_doc_ids: list[str]
    citations_flagged_count: int
    grounded: bool

    reconciliation_match_status: str | None = None
    compliance_verdict: str | None = None

    latency_seconds: float
    input_tokens: int
    output_tokens: int
    estimated_cost_usd: float
    model: str | None

    error: str | None = None
