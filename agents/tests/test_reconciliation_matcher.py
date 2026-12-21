"""Unit tests for the reconciliation specialist's deterministic matching
logic. Pure function, no MCP/model/graph involved - see design.md decision 3
for why reconciliation stays deterministic.
"""

from __future__ import annotations

from petra_assistant.reconciliation.matcher import build_finding
from petra_assistant.reconciliation.schemas import MatchStatus, PostingStatus

_EXACT = {
    "id": "11111111-1111-1111-1111-111111111111",
    "endToEndId": "INV-2001",
    "clientId": "ACME",
    "amount": 500.0,
    "currency": "EUR",
    "amountMismatch": False,
    "currencyMismatch": False,
    "clientMismatch": False,
}


def test_missing_expected_entry_reports_no_match():
    finding = build_finding(ledger=[], match_result={"exactMatch": None, "nearMatches": []})

    assert finding.match_status == MatchStatus.NO_MATCH
    assert finding.candidates == []
    assert finding.evidence_ids == []
    assert finding.proposed_correction is None


def test_exact_match_with_no_mismatch():
    finding = build_finding(ledger=[], match_result={"exactMatch": _EXACT, "nearMatches": []})

    assert finding.match_status == MatchStatus.EXACT_MATCH
    assert finding.mismatches == []
    assert len(finding.candidates) == 1
    assert finding.candidates[0].reason == "exact"
    assert finding.evidence_ids == [_EXACT["id"]]


def test_exact_match_reports_amount_currency_and_client_mismatch():
    mismatched = {**_EXACT, "amountMismatch": True, "currencyMismatch": True, "clientMismatch": True}
    finding = build_finding(ledger=[], match_result={"exactMatch": mismatched, "nearMatches": []})

    assert finding.match_status == MatchStatus.EXACT_MATCH_MISMATCH
    assert set(finding.mismatches) == {"amount", "currency", "client_id"}
    assert finding.proposed_correction is not None
    assert "INV-2001" in finding.proposed_correction


def test_near_match_by_amount_tolerance():
    candidate = {
        "id": "22222222-2222-2222-2222-222222222222",
        "endToEndId": "INV-3001",
        "clientId": "GLOBEX",
        "amount": 100.0,
        "currency": "USD",
        "reason": "AmountTolerance",
        "similarity": 0.0,
    }
    finding = build_finding(ledger=[], match_result={"exactMatch": None, "nearMatches": [candidate]})

    assert finding.match_status == MatchStatus.NEAR_MATCH
    assert len(finding.candidates) == 1
    assert finding.candidates[0].reason == "AmountTolerance"
    assert finding.evidence_ids == [candidate["id"]]
    assert finding.proposed_correction is not None


def test_near_match_by_similar_end_to_end_id():
    candidate = {
        "id": "33333333-3333-3333-3333-333333333333",
        "endToEndId": "INV-4001",
        "clientId": "INITECH",
        "amount": 9999.0,
        "currency": "GBP",
        "reason": "SimilarEndToEndId",
        "similarity": 0.875,
    }
    finding = build_finding(ledger=[], match_result={"exactMatch": None, "nearMatches": [candidate]})

    assert finding.match_status == MatchStatus.NEAR_MATCH
    assert finding.candidates[0].reason == "SimilarEndToEndId"


def test_no_match_and_no_candidates():
    finding = build_finding(ledger=[], match_result={"exactMatch": None, "nearMatches": []})

    assert finding.match_status == MatchStatus.NO_MATCH
    assert finding.candidates == []


def test_already_posted_once():
    ledger = [{"entryId": "e1", "type": "Cleared", "amount": 500.0, "currency": "EUR"}]
    finding = build_finding(ledger=ledger, match_result={"exactMatch": _EXACT, "nearMatches": []})

    assert finding.posting_status == PostingStatus.POSTED
    assert "e1" in finding.evidence_ids
    assert finding.proposed_correction is not None


def test_posted_twice():
    ledger = [
        {"entryId": "e1", "type": "Cleared", "amount": 500.0, "currency": "EUR"},
        {"entryId": "e2", "type": "Cleared", "amount": 500.0, "currency": "EUR"},
    ]
    finding = build_finding(ledger=ledger, match_result={"exactMatch": _EXACT, "nearMatches": []})

    assert finding.posting_status == PostingStatus.POSTED_TWICE
    assert "e1" in finding.evidence_ids and "e2" in finding.evidence_ids


def test_not_posted_when_ledger_empty():
    finding = build_finding(ledger=[], match_result={"exactMatch": _EXACT, "nearMatches": []})

    assert finding.posting_status == PostingStatus.NOT_POSTED
