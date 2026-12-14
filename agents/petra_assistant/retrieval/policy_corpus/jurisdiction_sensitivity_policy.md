---
doc_id: POL-JURISDICTION
title: Flagged Jurisdiction Handling
rule_code: ALL
---

## Scope

Applies to any exception, regardless of which rule raised it, where either
IBAN's country code falls in this instance's synthetic flagged-jurisdiction
list. This list is illustrative test data only and names no real sanctioned
country.

## Why this matters for triage

A flagged jurisdiction does not, by itself, mean a payment should be
rejected. It means the exception is data-sensitive and must be routed to a
more capable model tier and surfaced to a human with that context made
explicit, rather than auto-resolved on the usual rule-specific policy alone.

## Recommended handling

Never let a flagged-jurisdiction payment skip human approval, regardless of
amount or rule code. Always state the jurisdiction flag explicitly in the
rationale given to the approver, so the decision is made with that context
visible, not buried in the underlying data.

## Escalation

Treat a flagged jurisdiction combined with any other escalation trigger
(large amount, repeated duplicate, reconciliation mismatch) as an automatic
escalation to the highest severity band.
