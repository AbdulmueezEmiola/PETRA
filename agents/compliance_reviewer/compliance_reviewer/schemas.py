"""Request/response contracts for the compliance-reviewer HTTP endpoint.

Everything the service needs arrives in ReviewRequest - it has no MCP,
database, or Kafka access of its own (see design.md decision 6), so the
flagged-jurisdiction list and amount limit are request fields, not
constants looked up here.
"""

from __future__ import annotations

from enum import Enum

from pydantic import BaseModel, Field


class Action(str, Enum):
    RELEASE = "release"
    REJECT = "reject"
    ESCALATE = "escalate"


class PaymentSummary(BaseModel):
    end_to_end_id: str
    debtor_iban: str
    creditor_iban: str
    amount: float
    currency: str


class RecommendationSummary(BaseModel):
    action: Action
    rationale: str
    confidence: float = Field(ge=0.0, le=1.0)


class ReviewRequest(BaseModel):
    exception_id: str
    rule_code: str
    payment: PaymentSummary
    recommendation: RecommendationSummary
    approval_pending: bool = Field(
        description="True if this run is still correctly headed to a human-approval gate. "
        "False means something in the run would finalize without one - always a compliance failure."
    )
    flagged_jurisdictions: list[str] = Field(
        description="ISO-3166 country codes this instance treats as flagged. Synthetic test data, "
        "passed in by the caller since this service has no MCP/DB access of its own."
    )
    amount_limit: float


class Verdict(str, Enum):
    PASS = "pass"
    FLAGS = "flags"
    BLOCK = "block"


class Flag(BaseModel):
    code: str
    detail: str


class ReviewResponse(BaseModel):
    verdict: Verdict
    flags: list[Flag] = Field(default_factory=list)
