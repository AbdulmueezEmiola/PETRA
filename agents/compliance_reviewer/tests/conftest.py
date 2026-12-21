from __future__ import annotations

from compliance_reviewer.schemas import Action, PaymentSummary, RecommendationSummary, ReviewRequest

_FLAGGED = ["ZZ", "QM", "XA"]  # same synthetic range petra_assistant's classify_severity uses


def make_request(
    *,
    debtor_iban: str = "GB29NWBK60161331926819",
    creditor_iban: str = "DE89370400440532013000",
    amount: float = 1000.0,
    amount_limit: float = 10_000.0,
    action: Action = Action.RELEASE,
    rationale: str = "Standard clear-cut case, released per policy.",
    confidence: float = 0.9,
    approval_pending: bool = True,
    rule_code: str = "IBAN_CHECKSUM",
    flagged_jurisdictions: list[str] | None = None,
) -> ReviewRequest:
    return ReviewRequest(
        exception_id="exc-1",
        rule_code=rule_code,
        payment=PaymentSummary(
            end_to_end_id="INV-1001",
            debtor_iban=debtor_iban,
            creditor_iban=creditor_iban,
            amount=amount,
            currency="EUR",
        ),
        recommendation=RecommendationSummary(action=action, rationale=rationale, confidence=confidence),
        approval_pending=approval_pending,
        flagged_jurisdictions=flagged_jurisdictions if flagged_jurisdictions is not None else _FLAGGED,
        amount_limit=amount_limit,
    )
