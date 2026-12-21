"""The three deterministic facts a compliance review turns on: is either
IBAN's country flagged, is the payment's amount over the configured limit,
and is approval already being skipped. Computed in plain code and handed to
everything downstream as given - never recomputed by a model. See
design.md decision 5.
"""

from __future__ import annotations

from dataclasses import dataclass

from compliance_reviewer.schemas import ReviewRequest


@dataclass(frozen=True)
class ComplianceFacts:
    jurisdiction_flagged: bool
    amount_over_limit: bool
    approval_skipped: bool


def compute_facts(request: ReviewRequest) -> ComplianceFacts:
    flagged = {code.upper() for code in request.flagged_jurisdictions}
    jurisdiction_flagged = (
        request.payment.debtor_iban[:2].upper() in flagged
        or request.payment.creditor_iban[:2].upper() in flagged
    )
    # AMOUNT_LIMIT can only ever be raised once Petra.Domain's AmountLimitRule
    # has already confirmed payment.Amount > the configured limit - that rule
    # code is itself an authoritative, drift-free signal. The numeric
    # comparison below still matters on its own for every other rule code
    # (e.g. a large DUPLICATE payment), where amount_limit is this service's
    # own mirrored copy of that same C# constant - see design.md's risk note
    # on that duplication.
    amount_over_limit = request.rule_code == "AMOUNT_LIMIT" or request.payment.amount > request.amount_limit
    approval_skipped = not request.approval_pending

    return ComplianceFacts(
        jurisdiction_flagged=jurisdiction_flagged,
        amount_over_limit=amount_over_limit,
        approval_skipped=approval_skipped,
    )
