"""Typed state threaded through every node of the triage graph.

Everything here is JSON-serializable (plain dict/list/str/float, not Pydantic
model instances) because the Redis checkpointer persists this state between
graph steps, including across the human_approval interrupt.
"""

from __future__ import annotations

from typing import Any, TypedDict


class TriageState(TypedDict, total=False):
    exception_id: str

    # populated by classify_severity
    exception: dict[str, Any] | None
    severity: str | None
    data_sensitive: bool | None
    provider_tier: str | None

    # populated by retrieve_context
    evidence: list[dict[str, Any]]
    similar_cases: list[dict[str, Any]]

    # populated by draft_recommendation
    recommendation: dict[str, Any] | None

    # populated by verify_citations
    citations_verified: list[dict[str, Any]]
    citations_flagged: list[dict[str, Any]]

    # populated by critique
    critique: dict[str, Any] | None
    retry_count: int
    escalated: bool

    # populated by the supervisor's reconciliation specialist (only for
    # RECON_MISMATCH/DUPLICATE rule codes; absent otherwise)
    expected_payment_match: dict[str, Any] | None
    reconciliation_finding: dict[str, Any] | None

    # populated by the supervisor's compliance-review specialist
    compliance_verdict: str | None
    compliance_flags: list[dict[str, Any]]

    # populated after human_approval resumes
    decision: str | None
    decided_by: str | None
    decision_reason: str | None

    # populated by finalize
    final_status: str | None
