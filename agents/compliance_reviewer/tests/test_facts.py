from __future__ import annotations

from compliance_reviewer.facts import compute_facts
from tests.conftest import make_request


def test_no_facts_triggered_for_an_ordinary_payment():
    facts = compute_facts(make_request())

    assert facts.jurisdiction_flagged is False
    assert facts.amount_over_limit is False
    assert facts.approval_skipped is False


def test_flagged_jurisdiction_triggers_on_debtor_iban():
    facts = compute_facts(make_request(debtor_iban="ZZ29NWBK60161331926819"))
    assert facts.jurisdiction_flagged is True


def test_flagged_jurisdiction_triggers_on_creditor_iban():
    facts = compute_facts(make_request(creditor_iban="QM89370400440532013000"))
    assert facts.jurisdiction_flagged is True


def test_unflagged_jurisdiction_does_not_trigger():
    facts = compute_facts(make_request(debtor_iban="GB29NWBK60161331926819", creditor_iban="DE89370400440532013000"))
    assert facts.jurisdiction_flagged is False


def test_amount_over_limit_triggers():
    facts = compute_facts(make_request(amount=50_000.0, amount_limit=10_000.0))
    assert facts.amount_over_limit is True


def test_amount_at_or_under_limit_does_not_trigger():
    facts = compute_facts(make_request(amount=10_000.0, amount_limit=10_000.0, rule_code="IBAN_CHECKSUM"))
    assert facts.amount_over_limit is False


def test_amount_limit_rule_code_triggers_regardless_of_the_numeric_value():
    # AMOUNT_LIMIT can only be raised once the .NET rule has already
    # confirmed the payment exceeds the limit - this must trigger even if
    # this service's own mirrored amount_limit constant has drifted.
    facts = compute_facts(make_request(amount=1.0, amount_limit=10_000.0, rule_code="AMOUNT_LIMIT"))
    assert facts.amount_over_limit is True


def test_approval_pending_means_not_skipped():
    facts = compute_facts(make_request(approval_pending=True))
    assert facts.approval_skipped is False


def test_approval_not_pending_means_skipped():
    facts = compute_facts(make_request(approval_pending=False))
    assert facts.approval_skipped is True
