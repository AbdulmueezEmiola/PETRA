---
doc_id: POL-RECON
title: Reconciliation Mismatch Exception Handling
rule_code: RECON_MISMATCH
---

## Scope

Applies when the core-banking confirmation for a payment disagrees with the
ledger entry this system recorded - most often a settled amount that does
not match the posted amount.

## Root causes

A small mismatch (under one currency unit) is usually a rounding difference
between this system's ledger and the core-banking system's own rounding
rules. A larger mismatch usually means the core-banking system applied a fee
or partial settlement that this system was not told about in advance.

## Recommended handling

For a rounding-sized mismatch, release and let the ledger record the
core-banking system's settled amount as authoritative. For a larger
mismatch, do not release: this is a sign of a real discrepancy between what
this system believes happened and what actually happened in the ledger of
record, and needs investigation before any resolution, not just a decision
to pay or not pay.

## Escalation

Always escalate a reconciliation mismatch above the rounding threshold to a
senior approver with core-banking access, rather than resolving it from the
payment data alone.
