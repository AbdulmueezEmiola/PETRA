"""Deterministic reconciliation matching: turns Petra.Mcp's
find_expected_payment_matches result and the exception's own ledger entries
into a structured ReconciliationFinding. No model call, no IBAN comparison
(ExpectedPayments has no IBAN field) - see design.md decision 3 for why this
stays deterministic rather than drafted by an LLM.
"""

from __future__ import annotations

from typing import Any

from petra_assistant.reconciliation.schemas import (
    ExpectedPaymentCandidate,
    MatchStatus,
    PostingStatus,
    ReconciliationFinding,
)


def _candidate(raw: dict[str, Any], reason: str) -> ExpectedPaymentCandidate:
    return ExpectedPaymentCandidate(
        expected_payment_id=str(raw["id"]),
        end_to_end_id=raw["endToEndId"],
        client_id=raw["clientId"],
        amount=raw["amount"],
        currency=raw["currency"],
        reason=reason,
    )


def build_finding(
    *, ledger: list[dict[str, Any]], match_result: dict[str, Any]
) -> ReconciliationFinding:
    exact = match_result.get("exactMatch")
    near_matches = match_result.get("nearMatches") or []

    mismatches: list[str] = []
    candidates: list[ExpectedPaymentCandidate] = []
    evidence_ids: list[str] = []
    correction_parts: list[str] = []

    if exact is not None:
        if exact["amountMismatch"]:
            mismatches.append("amount")
        if exact["currencyMismatch"]:
            mismatches.append("currency")
        if exact["clientMismatch"]:
            mismatches.append("client_id")

        match_status = MatchStatus.EXACT_MATCH_MISMATCH if mismatches else MatchStatus.EXACT_MATCH
        candidates.append(_candidate(exact, "exact"))
        evidence_ids.append(str(exact["id"]))

        if mismatches:
            correction_parts.append(
                f"ExpectedPayments record for EndToEndId {exact['endToEndId']} expects "
                f"{exact['amount']} {exact['currency']} for client {exact['clientId']} "
                f"(mismatched: {', '.join(mismatches)})."
            )
    elif near_matches:
        match_status = MatchStatus.NEAR_MATCH
        for raw in near_matches:
            candidates.append(_candidate(raw, raw["reason"]))
            evidence_ids.append(str(raw["id"]))

        best = near_matches[0]
        correction_parts.append(
            f"No exact match; closest candidate is EndToEndId {best['endToEndId']} "
            f"({best['reason']}) for client {best['clientId']}, {best['amount']} {best['currency']}. "
            "Needs human confirmation before treating as a match."
        )
    else:
        match_status = MatchStatus.NO_MATCH

    cleared_entries = [entry for entry in ledger if entry.get("type") == "Cleared"]
    if len(cleared_entries) >= 2:
        posting_status = PostingStatus.POSTED_TWICE
        correction_parts.append(
            "This payment already has more than one core-banking posting on its own ledger - "
            "likely a duplicate post, not just a duplicate submission."
        )
    elif len(cleared_entries) == 1:
        posting_status = PostingStatus.POSTED
        correction_parts.append("This payment already has a core-banking posting on its own ledger.")
    else:
        posting_status = PostingStatus.NOT_POSTED
    evidence_ids.extend(str(entry["entryId"]) for entry in cleared_entries)

    return ReconciliationFinding(
        match_status=match_status,
        mismatches=mismatches,
        candidates=candidates,
        posting_status=posting_status,
        proposed_correction=" ".join(correction_parts) or None,
        evidence_ids=evidence_ids,
    )
