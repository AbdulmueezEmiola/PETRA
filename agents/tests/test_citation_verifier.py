"""Pure unit test for the programmatic citation check: a citation only
survives if its chunk_id was actually retrieved this run - the model gets
no benefit of the doubt.
"""

from __future__ import annotations

from petra_assistant.tools.schemas import Action, Citation, Recommendation
from petra_assistant.verification.citation_verifier import verify_citations


def _recommendation(citations: list[Citation]) -> Recommendation:
    return Recommendation(action=Action.ESCALATE, rationale="test", citations=citations, confidence=0.8)


def test_citation_with_retrieved_chunk_id_is_verified():
    citation = Citation(doc_id="POL-IBAN", chunk_id="POL-IBAN:0", quote="some policy text")
    verified, flagged = verify_citations(_recommendation([citation]), {"POL-IBAN:0"})

    assert verified == [citation]
    assert flagged == []


def test_citation_with_unretrieved_chunk_id_is_flagged_not_kept():
    citation = Citation(doc_id="POL-IBAN", chunk_id="POL-IBAN:99", quote="invented text")
    verified, flagged = verify_citations(_recommendation([citation]), {"POL-IBAN:0"})

    assert verified == []
    assert flagged == [citation]


def test_mixed_citations_are_split():
    real = Citation(doc_id="POL-IBAN", chunk_id="POL-IBAN:0", quote="real")
    invented = Citation(doc_id="POL-IBAN", chunk_id="POL-IBAN:99", quote="invented")
    verified, flagged = verify_citations(_recommendation([real, invented]), {"POL-IBAN:0"})

    assert verified == [real]
    assert flagged == [invented]


def test_no_citations_returns_two_empty_lists():
    # Recommendation itself now requires at least one citation (min_length=1) -
    # bypass that with model_construct, since this test is about
    # verify_citations' own defensive handling of an empty list, not whether
    # Recommendation can be built with zero citations.
    empty = Recommendation.model_construct(
        action=Action.ESCALATE, rationale="test", citations=[], confidence=0.8
    )
    verified, flagged = verify_citations(empty, {"POL-IBAN:0"})

    assert verified == []
    assert flagged == []
