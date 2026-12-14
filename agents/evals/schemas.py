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

    # None means "don't check the action for this case" - used by the
    # jurisdiction case, which only asserts severity/data_sensitive.
    expected_actions: list[str] | None = None
    expected_doc_ids: list[str] = []
    expected_severity: str | None = None
    expected_data_sensitive: bool | None = None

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

    latency_seconds: float
    input_tokens: int
    output_tokens: int
    estimated_cost_usd: float
    model: str | None

    error: str | None = None
