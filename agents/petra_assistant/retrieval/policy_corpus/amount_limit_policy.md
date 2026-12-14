---
doc_id: POL-AMOUNT-LIMIT
title: Amount Limit Exception Handling
rule_code: AMOUNT_LIMIT
---

## Scope

Applies when a single payment's amount exceeds the per-payment limit
configured for the originating client.

## Root causes

Large payments are usually legitimate: a client's infrequent large invoice,
a payroll run, or a one-off settlement. The limit exists to force a human
look at unusually large movements, not because large payments are inherently
suspect.

## Recommended handling

Release the payment once the amount is corroborated against the client's
invoice or contract reference in the remittance information, and the
beneficiary IBAN matches a previously paid beneficiary for that client. Treat
a large payment to a brand-new beneficiary IBAN with more caution than a
large payment to a known one.

## Escalation

Escalate rather than decide at the first level when the amount exceeds five
times the client's configured limit, or when the beneficiary IBAN has never
received a payment from this client before. Both of these combined with a
flagged jurisdiction should always escalate rather than release.
