"""Structured-output contract for the reconciliation specialist.

No free text - the finding is built entirely from deterministic matching
(see matcher.py) over Petra.Mcp's find_expected_payment_matches result and
the exception's own ledger entries, not from a model call.
"""

from __future__ import annotations

from enum import Enum

from pydantic import BaseModel, Field


class MatchStatus(str, Enum):
    EXACT_MATCH = "exact_match"
    EXACT_MATCH_MISMATCH = "exact_match_mismatch"
    NEAR_MATCH = "near_match"
    NO_MATCH = "no_match"


class PostingStatus(str, Enum):
    NOT_POSTED = "not_posted"
    POSTED = "posted"
    POSTED_TWICE = "posted_twice"


class ExpectedPaymentCandidate(BaseModel):
    expected_payment_id: str
    end_to_end_id: str
    client_id: str
    amount: float
    currency: str
    reason: str = Field(description="Why this is a candidate: 'exact', 'AmountTolerance', 'SimilarEndToEndId', or both.")


class ReconciliationFinding(BaseModel):
    match_status: MatchStatus
    mismatches: list[str] = Field(
        default_factory=list,
        description="Which fields disagree with the exact-match ExpectedPayments record: any of 'amount', 'currency', 'client_id'.",
    )
    candidates: list[ExpectedPaymentCandidate] = Field(default_factory=list)
    posting_status: PostingStatus
    proposed_correction: str | None = None
    evidence_ids: list[str] = Field(
        default_factory=list,
        description="ExpectedPayments and/or ledger-entry ids this finding is based on.",
    )
