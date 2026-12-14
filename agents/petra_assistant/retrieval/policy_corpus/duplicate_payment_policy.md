---
doc_id: POL-DUPLICATE
title: Duplicate Payment Exception Handling
rule_code: DUPLICATE
---

## Scope

Applies when a payment matches an already-cleared payment on end-to-end ID,
creditor IBAN and amount within the same value-date window.

## Root causes

Most duplicates come from a client resubmitting a file after a timeout or
error on their side without checking whether the original cleared. A smaller
share come from a genuine second, intentional payment that happens to share
an end-to-end ID because the client's own system reused a reference.

## Recommended handling

Reject the duplicate by default. Only release it if the client confirms in
writing that two separate payments were intended and provides a distinguishing
reference for the second one. Never release a duplicate on the strength of
the payment file alone.

## Escalation

Escalate to a senior approver, rather than deciding at the first level, when
the duplicate's amount exceeds the standard per-payment limit, or when the
same creditor IBAN has triggered this rule more than twice in 30 days, which
may indicate a client-side integration bug rather than a one-off resubmission.
