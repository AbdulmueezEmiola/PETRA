"""Structured-output contracts for the triage graph.

The model is never allowed to answer in free text alone: draft_recommendation
must fill this schema, and verify_citations checks every citation against the
evidence actually retrieved that run before anything reaches a human.
"""

from __future__ import annotations

from enum import Enum

from pydantic import BaseModel, Field


class Action(str, Enum):
    RELEASE = "release"
    REJECT = "reject"
    ESCALATE = "escalate"


class Citation(BaseModel):
    doc_id: str = Field(
        description="The doc_id of the retrieved evidence chunk this citation relies on, exactly as given in the evidence."
    )
    chunk_id: str = Field(
        description="The chunk_id of the retrieved evidence chunk this citation relies on, exactly as given in the evidence."
    )
    quote: str = Field(description="The exact policy text this citation relies on.")


class Recommendation(BaseModel):
    action: Action
    citations: list[Citation] = Field(
        min_length=1,
        description=(
            "Every retrieved evidence chunk this recommendation relies on. Required: at "
            "least one citation. Every chunk_id you reference in your rationale must "
            "appear here - never leave this empty if your rationale cites evidence."
        ),
    )
    rationale: str
    confidence: float = Field(ge=0.0, le=1.0)


class EvidenceChunk(BaseModel):
    doc_id: str
    chunk_id: str
    text: str
    score: float


class SimilarCase(BaseModel):
    exception_id: str
    rule_code: str
    message: str
    decision: str
    reason: str | None
    decided_at: str
    score: float


class Critique(BaseModel):
    confidence: float = Field(ge=0.0, le=1.0)
    contradicts_policy: bool
    notes: str


class SeverityAssessment(BaseModel):
    severity: str = Field(description="One of Low, Medium, High, Critical.")
    data_sensitive: bool
    rationale: str
